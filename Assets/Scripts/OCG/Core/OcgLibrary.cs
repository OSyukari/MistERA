using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;

namespace MistEra.Duels.Ocg
{
    // Process-wide card and script source for ocgcore. The core's readers are global (not per duel) and are called
    // from whichever thread runs a duel, so everything here is thread-safe.
    public static class OcgLibrary
    {
        // Raw cdb `datas` row. level packs the Pendulum scales; def holds link markers for Link monsters.
        [Serializable]
        public struct CardRow
        {
            public uint code, alias, type, level, attribute, race;
            public ulong setcode;
            public int atk, def;
        }

        const uint TypeLink = 0x4000000;
        const int ArtworkOffset = 20;   // alias farther than this from code is a rule code (same name), not an artwork

        static readonly Dictionary<uint, CardRow> cards = new Dictionary<uint, CardRow>();
        static readonly Dictionary<string, byte[]> scriptCache = new Dictionary<string, byte[]>();
        static readonly Dictionary<string, byte[]> virtualScripts = new Dictionary<string, byte[]>();
        static HashSet<string> scriptFiles;
        static HashSet<string> bootScriptFiles;
        static readonly object gate = new object();
        static string scriptDir;
        static string[] scriptDirs = new string[0];      // searched in order (ERA scripts first)
        static bool initialized;

        [ThreadStatic] static IntPtr scriptBuffer;
        [ThreadStatic] static int scriptBufferSize;
        [ThreadStatic] static byte[] logBuffer;

        // ocgcore's global card reader has no duel handle. Keep the seat-specific rows local
        // to each synchronous native call, including nested and background search duels.
        [ThreadStatic] static CardRow[] activeDuelists;
        internal readonly struct CardScope : IDisposable
        {
            readonly CardRow[] previous;
            public CardScope(CardRow[] rows)
            {
                previous = activeDuelists;
                activeDuelists = rows;
            }
            public void Dispose() => activeDuelists = previous;
        }

        internal static int BaseId(int code)
        {
#if UNITY_5_3_OR_NEWER
            return CustomCards.BaseId(code);
#else
            return code;
#endif
        }

        // Kept in statics so the delegates handed to native code are never collected.
        static readonly OcgNative.ScriptReader scriptReader = ReadScript;
        static readonly OcgNative.CardReader cardReader = ReadCard;
        static readonly OcgNative.MessageHandler messageHandler = OnMessage;
        static readonly OcgNative.EraReader eraReader = ReadEra;

        // Live duels by native handle, so Era.Get can reach the OcgDuel that asks.
        static readonly Dictionary<IntPtr, OcgDuel> duels = new Dictionary<IntPtr, OcgDuel>();

        internal static void Register(OcgDuel duel) { lock (gate) duels[duel.Handle] = duel; }
        internal static void Unregister(IntPtr handle) { lock (gate) duels.Remove(handle); }

        // Stage.Notify (Debug.Message("stage:...")) and script errors. Raised on the thread that runs the duel.
        public static event Action<IntPtr, string> Notify;
        public static event Action<IntPtr, string> ScriptError;

        public static string ScriptDirectory => scriptDir;
        public static int CardCount { get { lock (gate) return cards.Count; } }

        public static void Initialize(string scriptDirectory, string cardsJson) => Initialize(new[] { scriptDirectory }, cardsJson);

        public static void SetBootScriptFiles(HashSet<string> files)
        {
            lock (gate) bootScriptFiles = files;
        }

        static HashSet<string> IndexScriptFiles(string[] dirs)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (dirs == null) return set;
            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (var path in Directory.EnumerateFiles(dir, "*.lua"))
                        set.Add(Path.GetFileName(path));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
            return set;
        }

        // scriptDirectories are searched in order; the last one is the upstream script folder (ScriptDirectory).
        public static void Initialize(string[] scriptDirectories, string cardsJson)
        {
            lock (gate)
            {
                scriptDirs = scriptDirectories ?? new string[0];
                scriptDir = scriptDirs.Length > 0 ? scriptDirs[scriptDirs.Length - 1] : string.Empty;
                scriptCache.Clear();
                scriptFiles = IndexScriptFiles(scriptDirs);
                cards.Clear();
                LoadCards(cardsJson);
                if (!initialized)
                {
                    OcgNative.set_script_reader(scriptReader);
                    OcgNative.set_card_reader(cardReader);
                    OcgNative.set_message_handler(messageHandler);
                    OcgNative.set_era_reader(eraReader);
                    initialized = true;
                }
            }
        }

