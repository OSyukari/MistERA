using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MistEra.Duels
{
    // Prefer enabled mods. Local OCG illustrations are optional and never enter deck data.
    internal sealed class DuelArtwork : IDisposable
    {
        const int MaxCachedSprites = 320;
        const int TrimTargetSprites = 256;

        readonly Dictionary<int, int[]> available = new Dictionary<int, int[]>();
        static string Preference(int id) => "Duel.Art." + id;

        static string CardPath(int id, bool local = true)
        {
            string key = id.ToString();
            string mod = FindMod(key, scr_System_Serializer.current?.Mods);
            if (mod != null || !local) return mod;
            string home = Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3";
            string file = Path.Combine(home, "Picture", "Art", key + ".jpg");
            return File.Exists(file) ? file : null;
        }

        int[] Available(CardsDB.CardInfo card)
        {
            if (card.alternateArt == null) return Array.Empty<int>();
            int id = card.id;
            if (!available.TryGetValue(id, out var found))
            {
                var prints = new int[card.alternateArt.Length + 1];
                prints[0] = id;
                card.alternateArt.CopyTo(prints, 1);
                available[id] = found = Array.FindAll(prints, print => CardPath(print) != null);
            }
            return found;
        }

        public bool CanCycle(CardsDB.CardInfo card) => Available(card).Length > 1;

        static int NextPrint(int[] choices, int current, bool wrap)
        {
            int next = Array.IndexOf(choices, current) + 1;
            if (next < choices.Length) return choices[next];
            return wrap && choices.Length != 0 ? choices[0] : 0;
        }

        int SelectedPrint(CardsDB.CardInfo card)
        {
            var choices = Available(card);
            if (choices.Length == 0) return card.id;
            int saved = PlayerPrefs.GetInt(Preference(card.id), card.id);
            return Array.IndexOf(choices, saved) < 0 ? choices[0] : saved;
        }

        // Replace the cached face only after a successful decode. Callbacks and
        // pooled tiles always use the original password, even during a switch.
        public bool Cycle(CardsDB.CardInfo card, bool wrap)
        {
            int id = card.id;
            var choices = Available(card);
            if (choices.Length < 2) return false;
            int print = SelectedPrint(card);
            for (int i = 1; i < choices.Length; i++)
            {
                print = NextPrint(choices, print, wrap);
                if (print == 0) return false;
                var next = Load(print);
                if (next == null) continue;
                if (sprites.TryGetValue(id, out var previous)) Release(previous);
                sprites[id] = next;
                lastUsed[id] = ++useTick;
                PlayerPrefs.SetInt(Preference(id), print);
                return true;
            }
            return false;
        }

        readonly Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>();
        readonly Dictionary<int, long> lastUsed = new Dictionary<int, long>();
        readonly Dictionary<string, Sprite> frames = new Dictionary<string, Sprite>();
        static readonly string[] Extensions = { ".png", ".jpg", ".webp" };
        readonly HashSet<int> showing = new HashSet<int>();
        readonly HashSet<int> setupCards = new HashSet<int>();
        readonly List<int> expired = new List<int>();
        readonly Dictionary<int, List<Action<int, Sprite>>> pending = new Dictionary<int, List<Action<int, Sprite>>>();
        readonly HashSet<int> inFlight = new HashSet<int>();
        readonly ConcurrentQueue<LoadedBytes> readyQueue = new ConcurrentQueue<LoadedBytes>();
        Sprite starFace, heartFace;
        long useTick;
        int generation;

        readonly struct LoadedBytes
        {
            public readonly int id;
            public readonly int generation;
            public readonly string path;
            public readonly byte[] bytes;
            public readonly string error;

            public LoadedBytes(int id, int generation, string path, byte[] bytes, string error)
            {
                this.id = id;
                this.generation = generation;
                this.path = path;
                this.bytes = bytes;
                this.error = error;
            }
        }

        public void BeginPage()
        {
            showing.Clear();
            setupCards.Clear();
        }

        // The setup decks stay visible behind the picker as its preview changes.
        public void KeepSetupCards() => setupCards.UnionWith(showing);

        public void BeginPickerPreview() => showing.Clear();

        public void Trim()
        {
            if (sprites.Count <= MaxCachedSprites) return;
            expired.Clear();
            foreach (var id in sprites.Keys) if (!showing.Contains(id) && !setupCards.Contains(id)) expired.Add(id);
            expired.Sort((a, b) =>
            {
                lastUsed.TryGetValue(a, out long ta);
                lastUsed.TryGetValue(b, out long tb);
                return ta.CompareTo(tb);
            });
            int removeCount = Math.Min(expired.Count, sprites.Count - TrimTargetSprites);
            for (int i = 0; i < removeCount; i++)
            {
                int id = expired[i];
                Release(sprites[id]);
                sprites.Remove(id);
                lastUsed.Remove(id);
            }
        }

        internal static string FrameName(CardsDB.CardInfo card) => card?.type switch
        {
            "Normal Monster" => "Normal",
            "Effect Monster" => "Effect",
            "Ritual Monster" => "Ritual",
            "Fusion Monster" => "Fusion",
            "Synchro Monster" => "Synchro",
            "XYZ Monster" => "Xyz",
            "Link Monster" => "Link",
            "Pendulum Effect Monster" => "Pendulum",
            "Token" => "Token",
            "Spell Card" => "Spell",
            "Trap Card" => "Trap",
            _ => null
        };

        public Sprite Attribute(CardsDB.CardInfo card)
        {
            if (card == null || card.type == "Spell Card" || card.type == "Trap Card" ||
                card.attribute == CardAttribute.None) return null;
            return FrameSprite(Path.Combine("Attributes", card.attribute.ToString()));
        }

        public Sprite Back() => FrameSprite(Path.Combine("Frames", "Back"));

        // Attribute emblems and sleeves are shared across all pooled tiles.
        Sprite FrameSprite(string name)
        {
            if (name == null) return null;
            if (frames.TryGetValue(name, out var sprite)) return sprite;
            return frames[name] = Load(0, name);
        }

        static string FindMod(string key, IList<ModInfo> mods)
        {
            if (mods == null) return null;
            for (int i = mods.Count - 1; i >= 0; i--)
            {
                var mod = mods[i];
                if (!mod.enabled || string.IsNullOrEmpty(mod.assetPacksPath)) continue;
                foreach (var extension in Extensions)
                {
                    var file = new FileInfo(Path.Combine(mod.assetPacksPath, "Cards", key + extension));
                    if (file.Exists && !mod.IsExcluded(file)) return file.FullName;
                }
            }
            return null;
        }

        // Shared Resources textures belong to Unity. Only the sprite wrappers are ours.
        public Sprite Face(CardsDB.CardInfo card, Sprite loaded)
        {
            if (loaded != null || card == null) return loaded;
            return card.tags?.Contains("E.R.A") == true
                ? Placeholder(ref heartFace, "Duel/HeartFace")
                : Placeholder(ref starFace, "Duel/StarFace");
        }

        static Sprite Placeholder(ref Sprite sprite, string path)
        {
            if (sprite != null) return sprite;
            var texture = Resources.Load<Texture2D>(path);
            if (texture != null)
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
            return sprite;
        }

        public bool TryGetCached(int id, out Sprite sprite)
        {
            showing.Add(id);
            if (sprites.TryGetValue(id, out sprite))
            {
                lastUsed[id] = ++useTick;
                return true;
            }
            return false;
        }

        public Sprite Get(CardsDB.CardInfo card)
        {
            int id = card.id;
            if (TryGetCached(id, out var sprite)) return sprite;
            sprite = Load(SelectedPrint(card), local: card.tags?.Contains("E.R.A") != true);
            sprites[id] = sprite;
            lastUsed[id] = ++useTick;
            return sprite;
        }

        public void RequestAsync(CardsDB.CardInfo card, Action<int, Sprite> onReady)
        {
            int id = card.id;
            if (id <= 0)
            {
                onReady?.Invoke(id, null);
                return;
            }
            if (TryGetCached(id, out var cached))
            {
                onReady?.Invoke(id, cached);
                return;
            }
            if (!pending.TryGetValue(id, out var callbacks))
                pending[id] = callbacks = new List<Action<int, Sprite>>(2);
            if (onReady != null) callbacks.Add(onReady);
            if (!inFlight.Add(id)) return;

            string path = CardPath(SelectedPrint(card), card.tags?.Contains("E.R.A") != true);
            if (path == null)
            {
                inFlight.Remove(id);
                sprites[id] = null;
                lastUsed[id] = ++useTick;
                FlushCallbacks(id, null);
                return;
            }

            int gen = generation;
            Task.Run(() =>
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    readyQueue.Enqueue(new LoadedBytes(id, gen, path, bytes, null));
                }
                catch (Exception ex)
                {
                    readyQueue.Enqueue(new LoadedBytes(id, gen, path, null, ex.Message));
                }
            });
        }

        public void CancelPending()
        {
            pending.Clear();
        }

        public void PumpAsync(int maxPerFrame = 4)
        {
            int processed = 0;
            while (processed < maxPerFrame && readyQueue.TryDequeue(out var item))
            {
                if (item.generation != generation) continue;
                processed++;
                inFlight.Remove(item.id);
                Sprite sprite;
                if (sprites.TryGetValue(item.id, out var existing))
                {
                    sprite = existing;
                }
                else if (item.error != null || item.bytes == null)
                {
                    if (item.error != null) Debug.LogWarning($"Card art {item.id}: {item.error}");
                    sprite = null;
                    sprites[item.id] = null;
                }
                else
                {
                    sprite = DecodeSprite(item.id.ToString(), item.path, item.bytes);
                    sprites[item.id] = sprite;
                }
                lastUsed[item.id] = ++useTick;
                FlushCallbacks(item.id, sprite);
            }
        }

        void FlushCallbacks(int id, Sprite sprite)
        {
            if (!pending.TryGetValue(id, out var callbacks)) return;
            pending.Remove(id);
            for (int i = 0; i < callbacks.Count; i++)
                callbacks[i]?.Invoke(id, sprite);
        }

        Sprite Load(int id, string frame = null, bool local = true)
        {
            try
            {
                var mods = scr_System_Serializer.current?.Mods;
                if (frame == null && id <= 0) return null;
                string path = frame != null ? FindMod(frame, mods) : CardPath(id, local);
                if (path == null) return null;
                var bytes = File.ReadAllBytes(path);
                return DecodeSprite(frame ?? id.ToString(), path, bytes);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Card art {frame ?? id.ToString()}: {ex.Message}");
                return null;
            }
        }

        static Sprite DecodeSprite(string label, string path, byte[] bytes)
        {
            Texture2D texture = null;
            try
            {
                if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                {
                    texture = WebP.Texture2DExt.CreateTexture2DFromWebP(bytes, false, false, out var error);
                    if (error != WebP.Error.Success) throw new InvalidDataException(error.ToString());
                }
                else
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!texture.LoadImage(bytes, true)) throw new InvalidDataException(path);
                }
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    Vector2.one * .5f);
            }
            catch (Exception ex)
            {
                if (texture != null) Object.Destroy(texture);
                Debug.LogWarning($"Card art {label}: {ex.Message}");
                return null;
            }
        }

        static void Release(Sprite sprite)
        {
            if (sprite == null) return;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }

        public void Dispose()
        {
            generation++;
            pending.Clear();
            inFlight.Clear();
            while (readyQueue.TryDequeue(out _)) { }
            foreach (var sprite in sprites.Values) Release(sprite);
            foreach (var frame in frames.Values) Release(frame);
            if (starFace != null) Object.Destroy(starFace);
            if (heartFace != null) Object.Destroy(heartFace);
            starFace = heartFace = null;
            frames.Clear();
            available.Clear();
            sprites.Clear();
            lastUsed.Clear();
            showing.Clear();
        }
    }
}
