using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using MistEra.Duels;

public partial class CardsDB
{
    [NonSerialized] private Dictionary<int, CardInfo> byId;
    [NonSerialized] private Dictionary<int, int> byAlternateArt;
    [NonSerialized] private Dictionary<int, CardInfo> byOcgId, byEraocgId;
    [JsonIgnore] public FieldRegistry Fields { get; private set; }

    // Use a dedicated serializer. Never resolve a CLR name supplied by a card file.
    private static JsonSerializer Serializer()
    {
        var serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.Auto,
            SerializationBinder = new EffectNames(),
            MetadataPropertyHandling = MetadataPropertyHandling.ReadAhead,
            MissingMemberHandling = MissingMemberHandling.Error,
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 48
        });
        serializer.Converters.Add(new CardEnumNames { AllowIntegerValues = false });
        serializer.Converters.Add(new CardScalars());
        return serializer;
    }

    public static CardsDB LoadJson(string json)
    {
        using var input = new StringReader(json);
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new JsonSerializationException("Trailing data after card catalog.");
        foreach (var token in root.Descendants())
        {
            if (token is JProperty property && property.Name.StartsWith("$", StringComparison.Ordinal)
                && property.Name != "$type")
                throw new JsonSerializationException("Unsupported metadata at " + property.Path);
        }
        var db = root.ToObject<CardsDB>(Serializer());
        db.OnAfterDeserialize();
        return db;
    }

    public string ToJson()
    {
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        using var writer = new JsonTextWriter(output) { Formatting = Formatting.Indented };
        var serializer = Serializer();
        serializer.NullValueHandling = NullValueHandling.Ignore;
        serializer.Serialize(writer, this);
        writer.Flush();
        return output.ToString();
    }

    public CardInfo GetDefinition(int id)
    {
        if (byId == null) throw new InvalidOperationException("Card catalog is not prepared.");
        if (byId.TryGetValue(id, out var card)) return card;
        if (byAlternateArt != null && byAlternateArt.TryGetValue(id, out int baseId)) return byId[baseId];
        return byId[id];
    }

    internal void AddVariant(CardInfo variant)
    {
        byId.Add(variant.id, variant);
        data.Add(variant);
    }

    public int ResolveBaseId(int id)
    {
        if (byAlternateArt == null) throw new InvalidOperationException("Card catalog is not prepared.");
        return byAlternateArt.TryGetValue(id, out int baseId) ? baseId : id;
    }

    public bool TryResolveAlternateArt(int id, out int baseId)
    {
        if (byAlternateArt == null) throw new InvalidOperationException("Card catalog is not prepared.");
        return byAlternateArt.TryGetValue(id, out baseId);
    }

    public bool TryGetByOcgId(int ocgId, out CardInfo card)
    {
        if (byOcgId == null) throw new InvalidOperationException("Card catalog is not prepared.");
        return byOcgId.TryGetValue(ocgId, out card);
    }

    public bool TryGetByEraocgId(int eraocgId, out CardInfo card)
    {
        if (byEraocgId == null) throw new InvalidOperationException("Card catalog is not prepared.");
        return byEraocgId.TryGetValue(eraocgId, out card);
    }

    // A counterpart ID may be shared by the card that owns it and one version from the other catalog.
    // The owning card wins the lookup.
    private static void LinkCounterpart(Dictionary<int, CardInfo> links, HashSet<int> borrowed, int key,
        CardInfo card, string field)
    {
        if (key == 0) return;
        if (key < 0) throw new JsonSerializationException($"Negative {field} on card {card.id}");
        if (card.id != key && !borrowed.Add(key))
            throw new JsonSerializationException($"Duplicate {field} {key} on card {card.id}");
        if (card.id == key || !links.ContainsKey(key)) links[key] = card;
    }

    private void PrepareDefinitions()
    {
        byId = null;
        byAlternateArt = null;
        byOcgId = null;
        byEraocgId = null;
        Fields = null;
        if (data == null) throw new JsonSerializationException("Missing card list 'data'.");
        var index = new Dictionary<int, CardInfo>(data.Count);
        foreach (var card in data)
        {
            if (card == null || card.id <= 0 || string.IsNullOrWhiteSpace(card.name) || string.IsNullOrWhiteSpace(card.type))
                throw new JsonSerializationException("Each card requires a positive id, name and type.");
            if (index.ContainsKey(card.id)) throw new JsonSerializationException("Duplicate card id " + card.id);
            if (card.copies < 0) throw new JsonSerializationException("Negative deck count.");
            card.OnAfterDeserialize();
            index.Add(card.id, card);
        }
        var ocgIndex = new Dictionary<int, CardInfo>();
        var eraocgIndex = new Dictionary<int, CardInfo>();
        var ocgBorrowed = new HashSet<int>();
        var eraocgBorrowed = new HashSet<int>();
        foreach (var card in data)
        {
            LinkCounterpart(ocgIndex, ocgBorrowed, card.ocgId, card, "ocgId");
            LinkCounterpart(eraocgIndex, eraocgBorrowed, card.eraocgId, card, "eraocgId");
        }
        var altToBase = new Dictionary<int, int>();
        foreach (var card in data)
        {
            if (card.alternateArt == null) continue;
            foreach (int print in card.alternateArt)
            {
                if (print <= 0 || index.ContainsKey(print) || altToBase.ContainsKey(print))
                    throw new JsonSerializationException($"Invalid alternate illustration {print} on {card.id}.");
                altToBase.Add(print, card.id);
            }
        }
        DuelDecks.PrepareCopyLimits(data);
        // Resolve authored references before compiling any query or material candidates.
        var fields = new FieldRegistry(index);
        DuelState.PrepareGenni(index);
        foreach (var card in data)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (card.abilities == null) throw new JsonSerializationException("Missing abilities on " + card.id);
            card.recipe?.Prepare(card, data);
            card.passive?.Validate();
            if (card.supportRules?.aroused == true && card.supportRules.condition is CardQuery condition)
            {
                if (condition.filter?.aroused != null || condition.alternativeFilter?.aroused != null)
                    throw new JsonSerializationException("Continuous Arousal cannot depend on Arousal on " + card.id);
                condition.Prepare(data, index);
            }
            foreach (var ability in card.abilities)
            {
                if (ability == null || string.IsNullOrWhiteSpace(ability.id) || !ids.Add(ability.id))
                    throw new JsonSerializationException("Missing or duplicate ability id on " + card.id);
                ability.Prepare(data, index);
            }
            if (card.maintenance is DuelAbility upkeep)
            {
                if (string.IsNullOrWhiteSpace(upkeep.id) || !ids.Add(upkeep.id) || upkeep.from != CardZone.Monster ||
                    upkeep.phase != Phase.Standby && upkeep.phase != Phase.End || upkeep.steps == null ||
                    upkeep.steps.Count == 0 || upkeep.on != DuelEvent.None || upkeep.cost != null || upkeep.target != null)
                    throw new JsonSerializationException("Invalid maintenance on " + card.id);
                upkeep.Prepare(data, index);
            }
            if (card.effects == null) throw new JsonSerializationException("Missing effect list on card " + card.id);
            foreach (var effect in card.effects)
            {
                if (effect == null || string.IsNullOrWhiteSpace(effect.id) || !ids.Add(effect.id))
                    throw new JsonSerializationException("Missing or duplicate effect id on card " + card.id);
                effect.Prepare(card, data, index);
            }
        }
        byId = index;
        byAlternateArt = altToBase;
        byOcgId = ocgIndex;
        byEraocgId = eraocgIndex;
        Fields = fields;
    }
}