        // Default layout: script folders (ERA scripts first, then upstream OCG scripts; when scriptDirectories is null,
        // falls back to Data/OcgScriptsEra, Mods/OcgScriptsEra/OcgScriptsEra, Data/OcgScripts, Mods/OcgScripts/OcgScripts),
        // Data/OcgCards/cards.json (official card stats), Data/OcgCards/era_archetypes.json (ERA set codes).
        // ERA card stats come from the catalog: AddCatalogCards.
        public static void InitializeDefault(string dataPath, string[] scriptDirectories = null)
        {
            if (scriptDirectories == null)
            {
                var dirs = new List<string>(2);
                string root = Directory.GetParent(dataPath)?.FullName ?? dataPath;
                string dataEra = Path.Combine(dataPath, "OcgScriptsEra");
                string modEra = Path.Combine(root, "Mods", "OcgScriptsEra", "OcgScriptsEra");
                if (Directory.Exists(dataEra)) dirs.Add(dataEra);
                else if (Directory.Exists(modEra)) dirs.Add(modEra);

                string dataOcg = Path.Combine(dataPath, "OcgScripts");
                string modOcg = Path.Combine(root, "Mods", "OcgScripts", "OcgScripts");
                if (Directory.Exists(dataOcg)) dirs.Add(dataOcg);
                else if (Directory.Exists(modOcg)) dirs.Add(modOcg);

                scriptDirectories = dirs.ToArray();
            }
            Initialize(scriptDirectories, Path.Combine(dataPath, "OcgCards", "cards.json"));
            OcgEraCards.LoadArchetypes(Path.Combine(dataPath, "OcgCards", "era_archetypes.json"));
            OcgEraCards.LoadRaces(Path.Combine(dataPath, "OcgCards", "era_races.json"));
            // Synthetic 0/0 Duelist Avatar Tokens (seat 0 / seat 1) for real duelists without a bound card in deck.
            lock (gate)
            {
                foreach (uint code in new uint[] { OcgDuelHost.DuelistAvatarSeat0, OcgDuelHost.DuelistAvatarSeat1 })
                    if (!cards.ContainsKey(code))
                        cards[code] = new CardRow { code = code, type = OcgEraCards.TypeMonster | OcgEraCards.TypeNormal | OcgEraCards.TypeToken, level = 1, race = 0x1, attribute = 0x1 };
            }
        }

        // Adds catalog cards the official data does not have (ERA cards, tokens). Official rows win.
        // Also records each card's catalog gender (the fallback when no character is linked) and merges
        // ERA-range setcodes from catalog tags onto official cards so Lua IsSetCard reads card JSON tags directly.
        public static void AddCatalogCards(IEnumerable<OcgCatalogCard> catalogCards)
        {
            lock (gate)
            {
                foreach (var c in catalogCards)
                {
                    if (c.id <= 0 || BaseId(c.id) != c.id) continue;
                    int g = OcgEraCards.GenderCode(c.gender);
                    if (g != OcgEraCards.GenderNone) catalogGenders[c.id] = g;
                    if (c.hasCharacter) characterCards.Add(c.id);
                    if (c.primaryLink > 0) primaryLinks[c.id] = c.primaryLink;
                    if (!string.IsNullOrEmpty(c.characterBaseId))
                    {
                        characterBaseIds[c.id] = c.characterBaseId;
                        if (c.primaryLink > 0 && !linkBaseIds.ContainsKey(c.primaryLink))
                            linkBaseIds[c.primaryLink] = c.characterBaseId;
                        if (c.characterBaseId.StartsWith("era_duel_", StringComparison.Ordinal) &&
                            int.TryParse(c.characterBaseId.Substring(9), out int numId) && numId > 0)
                            linkBaseIds[numId] = c.characterBaseId;
                    }
                    bool era = c.tags != null && c.tags.Contains("E.R.A");
                    if (era) eraCards.Add(c.id);
                    // Effects can generate ordinary ERA cards as well as token definitions.
                    if (era || c.type == "Token") generatedCards.Add(c.id);
                    characterCardIndexDirty = true;
                    uint code = (uint)c.id;
                    bool isOfficial = cards.ContainsKey(code);
                    if (!isOfficial) cards[code] = OcgEraCards.ToRow(c);
                    var extra = OcgEraCards.ExtraSetCodes(c.tags, eraRangeOnly: isOfficial);
                    if (extra != null && extra.Length > 0) extraSetcodes[code] = extra;
                }
            }
        }

