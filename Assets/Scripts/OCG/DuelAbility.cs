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
        EffectActivated, MaterialDetached }
    public enum Limit { None, CopyTurn, NameTurn, NameChain, CopyChain }
    public enum Use { Source, Target, EventCard, Choose, SecondTarget, All, Summoned }
    public enum Duration { Turn, WhileSource, UntilLeaves, ThroughNextTurn }
    public enum Change { Attack, Defense, ProtectDestruction, PreventTarget, Silence, PreventBanish, Level, Attribute, Name, Arousal, ClearArousal, ExtraAttacks }
    public enum MoveReason { Move, Destroy, Discard, Tribute, Summon, Set, Banish, Normal }
    public enum ResponseKind { Any, DeckAccess, SpecialSummon, Monster, FieldDestruction }
    public enum AuraKind { None, AttackBonus, CenterBaseAttack, SwapStats, ProtectEffectDestroy, ProtectOpponentEffectDestroy, BattleDestroyBanish,
        Piercing, DoublePiercing, ZeroBattleDamage, PreventOpponentTarget,
        BattleProtection, PreventExtraTarget, ImmuneOpponentExtraEffects, BanishOpponentMaterials, NegateZeroStatEffect,
        ActivationLifeCost, NegateEffects, ChangeRace }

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
        public bool targetSelf, requireOwnSetCard;
        public bool stack = true;
        public int amount;
        public int minDistinctBanished;
        public CardFilter banishedFilter;
        // Targeting protection also applies to the controller's own effects.
        public bool bothPlayers;
        // The amount repeats for each matching card in the source controller's GY.
        public CardFilter graveFilter;
        // The bonus applies to DEF instead of ATK.
        public bool defense;
        // ChangeRace: the race every face-up monster on the field is treated as having.
        public string race;
    }

    [Serializable]
    public sealed class CardQuery
    {
        public CardZone zone;
        public Side side;
        public CardFilter filter;
        public bool faceUp, excludeSelf;
        public bool faceUpOnField, faceDownOnField, attackOnlyTrap, center, differentCostAttribute, withSynchro;
        public bool canBanish;
        // The card can be Tributed (e.g. excludes a Token that cannot be Tributed).
        public bool canTribute;
        // Once this card leaves, the player has a usable Main Monster Zone (GetMZoneCount(tp, c) > 0).
        public bool freesMainZone;
        // The card could be Special Summoned (revive limits, summon locks), without requiring a free zone now.
        public bool canSpecial;
        // A monster in Defense Position, face-up or face-down (IsDefensePos).
        public bool defensePosition;
        public bool sameRaceAsFirst, firstChoiceOnly, excludeFirst;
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
        public bool fromEventGroup;
        // A different face-up monster the opponent controls has ATK at most this card's.
        public bool weakerOpponentExists;
        public bool Includes(CardZone z) => z == zone || (also != null && also.Contains(z));
        [JsonIgnore] public IReadOnlyList<int> CandidateIds { get; private set; }

        internal void Prepare(List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            if (zone == CardZone.None || self && excludeSelf || (also != null && also.Contains(CardZone.None)) || (filter != null &&
                ((filter.cardId.HasValue && !index.ContainsKey(filter.cardId.Value)) ||
                 filter.minLevel < 0 || filter.maxLevel < 0 || filter.minLevel > filter.maxLevel ||
                 filter.maxOriginalAttack < 0 || alternativeFilter?.maxOriginalAttack < 0)))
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
        public int? displayNumber;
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
        public bool eventAsCost, eventFromHand;
        public bool equippedDestroyed, differentTargetLevels, sameExtraType;
        public bool battleAgainstSpecial, eventCardOnly;
        public bool recyclePairs, needsFreeExtra;
        public int? maxSpells;
        public bool opponentTurn, opponentResponse, emptyField, wasSet, onFieldBefore, alreadyPresent;
        public bool play, continuous, requireFaceUp, requireExtraMaterial, requireProcedure, requireEquip;
        public bool selfBanish, selfTribute, selfToGrave, allowSetTurn, pairedSummon, mandatory, inherent, activationLimit;
        public bool notSentThisTurn, eventNormalTrapLeave;
        public bool onceFaceUp, afterTributeNegate;
        public bool asTrap, delayedSearch;
        public int detach;
        public bool destroyedOther;
        // The event card is not this card copy.
        public bool eventNotSelf;
        // The event card was a face-up monster in the Monster Zone before the event.
        public bool eventWasFaceUp;
        // The event did not happen as a cost (e.g. "destroyed by battle or card effect").
        public bool eventNotCost;
        // With on: Added, any arrival in the hand that was not a draw (from the Deck, GY, banishment or field).
        public bool eventNotDrawn;
        // The event card's Special Summon was its proper procedure (e.g. a Link Summon).
        public bool eventProperProcedure;
        public bool toCenter, fromCenter, synchroMaterial, fusionMaterial;
        public int opponentSummons;
        public string activationGroup, priorTag;
        public CardFilter eventFilter;
        public ResponseKind response;
        public string responseGender;
        public bool requireAroused;
        public CardZone alternateFrom;
        public List<CardZone> alsoFrom;
        public int costCount = 1;
        internal bool MatchesFrom(CardZone z) => z == from || z == alternateFrom || alsoFrom != null && alsoFrom.Contains(z);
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
        // Availability needs a Spell card or effect activated this turn by either player.
        public bool spellActivatedThisTurn;
        // An inherent summon from the Extra Deck counts as the card's proper procedure.
        public bool properProcedure;
        // Uses per turn equal to the Normal Monsters used as this card's material.
        public bool usesNormalMaterials;
        // Set on generated abilities that resolve another Spell's activation effect.
        public int copiedFrom;
        public List<DuelAction> steps;

        public static int DisplayNumber(CardsDB.CardInfo card, int index)
        {
            if (card?.abilities != null && (uint)index < (uint)card.abilities.Count)
            {
                var explicitNumber = card.abilities[index].displayNumber;
                if (explicitNumber.HasValue) return explicitNumber.Value;
            }
            return index + 1;
        }

        internal void Prepare(List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            if (from == CardZone.None || steps == null || steps.Count == 0 || minimum < 1 ||
                displayNumber < 0 ||
                targetEventCard && (target == null || on == DuelEvent.None) ||
                paidForName != 0 && !index.ContainsKey(paidForName) ||
                respondsToTargetTag != null && timing != Timing.Response ||
                responseGender != null && (timing != Timing.Response || response != ResponseKind.Monster) ||
                detach < 0 || detach > 3 || detach != 0 && (cost == null ||
                    !cost.attachedToSelf && detach != 1 ||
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
                    (cost.zone == CardZone.Attached && (detach == 1 || steps[0] is EraAction { kind: GoblinEffect.ReturnRope }) ||
                     cost.zone == CardZone.Graveyard && cost.filter?.eraGender == "Female" ||
                     cost.zone == CardZone.BackRow && cost.filter?.cardId == 139911)) || cost.zone == payTo ||
                    !ZoneAction.Valid(cost.zone, payTo, payAs))) ||
                (timing == Timing.Trigger) != (on != DuelEvent.None) && !(timing == Timing.Fast && on == DuelEvent.Added) ||
                (respondsToType != null && timing != Timing.Response) ||
                (counter && timing != Timing.Response) ||
                (dispose && from != CardZone.BackRow && from != CardZone.Monster && !play) ||
                (secondTarget != null && target == null) || opponentSummons < 0 || ownTurn && opponentTurn ||
                (pairedSummon && steps.Count != 2) || (play && from != CardZone.Hand && from != CardZone.BackRow) ||
                costCount < 1 || costCount > 1 && cost == null ||
                alsoFrom != null && alsoFrom.Contains(CardZone.None) ||
                properProcedure && (!inherent || from != CardZone.ExtraDeck && from != CardZone.Hand && from != CardZone.Graveyard || cost == null || payTo == CardZone.None) ||
                copiedFrom < 0 ||
                eventWasFaceUp && (on != DuelEvent.Destroyed && on != DuelEvent.SentToGrave && on != DuelEvent.Moved &&
                    on != DuelEvent.Banished && on != DuelEvent.Battled) ||
                eventNotDrawn && on != DuelEvent.Added ||
                eventProperProcedure && (on != DuelEvent.Special && on != DuelEvent.Summoned || !eventSelf && !targetEventCard))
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
        // Runs only when the previous step did not happen (declined, no choice or failed): "... or destroy this card".
        public bool ifFailed;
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
        public bool arousedRefund;
        public bool banishInstead;
        public bool trapPlacement, summonAsSynchro, fromExtra;
        public bool revealToOpponent, banishOnLeave, faceDown, defense;
        public bool requireArrival;
        // The move happens as a cost (e.g. a maintenance cost "or destroy this card").
        public bool asCost;
        // Destroys the target only together with every face-up monster the
        // opponent controls whose ATK is at most the target's ATK. With none,
        // nothing is destroyed. The target must still match the ability's target filter.
        public bool alsoAtMostTargetAttack;
        [JsonIgnore] private CardFilter resolutionTargetFilter;
        internal static bool Valid(CardZone from, CardZone to, MoveReason reason)
        {
            if (to == CardZone.None || to == CardZone.Attached) return false;
            switch (reason)
            {
                case MoveReason.Destroy: return to == CardZone.Graveyard &&
                    (from == CardZone.Monster || from == CardZone.BackRow || from == CardZone.Hand || from == CardZone.Deck || from == CardZone.None);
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
            if (arousedRefund && (ability.detach <= 0 || reason != MoveReason.Destroy || use != Use.Choose) ||
                banishInstead && (use != Use.Target || reason != MoveReason.Summon || !optional) ||
                temporaryPair && (reason != MoveReason.Summon || use != Use.Choose || choice.side != Side.Mine ||
                ability.timing != Timing.Response || ability.from != CardZone.Hand) ||
                revealToOpponent && to != CardZone.Hand ||
                trapPlacement && (use != Use.Target || to != CardZone.BackRow) ||
                summonAsSynchro && (reason != MoveReason.Summon || choice?.zone != CardZone.ExtraDeck) ||
                alsoAtMostTargetAttack && (use != Use.Target || reason != MoveReason.Destroy) ||
                asCost && (use == Use.All || alsoAtMostTargetAttack || temporaryPair || trapPlacement || summonAsSynchro) ||
                ifSuccess && ifFailed ||
                !Valid(choice?.zone ?? (use == Use.Target ? ability.target.zone : CardZone.None), to, reason))
                throw new JsonSerializationException("Invalid move in " + ability.id);
            if (alsoAtMostTargetAttack) resolutionTargetFilter = ability.target.filter;
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => alsoAtMostTargetAttack ? state.DestroyTargetAndWeakerOpponents(slot, player, resolutionTargetFilter) :
                use == Use.All ? state.MoveAllMatching(choice, player, source, to, reason, takeControl, fromExtra, banishOnLeave, faceDown) :
                temporaryPair ? state.SummonTemporaryPair(player, source, slot) :
                trapPlacement ? state.PlaceContinuousTrap(slot) :
                summonAsSynchro ? state.CallShieldedSynchro(player, slot) :
                state.MoveWithOptions(slot, to, reason, takeControl ? player : -1, fromExtra, revealToOpponent,
                    banishOnLeave, faceDown, defense, use == Use.Choose ? choice : null, asCost);
    }

    // Special Summons one generated Token in Defense Position.
    [Serializable]
    public sealed class TokenAction : DuelAction
    {
        public int token;
        public bool defense;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (!index.TryGetValue(token, out var definition) || definition.type != "Token")
                throw new JsonSerializationException("Expected token in " + ability.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.SummonToken(player, token, defense);
    }

    // Changes a Defense Position monster to face-up Attack Position (a face-down one is flipped).
    // finalAttack: "its ATK becomes N until the end of this turn" when the change happens.
    [Serializable]
    public sealed class PositionAction : CardAction
    {
        public int? finalAttack;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (use != Use.Target && use != Use.Choose || finalAttack < 0)
                throw new JsonSerializationException("Invalid position change in " + ability.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ChangeToFaceUpAttack(slot, finalAttack);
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
        // Materials come from the hand and Deck only, never from the field.
        public bool noField;
        // The ability target is the only material. It may be in the GY and is
        // sent to materialTo instead of the GY. The Fusion may be required to
        // list the target's printed name as material.
        public bool materialFromTarget, choiceReferencesTarget;
        public CardZone materialTo;
        // At least one material must carry this tag.
        public string requiredMaterialTag;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            int modes = (recycleGrave ? 1 : 0) + (synchro ? 1 : 0) + (banishMaterials ? 1 : 0) +
                (useDeck ? 1 : 0) + (recycleFieldBanished ? 1 : 0);
            if (use != Use.Choose || choice.zone != CardZone.ExtraDeck || choice.side != Side.Mine || modes > 1 ||
                shield && !synchro || (banishBothFields || handAndFieldOnly || banishGraveWithName != 0) && !banishMaterials ||
                banishGraveWithName != 0 && !index.ContainsKey(banishGraveWithName) ||
                materialFromTarget && (ability.target == null || modes != 0) ||
                choiceReferencesTarget && !materialFromTarget || materialTo != CardZone.None && !materialFromTarget ||
                requiredMaterialTag != null && string.IsNullOrWhiteSpace(requiredMaterialTag) ||
                noField && !useDeck)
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
        public int addMaterials;
        public Duration duration;
        public CardAttribute? attribute;
        public int name;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (addMaterials < 0 || addMaterials != 0 && (change != Change.Arousal || use == Use.All) ||
                (change == Change.Attribute) != attribute.HasValue || attribute == CardAttribute.None ||
                (change == Change.Name) != (name != 0) || name != 0 && !index.ContainsKey(name))
                throw new JsonSerializationException("Invalid identity change in " + ability.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => use == Use.All ? state.ModifyAllMatching(choice, player, source, this) :
                state.Modify(slot, source, this) && (addMaterials == 0 || state.AddMaterialTokens(slot, addMaterials));
    }

    [Serializable]
    public sealed class NegateAction : DuelAction
    {
        public bool activation, destroy, permitEndRevival, gainDestroyedAttack;
        public bool recoverDestroyedAttack;
        // A fixed ATK gain when the negated card is destroyed, lasting until the source leaves.
        public int fixedGain;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (ability.timing != Timing.Response || permitEndRevival && ability.payAs != MoveReason.Tribute ||
                (gainDestroyedAttack || recoverDestroyedAttack) && !destroy || fixedGain < 0 || fixedGain > 0 && !destroy)
                throw new JsonSerializationException("Negation needs a response.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Negate(activation, destroy, permitEndRevival, gainDestroyedAttack, fixedGain, recoverDestroyedAttack);
    }

    [Serializable]
    public sealed class LifeAction : DuelAction
    {
        public int amount;
        public bool useHigherOriginalStat;
        // Uses the ability target's original ATK. The sign of amount selects damage or gain.
        public bool targetOriginalAttack;
        public bool opponent;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            bool hasChooseStep = false;
            if (targetOriginalAttack && ability.steps != null)
                foreach (var s in ability.steps)
                    if (s is CardAction { use: Use.Choose }) { hasChooseStep = true; break; }
            if ((amount == 0 && !targetOriginalAttack && !(ability.play && ability.continuous)) || useHigherOriginalStat && !ability.destroyedBattleOpponent ||
                targetOriginalAttack && (useHigherOriginalStat || ability.target == null && !hasChooseStep))
                throw new JsonSerializationException("Invalid life change.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Adjust(opponent ? 1 - player : player, targetOriginalAttack ?
                (amount < 0 ? -1 : 1) * state.TargetOriginalAttack() : amount * (useHigherOriginalStat ? state.BattleOpponentStat() : 1));
    }

    // Resolves steps during a later phase of the turn after the current one.
    // A step with Use.Summoned follows the monster this chain link summoned.
    [Serializable]
    public sealed class ScheduleAction : DuelAction
    {
        public Phase phase;
        public List<DuelAction> steps;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if ((phase != Phase.Standby && phase != Phase.End) || steps == null || steps.Count == 0)
                throw new JsonSerializationException("Invalid schedule in " + ability.id);
            var scheduled = new DuelAbility { id = "scheduled", from = CardZone.Graveyard, timing = Timing.Fast, steps = steps };
            foreach (var step in steps)
            {
                if (step == null || step is ScheduleAction || step is FusionAction || step.optional)
                    throw new JsonSerializationException("Invalid scheduled step in " + ability.id);
                step.Validate(scheduled, data, index);
                step.requiresField?.Prepare(data, index);
            }
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Schedule(this, player, source);
    }

    [Serializable]
    public sealed class DrawAction : DuelAction
    {
        public bool ifOpponentTarget;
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
