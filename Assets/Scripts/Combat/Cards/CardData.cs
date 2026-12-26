using System;
using System.Collections.Generic;

/// <summary>
/// Combat with cards. Port of Docs/Combat/cards_rules.js: same rules, same order of random rolls, so both can be compared fight by fight.
/// The rules are explained in Docs/Combat/Plan_Cards.md.<br/>
/// Nothing in this namespace touches Unity or game characters. Definitions and fighters are filled in from outside.
/// </summary>
namespace CardCombat
{
    /// <summary>Kinds of cards. Enemy sets are written with the same letters</summary>
    public static class CardKind
    {
        public const char None = '\0', Horizontal = 'H', Vertical = 'V', Thrust = 'T', Finisher = 'L', Execution = 'F', Move = 'M', Charge = 'C',
            Grapple = 'G', Pounce = 'P', Stone = 'R', Arrow = 'A', Web = 'W', Shoot = 'S';

        /// <summary>Can clash: swings and thrusts</summary>
        public static bool IsBlade(char kind) { return kind == Horizontal || kind == Vertical || kind == Thrust; }
    }

    /// <summary>What a kind of card does as an attack</summary>
    public class CardDef
    {
        public char Kind;
        /// <summary>What a guard has to match, None = not an attack</summary>
        public char Type;
        /// <summary>What this card can guard against, None = nothing</summary>
        public char Guard;
        public int Reach = 0, Near = 0;
        /// <summary>Tracking against the evasion of the target. Somebody broken cannot dodge</summary>
        public int Track = 1;
        /// <summary>How soon it lands after deciding on it: added to the speed die, and compared with the other card when two attack each other. Shots: see CardWeapon</summary>
        public int Speed = 0;
        /// <summary>Always counts as a heavy attack</summary>
        public bool Big = false;
    }

    public class CardCount
    {
        public char Kind;
        public int Count = 0;
    }

    /// <summary>After From comes To</summary>
    public class CardLink
    {
        public char From, To;
    }

    public class CardHit
    {
        public string ID = "";
        public int Damage = 0;
    }

    /// <summary>A deck. The first one that fits a carried weapon is used</summary>
    public class CardWeapon
    {
        public string ID = "";
        /// <summary>Tags the item needs. Empty = for whoever carries nothing that fits</summary>
        public List<string> RequireTags = new List<string>();
        public int Damage = 0;
        /// <summary>Everything that shoots: no combos, earns no cards. Mag = shots before reloading, Reach and Near = columns, Track = tracking of a beginner,
        /// Speed = how soon a shot lands, high for bullets and low for arrows and stones</summary>
        public bool Gun = false;
        public int Mag = 0, Reach = 0, Near = 0, Track = 0, Speed = 0;
        /// <summary>Its shots do not pierce, so bones do not help against them</summary>
        public bool Blunt = false;
        /// <summary>Skill of the game that decides if somebody is trained with it</summary>
        public string Skill = "skill_melee";
        /// <summary>The 9 cards that are drawn</summary>
        public List<CardCount> Pool = new List<CardCount>();
        /// <summary>3 cards that are never drawn: searched they go back after use, swapped in they are gone for the fight</summary>
        public List<CardCount> Extra = new List<CardCount>();
        /// <summary>Combo of somebody trained. The first one is where it starts</summary>
        public List<CardLink> Next = new List<CardLink>();

        public char After(char kind)
        {
            for (int i = 0; i < Next.Count; i++) if (Next[i].From == kind) return Next[i].To;
            return CardKind.None;
        }
    }

    /// <summary>What an enemy does in a round: up to a few steps, separated by spaces.<br/>
    /// Letters of cards, or M move, B back, g guard (becomes gH or gV), h before a letter = heavy</summary>
    public class CardSet
    {
        public string ID = "";
        public string Steps = "";
        /// <summary>Cards it costs, 0 = one per step</summary>
        public int Cost = 0;

        string[] parts = null;
        public string[] Parts { get { if (parts == null) parts = Steps.Split(' '); return parts; } }
        public int Price { get { return Cost > 0 ? Cost : Parts.Length; } }

        public CardSet() { }
        public CardSet(string id, string steps, int cost = 0) { ID = id; Steps = steps; Cost = cost; }
    }

    /// <summary>Values both sides have</summary>
    public class CardBody
    {
        public string ID = "";
        public int Hp = 10, Posture = 10, Weight = 60, Armor = 0, Speed = 0;
    }

    public class CardPerson : CardBody
    {
        public string Weapon = "";
        public int Skill = 0;
        /// <summary>null = those of the weapon</summary>
        public List<CardCount> Pool = null, Extra = null;
    }

    /// <summary>How a kind of enemy fights. The first one that fits its race and template tags is used</summary>
    public class CardFoe : CardBody
    {
        public List<string> RequireTags = new List<string>(), ExcludeTags = new List<string>();
        /// <summary>Posture as part of the character's HP</summary>
        public double PosturePerHp = 0.8;

        public bool Matches(List<string> tags)
        {
            for (int i = 0; i < RequireTags.Count; i++) if (!tags.Contains(RequireTags[i])) return false;
            for (int i = 0; i < ExcludeTags.Count; i++) if (tags.Contains(ExcludeTags[i])) return false;
            return true;
        }