        static readonly Dictionary<int, int> catalogGenders = new Dictionary<int, int>();
        static readonly HashSet<int> generatedCards = new HashSet<int>();

        // Generated cards may be absent from both decks. Snapshot both owner rosters
        // before the duel starts, without replacing replay or character overrides.
        internal static void AddGeneratedGenders(Dictionary<int, int> table, IDictionary<int, string> linked)
        {
            lock (gate)
            {
                foreach (int id in generatedCards)
                {
                    if (table.ContainsKey(id)) continue;
                    if (linked != null && linked.TryGetValue(id, out string gender))
                        table[id] = OcgEraCards.GenderCode(gender);
                    else if (catalogGenders.TryGetValue(id, out int value))
                        table[id] = value;
                }
            }
        }

        internal static void AppendGeneratedEraCards(StringBuilder script)
        {
            lock (gate)
                foreach (int id in eraCards) script.Append('[').Append(id).Append("]=true,");
        }
        static readonly HashSet<int> eraCards = new HashSet<int>();
        static readonly HashSet<int> characterCards = new HashSet<int>();
        static readonly Dictionary<int, string> characterBaseIds = new Dictionary<int, string>();
        static readonly Dictionary<int, int> primaryLinks = new Dictionary<int, int>();
        static readonly Dictionary<int, string> linkBaseIds = new Dictionary<int, string>();
        static readonly Dictionary<string, HashSet<int>> cardsByCharacterBase = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        static bool characterCardIndexDirty = true;
        static readonly Dictionary<uint, ushort[]> extraSetcodes = new Dictionary<uint, ushort[]>();

        public static bool IsEraCard(int code)
        {
            lock (gate) return eraCards.Contains(BaseId(code));
        }

        // True when the card has the E.R.A keyword and multiple distinct catalog cards resolve to the same character.
        public static bool IsCorruptedVariant(int code)
        {
            if (code <= 0) return false;
            lock (gate)
            {
                int id = BaseId(code);
                if (!eraCards.Contains(id)) return false;
                if (characterCardIndexDirty) RebuildCharacterCardIndexUnlocked();
                string baseId = CharacterBaseIdUnlocked(id);
                return !string.IsNullOrEmpty(baseId)
                    && cardsByCharacterBase.TryGetValue(baseId, out var set) && set.Count > 1;
            }
        }

        static string CharacterBaseIdUnlocked(int id)
        {
            if (characterBaseIds.TryGetValue(id, out var baseId)) return baseId;
            if (primaryLinks.TryGetValue(id, out int link) && linkBaseIds.TryGetValue(link, out baseId)) return baseId;
            return null;
        }

        static void RebuildCharacterCardIndexUnlocked()
        {
            cardsByCharacterBase.Clear();
            void Add(int cardId, string baseId)
            {
                if (string.IsNullOrEmpty(baseId)) return;
                if (!cardsByCharacterBase.TryGetValue(baseId, out var set))
                    cardsByCharacterBase[baseId] = set = new HashSet<int>();
                set.Add(cardId);
            }
            foreach (var kv in characterBaseIds) Add(kv.Key, kv.Value);
            foreach (var kv in primaryLinks)
                if (linkBaseIds.TryGetValue(kv.Value, out var baseId))
                    Add(kv.Key, baseId);
            characterCardIndexDirty = false;
        }

        public static bool HasCharacter(int code)
        {
            lock (gate) return characterCards.Contains(BaseId(code));
        }

        public static int[] AllCharacterCardIds()
        {
            lock (gate)
            {
                var arr = new int[characterCards.Count];
                characterCards.CopyTo(arr);
                return arr;
            }
        }