namespace MistEra.Duels
{
    // Json.NET otherwise rounds fractional integers and coerces numeric effect IDs to strings.
    internal sealed class CardScalars : JsonConverter
    {
        public override bool CanWrite => false;
        public override bool CanConvert(Type type) => type == typeof(int) || type == typeof(int?)
            || type == typeof(bool) || type == typeof(bool?) || type == typeof(string);

        public override object ReadJson(JsonReader reader, Type type, object existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null && (type == typeof(string) || Nullable.GetUnderlyingType(type) != null)) return null;
            if (type == typeof(string) && reader.TokenType == JsonToken.String) return reader.Value;
            if ((type == typeof(bool) || type == typeof(bool?)) && reader.TokenType == JsonToken.Boolean) return reader.Value;
            if ((type == typeof(int) || type == typeof(int?)) && reader.TokenType == JsonToken.Integer
                && int.TryParse(Convert.ToString(reader.Value, CultureInfo.InvariantCulture),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) return value;
            throw new JsonSerializationException("Expected " + type + " at " + reader.Path);
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            => throw new NotSupportedException();
    }

    internal sealed class CardEnumNames : StringEnumConverter
    {
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            var type = Nullable.GetUnderlyingType(objectType) ?? objectType;
            if (reader.TokenType == JsonToken.String && !Enum.IsDefined(type, (string)reader.Value))
                throw new JsonSerializationException("Expected one " + type.Name + " name at " + reader.Path);
            return base.ReadJson(reader, objectType, existingValue, serializer);
        }
    }