        /// <summary>For a single character with its own body. Shares the sets</summary>
        public CardFoe Clone() { return (CardFoe)MemberwiseClone(); }

        public int Damage = 0, Start = 3, Max = 5, Skill = 0;
        /// <summary>Column it starts in, -1 = the usual one</summary>
        public int Col = -1;
        /// <summary>Coward: holds back without the numbers, flees when it goes badly. Leader: nobody of its side flees while it stands.
        /// Clash: backs off when attacked, so weapons clash. Beast: holds with its teeth, never holds back. Unarmed: nothing to clash with.
        /// Bones: thrusts and bullets do less. Clumsy: tracking -1. Ambush: acts first in round 1. Hunter: web, pounce, bite, see CardEngine.Hunt</summary>
        public bool Coward, Leader, Clash, Beast, Unarmed, Bones, Clumsy, Ambush, Hunter;
        /// <summary>Everything it does with one card in a grapple</summary>
        public List<CardHit> Hits = new List<CardHit>();
        /// <summary>Sets: attacks. Close: when nothing is in reach. Stall: from a distance, while others are at the target</summary>
        public List<CardSet> Sets = new List<CardSet>(), Close = new List<CardSet>(), Stall = new List<CardSet>();
    }

    public class CardRules
    {
        public int Columns = 5, Die = 4, StartA = 1, StartB = 3;
        /// <summary>The normal draw stops at DrawTo in hand. Earned cards come on top, never more than Hand</summary>
        public int Start = 3, Draw = 2, DrawTo = 3, Hand = 5;
        /// <summary>Posture gained by raising a guard (enemies) or blocking with it (party)</summary>
        public int GuardPosture = 1;
        /// <summary>Posture a beginner loses when their attack is guarded</summary>
        public int GuardedPosture = 2;
        /// <summary>Posture both lose when weapons clash</summary>
        public int ClashPosture = 2;
        /// <summary>Damage needed to destroy a web, and the weight up to which it holds somebody</summary>
        public int Web = 4, WebHolds = 100;
        /// <summary>Speed of an ambusher on top in round 1</summary>
        public int Ambush = 5;
        /// <summary>Part of the damage thrusts and bullets do to bones, rounded down</summary>
        public double BonesPierce = 0.5;
        /// <summary>Part of a hit that posture takes, the rest is HP. Broken: all of it is HP</summary>
        public double PostureShare = 0.6;
        /// <summary>Posture regained per round while not broken</summary>
        public int PostureBack = 2;
        /// <summary>Damage of heavy attacks, charges and executions is multiplied by this</summary>
        public int Heavy = 2;
        /// <summary>The round it happens in and the whole next one, longer while pinned</summary>
        public int BrokenRounds = 2;
        /// <summary>Evasion while moving</summary>
        public int MoveEvasion = 1;
        /// <summary>Enemies attack together after holding back this many rounds</summary>
        public int Patience = 2;
        /// <summary>No more enemies than this go for the same character</summary>
        public int PerTarget = 3;
        public int Stone = 3;
        /// <summary>Posture damage of a grab: this x own weight / weight of the target</summary>
        public int Grab = 6;
        /// <summary>Above this weight attacks take less posture, by the square root of the weight</summary>
        public double HeavyFrom = 90;
        /// <summary>What somebody with a gun does in a grapple besides shooting</summary>
        public int Fists = 3;
        /// <summary>Close combat damage on top in a grapple, by skill</summary>
        public int[] CloseCombat = { 0, 4, 6 };
        /// <summary>For game characters. Party: posture as part of HP, base speed, and what heavy armor takes off it</summary>
        public double PartyPosture = 0.8;
        public int PartySpeed = 1, HeavyArmorSpeed = 1;
        /// <summary>Armor of somebody with rigid armor or anything else that protects on the torso</summary>
        public int HeavyArmor = 2, LightArmor = 1;
        /// <summary>Skill level of the game from which somebody counts as trained and as expert. Nobody is expert yet</summary>
        public int TrainedFrom = 2, ExpertFrom = 99;
        /// <summary>Only for Auto: what a card is worth to it, in HP</summary>
        public double CardValue = 0.7;
        /// <summary>What a search can find, in the order it is offered</summary>
        public string Search = "SHVTCG";
    }

    /// <summary>All definitions of the card combat</summary>
    public class CardLibrary
    {
        public const string Fists = "fists", CloseCombat = "close_combat";

        public CardRules Rules = new CardRules();
        public List<CardDef> Cards = new List<CardDef>();
        public List<CardWeapon> Weapons = new List<CardWeapon>();
        public List<CardFoe> Foes = new List<CardFoe>();

        readonly CardDef[] byKind = new CardDef[128];

        /// <summary>Call after filling it in</summary>
        public void Prepare()
        {
            Array.Clear(byKind, 0, byKind.Length);
            for (int i = 0; i < Cards.Count; i++) byKind[Cards[i].Kind] = Cards[i];
        }

        public CardDef Card(char kind) { return byKind[kind]; }

        public CardWeapon Weapon(string id)
        {
            for (int i = 0; i < Weapons.Count; i++) if (Weapons[i].ID == id) return Weapons[i];
            return null;
        }

        public CardFoe Foe(string id)
        {
            for (int i = 0; i < Foes.Count; i++) if (Foes[i].ID == id) return Foes[i];
            return null;
        }
    }
}
