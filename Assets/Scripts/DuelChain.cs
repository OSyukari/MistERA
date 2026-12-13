using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public readonly struct Activation
    {
        public readonly int source, abilityIndex, cost, target, secondTarget, costId;
        internal Activation(int slot, int index, int paid, int selected, int paidId, int second = -1)
        {
            source = slot; abilityIndex = index; cost = paid; target = selected;
            secondTarget = second;
            costId = paidId;
        }
    }

    public sealed partial class DuelState
    {
        private struct Link
        {
            internal DuelAbility ability;
            internal int player, source, sourceVersion, target, targetVersion, eventCard, eventVersion;
            internal bool activationNegated, effectNegated, previous;
            internal int step;
            internal int secondTarget, secondVersion, exchangeRemaining, eventAmount, firstPick;
            internal bool wasSet, grouped;
        }
        private readonly List<Link> chain = new List<Link>();
        private readonly List<Link> cleanup = new List<Link>();
        private readonly HashSet<(int, int, string, Limit)> used = new HashSet<(int, int, string, Limit)>();
        private bool resolving;
        public int ChainCount => chain.Count;
        public bool TopActivationNegated => chain.Count != 0 && chain[chain.Count - 1].activationNegated;
        public bool TopEffectNegated => chain.Count != 0 && chain[chain.Count - 1].effectNegated;

        private static bool SideMatches(Side side, int player, int other)
            => side == Side.Either || (side == Side.Mine) == (player == other);

        private bool Matches(CardQuery query, int player, int source, int slot, bool targeting)
        {
            if (!Has(slot) || query.excludeSelf && slot == source || query.self && slot != source) return false;
            var c = cards[slot];
            if (c.card == AnonymousCard && (query.filter != null || targeting || c.zone != CardZone.Hand))
                return false;
            if (!query.Includes(c.zone) || !SideMatches(query.side, player, c.player) ||
                query.faceUp && !c.up || query.equipped && !IsEquip(slot) ||
                query.attachedToSelf && c.parent != source || query.special && !c.special ||
                query.revivable && !SpecialCandidate(player, slot) || query.silenceable && !CanSilence(slot) ||
                targeting && (HasChange(slot, Change.PreventTarget) || !CanTarget(player, slot))) return false;
            if (query.faceDownOr && !c.up && Field(c.zone)) return true;
            // A monster being treated as an Equip Spell has no monster race
            // on the field. The face-down alternative above remains legal.
            if (c.zone == CardZone.BackRow && c.up && !string.IsNullOrEmpty(query.filter?.race))
                return false;
            // A private search may inspect the player's own deck. Never offer private opposing slots.
            if (player != c.player && VisibleId(player, slot) == 0 &&
                (!Field(c.zone) || query.filter != null)) return false;
            return query.filter == null || query.filter.Matches(c.card);
        }

        private bool EventFor(DuelAbility a, int player, int source, out Occurrence found)
        {
            found = new Occurrence { slot = -1 };
            if (a.on == DuelEvent.None) return true;
            var window = chain.Count == 0 ? events : triggerWindow;
            for (int i = window.Count - 1; i >= 0; i--)
            {
                var e = window[i];
                if (a.eventSelf && source != e.slot || !SideMatches(a.eventSide, player, e.player)) continue;
                if (a.eventSelf && !StillHere(source, e.revision) || a.wasSet && !e.wasSet ||
                    a.onFieldBefore && !Field(e.from) || a.alreadyPresent && cards[source].movedAt >= e.stamp) continue;
                if (a.on != e.kind && !(a.on == DuelEvent.Moved && e.slot >= 0) &&
                    !(a.on == DuelEvent.Summoned && e.kind == DuelEvent.Special) &&
                    !(a.on == DuelEvent.SentToGrave && e.to == CardZone.Graveyard) &&
                    !(a.on == DuelEvent.Banished && e.to == CardZone.Banished)) continue;
                if (a.eventFilter != null && !BattleInvolves(a.eventFilter, e)) continue;
                found = e;
                return true;
            }
            return false;
        }

        private (int, int, string, Limit) Key(int source, int player, DuelAbility a) =>
            (player, a.limit == Limit.CopyTurn ? source : cards[source].card.id, a.sharedLimit ?? a.id, a.limit);

        private bool Available(int player, int source, int index, out DuelAbility a, out Occurrence trigger)
        {
            a = null;
            trigger = default;
            if (resolving || Finished || !Has(source) || Controller(source) != player ||
                (uint)index >= (uint)cards[source].card.abilities.Count) return false;
            var c = cards[source];
            a = c.card.abilities[index];
            if (c.zone == CardZone.None || a.from != c.zone && a.alternateFrom != c.zone ||
                (a.ownTurn && ActivePlayer != player) ||
                (a.phase != Phase.Any && a.phase != CurrentPhase) || a.payLife > life[player] ||
                (a.limit != Limit.None && used.Contains(Key(source, player, a)))) return false;
            if (a.timing == Timing.Main && (ActivePlayer != player || CurrentPhase != Phase.Main || chain.Count != 0))
                return false;
            if (a.timing == Timing.Trigger && chain.Count != 0 && chain[chain.Count-1].ability.timing != Timing.Trigger) return false;
            if (a.timing == Timing.Response && chain.Count == 0) return false;
            if (!Meets(player, source, a)) return false;
            if (chain.Count > 0)
            {
                var top = chain[chain.Count - 1];
                if (top.ability.counter && !a.counter ||
                    a.respondsToType != null && cards[top.source].card.type != a.respondsToType) return false;
                foreach (var link in chain)
                    if (link.source == source && link.sourceVersion == c.revision &&
                        (a.dispose || link.ability.dispose || link.ability == a && a.timing == Timing.Trigger)) return false;
            }
            if (a.requires != null)
            {
                int needed = a.minimum;
                for (int i = 0; i < Count && needed > 0; i++)
                    if (Matches(a.requires, player, source, i, false)) needed--;
                if (needed > 0) return false;
            }
            return EventFor(a, player, source, out trigger);
        }

        private bool CostAllowed(DuelAbility a, int player, int source, int cost)
            => a.cost == null ? cost == -1 : Matches(a.cost, player, source, cost, false) &&
                (cards[cost].card != AnonymousCard || a.payAs == MoveReason.Discard && a.cost.zone == CardZone.Hand) &&
                CanMove(cost, a.payTo, a.payAs);

        private DuelState Preview(DuelAbility a, int player, int source, int cost)
        {
            if (a.target == null && !(a.steps[0] is CardAction { use: Use.Choose })) return this;
            if (cost < 0 && (cards[source].up || !Field(Zone(source)))) return this;
            var preview = Fork();
            preview.Pay(a, player, source, cost);
            return preview;
        }

        private void Pay(DuelAbility a, int player, int source, int cost)
        {
            if (a.play && Zone(source) == CardZone.Hand) Move(source, CardZone.BackRow, MoveReason.Move);
            var c = cards[source];
            if (Field(c.zone)) c.up = true;
            cards[source] = c;
            if (a.selfBanish) Move(source, CardZone.Banished, MoveReason.Banish);
            if (cost >= 0)
            {
                bool searched = Zone(cost) == CardZone.Deck;
                Move(cost, a.payTo, a.payAs);
                if (searched || Zone(cost) == CardZone.Deck) Shuffle(player);
            }
            Adjust(player, -(a.payHalf ? life[player] / 2 : a.payLife));
        }

        private bool TargetAllowed(DuelAbility a, int player, int source, int target)
        {
            if (a.target == null ? target != -1 : !Matches(a.target, player, source, target, true)) return false;
            if (a.target != null && a.steps[0] is ZoneAction {use:Use.Target,reason:MoveReason.Summon} &&
                !SpecialCandidate(player,target)) return false;
            if (a.steps[0] is CardAction first && first.use == Use.Choose && !first.optional && !(first is ExchangeAction))
            {
                var link = new Link { player = player, source = source, ability = a, firstPick = -1,
                    sourceVersion = cards[source].revision, target = target, targetVersion = target < 0 ? -1 : cards[target].revision };
                for (int k = 0; k < Count; k++) if (ChoiceAllowed(link, first, k)) return true;
                return false;
            }
            return true;
        }

        public void CollectActivations(int player, List<Activation> result)
        {
            result.Clear();
            for (int s = 0; s < Count; s++)
            {
                if (Controller(s) != player) continue;
                for (int k = 0; k < cards[s].card.abilities.Count; k++)
                {
                    if (!Available(player, s, k, out var a, out _)) continue;
                    for (int cost = a.cost == null ? -1 : 0; cost < (a.cost == null ? 0 : Count); cost++)
                    {
                        if (!CostAllowed(a, player, s, cost)) continue;
                        var paid = Preview(a, player, s, cost);
                        int paidId = cost < 0 ? 0 : cards[cost].card.id;
                        for (int t = a.target == null ? -1 : 0; t < (a.target == null ? 0 : Count); t++)
                        {
                            if (!paid.TargetAllowed(a, player, s, t)) continue;
                            if (a.secondTarget == null) result.Add(new Activation(s, k, cost, t, paidId));
                            else for (int u = 0; u < Count; u++)
                                if (u != t && paid.Matches(a.secondTarget, player, s, u, true))
                                    result.Add(new Activation(s, k, cost, t, paidId, u));
                        }
                    }
                }
            }
        }

        private readonly List<Occurrence> triggerWindow = new List<Occurrence>();
        public bool TryActivate(int player, int source, int abilityIndex, int cost = -1, int target = -1, int secondTarget = -1)
        {
            if (!Available(player, source, abilityIndex, out var a, out var trigger) ||
                !CostAllowed(a, player, source, cost)) return false;
            var paid = Preview(a, player, source, cost);
            if (!paid.TargetAllowed(a, player, source, target) ||
                (a.secondTarget == null ? secondTarget != -1 : secondTarget == target ||
                    !paid.Matches(a.secondTarget, player, source, secondTarget, true))) return false;
            if (chain.Count == 0)
            {
                triggerWindow.Clear();
                if (a.timing == Timing.Trigger) triggerWindow.AddRange(events);
                events.Clear();
            }
            if (a.limit != Limit.None) used.Add(Key(source, player, a));
            var c = cards[source];
            WatchPaid(player, a);
            Pay(a, player, source, cost);
            if (a.inherent) return Move(source, CardZone.Monster, MoveReason.Summon);
            chain.Add(new Link { ability = a, player = player, source = source,
                wasSet = !c.up && c.zone == CardZone.BackRow, eventAmount = trigger.amount, firstPick = -1,
                sourceVersion = a.play ? cards[source].revision : c.revision,
                secondTarget = secondTarget, secondVersion = secondTarget < 0 ? -1 : cards[secondTarget].revision,
                target = target, targetVersion = target < 0 ? -1 : cards[target].revision,
                eventCard = trigger.slot, eventVersion = trigger.revision, previous = true });
            return true;
        }

        internal bool Negate(bool activation, bool destroy)
        {
            if (chain.Count < 2) return false;
            int i = chain.Count - 2;
            var link = chain[i];
            if (activation) link.activationNegated = true;
            else link.effectNegated = true;
            if (activation && link.ability.activationLimit) used.Remove(Key(link.source, link.player, link.ability));
            chain[i] = link;
            if (destroy && cards[link.source].revision == link.sourceVersion)
                Move(link.source, CardZone.Graveyard, MoveReason.Destroy);
            return true;
        }

        private bool StillHere(int slot, int revision) => Has(slot) && cards[slot].revision == revision;
        private int ResolveSlot(Link link, CardAction action, int selected)
        {
            switch (action.use)
            {
                case Use.Source: return StillHere(link.source, link.sourceVersion) ? link.source : -1;
                case Use.Target: return StillHere(link.target, link.targetVersion +
                    (action is EquipAction { revivedTarget: true } ? 1 : 0)) ? link.target : -1;
                case Use.SecondTarget: return StillHere(link.secondTarget, link.secondVersion) ? link.secondTarget : -1;
                case Use.EventCard: return StillHere(link.eventCard, link.eventVersion) ? link.eventCard : -1;
                default: return ChoiceAllowed(link, action, selected) ? selected : -1;
            }
        }

        private bool PendingFusion(int player, int summon)
        {
            if (!PendingChoice || player != ChoosingPlayer) return false;
            var link = chain[chain.Count - 1];
            return link.ability.steps[link.step] is FusionAction fusion && ChoiceAllowed(link, fusion, summon);
        }

        private bool ChoiceAllowed(Link link, CardAction action, int slot)
        {
            if (!Matches(action.choice, link.player, link.source, slot, false) || cards[slot].card == AnonymousCard)
                return false;
            if (action is FusionAction f) return HasFusionGroup(link.player, slot, f.recycleGrave);
            if (action is LinkWithTargetAction) return LinkPairValid(link, slot);
            if (action is ZoneAction { reason: MoveReason.Summon } && !SpecialCandidate(link.player,slot)) return false;
            if (link.ability.pairedSummon && link.firstPick >= 0)
            {
                var tags = action.choice.filter.anyTag;
                foreach (var tag in tags)
                    if (cards[slot].card.tags.Contains(tag) && !cards[link.firstPick].card.tags.Contains(tag)) return true;
                return false;
            }
            return true;
        }

        // Calling ResolveTop closes the response window. False with PendingChoice means supply a decision.
        public bool PendingChoice { get; private set; }
        public bool MaySkip => PendingChoice && chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step].optional;
        public int ChoosingPlayer => PendingChoice ? chain[chain.Count - 1].player : -1;

        // Inspect a legal choice, including a private deck search, without revealing unrelated copies.
        public int ChoiceId(int player, int slot)
        {
            if (!PendingChoice || player != ChoosingPlayer || !Has(slot)) return 0;
            var link = chain[chain.Count - 1];
            var step = link.ability.steps[link.step];
            if (step is SilenceGroupAction) return CanSilence(slot) ? VisibleId(player, slot) : 0;
            if (!(step is CardAction card) || card.use != Use.Choose || !ChoiceAllowed(link, card, slot)) return 0;
            return Controller(slot) == player && Zone(slot) == CardZone.Deck ?
                cards[slot].card.id : VisibleId(player, slot);
        }
        public void CollectChoices(int player, List<int> result)
        {
            result.Clear();
            if (!PendingChoice || player != ChoosingPlayer) return;
            var link = chain[chain.Count - 1];
            if (link.ability.steps[link.step] is SilenceGroupAction) CollectSilenceChoices(link.source, result);
            if (link.ability.steps[link.step] is CardAction action && action.use == Use.Choose)
                for (int i = 0; i < Count; i++)
                    if (ChoiceAllowed(link, action, i)) result.Add(i);
        }

        public bool ResolveTop(int choice = -1, bool? accept = null, IReadOnlyList<int> materials = null)
        {
            if (chain.Count == 0 || Finished) return false;
            resolving = true;
            int i = chain.Count - 1;
            var link = chain[i];
            var steps = link.ability.steps;
            PendingChoice = false;
            if (link.activationNegated || link.effectNegated || link.ability.continuous && !StillHere(link.source, link.sourceVersion) ||
                (link.step == 0 && StillHere(link.source, link.sourceVersion) &&
                (HasChange(link.source, Change.Silence) || ColumnMuted(link.source))))
                link.step = steps.Count;
            while (link.step < steps.Count && !Finished)
            {
                var action = steps[link.step];
                if (action.ifSuccess && !link.previous) { link.step++; continue; }
                if (action is ExchangeAction exchange)
                {
                    if (!ExchangeStep(ref link, exchange, ref choice)) { chain[i]=link; PendingChoice=true; return false; }
                    link.step++;
                    continue;
                }
                if (action is SilenceGroupAction)
                {
                    if (!StillHere(link.source, link.sourceVersion) || EquippedRating(link.source) <= 0)
                    { link.step++; continue; }
                    if (!LegalSilence(link.source, materials)) { chain[i]=link; PendingChoice=true; return false; }
                    groupChoice = materials;
                }
                if (action is RuleAction { kind: RuleKind.PairBoost } boost && !HasOtherBoost(link, boost))
                { link.step++; continue; }
                var card = action as CardAction;
                bool choosing = card != null && card.use == Use.Choose;
                if (choosing)
                {
                    bool any = false;
                    for (int k = 0; k < Count && !any; k++) any = ChoiceAllowed(link, card, k);
                    if (!any) { link.previous = false; link.step++; continue; }
                }
                bool skip = action.optional && accept == false;
                int slot = card == null ? -1 : ResolveSlot(link, card, choice);
                if (!skip && ((action.optional && !accept.HasValue && !choosing) || (choosing && slot < 0)))
                {
                    chain[i] = link;
                    PendingChoice = true;
                    return false;
                }
                if (action is ZoneAction { noDirectAttack: true }) BlockDirect(link.player);
                if (link.ability.pairedSummon && link.step == 0) { BeginSummonGroup(); link.grouped = true; }
                if (!skip && action is FusionAction fusion)
                {
                    if (!SummonGroup(link.player, slot, materials, fusion.recycleGrave))
                    {
                        chain[i] = link;
                        PendingChoice = true;
                        return false;
                    }
                    link.previous = true;
                    materials = null;
                }
                else link.previous = !skip && (card == null || slot >= 0) &&
                    (!(action is EquipAction || action is ColumnAction) || StillHere(link.source, link.sourceVersion)) &&
                    (!(action is ModifyAction { duration: Duration.WhileSource }) ||
                        StillHere(link.source, link.sourceVersion)) &&
                    action.Run(this, link.player, slot, link.source);
                if (link.previous && link.ability.pairedSummon && link.step == 0) link.firstPick = slot;
                if (link.previous && action is ZoneAction zone && (zone.shuffle || zone.choice?.Includes(CardZone.Deck) == true))
                    Shuffle(link.player);
                groupChoice = null;
                if (choosing || action.optional) { choice = -1; accept = null; }
                link.step++;
            }
            if (link.grouped) EndSummonGroup();
            WatchSolved(i);
            chain.RemoveAt(i);
            if (link.ability.dispose) cleanup.Add(link);
            if (chain.Count == 0)
            {
                foreach (var spent in cleanup)
                    if (StillHere(spent.source, spent.sourceVersion))
                        Move(spent.source, CardZone.Graveyard, MoveReason.Move);
                cleanup.Clear();
                used.RemoveWhere(key => key.Item4 == Limit.NameChain);
                resolving = false;
            }
            return true;
        }
    }
}