    internal sealed class EffectNames : ISerializationBinder
    {
        public Type BindToType(string assemblyName, string typeName)
        {
            if (string.IsNullOrEmpty(assemblyName))
            {
                if (typeName == "MoveCards") return typeof(MoveCards);
                if (typeName == "MoveSelf") return typeof(MoveSelf);
                if (typeName == "Move") return typeof(ZoneAction);
                if (typeName == "Modify") return typeof(ModifyAction);
                if (typeName == "Negate") return typeof(NegateAction);
                if (typeName == "Schedule") return typeof(ScheduleAction);
                if (typeName == "Life") return typeof(LifeAction);
                if (typeName == "Draw") return typeof(DrawAction);
                if (typeName == "Striker") return typeof(StrikerAction);
                if (typeName == "Reveal") return typeof(RevealAction);
                if (typeName == "Fusion") return typeof(FusionAction);
                if (typeName == "Elfnote") return typeof(ElfnoteAction);
                if (typeName == "Watch") return typeof(WatchAction);
                if (typeName == "TributeToken") return typeof(TributeTokenAction);
                if (typeName == "Exchange") return typeof(ExchangeAction);
                if (typeName == "Equip") return typeof(EquipAction);
                if (typeName == "EquipMonster") return typeof(EquipMonsterAction);
                if (typeName == "Temporary") return typeof(TemporaryAction);
                if (typeName == "Column") return typeof(ColumnAction);
                if (typeName == "SilenceGroup") return typeof(SilenceGroupAction);
                if (typeName == "Token") return typeof(TokenAction);
                if (typeName == "Position") return typeof(PositionAction);
                if (typeName == "Rule") return typeof(RuleAction);
                if (typeName == "Overlay") return typeof(OverlayAction);
                if (typeName == "LinkWithTarget") return typeof(LinkWithTargetAction);
                if (typeName == "Tactics") return typeof(TacticsAction);
                if (typeName == "Dogma") return typeof(DogmaAction);
                if (typeName == "ZoneEffect") return typeof(ZoneEffectAction);
                if (typeName == "Branded") return typeof(BrandedAction);
                if (typeName == "Dracotail") return typeof(DracotailAction);
                if (typeName == "Labrynth") return typeof(LabrynthAction);
                if (typeName == "BlueArchive") return typeof(BlueArchiveAction);
                if (typeName == "Era") return typeof(EraAction);
                if (typeName == "Dogmarra") return typeof(DogmarraAction);
                if (typeName == "EraBranded") return typeof(EraBrandedAction);
                if (typeName == "Machine") return typeof(MachineAction);
                if (typeName == "GenericEra") return typeof(GenericEraAction);
            }
            throw new JsonSerializationException("Unknown card effect: " + typeName);
        }

