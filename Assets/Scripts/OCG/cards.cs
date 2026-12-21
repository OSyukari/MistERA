using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using MistEra.Duels;
public enum CardType
{
    // Fusion Monster
    None,

}

public enum CardAttribute
{
    None = -1,
    DARK,
    WATER,
    FIRE,
    LIGHT,
    EARTH,
    WIND,
    DIVINE
}

[System.Serializable]
public partial class CardsDB : I_SerializationCallbackReceiver
{
    public List<CardInfo> data;


    public void OnAfterDeserialize()
    {
        PrepareDefinitions();
    }

    [System.Serializable]
    public class CardInfo
    {
        // The player view replaces scalar fields only. Effect and recipe data
        // stay shared with the read-only template.
        internal CardInfo CreateView() => (CardInfo)MemberwiseClone();


        public void OnAfterDeserialize()
        {
            switch((type, race))
            {
                case ("Trap Card", "Normal"):
                    break;
            }
        }

        public int id;
        // Collection ordering metadata. Category is a bit mask that can exceed Int32.
        public long category;
        public bool ritualSpell;
        public string name;
        public List<string> typeline;
        // Dragon Fusion Effect

        public string type;
        // Fusion Monster 
        // Trap Card
        // Spell Card

        [NonSerialized][JsonIgnore]
        public CardType cardType = CardType.None;

        public bool isCardType(string type)
        {
            if (string.IsNullOrEmpty(type) || humanReadableCardType == null) return false;
            return humanReadableCardType.Contains(type);
        }

        public string humanReadableCardType;
        // Fusion Effect Monster
        // Normal Trap
        // Continuous Trap
        // Normal Spell
        // Quick-Play Spell
        // Counter Trap
        // Continuous Spell -> type + race
        // Field Spell

        public string frameType;
        // fusion
        // spell
        // trap

        public string desc;

        public string race;
        // Normal
        // Dragon
        // Continuous
        // Quick-Play
        // Counter
        // Field

        public int atk;
        public int def;
        public int level;
        public CardAttribute attribute = CardAttribute.None;
        public string archetype;
        public string eraGender;
        public int[] eraLinks;
        public int[] eraSourceLinks; // Ordered 連動ID from the source card, independent of authored links.
        public string eraCharacter;

        internal int AssignedEraId()
        {
            const string prefix = "era_duel_";
            return eraCharacter?.StartsWith(prefix, StringComparison.Ordinal) == true &&
                int.TryParse(eraCharacter.AsSpan(prefix.Length), out int value) && value > 0 ? value : 0;
        }

        internal int[] CompatibleSourceLinks()
        {
            if (eraSourceLinks == null || eraSourceLinks.Length == 0 || eraSourceLinks[0] <= 0) return null;
            int primary = eraSourceLinks[0];
            if (eraLinks?.Length > 0 && eraLinks[0] != primary) return null;
            int assigned = AssignedEraId();
            if (assigned > 0 && assigned != primary) return null;
            return eraSourceLinks;
        }

        // Keep authored slot numbers stable. Only matching source records can add slots.
        internal int[] LinkedIdentities()
        {
            var source = CompatibleSourceLinks();
            if (eraLinks == null || eraLinks.Length == 0) return source;
            if (source == null || source.Length == 1) return eraLinks;
            List<int> combined = null;
            for (int i = 1; i < source.Length; i++)
            {
                int link = source[i];
                if (link <= 0 || Array.IndexOf(eraLinks, link) >= 0 || combined?.Contains(link) == true) continue;
                (combined ??= new List<int>(eraLinks)).Add(link);
            }
            return combined?.ToArray() ?? eraLinks;
        }
        public string[] eraOutfitTags;
        public string[] eraStoredTags;       // while representing a stored character
        public string[] eraEquipTargetTags;  // this equipment -> its wearer
        public string[] eraEquippedCardTags; // this wearer -> attached monster
        public string[] eraOpponentTags;     // face-up legacy duelist equipment
        public int eraVariantArtHost;
        public int eraArtCharacterId; // JP illustration key, independent of roster identity
        public string ygoprodeck_url;
        public JToken card_sets, card_images, card_prices, banlist_info;
        [NonSerialized, JsonIgnore] internal Dictionary<string, int> deckLimits;
        [NonSerialized, JsonIgnore] internal int deckIdentity;
        public List<CardEffect> effects = new List<CardEffect>();
        public List<DuelAbility> abilities = new List<DuelAbility>();
        public MaterialRecipe recipe;
        public int linkRating;
        public int linkMarkers;
        public int scale;
        public bool tuner;
        public int copies, alias;
        // Optional counterpart IDs: the OCG passcode and the eraOCG2 card number of this card.
        public int ocgId, eraocgId;
        public int[] alternateArt;
        public List<string> tags;
        public FieldReferences references;
        public List<int> generatedCards;
        public List<string> hiddenTags;
        [NonSerialized, JsonIgnore] internal FieldLinks fieldLinks;
        public bool onceSpecial, onceProcedure;
        public bool specialOnly;
        // Cannot be Tributed for a Tribute Summon or a card effect.
        public bool noTribute;
        // A maintenance cost: while face-up in the Monster Zone, its steps run once at the start of each
        // `phase` of its controller's turn, without a chain (e.g. "Tribute 1 other monster or destroy this card").
        public DuelAbility maintenance;
        public bool ownEffectOnly, battleProofVsExtra, blocksExtraDeck, ritualProcedure;
        public WatchSpec passive;
        public EquipmentSpec equipment;
        public List<CardAura> auras;
        public ContinuousRules supportRules;
        public SpellCopySpec copySpells;
    }

    // Generates one ability per matching Spell that resolves that Spell's
    // activation effect. Costs and use limits of the copied Spell never apply.
    [System.Serializable]
    public sealed class SpellCopySpec
    {
        public CardFilter spells;
        public List<string> exceptRaces;
        public CardZone from = CardZone.Monster;
        public CardQuery cost;
        public CardZone payTo;
        public MoveReason payAs;
        public int payLife;
        public bool selfBanish;
        public Limit limit;
        public string sharedLimit;
        public List<DuelAction> extraSteps;
    }
}


/// <summary>
/// allow overwriting info
/// </summary>
public class CardInDeck
{

}

/// <summary>
/// On duel, create card for each cardinfo in deck ?
/// </summary>
public class Cards
{
    public CardsDB.CardInfo baseData;
    public CardsDB.CardInfo dataOverride;

    public string alternateText;



}

/*
when editing deck, allow modify card -> new instance of cardinfo
each card in deck hold multiple cardinfo




*/
