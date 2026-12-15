using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum Side { Mine, Opponent, Either }
    public enum Timing { Main, Fast, Response, Trigger }
    public enum Phase { Any, Draw, Standby, Main, Battle, End }
    public enum DuelEvent { None, Moved, Summoned, Destroyed, Discarded, Banished, SentToGrave, PhaseStart, Battled,
        Special, Added, Attack, BattleDamage, LeftExtraDeck,
        DamageStepStart, BeforeCalculation, Calculation, AfterCalculation, DamageStepEnd, Flipped, MonstersSentTogether,
        EffectActivated }
    public enum Limit { None, CopyTurn, NameTurn, NameChain, CopyChain }
    public enum Use { Source, Target, EventCard, Choose, SecondTarget, All }
    public enum Duration { Turn, WhileSource, UntilLeaves, ThroughNextTurn }
    public enum Change { Attack, Defense, ProtectDestruction, PreventTarget, Silence, PreventBanish, Level }
    public enum MoveReason { Move, Destroy, Discard, Tribute, Summon, Set, Banish, Normal }
    public enum ResponseKind { Any, DeckAccess, SpecialSummon, Monster, FieldDestruction }
    public enum AuraKind { None, AttackBonus, CenterBaseAttack, SwapStats, ProtectEffectDestroy, BattleDestroyBanish,
        Piercing, DoublePiercing, ZeroBattleDamage, PreventOpponentTarget,
        BattleProtection, PreventExtraTarget, ImmuneOpponentExtraEffects, BanishOpponentMaterials, NegateZeroStatEffect,
        ActivationLifeCost }

    [Serializable]
    public sealed class CardAura
    {
        public AuraKind kind;
        public bool requireProcedure;
        public CardZone sourceZone = CardZone.Monster;
        public Side targetSide = Side.Mine;
        public CardFilter targetFilter;
        public List<CardFilter> targetAnyOf;
        public bool targetCenter, targetPointer, requireSourcePoints, targetNonNormalNonLink;
        public bool stack = true;
        public int amount;
        public int minDistinctBanished;
        public CardFilter banishedFilter;
    }

    [Serializable]
    public sealed class CardQuery
    {
        public CardZone zone;
        public Side side;
        public CardFilter filter;
        public bool faceUp, excludeSelf;
        public bool faceUpOnField, center, differentCostAttribute, withSynchro;
        public bool canBanish;
        public bool sameRaceAsFirst, firstChoiceOnly;
        public int? attackOrDefense;
        public string exceptType;
        public CardFilter alternativeFilter;
        public CardZone alternativeZone;
        public int? currentLevelLimit, minCurrentLevel;
        public bool mainMonster, differentFromGrave;
        public bool trapDestination;
        public bool summonedFromExtra, extraMonster, includeRitual;
        public int? maxAttack;
        public int? minAttack;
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
            // Include every name the card can have in the queried zones. The
            // live check also accounts for hidden cards and effect negation.
            bool dynamicZone = Includes(CardZone.Monster) || Includes(CardZone.BackRow) || Includes(CardZone.Graveyard);
            bool Candidate(CardFilter match, CardsDB.CardInfo card)
            {
                if (match == null) return false;
                var rules = card.supportRules;
                if (rules?.fixedName > 0) return match.Matches(card, false, currentName: rules.fixedName);
                if (rules?.fieldGraveName > 0)
                    return match.Matches(card, false, inactiveTags: rules.nameTags) ||
                        dynamicZone && match.Matches(card, false, currentName: rules.fieldGraveName);
                return match.Matches(card);
            }
            foreach (var card in data)
                if (card.type != exceptType && (faceDownOr || filter == null || Candidate(filter, card) ||
                    Candidate(alternativeFilter, card))) ids.Add(card.id);
            CandidateIds = ids.AsReadOnly();
        }
    }

    [Serializable]
    public sealed class DuelAbility
    {
        public string id;
        public string eraEvent;
        public CardZone from;
        public Timing timing;
        public Phase phase;
        public DuelEvent on;
        public Side eventSide = Side.Either;
        public bool eventSelf, ownTurn, dispose, counter;
        public bool summonedThisTurn, battleParticipant, lostAce, lostExtra, battleDestroyed;
        public bool exceptDamageStep;
        public bool eventMonsterEffect;
        public CardQuery fastRequires;
        public CardZone eventFrom;
        public bool eventExtraMonster, eventSpellSummon, eventSingleSummon, eventFaceUp, eventOpponentEffect;
        public bool eventByEffect, fromHandOrField, destroyedBattleOpponent;
        public bool equippedDestroyed, differentTargetLevels, sameExtraType;
        public bool battleAgainstSpecial, eventCardOnly;
        public bool recyclePairs, needsFreeExtra;
        public int? maxSpells;
        public bool opponentTurn, opponentResponse, emptyField, wasSet, onFieldBefore, alreadyPresent;
        public bool play, continuous, requireFaceUp, requireExtraMaterial, requireProcedure, requireEquip;
        public bool selfBanish, selfTribute, allowSetTurn, pairedSummon, mandatory, inherent, activationLimit;
        public bool onceFaceUp, afterTributeNegate;
        public bool asTrap, delayedSearch;
        public int detach;
        public bool destroyedOther;
        public bool toCenter, fromCenter, synchroMaterial, fusionMaterial;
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
        public int banishDeckCost;
        public bool opponentMainMonster, opponentMonster, sentThisTurn, revealHandCost;
        public bool opponentControlsMoreMonsters;
        public bool fusionSentThisTurn, soleTargetOrPriorEffect;
        public int paidForName;
        public string respondsToTargetTag;
        public string eventExceptType;
        public bool targetEventCard, oncePerNameChain;
        public MaterialKind extraKindThisTurn;
        public int destroyedBy;
        public bool payHalf;
        public List<DuelAction> steps;

        internal void Prepare(List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            if (from == CardZone.None || steps == null || steps.Count == 0 || minimum < 1 ||
                targetEventCard && (target == null || on == DuelEvent.None) ||
                paidForName != 0 && !index.ContainsKey(paidForName) ||
                respondsToTargetTag != null && timing != Timing.Response ||
                detach < 0 || detach > 3 || detach != 0 && (cost?.attachedToSelf != true ||
                    cost.zone != CardZone.Attached || payTo != CardZone.Graveyard) ||
                toCenter && !inherent || synchroMaterial && (!eventSelf || on != DuelEvent.SentToGrave) ||
                fusionMaterial && (!eventSelf || on != DuelEvent.SentToGrave && on != DuelEvent.Moved) ||
                destroyedBattleOpponent && (on != DuelEvent.Destroyed || !battleDestroyed) ||
                selfTribute && selfBanish ||
                payLife < 0 || (payHalf && payLife != 0) ||
                banishDeckCost < 0 || banishDeckCost > 0 &&
                    (cost != null || target != null || !(steps[0] is DrawAction { optional: false })) ||
                (cost == null) != (payTo == CardZone.None) ||
                (cost != null && (cost.side != Side.Mine && !(cost.side == Side.Either &&
                    (cost.zone == CardZone.Attached && steps[0] is EraAction { kind: GoblinEffect.ReturnRope } ||
                     cost.zone == CardZone.Graveyard && cost.filter?.eraGender == "Female" ||
                     cost.zone == CardZone.BackRow && cost.filter?.cardId == 139911)) || cost.zone == payTo ||
                    !ZoneAction.Valid(cost.zone, payTo, payAs))) ||
                (timing == Timing.Trigger) != (on != DuelEvent.None) && !(timing == Timing.Fast && on == DuelEvent.Added) ||
                (respondsToType != null && timing != Timing.Response) ||
                (counter && timing != Timing.Response) ||
                (dispose && from != CardZone.BackRow && from != CardZone.Monster && !play) ||
                (secondTarget != null && target == null) || opponentSummons < 0 || ownTurn && opponentTurn ||
                (pairedSummon && steps.Count != 2) || (play && from != CardZone.Hand && from != CardZone.BackRow))
                throw new JsonSerializationException("Invalid ability " + id);
            requires?.Prepare(data, index);
            fastRequires?.Prepare(data, index);
            requiresAlso?.Prepare(data, index);
            absent?.Prepare(data, index);
            secondTarget?.Prepare(data, index);
            cost?.Prepare(data, index);
            target?.Prepare(data, index);
            foreach (var action in steps)
            {
                if (action == null) throw new JsonSerializationException("Null action in " + id);
                action.Validate(this, data, index);
                action.requiresField?.Prepare(data, index);
            }
        }
    }

    [Serializable]
    public abstract class DuelAction
    {
        public bool optional, ifSuccess;
        public CardZone activatedFrom;
        public CardQuery requiresField;
        public int? minGraveSpells, maxGraveSpells;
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
            if ((use == Use.Choose || use == Use.All) != (choice != null) ||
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
        public bool takeControl, noDirectAttack, shuffle, temporaryPair;
        public bool banishInstead;
        public bool trapPlacement, summonAsSynchro, fromExtra;
        public bool revealToOpponent, banishOnLeave, faceDown;
        public bool requireArrival;
        internal static bool Valid(CardZone from, CardZone to, MoveReason reason)
        {
            if (to == CardZone.None || to == CardZone.Attached) return false;
            switch (reason)
            {
                case MoveReason.Destroy: return to == CardZone.Graveyard &&
                    (from == CardZone.Monster || from == CardZone.BackRow || from == CardZone.Hand || from == CardZone.None);
                case MoveReason.Discard: return to == CardZone.Graveyard && (from == CardZone.Hand || from == CardZone.None);
                case MoveReason.Tribute: return to == CardZone.Graveyard &&
                    (from == CardZone.Monster || from == CardZone.Hand || from == CardZone.None);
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
            if (banishInstead && (use != Use.Target || reason != MoveReason.Summon || !optional) ||
                temporaryPair && (reason != MoveReason.Summon || use != Use.Choose || choice.side != Side.Mine ||
                ability.timing != Timing.Response || ability.from != CardZone.Hand) ||
                revealToOpponent && to != CardZone.Hand ||
                trapPlacement && (use != Use.Target || to != CardZone.BackRow) ||
                summonAsSynchro && (reason != MoveReason.Summon || choice?.zone != CardZone.ExtraDeck) ||
                !Valid(choice?.zone ?? (use == Use.Target ? ability.target.zone : CardZone.None), to, reason))
                throw new JsonSerializationException("Invalid move in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => use == Use.All ? state.MoveAllMatching(choice, player, source, to, reason, takeControl, fromExtra, banishOnLeave, faceDown) :
                temporaryPair ? state.SummonTemporaryPair(player, source, slot) :
                trapPlacement ? state.PlaceContinuousTrap(slot) :
                summonAsSynchro ? state.CallShieldedSynchro(player, slot) :
                state.MoveWithOptions(slot, to, reason, takeControl ? player : -1, fromExtra, revealToOpponent, banishOnLeave, faceDown);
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
        public bool recycleGrave, synchro, banishMaterials, shield, useDeck, recycleFieldBanished, includeSource;
        public string requiredMaterialRace;
        public bool banishBothFields, handAndFieldOnly, noDirectAttack;
        public bool includeOwnFaceDown;
        public int banishGraveWithName;
        public int maxMaterials;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            int modes = (recycleGrave ? 1 : 0) + (synchro ? 1 : 0) + (banishMaterials ? 1 : 0) +
                (useDeck ? 1 : 0) + (recycleFieldBanished ? 1 : 0);
            if (use != Use.Choose || choice.zone != CardZone.ExtraDeck || choice.side != Side.Mine || modes > 1 ||
                shield && !synchro || (banishBothFields || handAndFieldOnly || banishGraveWithName != 0) && !banishMaterials ||
                banishGraveWithName != 0 && !index.ContainsKey(banishGraveWithName))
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
        public int amountPerLevel;
        public Duration duration;
        internal override bool Run(DuelState state, int player, int slot, int source)
            => use == Use.All ? state.ModifyAllMatching(choice, player, source, this) : state.Modify(slot, source, this);
    }

    [Serializable]
    public sealed class NegateAction : DuelAction
    {
        public bool activation, destroy, permitEndRevival, gainDestroyedAttack;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (ability.timing != Timing.Response || permitEndRevival && ability.payAs != MoveReason.Tribute ||
                gainDestroyedAttack && !destroy)
                throw new JsonSerializationException("Negation needs a response.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Negate(activation, destroy, permitEndRevival, gainDestroyedAttack);
    }

    [Serializable]
    public sealed class LifeAction : DuelAction
    {
        public int amount;
        public bool useHigherOriginalStat;
        public bool opponent;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (amount == 0 || useHigherOriginalStat && !ability.destroyedBattleOpponent)
                throw new JsonSerializationException("Invalid life change.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Adjust(opponent ? 1 - player : player, amount * (useHigherOriginalStat ? state.BattleOpponentStat() : 1));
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