        public void BindToName(Type serializedType, out string assemblyName, out string typeName)
        {
            assemblyName = null;
            if (serializedType == typeof(MoveCards)) typeName = "MoveCards";
            else if (serializedType == typeof(MoveSelf)) typeName = "MoveSelf";
            else if (serializedType == typeof(ZoneAction)) typeName = "Move";
            else if (serializedType == typeof(ModifyAction)) typeName = "Modify";
            else if (serializedType == typeof(NegateAction)) typeName = "Negate";
            else if (serializedType == typeof(ScheduleAction)) typeName = "Schedule";
            else if (serializedType == typeof(LifeAction)) typeName = "Life";
            else if (serializedType == typeof(DrawAction)) typeName = "Draw";
            else if (serializedType == typeof(StrikerAction)) typeName = "Striker";
            else if (serializedType == typeof(RevealAction)) typeName = "Reveal";
            else if (serializedType == typeof(FusionAction)) typeName = "Fusion";
            else if (serializedType == typeof(ElfnoteAction)) typeName = "Elfnote";
            else if (serializedType == typeof(WatchAction)) typeName = "Watch";
            else if (serializedType == typeof(TributeTokenAction)) typeName = "TributeToken";
            else if (serializedType == typeof(ExchangeAction)) typeName = "Exchange";
            else if (serializedType == typeof(EquipAction)) typeName = "Equip";
            else if (serializedType == typeof(EquipMonsterAction)) typeName = "EquipMonster";
            else if (serializedType == typeof(TemporaryAction)) typeName = "Temporary";
            else if (serializedType == typeof(ColumnAction)) typeName = "Column";
            else if (serializedType == typeof(SilenceGroupAction)) typeName = "SilenceGroup";
            else if (serializedType == typeof(TokenAction)) typeName = "Token";
            else if (serializedType == typeof(PositionAction)) typeName = "Position";
            else if (serializedType == typeof(RuleAction)) typeName = "Rule";
            else if (serializedType == typeof(OverlayAction)) typeName = "Overlay";
            else if (serializedType == typeof(LinkWithTargetAction)) typeName = "LinkWithTarget";
            else if (serializedType == typeof(TacticsAction)) typeName = "Tactics";
            else if (serializedType == typeof(DogmaAction)) typeName = "Dogma";
            else if (serializedType == typeof(ZoneEffectAction)) typeName = "ZoneEffect";
            else if (serializedType == typeof(BrandedAction)) typeName = "Branded";
            else if (serializedType == typeof(DracotailAction)) typeName = "Dracotail";
            else if (serializedType == typeof(LabrynthAction)) typeName = "Labrynth";
            else if (serializedType == typeof(BlueArchiveAction)) typeName = "BlueArchive";
            else if (serializedType == typeof(EraAction)) typeName = "Era";
            else if (serializedType == typeof(DogmarraAction)) typeName = "Dogmarra";
            else if (serializedType == typeof(EraBrandedAction)) typeName = "EraBranded";
            else if (serializedType == typeof(MachineAction)) typeName = "Machine";
            else if (serializedType == typeof(GenericEraAction)) typeName = "GenericEra";
            else throw new JsonSerializationException("Unregistered card effect: " + serializedType);
        }
    }

    public enum CardZone { None, Deck, Hand, Monster, BackRow, Graveyard, Banished, ExtraDeck, Attached }

    [Serializable]
    public sealed class CardFilter
    {
        // ERA's merged Type is one printed identity, with two OCG Type memberships.
        public const string ScaledBeast = "Scaled Beast";
        public static bool MatchesRace(string actual, string required) =>
            actual == required || actual == ScaledBeast && required is "Reptile" or "Dinosaur";

        private bool MatchesAnyRace(string actual) =>
            anyRace == null || anyRace.Contains(actual) ||
            actual == ScaledBeast && (anyRace.Contains("Reptile") || anyRace.Contains("Dinosaur"));

        public int? cardId;
        public string archetype, type, race;
        public string eraGender;
        // Checked against a live copy, never against static catalog candidates.
        public bool? aroused;
        public CardAttribute? attribute;
        public int? minLevel, maxLevel;
        // Ceiling on the printed ATK.
        public int? maxOriginalAttack;
        public string tag, withoutTag;
        public string referencesTag, relatedTag;
        public int? referencesCard;
        public List<string> anyTag;
        public List<string> anyRace;
        public List<string> anyType;
        public int? exceptId;
        public bool monster, nonLink, effectMonster, spellTrap;
        // A Continuous Spell, or a card currently treated as one (IsAllTypes(TYPE_SPELL+TYPE_CONTINUOUS)).
        public bool continuousSpellCard;
        public bool equalStats, hasLevel, tuner;
        public CardAttribute? alternateAttribute, withoutAttribute;

        internal bool MatchesReferences(CardsDB.CardInfo card) =>
            (referencesTag == null || card.fieldLinks?.positive.Contains(referencesTag) == true)
            && (!referencesCard.HasValue || card.fieldLinks?.cards.Contains(referencesCard.Value) == true)
            && (relatedTag == null || card.fieldLinks?.Has(relatedTag) == true);