        public static string CharacterBaseId(int code)
        {
            lock (gate)
            {
                int id = BaseId(code);
                if (characterBaseIds.TryGetValue(id, out var baseId)) return baseId;
                if (primaryLinks.TryGetValue(id, out int link) && linkBaseIds.TryGetValue(link, out baseId)) return baseId;
                return null;
            }
        }

        public static Dictionary<int, string> AllCharacterBaseIds()
        {
            lock (gate)
            {
                var result = new Dictionary<int, string>(characterBaseIds);
                foreach (var kv in primaryLinks)
                    if (!result.ContainsKey(kv.Key) && linkBaseIds.TryGetValue(kv.Value, out var baseId))
                        result[kv.Key] = baseId;
                return result;
            }
        }

        // True when c<code>.lua exists in any script folder (ERA folder first).
        public static bool ScriptExists(uint code)
        {
#if UNITY_5_3_OR_NEWER
            if (CustomCards.TryGetInstance((int)code, out var variant) && variant.merge != null)
                return variant.merge.Script != null;
#endif
            string file = "c" + BaseId((int)code) + ".lua";
            lock (gate)
            {
                if (scriptFiles != null) return scriptFiles.Contains(file);
                if (bootScriptFiles != null) return bootScriptFiles.Contains(file);
            }
            foreach (var dir in scriptDirs) if (File.Exists(Path.Combine(dir, file))) return true;
            return false;
        }

        public static int CatalogGender(int code)
        {
            lock (gate) return catalogGenders.TryGetValue(BaseId(code), out int g) ? g : OcgEraCards.GenderNone;
        }

        public static bool TryGetCard(uint code, out CardRow row)
        {
#if UNITY_5_3_OR_NEWER
            if (CustomCards.TryGetInstance((int)code, out var instance))
            {
                lock (gate) if (!cards.TryGetValue((uint)instance.baseCardId, out row)) return false;
                if (instance.merge is MergeRecipe recipe)
                {
                    lock (gate)
                    {
                        if (!cards.TryGetValue((uint)recipe.secondaryId, out var donor)) return false;
                        if (recipe.secondaryAtk) row.atk = donor.atk;
                        if (recipe.secondaryDef && (row.type & TypeLink) == 0) row.def = donor.def;
                        if (recipe.secondaryRace) row.race = donor.race;
                        if (recipe.secondaryAttribute) row.attribute = donor.attribute;
                    }
                    row.code = code;
                    row.alias = 0;
                    return true;
                }
                var edits = instance.overrides;
                var changes = OcgEraCards.ToRow(new OcgCatalogCard { race = edits.race, attribute = edits.attribute });
                if (changes.race != 0) row.race = changes.race;
                if (changes.attribute != 0) row.attribute = changes.attribute;
                row.atk = edits.atk ?? row.atk;
                if ((row.type & TypeLink) == 0) row.def = edits.def ?? row.def;
                // Preserve link markers, ranks, pendulum scales and all unrelated type flags.
                if (edits.level.HasValue && (row.type & (TypeLink | OcgEraCards.TypeXyz)) == 0)
                    row.level = (row.level & ~0xffu) | (uint)edits.level.Value;
                if (edits.tuner.HasValue)
                    row.type = edits.tuner.Value ? row.type | OcgEraCards.TypeTuner : row.type & ~OcgEraCards.TypeTuner;
                row.code = code;
                return true;
            }
#endif
            lock (gate) return cards.TryGetValue(code, out row);
        }

        // A generated script served by name (e.g. a DuelCtx table or a stage script). Names must be unique
        // process-wide because the reader is not told which duel asks.
        public static void SetVirtualScript(string name, string text)
        {
            lock (gate) virtualScripts[name] = Encoding.UTF8.GetBytes(text);
        }

        public static void RemoveVirtualScript(string name)
        {
            lock (gate) virtualScripts.Remove(name);
        }

