using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MistEra.Duels
{
    // Only explicit edits belong in the save. Body stats and localized defaults
    // are resolved again from the character and the installed base definition.
    [Serializable]
    public sealed class CardOverrides
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string race;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string attribute;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? atk, def, level;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? tuner;

        [JsonIgnore] internal (string, string, int?, int?, int?, bool?) Key =>
            (attribute, race, atk, def, level, tuner);

        internal static bool HasDefense(CardsDB.CardInfo card) =>
            card.linkRating == 0 && !card.type.Contains("Link");
        internal static bool HasLevel(CardsDB.CardInfo card) =>
            HasDefense(card) && card.level > 0 && card.type.IndexOf("XYZ", StringComparison.OrdinalIgnoreCase) < 0;

        internal void ApplyStats(CardsDB.CardInfo card)
        {
            if (atk.HasValue) card.atk = atk.Value;
            if (def.HasValue) card.def = def.Value;
            if (level.HasValue) card.level = level.Value;
            if (!tuner.HasValue) return;
            card.tuner = tuner.Value;
            if (!card.tuner)
            {
                // Views share their base definition's lists until edited.
                if (card.typeline?.Contains("Tuner") == true)
                    card.typeline = card.typeline.FindAll(word => word != "Tuner");
                if (card.type.Contains("Tuner")) card.type = card.type.Replace("Tuner ", "");
            }
        }
    }

    [Serializable]
    public sealed class CardInstance
    {
        public int baseCardId;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public Guid uuid;
        public CardOverrides overrides = new CardOverrides();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public MergeRecipe merge;

        public CardInstance() { }
        public CardInstance(int id) => baseCardId = id;

        public static CardInstance Parse(JObject entry)
        {
            var id = entry["id"] ?? entry["baseCardId"];
            if (id?.Type != JTokenType.Integer || !int.TryParse(id.ToString(), out int code) ||
                code <= 0 || code == DeckCatalog.PlayerCardId ||
                entry["uuid"]?.Type != JTokenType.String ||
                !Guid.TryParse((string)entry["uuid"], out var key) || key == Guid.Empty)
                throw new JsonSerializationException("Invalid portable card at " + entry.Path);
            var result = new CardInstance(code) { uuid = key };
            if (entry["merge"] is JObject recipe && entry["overrides"] == null)
            {
                result.merge = MergeRecipe.Parse(recipe);
                return result;
            }
            if (entry["merge"] != null || !(entry["overrides"] is JObject edits) || edits.Count == 0)
                throw new JsonSerializationException("Invalid portable card at " + entry.Path);
            foreach (var field in edits.Properties())
            {
                if (field.Name is "atk" or "def" or "level")
                {
                    if (field.Value.Type != JTokenType.Integer || !int.TryParse(field.Value.ToString(), out int number) ||
                        (field.Name == "level" ? number < 1 || number > 12 : number < 0 || number > 9999))
                        throw new JsonSerializationException("Invalid card stat at " + field.Path);
                    if (field.Name == "level") result.overrides.level = number;
                    else if (field.Name == "atk") result.overrides.atk = number;
                    else result.overrides.def = number;
                    continue;
                }
                if (field.Name == "tuner")
                {
                    if (field.Value.Type != JTokenType.Boolean)
                        throw new JsonSerializationException("Invalid tuner flag at " + field.Path);
                    result.overrides.tuner = (bool)field.Value;
                    continue;
                }
                if (field.Value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)field.Value))
                    throw new JsonSerializationException("Invalid card edit at " + field.Path);
                string value = ((string)field.Value).Trim();
                switch (field.Name)
                {
                    case "attribute":
                        value = value.ToUpperInvariant();
                        if (value != "LIGHT" && value != "DARK" && value != "FIRE" && value != "WATER" &&
                            value != "WIND" && value != "EARTH" && value != "DIVINE")
                            throw new JsonSerializationException("Unknown attribute " + value);
                        result.overrides.attribute = value;
                        break;
                    case "race":
                        foreach (var race in Ocg.OcgEraCards.SupportedRaces)
                            if (string.Equals(race, value, StringComparison.OrdinalIgnoreCase))
                            {
                                result.overrides.race = race;
                                break;
                            }
                        if (result.overrides.race == null)
                            throw new JsonSerializationException("Unknown race " + value);
                        break;
                    default: throw new JsonSerializationException("Unsupported card edit " + field.Name);
                }
            }
            return result;
        }
    }

    public static class CustomCards
    {
        static bool racesLoaded;
        internal static void EnsureRaces()
        {
            if (racesLoaded) return;
            string data = scr_System_Serializer.current != null ? scr_System_Serializer.DataPath :
                Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data");
            Ocg.OcgEraCards.LoadRaces(Path.Combine(data, "OcgCards", "era_races.json"));
            racesLoaded = true;
        }

        // These are native duel codes only. Deck files always carry the full portable
        // identity. A replay keeps its original codes even after a preset is changed.
        const int VariantRange = 1 << 30;
        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, CardInstance> variants = new();

        internal static int Register(CardInstance card)
        {
            string key = card.uuid.ToString("N") + "/" + card.baseCardId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "/" + card.overrides.attribute + "/" + card.overrides.race;
            // Keep the original codes for race/attribute-only replays.
            var edits = card.overrides;
            if (edits.atk.HasValue || edits.def.HasValue || edits.level.HasValue || edits.tuner.HasValue)
                key += FormattableString.Invariant($"/{edits.atk}/{edits.def}/{edits.level}/{edits.tuner}");
            if (card.merge != null) key += "/merge/" + card.merge.Key;
            uint hash = 2166136261;
            foreach (char c in key) hash = unchecked((hash ^ c) * 16777619);
            int code = VariantRange | ((int)hash & (VariantRange - 1));
            if (card.merge != null && !variants.ContainsKey(code))
            {
                // A draft may keep changing after preview. Freeze the native identity.
                card = MonsterMerge.RegisterScript(code, card);
            }
            var registered = variants.GetOrAdd(code, card);
            if (registered.uuid != card.uuid || registered.baseCardId != card.baseCardId ||
                registered.overrides.Key != card.overrides.Key || registered.merge?.Key != card.merge?.Key)
                throw new JsonSerializationException("Conflicting runtime card code for " + card.uuid);
            return code;
        }

        public static int BaseId(int code) =>
            code >= VariantRange && variants.TryGetValue(code, out var v) ? v.baseCardId : code;

        internal static bool TryGetInstance(int code, out CardInstance instance)
        {
            instance = null;
            return code >= VariantRange && variants.TryGetValue(code, out instance);
        }

        internal static JObject Entry(int code, int copies)
        {
            var entry = new JObject { ["id"] = code, ["copies"] = copies };
            if (code >= VariantRange && variants.TryGetValue(code, out var v))
            {
                entry["id"] = v.baseCardId;
                entry["uuid"] = v.uuid.ToString("D");
                if (v.merge != null) entry["merge"] = JObject.FromObject(v.merge);
                else entry["overrides"] = JObject.FromObject(v.overrides);
            }
            return entry;
        }

        public static Dictionary<int, CardInstance> Snapshot(uint[][] mains, uint[][] extras)
        {
            if (variants.IsEmpty) return null;
            Dictionary<int, CardInstance> result = null;
            Add(mains);
            Add(extras);
            return result;

            void Add(uint[][] decks)
            {
                if (decks == null) return;
                foreach (var deck in decks)
                    if (deck != null)
                        foreach (uint code in deck)
                            if (code >= VariantRange && variants.TryGetValue((int)code, out var card))
                                (result ??= new Dictionary<int, CardInstance>())[(int)code] = card;
            }
        }

        public static void Restore(Dictionary<int, CardInstance> snapshot)
        {
            if (snapshot == null) return;
            foreach (var pair in snapshot)
                if (Register(pair.Value) != pair.Key)
                    throw new JsonSerializationException("Invalid replay card code " + pair.Key);
        }

        public static void RefreshPlayer(Character_Trainable player)
        {
            EnsureRaces();
            if (player != null) DuelCatalog.Current?.RefreshPlayer(player);
        }
    }

    // Keep polymorphic effects opaque until the card serializer has its restricted binder.
    // Modules are merged before resolving cross-file filters, recipes and effect references.
    [Serializable]
    public sealed class DuelCardIndex : I_IndexMergeable, I_IndexHasID
    {
        public Dictionary<string, JObject> modules;
        [JsonIgnore] public DeckCatalog Catalog { get; private set; }

        public void MergeWith(I_IndexMergeable other)
        {
            if (!(other is DuelCardIndex index) || index.modules == null) return;
            modules ??= new Dictionary<string, JObject>(StringComparer.Ordinal);
            foreach (var entry in index.modules) modules[entry.Key] = entry.Value;
            Catalog = null;
        }

        public void RegisterAllID(List<string> messages)
        {
            Catalog = null;
            if (modules == null || modules.Count == 0) return;
            try
            {
                Catalog = DeckCatalog.FromModules(modules);
                messages.Add("Registered " + Catalog.AllCards.Count + " duel cards.");
                messages.AddRange(Catalog.Fields.Diagnostics);
            }
            catch (JsonException ex)
            {
                Debug.LogError("Cannot initialize duel cards: " + ex.Message);
            }
        }
    }

    public static class DuelCatalog
    {
        public static string PresetRoot => Path.Combine(scr_System_Serializer.current != null
            ? scr_System_Serializer.PresetPath
            : Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Presets"), "Decks");

        public static bool Available => scr_System_CentralControl.current != null &&
            !scr_System_CentralControl.current.isSafeMode && Current?.AllCards?.Count > 0;

        public static DeckCatalog Current
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    return DeckCatalog.Load(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data", "Cards"));
#endif
                return scr_System_Serializer.current?.MasterList?.Cards?.Catalog;
            }
        }
    }
}