        /// <summary>
        /// Precise ERA gender matching. Futanari = female appearance + penis.
        /// "Female" matches Female or Futanari; "Male" matches Male; "HasPenis" matches Male or Futanari;
        /// "Futanari" matches Futanari; "Genderless" matches null/empty; "AnyGender" matches any non-empty;
        /// "NonFemale" matches Male or Genderless.
        /// </summary>
        public static bool MatchesEraGender(string filterGender, string actualGender)
        {
            if (string.IsNullOrEmpty(filterGender)) return true;
            switch (filterGender)
            {
                case "Female": return actualGender == "Female" || actualGender == "Futanari";
                case "Male": return actualGender == "Male";
                case "HasPenis": return actualGender == "Male" || actualGender == "Futanari";
                case "Futanari": return actualGender == "Futanari";
                case "Genderless": return string.IsNullOrEmpty(actualGender);
                case "AnyGender": return !string.IsNullOrEmpty(actualGender);
                case "NonFemale": return actualGender != "Female" && actualGender != "Futanari";
                default: return actualGender == filterGender;
            }
        }

        internal bool Matches(CardsDB.CardInfo card) => Matches(card, false);
        internal bool Matches(CardsDB.CardInfo card, bool continuousSpell, bool? currentTuner = null,
            int? currentName = null, List<string> inactiveTags = null, CardAttribute? currentAttribute = null,
            string currentRace = null, int? currentBaseAttack = null)
        {
            int identity = currentName ?? card.id;
            CardAttribute element = currentAttribute ?? card.attribute;
            string actualRace = currentRace ?? card.race;
            return (!cardId.HasValue || cardId.Value == identity)
                && identity != exceptId
                && (tag == null || card.tags?.Contains(tag) == true && inactiveTags?.Contains(tag) != true)
                && (withoutTag == null || card.tags?.Contains(withoutTag) != true || inactiveTags?.Contains(withoutTag) == true)
                && (anyTag == null || HasTag(card, inactiveTags))
                && MatchesReferences(card)
                && (!monster || !continuousSpell && (card.type.Contains("Monster") || card.type == "Token"))
                && (!equalStats || card.atk == card.def)
                && (!tuner || !continuousSpell && (currentTuner ?? card.tuner))
                && (!hasLevel || card.level > 0 && card.recipe?.kind != MaterialKind.Xyz && card.linkRating == 0)
                && (!nonLink || card.linkRating == 0)
                && (!effectMonster || !continuousSpell && card.type.Contains("Monster") && card.type != "Normal Monster")
                && (!spellTrap || continuousSpell || card.type == "Spell Card" || card.type == "Trap Card")
                && (!continuousSpellCard || continuousSpell || card.type == "Spell Card" && card.race == "Continuous")
                && (archetype == null || archetype == card.archetype)
                && (type == null || type == (continuousSpell ? "Spell Card" : card.type))
                && (anyType == null || anyType.Contains(continuousSpell ? "Spell Card" : card.type)) &&
                (!attribute.HasValue || attribute.Value == element || alternateAttribute == element)
                && (!withoutAttribute.HasValue || withoutAttribute.Value != element)
                && (!minLevel.HasValue || card.level >= minLevel.Value)
                && (!maxLevel.HasValue || card.level <= maxLevel.Value) &&
                (!maxOriginalAttack.HasValue || (currentBaseAttack ?? card.atk) <= maxOriginalAttack.Value) &&
                (race == null || MatchesRace(actualRace, race)) &&
                MatchesAnyRace(actualRace);
        }

        private bool HasTag(CardsDB.CardInfo card, List<string> inactiveTags)
        {
            if (card.tags != null)
                foreach (var name in anyTag)
                    if (card.tags.Contains(name) && inactiveTags?.Contains(name) != true) return true;
            return false;
        }
    }

    [Serializable]
    public abstract class CardEffect
    {
        public string id;
        public CardZone from, to;
        [NonSerialized] private CardsDB.CardInfo source;
        [NonSerialized] private HashSet<CardsDB.CardInfo> candidates;
        [NonSerialized] private IReadOnlyList<int> candidateIds;

        // Shared by deck analysis and runtime selection. IDs do not imply a copy is in play.
        [JsonIgnore] public IReadOnlyList<int> CandidateIds => candidateIds;
        [JsonIgnore] public virtual int RequiredCount => 1;