        static void LoadCards(string path)
        {
            using (var reader = new JsonTextReader(new StreamReader(path)))
            {
                while (reader.Read())
                    if (reader.TokenType == JsonToken.PropertyName && (string)reader.Value == "cards")
                        break;
                reader.Read();   // StartArray of rows
                var row = new long[9];
                while (reader.Read() && reader.TokenType == JsonToken.StartArray)
                {
                    int i = 0;
                    while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                        if (i < row.Length) row[i++] = Convert.ToInt64(reader.Value);
                    var c = new CardRow
                    {
                        code = (uint)row[0], alias = (uint)row[1], setcode = unchecked((ulong)row[2]), type = (uint)row[3],
                        level = (uint)row[4], attribute = (uint)row[5], race = (uint)row[6], atk = (int)row[7], def = (int)row[8]
                    };
                    cards[c.code] = c;
                }
            }
        }

        // Analyze exactly the bytes selected by the duel's script search order, including mod overrides.
        internal static byte[] CardScript(uint code)
        {
#if UNITY_5_3_OR_NEWER
            if (CustomCards.TryGetInstance((int)code, out var variant) && variant.merge != null)
                return variant.merge.Script;
#endif
            return code == 0 ? null : GetScript("./script/c" + BaseId((int)code) + ".lua");
        }

        static byte[] GetScript(string name)
        {
            lock (gate)
            {
                if (virtualScripts.TryGetValue(name, out var v)) return v;
                if (scriptCache.TryGetValue(name, out var cached)) return cached;
                byte[] bytes = null;
                if (name.StartsWith("./script/", StringComparison.Ordinal))
                {
                    string file = name.Substring(9);
#if UNITY_5_3_OR_NEWER
                    if (file.Length == 15 && file[0] == 'c' && file.EndsWith(".lua", StringComparison.Ordinal)
                        && int.TryParse(file.AsSpan(1, 10), out int id) && CustomCards.TryGetInstance(id, out var variant)
                        && variant.merge != null)
                        return variant.merge.Script;
#endif
                    foreach (var dir in scriptDirs)
                    {
                        string path = Path.Combine(dir, file);
                        if (File.Exists(path)) { bytes = File.ReadAllBytes(path); break; }
                    }
                }
                else if (File.Exists(name)) bytes = File.ReadAllBytes(name);
                scriptCache[name] = bytes;
                return bytes;
            }
        }

        [AOT.MonoPInvokeCallback(typeof(OcgNative.ScriptReader))]
        static IntPtr ReadScript(IntPtr namePtr, IntPtr lenPtr)
        {
            byte[] bytes = GetScript(Marshal.PtrToStringAnsi(namePtr));
            if (bytes == null) return IntPtr.Zero;
            // The core compiles the script from this pointer before asking for another one on this thread.
            if (scriptBufferSize < bytes.Length)
            {
                if (scriptBuffer != IntPtr.Zero) Marshal.FreeHGlobal(scriptBuffer);
                scriptBufferSize = Math.Max(bytes.Length, 256 * 1024);
                scriptBuffer = Marshal.AllocHGlobal(scriptBufferSize);
            }
            Marshal.Copy(bytes, 0, scriptBuffer, bytes.Length);
            Marshal.WriteInt32(lenPtr, bytes.Length);
            return scriptBuffer;
        }

