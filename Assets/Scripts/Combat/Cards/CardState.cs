using System;
using System.Collections.Generic;

namespace CardCombat
{
    public enum CardResult { Ongoing, Defeat, Victory }
    public enum CardUse { None, Attack, Guard, Evade, Move, AttackWeb, Reload, Pass }
    /// <summary>Drawn cards go back into the pile. Copy: earned, gone after use. Combo: follow-up, gone at the end of the round.
    /// Search: from the extra deck, goes back there. Swap: from the extra deck, gone for the fight</summary>
    public enum CardFrom { Pile, Copy, Combo, Search, Swap }
    /// <summary>Pay: discard one card for it. Free: after a grab</summary>
    public enum CardSearchState { None, Pay, Free }

    /// <summary>Why something is not possible, None = it is</summary>
    public enum CardWhy
    {
        None, NoPlan, CannotAct, NotInHand, CannotGuard, InGrapple, StuckInWeb, NotInWeb, NeedsAttack, CannotBeHeavy, NothingToReload, MagazineFull,
        CannotEvade, NeedsSecondCard, NoRoom, EnemyInTheWay, NotAnAttack, NoTarget, OnlyInGrapple, NeedsMove, CannotAimFists, NoBullets, OutOfReach, TooClose
    }

    /// <summary>One card. Never changed, so copies of a battle can share it</summary>
    public class Card
    {
        public readonly int ID;
        public readonly char Kind;
        public readonly CardFrom From;
        public Card(int id, char kind, CardFrom from = CardFrom.Pile) { ID = id; Kind = kind; From = from; }
    }

    /// <summary>A search planned together with a move, evade or grab. Never changed</summary>
    public class CardSearch
    {
        public readonly char Kind;
        public readonly int Discard;
        public CardSearch(char kind, int discard) { Kind = kind; Discard = discard; }
    }

    /// <summary>What a character of the party does in one step. Replace it instead of changing it, copies of a battle share it</summary>
    public class CardPlan
    {
        public CardUse Use = CardUse.None;
        public int Card = -1;
        /// <summary>Kind of the card, None = do not check. It may be a follow-up or a searched card that is not in hand yet: if it never comes, the action is lost</summary>
        public char Kind = CardKind.None;
        public int Target = -1;
        /// <summary>Move: +1 or -1 column</summary>
        public int Dir = 0;
        /// <summary>Second card to discard: a heavy attack, or a move without a Move card. -1 = none</summary>
        public int Extra = -1;
        /// <summary>Lets the hits land instead of clashing</summary>
        public bool Trade = false;
        public CardSearch Search = null;

        public CardPlan Clone() { return (CardPlan)MemberwiseClone(); }
    }

    public class CardFighter
    {
        // who it is, fixed for the fight
        public int Index;
        /// <summary>0 = party, 1 = enemies</summary>
        public int Side;
        /// <summary>The game's character</summary>
        public object Source = null;
        /// <summary>null for the party</summary>
        public CardFoe Foe = null;
        /// <summary>null for enemies</summary>
        public CardWeapon Weapon = null;
        public int MaxHp, MaxPosture, Weight, Armor, BaseSpeed, Damage, Skill;
        public List<CardHit> Hits = null;

        // state
        public int Hp, Posture, Speed, Pos;
        /// <summary>HP the game's character already knows about</summary>
        public int SyncedHp;
        public bool Broken = false;
        public int BrokenFor = 0;
        /// <summary>Who this one has grabbed, -1 = nobody</summary>
        public int Hold = -1;
        /// <summary>What is left of a web it is stuck in, 0 = free</summary>
        public int Web = 0;
        public bool Moved = false;

        // only during a step
        public char Guard = CardKind.None;
        public bool Evading, Moving, Dodged, WasHit, GuardPaid, Trade;
        /// <summary>Who it tried to grab in this step</summary>
        public int Tried = -1;
        public Card GuardCard = null;

        // party
        public List<Card> Hand = null, Pile = null, Used = null;
        /// <summary>Earned, arrive next round</summary>
        public List<char> Gains = null;
        public List<char> Extra = null;
        /// <summary>One per step from the next one on, null = nothing planned</summary>
        public List<CardPlan> Plans = null;
        /// <summary>Goes before Plans, for the current step only</summary>
        public CardPlan Plan = null;
        public CardSearchState Search = CardSearchState.None;
        public bool Chained = false;
        public int Ammo = 0;

        // enemies
        public int Cards = 0, Landed = 0;
        public CardSet Set = null;
        /// <summary>Current step of Set</summary>
        public int At = 0;
        public int Target = -1;
        public bool Fleeing = false, Fled = false;

        public bool Up { get { return Hp > 0 && !Fled; } }
        public bool Able { get { return Up && !Broken; } }

        public Card Find(int id)
        {
            if (Hand == null) return null;
            for (int i = 0; i < Hand.Count; i++) if (Hand[i].ID == id) return Hand[i];
            return null;
        }