        internal void Prepare(CardsDB.CardInfo owner, List<CardsDB.CardInfo> catalog,
                              Dictionary<int,CardsDB.CardInfo> index)
        {
            string context = $"Card {owner.id}, effect '{id}': ";
            if (from == CardZone.None || to == CardZone.None || from > CardZone.ExtraDeck ||
                to > CardZone.ExtraDeck || from == to || RequiredCount <= 0)
                throw new JsonSerializationException(context + "invalid zones or count.");
            Validate(index, context);
            source = owner;
            candidates = new HashSet<CardsDB.CardInfo>();
            var ids = new List<int>();
            foreach (var card in catalog)
                if (MatchesDefinition(owner, card))
                {
                    candidates.Add(card);
                    ids.Add(card.id);
                }
            candidateIds = ids.AsReadOnly();
        }

        internal virtual void Validate(Dictionary<int,CardsDB.CardInfo> index, string context) { }
        internal abstract bool MatchesDefinition(CardsDB.CardInfo owner, CardsDB.CardInfo card);
        internal abstract bool MatchesCopy(int sourceSlot, int targetSlot);

        public bool CanSelect(CardPosition position, int sourceSlot, int targetSlot)
        {
            return source != null && position.Has(sourceSlot) && position.Has(targetSlot)
                && position.Definition(sourceSlot) == source && position.Zone(targetSlot) == from
                && candidates.Contains(position.Definition(targetSlot)) && MatchesCopy(sourceSlot, targetSlot);
        }

        public void CollectTargets(CardPosition position, int sourceSlot, List<int> slots)
        {
            slots.Clear();
            for (int i = 0; i < position.Count; i++)
                if (CanSelect(position, sourceSlot, i)) slots.Add(i);
        }

        public bool TryApply(CardPosition position, int sourceSlot, IReadOnlyList<int> slots)
        {
            if (slots == null || slots.Count != RequiredCount) return false;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!CanSelect(position, sourceSlot, slots[i])) return false;
                for (int j = 0; j < i; j++)
                    if (slots[j] == slots[i]) return false;
            }
            for (int i = 0; i < slots.Count; i++) position.Move(slots[i], to);
            return true;
        }
    }

    [Serializable]
    public sealed class MoveCards : CardEffect
    {
        public CardFilter filter;
        public int count = 1;
        public bool excludeSelf;
        [JsonIgnore] public override int RequiredCount => count;

        internal override void Validate(Dictionary<int,CardsDB.CardInfo> index, string context)
        {
            if (filter == null || (filter.cardId.HasValue && !index.ContainsKey(filter.cardId.Value))
                || filter.minLevel < 0 || filter.maxLevel < 0 || filter.minLevel > filter.maxLevel)
                throw new JsonSerializationException(context + "invalid filter or unknown card reference.");
        }

        internal override bool MatchesDefinition(CardsDB.CardInfo owner, CardsDB.CardInfo card) => filter.Matches(card);
        internal override bool MatchesCopy(int sourceSlot, int targetSlot) => !excludeSelf || sourceSlot != targetSlot;
    }

    [Serializable]
    public sealed class MoveSelf : CardEffect
    {
        internal override bool MatchesDefinition(CardsDB.CardInfo owner, CardsDB.CardInfo card) => owner == card;
        internal override bool MatchesCopy(int sourceSlot, int targetSlot) => sourceSlot == targetSlot;
    }

    // A single player's zone membership. Stable slots distinguish copies of a definition.
    public sealed class CardPosition
    {
        private readonly CardsDB catalog;
        private readonly List<CardsDB.CardInfo> cards = new List<CardsDB.CardInfo>();
        private readonly List<CardZone> zones = new List<CardZone>();
        public CardPosition(CardsDB catalog) { this.catalog = catalog; }
        public int Count => cards.Count;
        public bool Has(int slot) => (uint)slot < (uint)Count;
        public CardsDB.CardInfo Definition(int slot) => cards[slot];
        public CardZone Zone(int slot) => zones[slot];
        public int Add(int id, CardZone zone)
        {
            if (zone <= CardZone.None || zone > CardZone.ExtraDeck) throw new ArgumentOutOfRangeException(nameof(zone));
            cards.Add(catalog.GetDefinition(id));
            zones.Add(zone);
            return Count - 1;
        }
        internal void Move(int slot, CardZone zone) => zones[slot] = zone;
    }
}