        // card_data layout (card_data.h): code, alias, setcode[16] (u16), type, level, attribute, race, attack, defense,
        // lscale, rscale, link_marker, rule_code — 80 bytes.
        [AOT.MonoPInvokeCallback(typeof(OcgNative.CardReader))]
        static uint ReadCard(uint code, IntPtr d)
        {
            for (int i = 0; i < 80; i += 4) Marshal.WriteInt32(d, i, 0);
            if (!TryGetCard(code, out var r)) return 0;
            uint source = (uint)BaseId((int)code);
            var seats = activeDuelists;
            if (seats != null)
                for (int i = 0; i < seats.Length; i++)
                    if (seats[i].code == code) { r = seats[i]; break; }
            ushort[] extra;
            lock (gate) extraSetcodes.TryGetValue(source, out extra);
            uint alias = r.alias, ruleCode = 0;
            if (alias != 0 && Math.Abs((long)source - alias) > ArtworkOffset) { ruleCode = alias; alias = 0; }
            // The core loads scripts and checks original names through alias. Preserve rule_code separately.
            if (source != code && alias == 0) alias = source;
#if UNITY_5_3_OR_NEWER
            if (CustomCards.TryGetInstance((int)code, out var variant) && variant.merge != null)
            {
                // alias also selects the Lua script. Keep the synthetic script and give
                // the primary its normal duel name. The script adds the second name.
                alias = 0;
                ruleCode = source;
                lock (gate)
                {
                    uint donorId = (uint)variant.merge.secondaryId;
                    extraSetcodes.TryGetValue(donorId, out var donorExtra);
                    extra = MergeSets(r.setcode, extra, cards[donorId].setcode, donorExtra);
                }
            }
#endif
            Marshal.WriteInt32(d, 0, (int)r.code);
            Marshal.WriteInt32(d, 4, (int)alias);
            ulong sc = r.setcode;
            int n = 0;
            for (; sc != 0 && n < 16; sc >>= 16)
                if ((sc & 0xffff) != 0) Marshal.WriteInt16(d, 8 + 2 * n++, (short)(sc & 0xffff));
            if (extra != null)
            {
                for (int i = 0; i < extra.Length && n < 16; i++)
                {
                    ushort ec = extra[i];
                    if (ec == 0) continue;
                    bool dup = false;
                    for (ulong check = r.setcode; check != 0; check >>= 16)
                        if ((ushort)(check & 0xffff) == ec) { dup = true; break; }
                    if (!dup) Marshal.WriteInt16(d, 8 + 2 * n++, (short)ec);
                }
            }
            bool link = (r.type & TypeLink) != 0;
            Marshal.WriteInt32(d, 40, (int)r.type);
            Marshal.WriteInt32(d, 44, (int)(r.level & 0xff));
            Marshal.WriteInt32(d, 48, (int)r.attribute);
            Marshal.WriteInt32(d, 52, (int)OcgEraCards.ExpandRace(r.race));    // eraOCG races count both ways
            Marshal.WriteInt32(d, 56, r.atk);
            Marshal.WriteInt32(d, 60, link ? 0 : r.def);
            Marshal.WriteInt32(d, 64, (int)((r.level >> 24) & 0xff));
            Marshal.WriteInt32(d, 68, (int)((r.level >> 16) & 0xff));
            Marshal.WriteInt32(d, 72, link ? r.def : 0);
            Marshal.WriteInt32(d, 76, (int)ruleCode);
            return 0;
        }

#if UNITY_5_3_OR_NEWER
        static ushort[] MergeSets(ulong primary, ushort[] primaryExtra, ulong secondary, ushort[] secondaryExtra)
        {
            var sets = new List<ushort>(16);
            if (primaryExtra != null) sets.AddRange(primaryExtra);
            for (; secondary != 0; secondary >>= 16) Add((ushort)secondary);
            if (secondaryExtra != null) foreach (ushort code in secondaryExtra) Add(code);
            return sets.ToArray();

            void Add(ushort code)
            {
                if (code == 0 || sets.Contains(code)) return;
                for (ulong check = primary; check != 0; check >>= 16)
                    if ((ushort)check == code) return;
                sets.Add(code);
            }
        }
#endif

        // Era.Get(key, player, code) from Lua.
        [AOT.MonoPInvokeCallback(typeof(OcgNative.EraReader))]
        static int ReadEra(IntPtr pduel, IntPtr key, int player, uint code)
        {
            OcgDuel duel;
            lock (gate) duels.TryGetValue(pduel, out duel);
            return duel != null ? duel.ReadEra(Marshal.PtrToStringUTF8(key) ?? string.Empty, player, code) : 0;
        }

        // type 1 = script error, type 2 = Debug.Message.
        [AOT.MonoPInvokeCallback(typeof(OcgNative.MessageHandler))]
        static uint OnMessage(IntPtr pduel, uint type)
        {
            if (logBuffer == null) logBuffer = new byte[256];
            OcgNative.get_log_message(pduel, logBuffer);
            int len = Array.IndexOf(logBuffer, (byte)0);
            string text = Encoding.UTF8.GetString(logBuffer, 0, len < 0 ? logBuffer.Length : len);
            if (type == 2) Notify?.Invoke(pduel, text);
            else ScriptError?.Invoke(pduel, text);
            return 0;
        }
    }
}
