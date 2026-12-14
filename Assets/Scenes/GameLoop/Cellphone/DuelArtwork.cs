using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MistEra.Duels
{
    // Only enabled mods participate. Never make the MDPro installation a runtime dependency.
    internal sealed class DuelArtwork : IDisposable
    {
        const int MaxCachedSprites = 320;
        const int TrimTargetSprites = 256;

        readonly Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>();
        readonly Dictionary<int, long> lastUsed = new Dictionary<int, long>();
        readonly Dictionary<string, Sprite> frames = new Dictionary<string, Sprite>();
        static readonly string[] Extensions = { ".png", ".jpg", ".webp" };
        readonly HashSet<int> showing = new HashSet<int>();
        readonly List<int> expired = new List<int>();
        readonly Dictionary<int, List<Action<int, Sprite>>> pending = new Dictionary<int, List<Action<int, Sprite>>>();
        readonly HashSet<int> inFlight = new HashSet<int>();
        readonly ConcurrentQueue<LoadedBytes> readyQueue = new ConcurrentQueue<LoadedBytes>();
        readonly string eraRoot = Environment.GetEnvironmentVariable("ERAOCG_HOME") ?? @"D:\Era Repository\[本体]eraOCG2";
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

        public void BeginPage() => showing.Clear();

        public void Trim()
        {
            if (sprites.Count <= MaxCachedSprites) return;
            expired.Clear();
            foreach (var id in sprites.Keys) if (!showing.Contains(id)) expired.Add(id);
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

        internal static string Find(int id, IList<ModInfo> mods, string root)
        {
            if (id <= 0) return null;
            var match = FindMod(id.ToString(), mods);
            if (match != null || string.IsNullOrEmpty(root)) return match;
            string path = Path.Combine(root, "resources", "DUEL", id + "_DUEL");
            if (File.Exists(path + ".png")) return path + ".png";
            return File.Exists(path + ".webp") ? path + ".webp" : null;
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

        public Sprite Get(int id)
        {
            if (TryGetCached(id, out var sprite)) return sprite;
            sprite = Load(id);
            sprites[id] = sprite;
            lastUsed[id] = ++useTick;
            return sprite;
        }

        public void RequestAsync(int id, Action<int, Sprite> onReady)
        {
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

            var mods = scr_System_Serializer.current?.Mods;
            string path = Find(id, mods, eraRoot);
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

        Sprite Load(int id, string frame = null)
        {
            try
            {
                var mods = scr_System_Serializer.current?.Mods;
                string path = frame == null ? Find(id, mods, eraRoot) : FindMod(frame, mods);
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
            frames.Clear();
            sprites.Clear();
            lastUsed.Clear();
            showing.Clear();
        }
    }
}
