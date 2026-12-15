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

        public void OnAfterDeserialize()
        {
            switch((type, race))
            {
                case ("Trap Card", "Normal"):
                    break;
            }
        }

        public int id;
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
        public string ygoprodeck_url;
        public JToken card_sets, card_images, card_prices, banlist_info;
        [NonSerialized, JsonIgnore] internal Dictionary<string, int> deckLimits;
        [NonSerialized, JsonIgnore] internal int deckIdentity;
        public List<CardEffect> effects = new List<CardEffect>();
        public List<DuelAbility> abilities = new List<DuelAbility>();
        public MaterialRecipe recipe;
        public int linkRating;
        public int linkMarkers;
        public bool tuner;
        public int copies, alias;
        public int[] alternateArt;
        public List<string> tags;
        public FieldReferences references;
        public List<int> generatedCards;
        public List<string> hiddenTags;
        [NonSerialized, JsonIgnore] internal FieldLinks fieldLinks;
        public bool onceSpecial, onceProcedure;
        public bool specialOnly;
        public bool ownEffectOnly, battleProofVsExtra, blocksExtraDeck, ritualProcedure;
        public WatchSpec passive;
        public EquipmentSpec equipment;
        public List<CardAura> auras;
        public ContinuousRules supportRules;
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
