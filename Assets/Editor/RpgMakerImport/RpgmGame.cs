using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

public enum RpgmEngine { None, MV, MZ, VXAce, Unsupported }

/// <summary>One RGSS3 MenuPictureSprite P[id] animation layer: keyframes (tick -> image name) looping over 0..MaxFrame.</summary>
public class RpgmMenuPictureSpriteDef
{
    public int Id;
    public int LayerIndex;
    public string ScriptFile = "";
    public int MaxFrame;
    /// <summary>Sorted (frameTick, imageName) keyframes.</summary>
    public readonly List<(int tick, string name)> Keyframes = new List<(int, string)>();
}

/// <summary>One LL_LoopAnimation "animations" entry: frames are paths under img/ll_loopanimation, each shown Ticks frames, looped forever.</summary>
public class RpgmLoopAnimationDef
{
    public string Id = "";
    /// <summary>Image path per step (the part before the first ',' of each line; SE name / volume / pitch / pan follow it).</summary>
    public readonly List<string> Frames = new List<string>();
    public int Ticks = 4;
    /// <summary>Some frame lines play a sound effect.</summary>
    public bool HasSe;
}

/// <summary>
/// An RPG Maker MV/MZ game folder (Plan_RpgMakerAnimConvert.md A1-A2): engine detection, the picture file index, image decryption
/// and the PictureAnimation plugin settings. Touches no Unity API, so a scan can run on a worker thread.
/// </summary>
public class RpgmGame
{
    static readonly byte[] PngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52 };
    static readonly byte[] RpgmvSignature = { 0x52, 0x50, 0x47, 0x4D, 0x56 }; // "RPGMV"
    const int FakeHeaderLength = 16;

    public string InputFolder;
    /// <summary>Folder holding js/, data/ and img/ (the game root, or its www/ on MV).</summary>
    public string Root;
    public string DataFolder;
    public string PicturesFolder;
    /// <summary>VX Ace unpacked Scripts/ folder (null on MV/MZ).</summary>
    public string ScriptsFolder;
    /// <summary>VX Ace unpacked YAML/ folder if present (null otherwise).</summary>
    public string YamlFolder;
    /// <summary>VX Ace RGSS3A archive (Game.rgss3a) if present; null when unpacked or MV/MZ.</summary>
    public RpgmRgss3Archive Rgss3Archive;
    string rgss3aPath;
    public RpgmEngine Engine;
    public string EngineLabel = "";
    /// <summary>Why the game can't be used; null when it can.</summary>
    public string Error;

    public bool HasEncryptedImages;
    public byte[] Key;
    /// <summary>"System.json", "recovered from &lt;file&gt;" or "not encrypted".</summary>
    public string KeySource = "";

    /// <summary>Enabled PictureAnimation plugin entry name in plugins.js; null when none.</summary>
    public string PictureAnimationPlugin;
    /// <summary>Plugin param 最初のセルに戻る (MV) / returnToFirstCell (MZ); missing = true like the plugin.</summary>
    public bool ReturnToFirstCell = true;

    /// <summary>Enabled LL_LoopAnimation (Lulu's Church) plugin entry name in plugins.js; null when none.</summary>
    public string LoopAnimationPlugin;
    /// <summary>LL_LoopAnimation "animations" list in plugin order (duplicates and empty separator entries included, like the plugin sees it).</summary>
    public readonly List<RpgmLoopAnimationDef> LoopAnimations = new List<RpgmLoopAnimationDef>();
    /// <summary>LL_LoopAnimation titleAnimations1-8 that play as animations (fixedFrame empty): slot -> animation id.</summary>
    public readonly List<(int slot, string id)> LoopAnimationTitle = new List<(int, string)>();
    /// <summary>VX Ace MenuPictureSprite P[id] definitions parsed from Scripts/*.rb.</summary>
    public readonly List<RpgmMenuPictureSpriteDef> MenuPictureSprites = new List<RpgmMenuPictureSpriteDef>();

    /// <summary>
    /// Image name -> file. img/pictures (or Graphics/Pictures) files are keyed as event commands use them (path under pictures, '/' separated, no
    /// extension); img/ll_loopanimation files get the <see cref="LoopAnimationPrefix"/> so both folders share one index.
    /// </summary>
    public readonly Dictionary<string, string> Pictures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Bare filename stem -> Pictures key (used by VX Ace scripts that look up pictures across subfolders by stem).</summary>
    public readonly Dictionary<string, string> PicturesByStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public int EncryptedPictureCount;
    /// <summary>How many Pictures entries come from img/ll_loopanimation.</summary>
    public int LoopAnimationImageCount;

    public const string LoopAnimationFolder = "ll_loopanimation";
    public const string LoopAnimationPrefix = LoopAnimationFolder + "/";
    public const string ArchiveUriPrefix = "rgss3a://";

    public bool IsValid => Error == null && (Engine == RpgmEngine.MV || Engine == RpgmEngine.MZ || Engine == RpgmEngine.VXAce);

    public static RpgmGame Detect(string folder)
    {
        var game = new RpgmGame { InputFolder = folder };
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            game.Error = "Folder not found.";
            return game;
        }

        if (!game.FindRoot(folder))
        {
            if (HasLegacyRgssArchive(folder))
            {
                game.Engine = RpgmEngine.Unsupported;
                game.EngineLabel = "RPG Maker XP / VX";
                game.Error = "RGSS1/RGSS2 archives (.rgssad / .rgss2a) are not supported.";
            }
            else
            {
                game.Error = "Not an RPG Maker MV/MZ/VX Ace game (no js/rpg_core.js, js/rmmz_core.js, Game.rgss3a, or unpacked VX Ace folder found).";
            }
            return game;
        }

        if (game.Engine == RpgmEngine.VXAce)
        {
            game.DataFolder = Path.Combine(game.Root, "Data");
            game.PicturesFolder = Path.Combine(game.Root, "Graphics", "Pictures");
            var scripts = Path.Combine(game.Root, "Scripts");
            if (Directory.Exists(scripts)) game.ScriptsFolder = scripts;
            var yaml = Path.Combine(game.Root, "YAML");
            if (Directory.Exists(yaml)) game.YamlFolder = yaml;

            if (!string.IsNullOrEmpty(game.rgss3aPath))
            {
                try { game.Rgss3Archive = RpgmRgss3Archive.Open(game.rgss3aPath); }
                catch (Exception e) { game.Error = "Failed to read RGSS3A archive: " + e.Message; return game; }
            }
            if (!Directory.Exists(game.PicturesFolder) && game.Rgss3Archive == null)
            {
                game.Error = "Graphics/Pictures/ folder missing.";
                return game;
            }
            game.IndexVxAcePictures();
            game.ReadVxAceScripts();
            game.KeySource = game.Rgss3Archive != null ? Path.GetFileName(game.rgss3aPath) : "not encrypted";
            return game;
        }

        game.DataFolder = Path.Combine(game.Root, "data");
        game.PicturesFolder = Path.Combine(game.Root, "img", "pictures");
        if (!Directory.Exists(game.DataFolder)) { game.Error = "data/ folder missing."; return game; }
        if (!Directory.Exists(game.PicturesFolder)) { game.Error = "img/pictures/ folder missing."; return game; }

        game.IndexPictures();
        game.ReadPlugins();
        game.ResolveKey();
        return game;
    }

    bool FindRoot(string folder)
    {
        if (TryRoot(folder, false) || TryRoot(Path.Combine(folder, "www"), true)) return true;
        // some releases keep the game one folder down (e.g. <release>/GAME/)
        foreach (var sub in Directory.GetDirectories(folder))
        {
            if (TryRoot(sub, false) || TryRoot(Path.Combine(sub, "www"), true)) return true;
        }
        return false;
    }

    bool TryRoot(string dir, bool isWww)
    {
        if (!Directory.Exists(dir)) return false;
        if (File.Exists(Path.Combine(dir, "js", "rmmz_core.js")))
        {
            Root = dir; Engine = RpgmEngine.MZ; EngineLabel = "MZ";
            return true;
        }
        if (File.Exists(Path.Combine(dir, "js", "rpg_core.js")))
        {
            Root = dir; Engine = RpgmEngine.MV; EngineLabel = isWww ? "MV (www/)" : "MV";
            return true;
        }
        if (!isWww)
        {
            string archive = FindRgss3Archive(dir);
            if (archive != null)
            {
                Root = dir; Engine = RpgmEngine.VXAce; EngineLabel = "VX Ace (RGSS3A)";
                rgss3aPath = archive;
                return true;
            }
            if (Directory.Exists(Path.Combine(dir, "Graphics", "Pictures"))
                && (Directory.Exists(Path.Combine(dir, "Scripts")) || File.Exists(Path.Combine(dir, "Data", "Scripts.rvdata2"))))
            {
                Root = dir; Engine = RpgmEngine.VXAce; EngineLabel = "VX Ace (unpacked)";
                return true;
            }
        }
        return false;
    }

    static string FindRgss3Archive(string folder)
    {
        foreach (var f in Directory.GetFiles(folder))
        {
            if (Path.GetExtension(f).Equals(".rgss3a", StringComparison.OrdinalIgnoreCase)) return f;
        }
        return null;
    }

    static bool HasLegacyRgssArchive(string folder)
    {
        foreach (var f in Directory.GetFiles(folder))
        {
            var ext = Path.GetExtension(f);
            if (ext.Equals(".rgss2a", StringComparison.OrdinalIgnoreCase) || ext.Equals(".rgssad", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    static bool IsEncryptedExt(string ext) =>
        ext.Equals(".rpgmvp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".png_", StringComparison.OrdinalIgnoreCase);

    void IndexVxAcePictures()
    {
        if (Directory.Exists(PicturesFolder)) IndexImageFolder(PicturesFolder, "");
        if (Rgss3Archive == null) return;
        const string prefix = "Graphics/Pictures/";
        foreach (var entryName in Rgss3Archive.EntryNames)
        {
            if (!entryName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var ext = Path.GetExtension(entryName);
            if (!ext.Equals(".png", StringComparison.OrdinalIgnoreCase)) continue;
            var name = entryName.Substring(prefix.Length, entryName.Length - prefix.Length - ext.Length);
            // loose file on disk wins over archive entry (matches RGSS3 load order)
            if (Pictures.ContainsKey(name)) continue;
            Pictures[name] = ArchiveUriPrefix + entryName;
            EncryptedPictureCount++;
            var stem = Path.GetFileNameWithoutExtension(entryName);
            if (!PicturesByStem.ContainsKey(stem)) PicturesByStem[stem] = name;
        }
    }

    void IndexPictures()
    {
        IndexImageFolder(PicturesFolder, "");
        var loopFolder = Path.Combine(Root, "img", LoopAnimationFolder);
        if (Directory.Exists(loopFolder))
        {
            int before = Pictures.Count;
            IndexImageFolder(loopFolder, LoopAnimationPrefix);
            LoopAnimationImageCount = Pictures.Count - before;
        }
        foreach (var kv in Pictures) if (IsEncryptedExt(Path.GetExtension(kv.Value))) EncryptedPictureCount++;
    }

    void IndexImageFolder(string folder, string keyPrefix)
    {
        int prefix = folder.Length + 1;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            bool plain = ext.Equals(".png", StringComparison.OrdinalIgnoreCase);
            bool encrypted = IsEncryptedExt(ext);
            if (!plain && !encrypted) continue;
            var name = keyPrefix + file.Substring(prefix, file.Length - prefix - ext.Length).Replace('\\', '/');
            // a plain .png next to its encrypted twin wins (no decryption needed)
            if (Pictures.TryGetValue(name, out var existing) && !IsEncryptedExt(Path.GetExtension(existing))) continue;
            Pictures[name] = file;
            if (Engine == RpgmEngine.VXAce)
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (!PicturesByStem.ContainsKey(stem)) PicturesByStem[stem] = name;
            }
        }
    }

    void ReadPlugins()
    {
        var path = Path.Combine(Root, "js", "plugins.js");
        if (!File.Exists(path)) return;
        JArray plugins;
        try
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            int start = text.IndexOf('[');
            int end = text.LastIndexOf(']');
            if (start < 0 || end <= start) return;
            plugins = JArray.Parse(text.Substring(start, end - start + 1));
        }
        catch (Exception) { return; }

        foreach (var token in plugins)
        {
            if (!(token is JObject p)) continue;
            var name = (string)p["name"] ?? "";
            if (p["status"]?.Type != JTokenType.Boolean || !(bool)p["status"]) continue;
            var param = p["parameters"] as JObject;
            if (IsLoopAnimationPlugin(name))
            {
                LoopAnimationPlugin = name;
                ReadLoopAnimationParams(param);
                continue;
            }
            if (!IsPictureAnimationPlugin(name)) continue;
            PictureAnimationPlugin = name;
            var ret = (string)(param?["最初のセルに戻る"] ?? param?["returnToFirstCell"]);
            ReturnToFirstCell = !string.Equals(ret, "false", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>LL_LoopAnimation by file name under any folder prefix.</summary>
    public static bool IsLoopAnimationPlugin(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        int slash = name.LastIndexOf('/');
        var file = slash >= 0 ? name.Substring(slash + 1) : name;
        return file.Equals("LL_LoopAnimation", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// "animations" is a JSON array of JSON-encoded structs { id, animationFrames (newline separated "image[,se[,var[,vol[,pitch[,pan]]]]]"),
    /// frame }; titleAnimations1-8 are JSON-encoded structs whose fixedFrame is empty when they play as animations.
    /// </summary>
    void ReadLoopAnimationParams(JObject param)
    {
        LoopAnimations.Clear();
        LoopAnimationTitle.Clear();
        if (param == null) return;
        if (ParseNested((string)param["animations"]) is JArray list)
        {
            foreach (var item in list)
            {
                var o = item.Type == JTokenType.String ? ParseNested((string)item) as JObject : item as JObject;
                if (o == null) continue;
                var def = new RpgmLoopAnimationDef { Id = (string)o["id"] ?? "" };
                if (int.TryParse(((string)o["frame"] ?? "").Trim(), out int ticks)) def.Ticks = Math.Max(1, ticks);
                foreach (var line in ((string)o["animationFrames"] ?? "").Split('\n'))
                {
                    var l = line.TrimEnd('\r');
                    if (l.Length == 0) continue; // the plugin filters empty lines only; it does not trim
                    int comma = l.IndexOf(',');
                    def.Frames.Add(comma >= 0 ? l.Substring(0, comma) : l);
                    if (comma >= 0 && comma + 1 < l.Length && l[comma + 1] != ',') def.HasSe = true;
                }
                LoopAnimations.Add(def);
            }
        }
        for (int slot = 1; slot <= 8; slot++)
        {
            if (!(ParseNested((string)param["titleAnimations" + slot]) is JObject t)) continue;
            var id = (string)t["id"] ?? "";
            if (id.Length > 0 && string.IsNullOrEmpty((string)t["fixedFrame"])) LoopAnimationTitle.Add((slot, id));
        }
    }

    static JToken ParseNested(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try { return JToken.Parse(text); }
        catch (Exception) { return null; }
    }

    // ------------------------------------------------------------------ VX Ace Scripts (MenuPictureSprite)

    static readonly Regex RubyPAssign = new Regex(@"\bP\s*\[\s*(\d+)\s*\]\s*=\s*\[", RegexOptions.CultureInvariant);
    static readonly Regex RubyMaxFrame = new Regex(@":m\s*=>\s*(\d+)", RegexOptions.CultureInvariant);
    static readonly Regex RubyPKey = new Regex(@":p\s*=>\s*\{", RegexOptions.CultureInvariant);
    static readonly Regex RubyFrameEntry = new Regex(@"(\d+)\s*=>\s*\{[^{}]*:name\s*=>\s*[""']([^""']+)[""']", RegexOptions.CultureInvariant);

    /// <summary>Parses RGSS3 MenuPictureSprite P[id] = [ { :m => ..., :p => { tick => { :name => "..." }, ... } }, ... ] definitions from Scripts/*.rb or Data/Scripts.rvdata2.</summary>
    void ReadVxAceScripts()
    {
        MenuPictureSprites.Clear();
        if (!string.IsNullOrEmpty(ScriptsFolder) && Directory.Exists(ScriptsFolder))
        {
            var files = Directory.GetFiles(ScriptsFolder, "*.rb");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                string raw;
                try { raw = File.ReadAllText(file, Encoding.UTF8); }
                catch (Exception) { continue; }
                ParseMenuPictureSpriteScript(raw, Path.GetFileName(file));
            }
            if (MenuPictureSprites.Count > 0) return;
        }

        // Packed or unpacked Data/Scripts.rvdata2: Ruby Marshal array of [id, title, zlib-compressed Ruby source]
        byte[] rawScripts = ReadVxAceData("Data/Scripts.rvdata2");
        if (rawScripts == null) return;
        int scriptIdx = 0;
        for (int pos = 0; pos < rawScripts.Length - 2; pos++)
        {
            if (rawScripts[pos] != 0x78) continue;
            byte b1 = rawScripts[pos + 1];
            if (b1 != 0x9C && b1 != 0xDA && b1 != 0x01) continue;
            if (!TryDecompressZlib(rawScripts, pos, out var text)) continue;
            scriptIdx++;
            ParseMenuPictureSpriteScript(text, $"Scripts.rvdata2#{scriptIdx}");
        }
    }

    /// <summary>Reads a VX Ace data file (e.g. "Data/Scripts.rvdata2") from disk first, falling back to Game.rgss3a.</summary>
    public byte[] ReadVxAceData(string relPath)
    {
        var disk = Path.Combine(Root, relPath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(disk))
        {
            try { return File.ReadAllBytes(disk); } catch (Exception) { }
        }
        return Rgss3Archive != null && Rgss3Archive.TryReadEntry(relPath, out var data) ? data : null;
    }

    static bool TryDecompressZlib(byte[] data, int offset, out string text)
    {
        text = null;
        try
        {
            // DeflateStream reads raw deflate (skip 2-byte zlib header)
            using (var ms = new MemoryStream(data, offset + 2, data.Length - offset - 2))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                ds.CopyTo(outMs);
                text = Encoding.UTF8.GetString(outMs.ToArray());
                return true;
            }
        }
        catch (Exception) { return false; }
    }

    void ParseMenuPictureSpriteScript(string raw, string label)
    {
        if (string.IsNullOrEmpty(raw)) return;
        if (raw.IndexOf("MenuPictureSprite", StringComparison.Ordinal) < 0 && raw.IndexOf("P[", StringComparison.Ordinal) < 0) return;

        string text = StripRubyComments(raw);
        foreach (Match m in RubyPAssign.Matches(text))
        {
            if (!int.TryParse(m.Groups[1].Value, out int pid)) continue;
            int arrStart = m.Index + m.Length - 1; // '['
            int arrEnd = FindBalanced(text, arrStart, '[', ']');
            if (arrEnd < 0) continue;

            int layer = 0;
            int pos = arrStart + 1;
            while (pos < arrEnd)
            {
                int objStart = text.IndexOf('{', pos, arrEnd - pos);
                if (objStart < 0) break;
                int objEnd = FindBalanced(text, objStart, '{', '}');
                if (objEnd < 0 || objEnd > arrEnd) break;

                string layerText = text.Substring(objStart, objEnd - objStart + 1);
                var pMatch = RubyPKey.Match(layerText);
                if (pMatch.Success)
                {
                    int pStart = pMatch.Index + pMatch.Length - 1; // '{'
                    int pEnd = FindBalanced(layerText, pStart, '{', '}');
                    if (pEnd > pStart)
                    {
                        string pBody = layerText.Substring(pStart + 1, pEnd - pStart - 1);
                        var frames = RubyFrameEntry.Matches(pBody);
                        if (frames.Count >= 2)
                        {
                            var def = new RpgmMenuPictureSpriteDef { Id = pid, LayerIndex = layer, ScriptFile = label };
                            var mMatch = RubyMaxFrame.Match(layerText);
                            if (mMatch.Success && int.TryParse(mMatch.Groups[1].Value, out int maxF)) def.MaxFrame = maxF;
                            for (int k = 0; k < frames.Count; k++)
                            {
                                if (int.TryParse(frames[k].Groups[1].Value, out int tick))
                                    def.Keyframes.Add((tick, frames[k].Groups[2].Value));
                            }
                            def.Keyframes.Sort((a, b) => a.tick.CompareTo(b.tick));
                            if (def.Keyframes.Count >= 2) MenuPictureSprites.Add(def);
                        }
                    }
                }
                layer++;
                pos = objEnd + 1;
            }
        }
    }

    static string StripRubyComments(string src)
    {
        var sb = new StringBuilder(src.Length);
        bool inBlock = false;
        using (var sr = new StringReader(src))
        {
            string line;
            while ((line = sr.ReadLine()) != null)
            {
                if (inBlock)
                {
                    if (line.StartsWith("=end", StringComparison.Ordinal)) inBlock = false;
                    sb.Append('\n');
                    continue;
                }
                if (line.StartsWith("=begin", StringComparison.Ordinal))
                {
                    inBlock = true;
                    sb.Append('\n');
                    continue;
                }
                char quote = '\0';
                for (int i = 0; i < line.Length; i++)
                {
                    char c = line[i];
                    if (quote != '\0')
                    {
                        if (c == '\\' && i + 1 < line.Length) { sb.Append(c).Append(line[++i]); continue; }
                        if (c == quote) quote = '\0';
                        sb.Append(c);
                    }
                    else
                    {
                        if (c == '#') break;
                        if (c == '"' || c == '\'') quote = c;
                        sb.Append(c);
                    }
                }
                sb.Append('\n');
            }
        }
        return sb.ToString();
    }

    static int FindBalanced(string text, int openIndex, char openChar, char closeChar)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = openIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == '\\' && i + 1 < text.Length) { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '"' || c == '\'') { quote = c; continue; }
            if (c == openChar) depth++;
            else if (c == closeChar) { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    /// <summary>Triacontane PictureAnimation under any folder prefix, including the misspelled MV file name PictureAnimetion.</summary>
    public static bool IsPictureAnimationPlugin(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        int slash = name.LastIndexOf('/');
        var file = slash >= 0 ? name.Substring(slash + 1) : name;
        return file.Equals("PictureAnimation", StringComparison.OrdinalIgnoreCase) || file.Equals("PictureAnimetion", StringComparison.OrdinalIgnoreCase);
    }

    void ResolveKey()
    {
        var systemPath = Path.Combine(DataFolder, "System.json");
        string keyHex = null;
        if (File.Exists(systemPath))
        {
            try
            {
                var sys = JObject.Parse(File.ReadAllText(systemPath, Encoding.UTF8));
                HasEncryptedImages = sys["hasEncryptedImages"]?.Type == JTokenType.Boolean && (bool)sys["hasEncryptedImages"];
                keyHex = (string)sys["encryptionKey"];
            }
            catch (Exception) { /* fall back to key recovery */ }
        }

        if (EncryptedPictureCount == 0)
        {
            KeySource = "not encrypted";
            return;
        }

        string sample = null;
        foreach (var kv in Pictures)
        {
            if (IsEncryptedExt(Path.GetExtension(kv.Value))) { sample = kv.Value; break; }
        }
        byte[] head = ReadHead(sample, 32);

        var systemKey = ParseHex(keyHex);
        if (systemKey != null && head != null && KeyDecryptsPng(head, systemKey))
        {
            Key = systemKey;
            KeySource = "System.json";
            return;
        }
        if (head != null && head.Length >= 32 && StartsWith(head, RpgmvSignature))
        {
            Key = new byte[16];
            for (int i = 0; i < 16; i++) Key[i] = (byte)(head[FakeHeaderLength + i] ^ PngHeader[i]);
            KeySource = "recovered from " + Path.GetFileName(sample);
            return;
        }
        Error = "Images are encrypted but no key could be found (System.json key missing or wrong, and key recovery failed).";
    }

    static bool KeyDecryptsPng(byte[] head, byte[] key)
    {
        if (head.Length < 32) return false;
        for (int i = 0; i < 8; i++)
        {
            if ((byte)(head[FakeHeaderLength + i] ^ key[i]) != PngHeader[i]) return false;
        }
        return true;
    }

    static byte[] ParseHex(string hex)
    {
        if (string.IsNullOrEmpty(hex) || hex.Length < 32) return null;
        var bytes = new byte[16];
        for (int i = 0; i < 16; i++)
        {
            if (!byte.TryParse(hex.Substring(i * 2, 2), System.Globalization.NumberStyles.HexNumber, null, out bytes[i])) return null;
        }
        return bytes;
    }

    static bool StartsWith(byte[] data, byte[] prefix)
    {
        if (data.Length < prefix.Length) return false;
        for (int i = 0; i < prefix.Length; i++) if (data[i] != prefix[i]) return false;
        return true;
    }

    static byte[] ReadHead(string path, int count)
    {
        if (path == null) return null;
        try
        {
            using (var fs = File.OpenRead(path))
            {
                var buf = new byte[count];
                int read = fs.Read(buf, 0, count);
                if (read < count) Array.Resize(ref buf, read);
                return buf;
            }
        }
        catch (Exception) { return null; }
    }

    /// <summary>PNG bytes of a picture file: plain .png as is, .rpgmvp / .png_ decrypted, or rgss3a:// extracted from Game.rgss3a. Throws on a bad file.</summary>
    public byte[] ReadPng(string file)
    {
        if (file != null && file.StartsWith(ArchiveUriPrefix, StringComparison.Ordinal))
        {
            var entryName = file.Substring(ArchiveUriPrefix.Length);
            if (Rgss3Archive == null || !Rgss3Archive.TryReadEntry(entryName, out var entryBytes))
                throw new FileNotFoundException("RGSS3A entry not found: " + entryName);
            return entryBytes;
        }
        var data = File.ReadAllBytes(file);
        if (!IsEncryptedExt(Path.GetExtension(file))) return data;
        if (Key == null) throw new InvalidDataException("no decryption key");
        if (data.Length < FakeHeaderLength + 16 || !StartsWith(data, RpgmvSignature)) throw new InvalidDataException("not an RPG Maker encrypted image");
        var png = new byte[data.Length - FakeHeaderLength];
        Buffer.BlockCopy(data, FakeHeaderLength, png, 0, png.Length);
        for (int i = 0; i < 16; i++) png[i] ^= Key[i];
        for (int i = 0; i < 8; i++) if (png[i] != PngHeader[i]) throw new InvalidDataException("decrypted data is not a PNG (wrong key?)");
        return png;
    }

    /// <summary>Image size from PNG IHDR, supporting both disk files and rgss3a:// entries.</summary>
    public bool TryReadImageSize(string file, out int width, out int height)
    {
        if (file != null && file.StartsWith(ArchiveUriPrefix, StringComparison.Ordinal))
        {
            width = height = 0;
            if (Rgss3Archive == null) return false;
            var head = Rgss3Archive.ReadEntryHead(file.Substring(ArchiveUriPrefix.Length), 24);
            if (head == null || head.Length < 24) return false;
            width = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
            height = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
            return width > 0 && height > 0;
        }
        return TryReadSize(file, out width, out height);
    }

    /// <summary>
    /// Image size from the PNG IHDR. Width/height sit right after the 16 XORed bytes, so encrypted files need no key.
    /// </summary>
    public static bool TryReadSize(string file, out int width, out int height)
    {
        width = height = 0;
        int offset = IsEncryptedExt(Path.GetExtension(file)) ? FakeHeaderLength : 0;
        var head = ReadHead(file, offset + 24);
        if (head == null || head.Length < offset + 24) return false;
        width = (head[offset + 16] << 24) | (head[offset + 17] << 16) | (head[offset + 18] << 8) | head[offset + 19];
        height = (head[offset + 20] << 24) | (head[offset + 21] << 16) | (head[offset + 22] << 8) | head[offset + 23];
        return width > 0 && height > 0;
    }
}

/// <summary>Read-only RGSS3A (.rgss3a, RGSSAD v3) archive index and thread-safe on-demand entry reader.</summary>
public class RpgmRgss3Archive
{
    public struct Entry
    {
        public string Name; // '/' separated
        public long Offset;
        public int Size;
        public uint Key;
    }

    public readonly string ArchivePath;
    readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> entryNames = new List<string>();

    public IReadOnlyList<string> EntryNames => entryNames;

    RpgmRgss3Archive(string path) { ArchivePath = path; }

    public static RpgmRgss3Archive Open(string path)
    {
        var arc = new RpgmRgss3Archive(path);
        using (var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var br = new BinaryReader(fs))
        {
            var hdr = br.ReadBytes(8);
            if (hdr.Length < 8 || hdr[0] != 'R' || hdr[1] != 'G' || hdr[2] != 'S' || hdr[3] != 'S'
                || hdr[4] != 'A' || hdr[5] != 'D' || hdr[6] != 0 || hdr[7] != 3)
                throw new InvalidDataException("Not an RGSS3A (RGSSAD v3) archive.");

            uint key = unchecked(br.ReadUInt32() * 9u + 3u);
            while (fs.Position + 16 <= fs.Length)
            {
                uint off = br.ReadUInt32() ^ key;
                if (off == 0) break;
                uint size = br.ReadUInt32() ^ key;
                uint ekey = br.ReadUInt32() ^ key;
                int nameLen = (int)(br.ReadUInt32() ^ key);
                if (nameLen <= 0 || nameLen > 4096 || fs.Position + nameLen > fs.Length)
                    throw new InvalidDataException("Corrupt RGSS3A directory entry.");
                var nameBytes = br.ReadBytes(nameLen);
                for (int i = 0; i < nameLen; i++)
                    nameBytes[i] ^= (byte)((key >> (8 * (i & 3))) & 0xFF);
                var name = Encoding.UTF8.GetString(nameBytes).Replace('\\', '/');
                var e = new Entry { Name = name, Offset = off, Size = (int)size, Key = ekey };
                arc.entries[name] = e;
                arc.entryNames.Add(name);
            }
        }
        return arc;
    }

    public bool TryReadEntry(string name, out byte[] data)
    {
        data = null;
        if (!entries.TryGetValue(name.Replace('\\', '/'), out var e)) return false;
        data = ReadEntryHead(e, e.Size);
        return data != null;
    }

    public byte[] ReadEntryHead(string name, int maxBytes)
    {
        if (!entries.TryGetValue(name.Replace('\\', '/'), out var e)) return null;
        return ReadEntryHead(e, Math.Min(e.Size, maxBytes));
    }

    byte[] ReadEntryHead(Entry e, int count)
    {
        if (count <= 0) return Array.Empty<byte>();
        try
        {
            var buf = new byte[count];
            using (var fs = File.Open(ArchivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                fs.Position = e.Offset;
                int total = 0;
                while (total < count)
                {
                    int r = fs.Read(buf, total, count - total);
                    if (r <= 0) break;
                    total += r;
                }
                if (total < count) Array.Resize(ref buf, total);
            }
            uint k = e.Key;
            for (int i = 0; i < buf.Length; i += 4)
            {
                int chunk = Math.Min(4, buf.Length - i);
                for (int j = 0; j < chunk; j++)
                    buf[i + j] ^= (byte)((k >> (8 * j)) & 0xFF);
                k = unchecked(k * 7u + 3u);
            }
            return buf;
        }
        catch (Exception) { return null; }
    }
}
