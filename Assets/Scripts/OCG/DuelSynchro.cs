using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum OverlayChoice { Attach, Tribute, Photon }

    [System.Serializable]
    public sealed class OverlayAction : CardAction
    {
        public OverlayChoice kind;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (use != Use.Choose || ability.from != CardZone.Monster)
                throw new JsonSerializationException("Overlay action requires a choice and monster source.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveOverlay(player, source, slot, kind);
    }

    public sealed partial class DuelState
    {
        private const int Ptolemy = 6195332, Zeus = 90448279, Irisfil = 64626565, Howling = 28331069;
        private bool xyzBattled, secondMain;
        private int boostedXyz;

        private bool IsXyz(int slot) => Has(slot) && cards[slot].card.recipe?.kind == MaterialKind.Xyz;

        // Runtime slots only. The two negative duelist identities are -1 and -2.
        internal const int MaterialTokenId = -3;
        private static readonly CardsDB.CardInfo materialToken = new CardsDB.CardInfo
        {
            id = MaterialTokenId, name = "Xyz Material Token", type = string.Empty
        };

        public bool IsMaterialToken(int slot) => Has(slot) && cards.Read(slot).card == materialToken &&
            Zone(slot) == CardZone.Attached;

        public bool AddMaterialTokens(int host, int count)
        {
            if (count <= 0 || !IsXyz(host) || Zone(host) != CardZone.Monster || !cards.Read(host).up) return false;
            int player = Controller(host);
            // Reuse expired slots in deterministic order. Revision changes keep old references stale.
            int next = 0;
            while (count-- > 0)
            {
                while (next < Count && (cards.Read(next).card != materialToken || Zone(next) != CardZone.None)) next++;
                if (next == Count) EraGenerate(materialToken, player);
                cards[next] = new Copy
                {
                    card = materialToken, owner = player, player = player, zone = CardZone.Attached,
                    up = true, position = -1, parent = host, movedAt = ++stamp, revision = cards.Read(next).revision + 1
                };
                next++;
            }
            return true;
        }

        // Record the host separately from any destination event for the material.
        // Transfer and cleanup on host departure are not detach payments.
        private bool DetachMaterial(int slot, bool ruleMove = false)
        {
            int host = AttachedTo(slot);
            if (!Has(host) || !Move(slot, CardZone.Graveyard, MoveReason.Move, ruleMove: ruleMove)) return false;
            events.Add(new Occurrence
            {
                kind = DuelEvent.MaterialDetached, slot = host, player = Controller(host),
                revision = cards.Read(host).revision, amount = 1, stamp = ++stamp, batch = moveBatch
            });
            return true;
        }

        private bool MoveMaterialToken(int slot, CardZone to, int parent)
        {
            if (!IsMaterialToken(slot)) return false;
            var c = cards[slot];
            if (to == CardZone.Attached)
            {
                if (!IsXyz(parent) || Zone(parent) != CardZone.Monster || parent == c.parent) return false;
                c.parent = parent;
            }
            else
            {
                // Detaching never sends a card to a destination or triggers an arrival.
                c.zone = CardZone.None;
                c.parent = -1;
                c.up = false;
            }
            c.movedAt = ++stamp;
            c.revision++;
            cards[slot] = c;
            return true;
        }

        private bool CanOverlay(int player, int summon, int material)
        {
            if (BlueArchiveCanOverlay(player, summon, material)) return true;
            if (!IsXyz(material) || Zone(material) != CardZone.Monster || Controller(material) != player ||
                !cards[material].up || Crowned(material)) return false;
            int id = cards[summon].card.id;
            if (used.Contains((player, id, "overlay", Limit.NameTurn))) return false;
            var c = cards[material];
            switch (id)
            {
                case Zeus: return xyzBattled;
                case Irisfil: return c.activatedTurn != Turn;
                case Howling: return c.card.level == 8;
                case Ptolemy:
                    return IsSecondMainPhase && (c.card.tags?.Contains("tellarknight") == true ||
                        c.card.tags?.Contains("Constellar") == true);
                default: return false;
            }
        }

        private bool IsSecondMainPhase =>
#if DUEL_DIAGNOSTICS
            InSecondMain;
#else
            secondMain;
#endif

        private bool OverlaySummon(int player, int summon, IReadOnlyList<int> slots, int position)
        {
            BlueArchiveOnOverlay(player, summon);
            int material = slots[0];
            int destination = Placement(player, true, false, slots, position);
            if (destination < 0) return false;
            events.Clear();
            // Reparent before the old monster leaves, so Move does not discard the stack.
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.parent != material) continue;
                c.parent = summon;
                cards[i] = c;
            }
            Move(material, CardZone.Attached, MoveReason.Move, parent: summon);
            used.Add((player, cards[summon].card.id, "overlay", Limit.NameTurn));
            return Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true,
                extraMaterial: true, position: destination);
        }

        private bool SevenNames(int slot)
        {
            if (cards[slot].card.id != Ptolemy || Zone(slot) != CardZone.Monster || !cards[slot].up ||
                HasChange(slot, Change.Silence)) return false;
            System.Span<int> ids = stackalloc int[7];
            int found = 0;
            foreach (var c in cards)
            {
                if (c.player != Controller(slot) || !c.up ||
                    (c.zone != CardZone.Graveyard && c.zone != CardZone.Banished) ||
                    c.card.tags?.Contains("tellarknight") != true || !c.card.type.Contains("Monster")) continue;
                int k = 0;
                while (k < found && ids[k] != c.card.id) k++;
                if (k == found) ids[found++] = c.card.id;
                if (found == 7) return true;
            }
            return false;
        }

        private int XyzBonus(int slot, Change change)
        {
            if ((change != Change.Attack && change != Change.Defense) || !IsXyz(slot) || !cards[slot].up) return 0;
            int bonus = SevenNames(slot) ? 2700 : 0;
            if (change == Change.Attack && CurrentPhase == Phase.Battle && Zone(slot) == CardZone.Monster &&
                (boostedXyz & (1 << Controller(slot))) != 0) bonus += cards[slot].card.level * 100;
            return bonus;
        }

        private bool HasAttachments(int source, int count)
        {
            foreach (var c in cards) if (c.parent == source && --count == 0) return true;
            return false;
        }

        // An explicit opt-in for the next destruction this turn. Passing -1 cancels the choice.
        public bool ChooseDestructionReplacement(int player, int monster, int material)
        {
            if (!Has(monster) || Controller(monster) != player || !cards[monster].up) return false;
            if (cards[monster].card.id != Irisfil || Zone(monster) != CardZone.Monster ||
                material != -1 && !CanReplaceWith(player, material)) return false;
            var c = cards[monster];
            c.replacement = material + 1;
            c.replacementRevision = material < 0 ? 0 : cards[material].revision;
            c.replacementTurn = Turn;
            cards[monster] = c;
            return true;
        }

        private bool CanReplaceWith(int player, int material)
            => Has(material) && Zone(material) == CardZone.Attached && Has(AttachedTo(material)) &&
               Controller(AttachedTo(material)) == player && Zone(AttachedTo(material)) == CardZone.Monster;

        private bool ReplaceDestruction(int monster)
        {
            var c = cards[monster];
            int slot = c.replacement - 1;
            if (c.replacementTurn != Turn || !StillHere(slot, c.replacementRevision) ||
                c.card.id != Irisfil || !CanReplaceWith(c.player, slot) || HasChange(monster, Change.Silence)) return false;
            c.replacement = 0;
            cards[monster] = c;
            return Move(slot, CardZone.Graveyard, MoveReason.Move);
        }

        // Live response search and the practice fallback both break ties in offer order.
        // Preserve every human choice and each group's original order for replay.
        private void PreferDetachments(int player, List<Activation> offers, int first)
        {
            int Priority(int slot) => Controller(AttachedTo(slot)) != player ? 2 : IsMaterialToken(slot) ? 1 : 0;
            int Score(Activation offer)
            {
                if (offer.costs == null) return Priority(offer.cost);
                int score = 0;
                foreach (int slot in offer.costs) score += Priority(slot);
                return score;
            }
            for (int i = first + 1; i < offers.Count; i++)
            {
                var item = offers[i];
                int score = Score(item);
                if (score == 0) continue;
                int j = i;
                while (j > first && Score(offers[j - 1]) < score)
                {
                    offers[j] = offers[j - 1];
                    j--;
                }
                offers[j] = item;
            }
        }

        private void CollectDetachments(int player, int source, int index, DuelAbility a, List<Activation> result)
        {
            if (a.steps[0] is RuleAction { kind: RuleKind.ShuffleTargets })
            {
                var costs = new List<int>();
                var targets = new List<int>();
                for (int i = 0; i < Count; i++)
                {
                    if (CostAllowed(a, player, source, i)) costs.Add(i);
                    if (Matches(a.target, player, source, i, true)) targets.Add(i);
                }
                int max = System.Math.Min(costs.Count, targets.Count);
                // Single-target offers are already collected by the standard path.
                for (int length = 2; length <= max; length++)
                {
                    var paid = new int[length];
                    var picked = new int[length];
                    void Select(int from, int depth, bool selectingCosts)
                    {
                        if (depth == length)
                        {
                            if (selectingCosts) Select(0, 0, false);
                            else result.Add(new Activation(source, index, -1, -1, 0,
                                costs: (int[])paid.Clone(), targets: (int[])picked.Clone()));
                            return;
                        }
                        var pool = selectingCosts ? costs : targets;
                        for (int i = from; i <= pool.Count - (length - depth); i++)
                        {
                            (selectingCosts ? paid : picked)[depth] = pool[i];
                            Select(i + 1, depth + 1, selectingCosts);
                        }
                    }
                    Select(0, 0, true);
                }
                return;
            }
            var group = new int[a.detach];
            void Search(int from, int depth)
            {
                if (depth == group.Length)
                {
                    if (TargetAllowed(a, player, source, -1, group[0]))
                        result.Add(new Activation(source, index, -1, -1, 0, costs: (int[])group.Clone()));
                    return;
                }
                for (int i = from; i < Count; i++)
                    if (CostAllowed(a, player, source, i))
                    {
                        group[depth] = i;
                        Search(i + 1, depth + 1);
                    }
            }
            Search(0, 0);
        }

        private bool OverlayCosts(DuelAbility a, int source, int player, ref int cost, ref int target,
            ref IReadOnlyList<int> costs, IReadOnlyList<int> targets, out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (costs == null)
            {
                if (a.detach != 1 || !CostAllowed(a, player, source, cost)) return false;
                costs = new[] { cost };
            }
            else if (cost != -1 || costs.Count == 0) return false;
            bool shuffle = a.steps[0] is RuleAction { kind: RuleKind.ShuffleTargets };
            if (!shuffle && (targets != null || costs.Count != a.detach)) return false;
            if (shuffle)
            {
                if (targets != null && target != -1) return false;
                targets ??= new[] { target };
                if (targets.Count != costs.Count) return false;
                selected = new int[targets.Count];
                versions = new int[targets.Count];
            }
            for (int i = 0; i < costs.Count; i++)
            {
                if (!CostAllowed(a, player, source, costs[i])) return false;
                for (int k = 0; k < i; k++)
                    if (costs[k] == costs[i] || shuffle && targets[k] == targets[i]) return false;
                if (!shuffle) continue;
                if (!Matches(a.target, player, source, targets[i], true)) return false;
                selected[i] = targets[i];
                versions[i] = cards[targets[i]].revision;
            }
            cost = costs[0];
            if (shuffle) target = selected[0];
            return true;
        }

        private bool OverlayChoiceAllowed(Link link, OverlayChoice kind, int slot)
        {
            if (kind == OverlayChoice.Tribute)
            {
                if (!IsXyz(slot) || !CanMove(slot, CardZone.Graveyard, MoveReason.Tribute)) return false;
                if (resolving) return true;
                for (int i = 0; i < Count; i++)
                    if (i != slot && i != link.source && CanSilence(i)) return true;
                return false;
            }
            return StillHere(link.source, link.sourceVersion) || kind == OverlayChoice.Photon &&
                SpecialCandidate(link.player, slot);
        }

        internal bool ResolveOverlay(int player, int source, int slot, OverlayChoice kind)
        {
            if (kind == OverlayChoice.Tribute)
            {
                if (!Move(slot, CardZone.Graveyard, MoveReason.Tribute)) return false;
                for (int i = 0; i < Count; i++)
                    if (i != source && CanSilence(i)) Modify(i, source, turnSilence);
                return true;
            }
            bool fromDeck = Zone(slot) == CardZone.Deck;
            if (!Move(slot, CardZone.Attached, MoveReason.Move, parent: source)) return false;
            if (fromDeck) Shuffle(player);
            return true;
        }

        private bool ShuffleTargets(Link link)
        {
            int shuffled = 0;
            for (int i = 0; i < link.targets.Length; i++)
            {
                int slot = link.targets[i];
                if (StillHere(slot, link.versions[i]) && Move(slot, CardZone.Deck, MoveReason.Move) &&
                    Zone(slot) == CardZone.Deck) shuffled |= 1 << Owner(slot);
            }
            if ((shuffled & 1) != 0) Shuffle(0);
            if ((shuffled & 2) != 0) Shuffle(1);
            return true;
        }

        private bool ClearOtherCards(Link link)
        {
            for (int i = 0; i < Count; i++)
                if ((i != link.source || !StillHere(i, link.sourceVersion)) && Field(Zone(i)))
                    Move(i, CardZone.Graveyard, MoveReason.Move);
            return true;
        }
        private const int PsychicEnd = 60465049;

        internal bool PlaceContinuousTrap(int slot)
        {
            if (!HasBackRowSpace(Owner(slot)) || !Move(slot, CardZone.BackRow, MoveReason.Move, Owner(slot)))
                return false;
            var c = cards[slot];
            c.continuousTrap = true;
            cards[slot] = c;
            return true;
        }

        private void ShieldSynchro(int slot)
        {
            var c = cards[slot];
            c.synchroShieldTurn = Turn;
            cards[slot] = c;
        }

        internal bool CallShieldedSynchro(int player, int slot)
        {
            if (!Move(slot, CardZone.Monster, MoveReason.Summon, player, procedure: true)) return false;
            ShieldSynchro(slot);
            return true;
        }

        private bool CanStartShieldedSynchro(int player, int slot)
        {
            if (cards[slot].card.recipe?.kind != MaterialKind.Synchro ||
                cards[slot].card.supportRules?.effectOnlyFromExtra == true ||
                !CanSpecial(player, cards[slot].card, CardZone.ExtraDeck) || Placement(player, true, false) < 0)
                return false;
            // The first summon still resolves if a response removed all follow-up materials.
            if (resolving) return true;
            var preview = Fork();
            if (!preview.CallShieldedSynchro(player, slot)) return false;
            for (int i = 0; i < Count; i++)
                if (i != slot && Zone(i) == CardZone.ExtraDeck && Controller(i) == player &&
                    preview.HasFusionGroup(player, i, false, synchro: true)) return true;
            return false;
        }

        private bool CanReviveAfterReturn(int player, int source, int target)
        {
            return EligibleSpecialSummon(player, target) &&
                (MonsterPosition(source) < 5 || Placement(player, false, false) >= 0);
        }

        private bool WouldDestroyField(Link top)
        {
            foreach (var step in top.ability.steps)
            {
                if (step is StrikerAction { kind: StrikerKind.DestroyOpponent } && BattleParticipant(top.source) &&
                    BattleParticipant(top.source == attacking ? defending : attacking)) return true;
                if (step is ZoneAction { reason: MoveReason.Destroy } move)
                {
                    if (move.use == Use.Choose) continue; // No card is committed yet.
                    int slot = ResolveSlot(top, move, -1);
                    if (Has(slot) && Field(Zone(slot))) return true;
                }
                if (chain.Count < 2) continue;
                var prior = chain[chain.Count - 2];
                if (StillHere(prior.source, prior.sourceVersion) && Field(Zone(prior.source)) &&
                    (step is RuleAction { kind: RuleKind.DestroyFieldSource } ||
                     step is NegateAction { destroy: true } && !prior.ability.play)) return true;
            }
            return false;
        }

        private void AfterNegation(Link reply, int destroyed, bool revive, bool gain, int fixedGain = 0)
        {
            var c = cards[reply.source];
            if (revive && c.zone == CardZone.Graveyard && c.revision == reply.sourceVersion + 1)
            {
                c.revivalTurn = Turn;
                cards[reply.source] = c;
            }
            if ((gain || fixedGain > 0) && c.revision == reply.sourceVersion && c.zone == CardZone.Monster && c.up)
                Modify(reply.source, reply.source, new ModifyAction {
                    change = Change.Attack, duration = Duration.UntilLeaves,
                    amount = gain ? cards[destroyed].originalAttack : fixedGain });
        }

        private bool BoostTeam(int player, int source, int amount)
        {
            var boost = new ModifyAction { change = Change.Attack, duration = Duration.UntilLeaves, amount = amount };
            bool success = false;
            for (int i = 0; i < Count; i++)
                if (Zone(i) == CardZone.Monster && Controller(i) == player && cards[i].up)
                    success |= Modify(i, source, boost);
            return success;
        }

        private bool SynchroImmune(int slot, int source)
        {
            if (!Has(source) || Zone(slot) != CardZone.Monster || !cards[slot].up ||
                Controller(slot) == Controller(source)) return false;
            var c = cards[slot];
            return c.synchroShieldTurn == Turn || SevenNames(slot) || c.card.id == PsychicEnd && c.procedure &&
                !(resolving && chain.Count > 0 && chain[chain.Count - 1].ability.delayedSearch) &&
                life[c.player] <= life[1 - c.player] && !HasChange(slot, Change.Silence);
        }

    }
}
