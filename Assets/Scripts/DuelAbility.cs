using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum Side { Mine, Opponent, Either }
    public enum Timing { Main, Fast, Response, Trigger }
    public enum Phase { Any, Draw, Standby, Main, Battle, End }
    public enum DuelEvent { None, Moved, Summoned, Destroyed, Discarded, Banished, SentToGrave, PhaseStart,
        Special, Added, Attack, BattleDamage }
    public enum Limit { None, CopyTurn, NameTurn, NameChain }
    public enum Use { Source, Target, EventCard, Choose, SecondTarget }
    public enum Duration { Turn, WhileSource, UntilLeaves }
    public enum Change { Attack, Defense, ProtectDestruction, PreventTarget, Silence, PreventBanish }
    public enum MoveReason { Move, Destroy, Discard, Tribute, Summon, Set, Banish, Normal }
    public enum ResponseKind { Any, DeckAccess, SpecialSummon }

    [Serializable]
    public sealed class CardQuery
    {
        public CardZone zone;
        public Side side;
        public CardFilter filter;
        public bool faceUp, excludeSelf;
        public List<CardZone> also;
        public bool self, equipped, attachedToSelf, special, faceDownOr, revivable, silenceable;
        public bool Includes(CardZone z) => z == zone || (also != null && also.Contains(z));
        [JsonIgnore] public IReadOnlyList<int> CandidateIds { get; private set; }

        internal void Prepare(List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            if (zone == CardZone.None || self && excludeSelf || (also != null && also.Contains(CardZone.None)) || (filter != null &&
                ((filter.cardId.HasValue && !index.ContainsKey(filter.cardId.Value)) ||
                 filter.minLevel < 0 || filter.maxLevel < 0 || filter.minLevel > filter.maxLevel)))
                throw new JsonSerializationException("Invalid card query.");
            var ids = new List<int>();
            foreach (var card in data)
                if (faceDownOr || filter == null || filter.Matches(card)) ids.Add(card.id);
            CandidateIds = ids.AsReadOnly();
        }
    }

    [Serializable]
    public sealed class DuelAbility
    {
        public string id;
        public CardZone from;
        public Timing timing;
        public Phase phase;
        public DuelEvent on;
        public Side eventSide = Side.Either;
        public bool eventSelf, ownTurn, dispose, counter;
        public bool opponentTurn, opponentResponse, emptyField, wasSet, onFieldBefore, alreadyPresent;
        public bool play, continuous, requireFaceUp, requireExtraMaterial, requireProcedure, requireEquip;
        public bool selfBanish, pairedSummon, mandatory, inherent, activationLimit;
        public int opponentSummons;
        public string activationGroup, priorTag;
        public CardFilter eventFilter;
        public ResponseKind response;
        public CardZone alternateFrom;
        public CardQuery absent, requiresAlso, secondTarget;
        public string respondsToType;
        public Limit limit;
        public string sharedLimit;
        public CardQuery requires, cost, target;
        public int minimum = 1;
        public CardZone payTo;
        public MoveReason payAs;
        public int payLife;
        public bool payHalf;
        public List<DuelAction> steps;

        internal void Prepare(List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            if (from == CardZone.None || steps == null || steps.Count == 0 || minimum < 1 ||
                payLife < 0 || (payHalf && payLife != 0) ||
                (cost == null) != (payTo == CardZone.None) ||
                (cost != null && (cost.side != Side.Mine || cost.zone == payTo ||
                    !ZoneAction.Valid(cost.zone, payTo, payAs))) ||
                (timing == Timing.Trigger) != (on != DuelEvent.None) ||
                (respondsToType != null && timing != Timing.Response) ||
                (counter && timing != Timing.Response) ||
                (dispose && from != CardZone.BackRow && from != CardZone.Monster && !play) ||
                (secondTarget != null && target == null) || opponentSummons < 0 || ownTurn && opponentTurn ||
                (pairedSummon && steps.Count != 2) || (play && from != CardZone.Hand && from != CardZone.BackRow))
                throw new JsonSerializationException("Invalid ability " + id);
            requires?.Prepare(data, index);
            requiresAlso?.Prepare(data, index);
            absent?.Prepare(data, index);
            secondTarget?.Prepare(data, index);
            cost?.Prepare(data, index);
            target?.Prepare(data, index);
            foreach (var action in steps)
            {
                if (action == null) throw new JsonSerializationException("Null action in " + id);
                action.Validate(this, data, index);
            }
        }
    }

    [Serializable]
    public abstract class DuelAction
    {
        public bool optional, ifSuccess;
        internal abstract void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index);
        internal abstract bool Run(DuelState state, int player, int slot, int source);
    }

    [Serializable]
    public abstract class CardAction : DuelAction
    {
        public Use use;
        public CardQuery choice;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if ((use == Use.Choose) != (choice != null) ||
                (use == Use.Target && ability.target == null) ||
                (use == Use.SecondTarget && ability.secondTarget == null) ||
                (use == Use.EventCard && (ability.on == DuelEvent.None || ability.on == DuelEvent.PhaseStart)))
                throw new JsonSerializationException("Invalid selection in " + ability.id);
            choice?.Prepare(data, index);
        }
    }

    [Serializable]
    public sealed class ZoneAction : CardAction
    {
        public CardZone to;
        public MoveReason reason;
        public bool takeControl, noDirectAttack, shuffle;
        internal static bool Valid(CardZone from, CardZone to, MoveReason reason)
        {
            if (to == CardZone.None || to == CardZone.Attached) return false;
            switch (reason)
            {
                case MoveReason.Destroy: return to == CardZone.Graveyard &&
                    (from == CardZone.Monster || from == CardZone.BackRow || from == CardZone.None);
                case MoveReason.Discard: return to == CardZone.Graveyard && (from == CardZone.Hand || from == CardZone.None);
                case MoveReason.Tribute: return to == CardZone.Graveyard && (from == CardZone.Monster || from == CardZone.None);
                case MoveReason.Summon: return to == CardZone.Monster;
                case MoveReason.Set: return to == CardZone.BackRow || to == CardZone.Monster;
                case MoveReason.Banish: return to == CardZone.Banished;
                default: return true;
            }
        }

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (!Valid(choice?.zone ?? (use == Use.Target ? ability.target.zone : CardZone.None), to, reason))
                throw new JsonSerializationException("Invalid move in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Move(slot, to, reason, takeControl ? player : -1);
    }

    [Serializable]
    public sealed class RevealAction : CardAction
    {
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Reveal(slot);
    }

    [Serializable]
    public sealed class FusionAction : CardAction
    {
        public bool recycleGrave;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (use != Use.Choose || choice.zone != CardZone.ExtraDeck || choice.side != Side.Mine)
                throw new JsonSerializationException("Fusion requires an Extra Deck choice.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Fusion needs a selected material group.");
    }

    [Serializable]
    public sealed class ModifyAction : CardAction
    {
        public Change change;
        public int amount;
        public Duration duration;
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Modify(slot, source, this);
    }

    [Serializable]
    public sealed class NegateAction : DuelAction
    {
        public bool activation, destroy;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (ability.timing != Timing.Response)
                throw new JsonSerializationException("Negation needs a response.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Negate(activation, destroy);
    }

    [Serializable]
    public sealed class LifeAction : DuelAction
    {
        public int amount;
        public bool opponent;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (amount == 0) throw new JsonSerializationException("Missing life change.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Adjust(opponent ? 1 - player : player, amount);
    }

    [Serializable]
    public sealed class DrawAction : DuelAction
    {
        public int count = 1;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (count < 1) throw new JsonSerializationException("Invalid draw count.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Draw(player, count);
    }
}