        public CardFighter Clone()
        {
            var f = (CardFighter)MemberwiseClone();
            if (Side == 0)
            {
                f.Hand = new List<Card>(Hand);
                f.Pile = new List<Card>(Pile);
                f.Used = new List<Card>(Used);
                f.Gains = new List<char>(Gains);
                f.Extra = new List<char>(Extra);
                f.Plans = new List<CardPlan>(Plans);
            }
            return f;
        }
    }

    public enum CardEvent
    {
        /// <summary>Somebody did something or failed to: Fighter, Speed, Use, Kind, Target, Result, Detail</summary>
        Action,
        /// <summary>Arrived in column Value: Who</summary>
        Moved,
        Blocked, Retargets, GetsAway, TooLight, Pins, Breaks, Finds, SwapsIn, NoSearch
    }
    public enum CardOutcome { None, Success, Hit, Miss, Blocked, Clash, Failure }
    public enum CardDetail
    {
        None, ActionLost, Interrupted, Damage, AlreadyDown, HeldBack, OutOfReach, TooClose, NoBullets, StoppedByArmor, StuckInWeb, EnemyInTheWay, Clash,
        KnockedAside, Evaded, Guarded, DodgedByMove, LowTracking, TooHeavyForWeb, CaughtInWeb, WebLeft, WebDestroyed, Reloaded, ReloadInterrupted
    }
    public enum CardNote { None, BreaksOff, Exchange }

    /// <summary>One line of what happened. Texts are made from it outside</summary>
    public class CardLog
    {
        public CardEvent Event;
        public int Round, Step;
        public int Fighter = -1, Target = -1, Speed = 0;
        public CardUse Use = CardUse.None;
        public char Kind = CardKind.None;
        public bool Heavy = false;
        /// <summary>In a grapple: which of the hits, see CardFighter.Hits</summary>
        public string HitID = null;
        public CardOutcome Result = CardOutcome.None;
        public CardDetail Detail = CardDetail.None;
        /// <summary>For ActionLost</summary>
        public CardWhy Why = CardWhy.None;
        /// <summary>Damage done to the target</summary>
        public int Hp = 0, Posture = 0;
        /// <summary>The target went down</summary>
        public bool Down = false;
        /// <summary>Posture Fighter lost by it, and Target gained</summary>
        public int OwnPosture = 0, Back = 0;
        /// <summary>The rest of the enemy's cards for this round is lost</summary>
        public bool ComboLost = false;
        /// <summary>Column, what is left of a web, bullets, or the direction of a move</summary>
        public int Value = 0;
        public List<int> Who = null;
        public CardNote Note = CardNote.None;
        /// <summary>BreaksOff: whom it was going for. Exchange: both card speeds</summary>
        public int NoteA = 0, NoteB = 0;
    }

    public class CardAct
    {
        public CardFighter Fighter;
        public CardUse Use;
        public char Kind = CardKind.None;
        public int Target = -1, Dir = 0, Speed = 0;
        /// <summary>Part of Speed that comes from the card</summary>
        public int CardSpeed = 0;
        public bool Heavy = false, Clashed = false, Done = false;
        public Card Card = null;
        public CardSearch Search = null;
        public CardNote Note = CardNote.None;
        public int NoteA = 0, NoteB = 0;
    }

    /// <summary>A step that is being played, kept while the player picks a new target</summary>
    public class CardStep
    {
        public List<CardAct> Acts = new List<CardAct>();
        public int At = 0;
        public List<CardAct> Movers = new List<CardAct>();
    }

    /// <summary>The target of an attack went down before it, somebody else is in reach</summary>
    public class CardRetarget
    {
        public int Fighter;
        public char Kind;
        public bool Heavy;
        public List<int> Choices = new List<int>();
    }

    public class CardBattle
    {
        public CardFighter[] Fighters = new CardFighter[0];
        /// <summary>0 to below 1. Shared with copies</summary>
        public Func<double> Rand;
        public int NextID = 1, Round = 0, Step = 0, Waited = 0;
        public bool Rushing = false;
        public CardResult Result = CardResult.Ongoing;
        public List<CardLog> Log = new List<CardLog>();
        /// <summary>Follow-ups given so far</summary>
        public int Combos = 0;
        public CardStep Pending = null;
        public CardRetarget Retarget = null;

        /// <summary>Preview: attacks pick a new target on their own, and searching does not shuffle</summary>
        public bool IsPreview = false;
        /// <summary>Preview: keep the state right before this fighter attacks in Seen, and whom it attacks in SeenTarget</summary>
        public int Watch = -1, SeenTarget = -1;
        public CardBattle Seen = null;

        /// <summary>A copy to try things on. Without the log, and without a step that is being played</summary>
        public CardBattle Clone()
        {
            var b = (CardBattle)MemberwiseClone();
            b.Fighters = new CardFighter[Fighters.Length];
            for (int i = 0; i < Fighters.Length; i++) b.Fighters[i] = Fighters[i].Clone();
            b.Log = new List<CardLog>();
            b.Pending = null;
            b.Retarget = null;
            b.Combos = 0;
            return b;
        }

        public CardBattle Preview()
        {
            var b = Clone();
            b.IsPreview = true;
            return b;
        }
    }
}
