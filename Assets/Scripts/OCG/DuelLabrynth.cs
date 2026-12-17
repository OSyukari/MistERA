using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum LabrynthKind
    {
        None,
        CooclockSetTurn,
        CooclockRecover,
        ServantFollowUp,
        LovelySet,
        LovelyDestroy,
        WelcomeLabyrinthBonus,
        AriasDeploy,
        SetUpRecycle,
        BigWelcomeBounce,
        BarrageCopy,
        BarrageNoDamage,
        LadySet
    }

    [Serializable]
    public sealed class LabrynthAction : DuelAction
    {
        public LabrynthKind kind;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (kind == LabrynthKind.None)
                throw new JsonSerializationException("Invalid Labrynth action in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Resolve via ResolveLabrynth.");
    }

    public sealed partial class DuelState
    {
        private const int LabrynthCooclock = 2511;
        private const int AriannaServant = 1225009;
        private const int LovelyLabrynth = 2347656;
        private const int WelcomeLabrynth = 5380979;
        private const int FarewelcomeLabrynth = 32785578;
        private const int LabrynthLabyrinth = 33407125;
        private const int LabrynthChandraglier = 37629703;
        private const int LabrynthArchfiend = 48745395;
        private const int LabrynthBarrage = 68779682;
        private const int LabrynthSetUp = 69895264;
        private const int AriasButler = 73602965;
        private const int LabrynthStovieTorbie = 74018812;
        private const int ArianeServant = 75730490;
        private const int LadyLabrynth = 81497285;
        private const int BigWelcomeLabrynth = 92714517;
        private const string LabrynthTag = "Labrynth";

        private static readonly CardQuery LovelyFiendRequirement = new CardQuery
        {
            zone = CardZone.Monster,
            side = Side.Mine,
            faceUp = true,
            filter = new CardFilter { race = "Fiend", monster = true }
        };

        private int cooclockMask, cooclockUsedMask;
        private int ladyActiveTurn;
        private int barrageNoDamageUntil0, barrageNoDamageUntil1;

        private void CopyLabrynth(DuelState other)
        {
            cooclockMask = other.cooclockMask;
            cooclockUsedMask = other.cooclockUsedMask;
            ladyActiveTurn = other.ladyActiveTurn;
            barrageNoDamageUntil0 = other.barrageNoDamageUntil0;
            barrageNoDamageUntil1 = other.barrageNoDamageUntil1;
        }

        private void LabrynthPhase(bool nextTurn)
        {
            if (nextTurn)
            {
                cooclockMask = 0;
                cooclockUsedMask = 0;
            }
        }

        private static bool IsNormalTrap(CardsDB.CardInfo card)
            => card != null && card.type == "Trap Card" && card.race == "Normal";

        private static bool IsLabrynthCard(CardsDB.CardInfo card)
            => card?.tags != null && card.tags.Contains(LabrynthTag);

        private bool IsResolvingNormalTrap()
            => chain.Count > 0 && IsNormalTrap(cards[chain[chain.Count - 1].source].card);

        private static bool IsAttackOnlyNormalTrap(CardsDB.CardInfo card)
        {
            if (!IsNormalTrap(card) || card.abilities == null) return false;
            bool hasAttackPlay = false;
            for (int i = 0; i < card.abilities.Count; i++)
            {
                var ab = card.abilities[i];
                if (!ab.play) continue;
                if (ab.on == DuelEvent.Attack) hasAttackPlay = true;
                else return false;
            }
            return hasAttackPlay;
        }

        private bool ControlsFaceDown(int player)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && Field(c.zone) && !c.up) return true;
            }
            return false;
        }

        private bool ControlsFaceUpFiend(int player, int minLevel = 0)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == CardZone.Monster && c.up &&
                    c.card.race == "Fiend" && (minLevel <= 0 || Level(i) >= minLevel))
                    return true;
            }
            return false;
        }

        private bool ControlsFaceUpLabrynthMonster(int player)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == CardZone.Monster && c.up && IsLabrynthCard(c.card))
                    return true;
            }
            return false;
        }

        private bool ActiveLabrynthOnField(int player, int cardId, CardZone zone)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || c.zone != zone || !c.up || c.card.id != cardId) continue;
                if (zone == CardZone.BackRow)
                {
                    if (ActiveEquipment(i)) return true;
                }
                else if (!HasChange(i, Change.Silence) && !ColumnMuted(i) && !Doomed(i))
                    return true;
            }
            return false;
        }

        private bool CanUseCooclock(int player, int source)
            => (cooclockMask & ~cooclockUsedMask & (1 << player)) != 0 &&
                IsNormalTrap(cards[source].card) && ControlsFaceUpLabrynthMonster(player);

        private void ConsumeCooclock(int player) => cooclockUsedMask |= 1 << player;

        private static bool IsCooclockTriggerSource(DuelAbility a, CardsDB.CardInfo card)
            => (IsLabrynthCard(card) && card.id != LabrynthCooclock) || (a.play && IsNormalTrap(card));

        private void MarkCooclockCost(int player)
        {
            if (events.Count == 0) return;
            int idx = events.Count - 1;
            var e = events[idx];
            e.handCostLabrynth = true;
            e.effectPlayer = player;
            events[idx] = e;
        }

        private void RecordLabrynthActivation(CardsDB.CardInfo card, DuelAbility a)
        {
            if (a.inherent) return;
            if ((a.play && IsNormalTrap(card)) || (IsLabrynthCard(card) && card.id != LadyLabrynth))
                ladyActiveTurn = Turn;
        }

        private bool LabrynthPreventsDamage(int targetPlayer, int amount)
        {
            if (amount >= 0 || !resolving || chain.Count == 0) return false;
            int attacker = chain[chain.Count - 1].player;
            if (attacker == targetPlayer) return false;
            int until = attacker == 0 ? barrageNoDamageUntil0 : barrageNoDamageUntil1;
            return Turn <= until;
        }

        private int LabrynthAttackBonus(int slot)
        {
            ref readonly var c = ref cards.Read(slot);
            if (c.card.id != LabrynthArchfiend || c.zone != CardZone.Monster || !c.up ||
                HasChange(slot, Change.Silence) || ColumnMuted(slot))
                return 0;
            int player = c.player;
            int distinct = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var g = ref cards.Read(i);
                if (g.player != player || g.zone != CardZone.Graveyard || !IsNormalTrap(g.card)) continue;
                int id = CurrentNameId(i);
                bool seen = false;
                for (int j = 0; j < i; j++)
                {
                    ref readonly var prev = ref cards.Read(j);
                    if (prev.player == player && prev.zone == CardZone.Graveyard &&
                        IsNormalTrap(prev.card) && CurrentNameId(j) == id)
                    { seen = true; break; }
                }
                if (!seen) distinct++;
            }
            return distinct * 400;
        }

        private bool LabrynthAttackTargetAllowed(int defenderPlayer, int defender)
        {
            if (!ActiveLabrynthOnField(defenderPlayer, LabrynthArchfiend, CardZone.Monster)) return true;
            ref readonly var d = ref cards.Read(defender);
            return !(d.up && d.card.race == "Fiend" && d.card.id != LabrynthArchfiend);
        }

        private bool LabrynthEvent(int player, int source, DuelAbility a, Occurrence e)
        {
            int id = cards[source].card.id;
            if (id == LabrynthCooclock && a.id == "recover")
                return e.handCostLabrynth && e.effectPlayer == player && e.slot != source &&
                    cards[source].movedAt < e.stamp;
            if (id == LabrynthLabyrinth && a.id == "summonFiend")
                return e.kind == DuelEvent.EffectActivated && e.player == player &&
                    e.normalTrapEffect && e.effectId > 0 && !IsLabrynthCard(catalog.GetDefinition(e.effectId));
            if (id == LabrynthArchfiend && a.id == "summonHand")
                return e.kind == DuelEvent.EffectActivated && e.effectId > 0 &&
                    catalog.GetDefinition(e.effectId).type == "Trap Card";
            return true;
        }

        private bool LabrynthAvailable(int player, int source, DuelAbility a)
        {
            if (chain.Count > 0)
            {
                var top = chain[chain.Count - 1];
                if (top.player != player && top.ability.play && IsNormalTrap(cards[top.source].card) &&
                    cards[source].card.type.Contains("Monster") &&
                    ActiveLabrynthOnField(top.player, LovelyLabrynth, CardZone.Monster))
                    return false;
            }
            int id = cards[source].card.id;
            if (id == LadyLabrynth && a.id == "summonHand")
                return ladyActiveTurn == Turn && SpecialCandidate(player, source);
            if (id == AriasButler && a.id == "revive")
            {
                if (chain.Count < 2) return false;
                var top = chain[chain.Count - 1];
                var prev = chain[chain.Count - 2];
                if (top.player != 1 - player || prev.player != player) return false;
                var prevCard = cards[prev.source].card;
                bool validPrev = (IsLabrynthCard(prevCard) && prevCard.id != AriasButler) || IsNormalTrap(prevCard);
                return validPrev && SpecialCandidate(player, source);
            }
            if (a.steps[0] is LabrynthAction lab)
            {
                switch (lab.kind)
                {
                    case LabrynthKind.CooclockRecover:
                        return CanMove(source, CardZone.Hand, MoveReason.Move) || SpecialCandidate(player, source);
                    case LabrynthKind.ServantFollowUp:
                        return CanDrawCount(player, 1);
                    case LabrynthKind.LovelyDestroy:
                        return HasOpponentHandOrField(player);
                    case LabrynthKind.AriasDeploy:
                        return AriasHasOption(player, source);
                    case LabrynthKind.LadySet:
                    {
                        if (chain.Count == 0) return false;
                        var top = chain[chain.Count - 1];
                        if (!top.ability.play || !IsNormalTrap(cards[top.source].card)) return false;
                        if (!HasBackRowSpace(player)) return false;
                        int activeName = CurrentNameId(top.source);
                        for (int i = 0; i < Count; i++)
                            if (Controller(i) == player && Zone(i) == CardZone.Deck &&
                                IsNormalTrap(cards[i].card) && CurrentNameId(i) != activeName)
                                return true;
                        return false;
                    }
                    case LabrynthKind.BarrageCopy:
                    {
                        if (chain.Count == 0) return false;
                        var top = chain[chain.Count - 1];
                        if (top.player != player || !top.wasSet || !top.ability.play ||
                            !IsNormalTrap(cards[top.source].card) || cards[top.source].card.id == LabrynthBarrage)
                            return false;
                        return BarrageCanCopy(player, source, top);
                    }
                    case LabrynthKind.SetUpRecycle:
                        return CountSetUpTargets(player, source) >= 2;
                    case LabrynthKind.BigWelcomeBounce:
                        return HasBigWelcomeTarget(player, source);
                }
            }
            return true;
        }

        private bool CanDrawCount(int player, int needed)
        {
            if (deckToHandBlocked) return false;
            int count = 0;
            foreach (int slot in deck)
                if (Controller(slot) == player && ++count >= needed) return true;
            return false;
        }

        private bool HasOpponentHandOrField(int player)
        {
            int opp = 1 - player;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == opp && (c.zone == CardZone.Hand || Field(c.zone))) return true;
            }
            return false;
        }

        private bool AriasHasOption(int player, int source)
        {
            bool freedMonster = Zone(source) == CardZone.Monster && MonsterPosition(source) < 5;
            bool canSummonSpace = freedMonster || Placement(player, false, false) >= 0;
            bool canSetSpace = HasBackRowSpace(player);
            for (int i = 0; i < Count; i++)
            {
                if (i == source) continue;
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || c.zone != CardZone.Hand) continue;
                if (canSummonSpace && IsLabrynthCard(c.card) && c.card.type.Contains("Monster") &&
                    EligibleSpecialSummon(player, i))
                    return true;
                if (canSetSpace && IsNormalTrap(c.card))
                    return true;
            }
            return false;
        }

        private bool IsSetUpTarget(int player, int source, int slot)
        {
            if (!Has(slot) || slot == source) return false;
            ref readonly var c = ref cards.Read(slot);
            if (c.player != player) return false;
            if (c.zone != CardZone.Graveyard && !(c.zone == CardZone.Banished && c.up)) return false;
            if (c.card.type != "Spell Card" && c.card.type != "Trap Card") return false;
            if (!IsLabrynthCard(c.card) || CurrentNameId(slot) == LabrynthSetUp) return false;
            return CanTarget(player, slot) && PassesTargetShield(player, source, slot) &&
                CanMove(slot, CardZone.Deck, MoveReason.Move);
        }

        private int CountSetUpTargets(int player, int source)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
                if (IsSetUpTarget(player, source, i)) count++;
            return count;
        }

        private bool IsBigWelcomeTarget(int player, int source, int slot)
        {
            if (!Has(slot)) return false;
            ref readonly var c = ref cards.Read(slot);
            if (!Field(c.zone)) return false;
            if (!CanTarget(player, slot) || !PassesTargetShield(player, source, slot)) return false;
            if (!CanMove(slot, CardZone.Hand, MoveReason.Move)) return false;
            if (c.player == player)
                return c.zone == CardZone.Monster && c.up && c.card.race == "Fiend";
            return ControlsFaceUpFiend(player, 8);
        }

        private bool HasBigWelcomeTarget(int player, int source)
        {
            for (int i = 0; i < Count; i++)
                if (IsBigWelcomeTarget(player, source, i)) return true;
            return false;
        }

        private bool BarrageCanCopy(int player, int source, Link top)
        {
            var copied = top.ability;
            if (copied.target != null)
            {
                for (int t = 0; t < Count; t++)
                    if (BarrageTargetValid(player, source, copied, t)) return true;
                return false;
            }
            if (copied.steps.Count > 0 && copied.steps[0] is CardAction { use: Use.Choose, optional: false } first)
            {
                var probe = new Link { player = player, source = source, ability = copied, firstPick = -1,
                    sourceVersion = cards[source].revision, target = -1, targetVersion = -1 };
                for (int k = 0; k < Count; k++)
                    if (ChoiceAllowed(probe, first, k)) return true;
                return false;
            }
            return true;
        }

        private bool BarrageTargetValid(int player, int source, DuelAbility copied, int target)
        {
            if (copied.target == null) return target == -1;
            if (!Matches(copied.target, player, source, target, true)) return false;
            if (copied.steps.Count > 0 && copied.steps[0] is ZoneAction { use: Use.Target, reason: MoveReason.Summon } &&
                !SpecialCandidate(player, target)) return false;
            if (copied.steps.Count > 0 && copied.steps[0] is ZoneAction { use: Use.Target, reason: MoveReason.Set, to: CardZone.BackRow } &&
                !HasBackRowSpace(player)) return false;
            return true;
        }

        private bool LabrynthTargetAllowed(LabrynthAction lab, DuelAbility a, int player, int source, int target)
        {
            switch (lab.kind)
            {
                case LabrynthKind.LovelySet:
                    return target >= 0 && Matches(a.target, player, source, target, true) && HasBackRowSpace(player);
                case LabrynthKind.BigWelcomeBounce:
                    return IsBigWelcomeTarget(player, source, target);
                case LabrynthKind.SetUpRecycle:
                    return true;
                case LabrynthKind.BarrageCopy:
                    return chain.Count > 0 && BarrageTargetValid(player, source, chain[chain.Count - 1].ability, target);
                case LabrynthKind.AriasDeploy:
                    return target == -1 && AriasHasOption(player, source);
                default:
                    return a.target == null ? target == -1 : Matches(a.target, player, source, target, true);
            }
        }

        private bool CollectLabrynth(int player, int source, int index, DuelAbility a, List<Activation> result)
        {
            var lab = (LabrynthAction)a.steps[0];
            if (lab.kind == LabrynthKind.SetUpRecycle)
            {
                var valid = new List<int>();
                for (int i = 0; i < Count; i++)
                    if (IsSetUpTarget(player, source, i)) valid.Add(i);
                for (int i = 0; i < valid.Count; i++)
                    for (int j = i + 1; j < valid.Count; j++)
                        result.Add(new Activation(source, index, -1, -1, 0, targets: new[] { valid[i], valid[j] }));
                return true;
            }
            if (lab.kind == LabrynthKind.BigWelcomeBounce)
            {
                for (int i = 0; i < Count; i++)
                    if (IsBigWelcomeTarget(player, source, i))
                        result.Add(new Activation(source, index, -1, i, 0));
                return true;
            }
            if (lab.kind == LabrynthKind.BarrageCopy)
            {
                if (chain.Count == 0) return true;
                var copied = chain[chain.Count - 1].ability;
                if (copied.target == null)
                {
                    if (BarrageCanCopy(player, source, chain[chain.Count - 1]))
                        result.Add(new Activation(source, index, -1, -1, 0));
                }
                else
                {
                    for (int t = 0; t < Count; t++)
                        if (BarrageTargetValid(player, source, copied, t))
                            result.Add(new Activation(source, index, -1, t, 0));
                }
                return true;
            }
            return false;
        }

        private bool LabrynthTargets(LabrynthAction lab, int player, int source, DuelAbility a,
            ref int target, ref int secondTarget, ref IReadOnlyList<int> targets,
            out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (lab.kind == LabrynthKind.SetUpRecycle)
            {
                int t0, t1;
                if (targets != null)
                {
                    if (targets.Count != 2 || target != -1 || secondTarget != -1) return false;
                    t0 = targets[0];
                    t1 = targets[1];
                }
                else
                {
                    if (target < 0 || secondTarget < 0) return false;
                    t0 = target;
                    t1 = secondTarget;
                }
                if (t0 == t1 || !IsSetUpTarget(player, source, t0) || !IsSetUpTarget(player, source, t1))
                    return false;
                selected = new[] { t0, t1 };
                versions = new[] { cards[t0].revision, cards[t1].revision };
                target = -1;
                secondTarget = -1;
                targets = null;
                return true;
            }
            if (lab.kind == LabrynthKind.BarrageCopy)
            {
                if (targets != null || secondTarget != -1 || chain.Count == 0) return false;
                return BarrageTargetValid(player, source, chain[chain.Count - 1].ability, target);
            }
            return true;
        }

        private void CaptureLabrynthLink(ref Link link)
        {
            if (chain.Count == 0 || link.ability.steps.Count == 0) return;
            if (link.ability.steps[0] is LabrynthAction lab)
            {
                var top = chain[chain.Count - 1];
                if (lab.kind == LabrynthKind.LadySet)
                    link.eventAmount = CurrentNameId(top.source);
                else if (lab.kind == LabrynthKind.BarrageCopy)
                {
                    link.copiedAbility = top.ability;
                    link.copiedSource = top.source;
                }
            }
        }

        private int FreeBackRowCount(int player)
        {
            int occupied = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == CardZone.BackRow && !IsFieldSpell(i)) occupied++;
            }
            return Math.Max(0, 5 - occupied);
        }

        private int DistinctSettableNonLabrynthNormalTraps(int player)
        {
            int distinct = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || c.zone != CardZone.Deck ||
                    !IsNormalTrap(c.card) || IsLabrynthCard(c.card)) continue;
                int id = CurrentNameId(i);
                bool seen = false;
                for (int j = 0; j < i; j++)
                {
                    ref readonly var prev = ref cards.Read(j);
                    if (prev.player == player && prev.zone == CardZone.Deck &&
                        IsNormalTrap(prev.card) && !IsLabrynthCard(prev.card) && CurrentNameId(j) == id)
                    { seen = true; break; }
                }
                if (!seen) distinct++;
            }
            return distinct;
        }

        private bool LabrynthMaySkip(Link link)
        {
            if (link.step >= link.ability.steps.Count) return false;
            if (link.ability.steps[link.step] is not LabrynthAction lab) return false;
            return lab.kind switch
            {
                LabrynthKind.ServantFollowUp => true,
                LabrynthKind.WelcomeLabyrinthBonus => true,
                LabrynthKind.SetUpRecycle => link.setupGoal > 0 && (link.setupPicked == null || link.setupPicked.Length == 0),
                _ => false
            };
        }

        private bool LabrynthChoice(Link link, LabrynthAction lab, int slot)
        {
            if (!Has(slot)) return false;
            ref readonly var c = ref cards.Read(slot);
            switch (lab.kind)
            {
                case LabrynthKind.ServantFollowUp:
                    if (c.player != link.player || c.zone != CardZone.Hand) return false;
                    if (c.card.race == "Fiend" && c.card.type.Contains("Monster") && SpecialCandidate(link.player, slot))
                        return true;
                    return (c.card.type == "Spell Card" || c.card.type == "Trap Card") && CanPlaceSpellTrap(link.player, slot);
                case LabrynthKind.LovelyDestroy:
                    return c.player == 1 - link.player && Field(c.zone) &&
                        CanMove(slot, CardZone.Graveyard, MoveReason.Destroy) && !ImmuneToActivation(slot, link.source);
                case LabrynthKind.WelcomeLabyrinthBonus:
                    return slot != link.source && Field(c.zone) &&
                        CanMove(slot, CardZone.Graveyard, MoveReason.Destroy) && !ImmuneToActivation(slot, link.source);
                case LabrynthKind.AriasDeploy:
                    if (c.player != link.player || c.zone != CardZone.Hand) return false;
                    if (IsLabrynthCard(c.card) && c.card.type.Contains("Monster") && SpecialCandidate(link.player, slot))
                        return true;
                    return IsNormalTrap(c.card) && HasBackRowSpace(link.player);
                case LabrynthKind.LadySet:
                    return c.player == link.player && c.zone == CardZone.Deck &&
                        IsNormalTrap(c.card) && CurrentNameId(slot) != link.eventAmount && HasBackRowSpace(link.player);
                case LabrynthKind.SetUpRecycle:
                    if (link.setupGoal <= 0 || c.player != link.player || c.zone != CardZone.Deck ||
                        !IsNormalTrap(c.card) || IsLabrynthCard(c.card)) return false;
                    if (link.setupPicked != null)
                    {
                        int id = CurrentNameId(slot);
                        for (int i = 0; i < link.setupPicked.Length; i++)
                            if (link.setupPicked[i] == slot || CurrentNameId(link.setupPicked[i]) == id) return false;
                    }
                    return true;
                default:
                    return false;
            }
        }

        private bool ResolveLabrynth(ref Link link, LabrynthAction lab, int choice, bool? accept)
        {
            int player = link.player;
            switch (lab.kind)
            {
                case LabrynthKind.CooclockSetTurn:
                    cooclockMask |= 1 << player;
                    link.previous = true;
                    return true;

                case LabrynthKind.CooclockRecover:
                {
                    if (!StillHere(link.source, link.sourceVersion)) { link.previous = false; return true; }
                    bool canHand = CanMove(link.source, CardZone.Hand, MoveReason.Move);
                    bool canSummon = SpecialCandidate(player, link.source);
                    if (!canHand && !canSummon) { link.previous = false; return true; }
                    if (canHand && canSummon && !accept.HasValue) return false;
                    bool summon = canSummon && (!canHand || accept == true);
                    link.previous = summon
                        ? Move(link.source, CardZone.Monster, MoveReason.Summon, player)
                        : Move(link.source, CardZone.Hand, MoveReason.Move);
                    return true;
                }

                case LabrynthKind.ServantFollowUp:
                {
                    if (link.bounces == 0)
                    {
                        if (!Draw(player, 1)) { link.previous = false; return true; }
                        link.previous = true;
                        link.bounces = 1;
                    }
                    bool any = false;
                    for (int i = 0; i < Count && !any; i++)
                        if (LabrynthChoice(link, lab, i)) any = true;
                    if (!any) return true;
                    if (accept == false) return true;
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    ref readonly var picked = ref cards.Read(choice);
                    if (picked.card.type.Contains("Monster"))
                        Move(choice, CardZone.Monster, MoveReason.Summon, player);
                    else
                        Move(choice, CardZone.BackRow, MoveReason.Set, player);
                    return true;
                }

                case LabrynthKind.LovelySet:
                {
                    if (!StillHere(link.target, link.targetVersion) || !HasBackRowSpace(player))
                    { link.previous = false; return true; }
                    if (!Move(link.target, CardZone.BackRow, MoveReason.Set, player))
                    { link.previous = false; return true; }
                    var setCard = cards[link.target];
                    setCard.activateRequirement = LovelyFiendRequirement;
                    cards[link.target] = setCard;
                    link.previous = true;
                    return true;
                }

                case LabrynthKind.LovelyDestroy:
                {
                    int opp = 1 - player;
                    var hand = new List<int>();
                    bool hasField = false;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != opp) continue;
                        if (c.zone == CardZone.Hand && CanMove(i, CardZone.Graveyard, MoveReason.Destroy))
                            hand.Add(i);
                        else if (LabrynthChoice(link, lab, i))
                            hasField = true;
                    }
                    if (hand.Count == 0 && !hasField) { link.previous = false; return true; }
                    if (hand.Count > 0 && !hasField)
                    {
                        int pick = hand[RandomIndex(hand.Count)];
                        link.previous = Move(pick, CardZone.Graveyard, MoveReason.Destroy);
                        return true;
                    }
                    if (hand.Count > 0 && accept == true && choice < 0)
                    {
                        int pick = hand[RandomIndex(hand.Count)];
                        link.previous = Move(pick, CardZone.Graveyard, MoveReason.Destroy);
                        return true;
                    }
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    link.previous = Move(choice, CardZone.Graveyard, MoveReason.Destroy);
                    return true;
                }

                case LabrynthKind.WelcomeLabyrinthBonus:
                {
                    if (!link.wasSet || !link.ability.play ||
                        !ActiveLabrynthOnField(player, LabrynthLabyrinth, CardZone.BackRow) ||
                        used.Contains((player, LabrynthLabyrinth, "labyrinthDestroy", Limit.NameTurn)))
                        return true;
                    bool any = false;
                    for (int i = 0; i < Count && !any; i++)
                        if (LabrynthChoice(link, lab, i)) any = true;
                    if (!any) return true;
                    if (accept == false) return true;
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    used.Add((player, LabrynthLabyrinth, "labyrinthDestroy", Limit.NameTurn));
                    Move(choice, CardZone.Graveyard, MoveReason.Destroy);
                    return true;
                }

                case LabrynthKind.AriasDeploy:
                {
                    bool any = false;
                    for (int i = 0; i < Count && !any; i++)
                        if (LabrynthChoice(link, lab, i)) any = true;
                    if (!any) { link.previous = false; return true; }
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    ref readonly var picked = ref cards.Read(choice);
                    if (picked.card.type.Contains("Monster"))
                    {
                        link.previous = Move(choice, CardZone.Monster, MoveReason.Summon, player);
                    }
                    else
                    {
                        link.previous = Move(choice, CardZone.BackRow, MoveReason.Set, player);
                        if (link.previous && Zone(choice) == CardZone.BackRow)
                        {
                            var setTrap = cards[choice];
                            setTrap.setTurnFree = true;
                            cards[choice] = setTrap;
                        }
                    }
                    return true;
                }

                case LabrynthKind.SetUpRecycle:
                {
                    if (link.setupGoal == 0)
                    {
                        int returned = 0;
                        if (link.targets != null)
                        {
                            for (int i = 0; i < link.targets.Length; i++)
                            {
                                int slot = link.targets[i];
                                if (StillHere(slot, link.versions[i]) &&
                                    Move(slot, CardZone.Deck, MoveReason.Move) &&
                                    Zone(slot) == CardZone.Deck)
                                    returned++;
                            }
                        }
                        if (returned > 0) Shuffle(player);
                        link.previous = returned > 0;
                        if (returned == 0 || !ControlsFaceUpFiend(player) ||
                            FreeBackRowCount(player) < returned ||
                            DistinctSettableNonLabrynthNormalTraps(player) < returned)
                            return true;
                        link.setupGoal = returned;
                        link.setupPicked = Array.Empty<int>();
                        return false;
                    }
                    if (accept == false && (link.setupPicked == null || link.setupPicked.Length == 0))
                        return true;
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    var next = new int[link.setupPicked.Length + 1];
                    Array.Copy(link.setupPicked, next, link.setupPicked.Length);
                    next[link.setupPicked.Length] = choice;
                    link.setupPicked = next;
                    if (next.Length < link.setupGoal) return false;
                    for (int i = 0; i < next.Length; i++)
                        Move(next[i], CardZone.BackRow, MoveReason.Set, player);
                    Shuffle(player);
                    return true;
                }

                case LabrynthKind.BigWelcomeBounce:
                {
                    if (!StillHere(link.target, link.targetVersion) || ImmuneToActivation(link.target, link.source))
                    { link.previous = false; return true; }
                    link.previous = Move(link.target, CardZone.Hand, MoveReason.Move);
                    return true;
                }

                case LabrynthKind.LadySet:
                {
                    bool any = false;
                    for (int i = 0; i < Count && !any; i++)
                        if (LabrynthChoice(link, lab, i)) any = true;
                    if (!any) { link.previous = false; return true; }
                    if (!Has(choice) || !LabrynthChoice(link, lab, choice)) return false;
                    link.previous = Move(choice, CardZone.BackRow, MoveReason.Set, player);
                    if (link.previous) Shuffle(player);
                    return true;
                }

                case LabrynthKind.BarrageCopy:
                {
                    var copiedSteps = new List<DuelAction>();
                    if (link.copiedAbility?.steps != null)
                    {
                        for (int i = 0; i < link.copiedAbility.steps.Count; i++)
                        {
                            var s = link.copiedAbility.steps[i];
                            if (s is LabrynthAction { kind: LabrynthKind.WelcomeLabyrinthBonus }) continue;
                            copiedSteps.Add(s);
                        }
                    }
                    copiedSteps.Add(new LabrynthAction { kind = LabrynthKind.BarrageNoDamage });
                    link.ability = new DuelAbility
                    {
                        id = link.ability.id,
                        from = link.ability.from,
                        timing = link.ability.timing,
                        play = true,
                        dispose = true,
                        target = link.copiedAbility?.target,
                        secondTarget = link.copiedAbility?.secondTarget,
                        steps = copiedSteps
                    };
                    link.step = -1;
                    link.previous = true;
                    return true;
                }

                case LabrynthKind.BarrageNoDamage:
                {
                    int until = ActivePlayer == player ? Turn + 1 : Turn + 2;
                    if (player == 0) barrageNoDamageUntil0 = Math.Max(barrageNoDamageUntil0, until);
                    else barrageNoDamageUntil1 = Math.Max(barrageNoDamageUntil1, until);
                    link.previous = true;
                    return true;
                }

                default:
                    return true;
            }
        }
    }
}
