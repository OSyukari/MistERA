using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    public readonly struct SummonOffer
    {
        public readonly int slot;
        public readonly bool normal;
        public readonly int[] materials;
        internal SummonOffer(int slot, bool normal, int[] materials)
        {
            this.slot = slot;
            this.normal = normal;
            this.materials = materials;
        }
    }

    public enum RuleKind { None, Restrict, SendOthers, BattleLoss, StopAttack, Remain, PairBoost }

    [Serializable]
    public sealed class RuleAction : DuelAction
    {
        public RuleKind kind;
        public CardFilter allow;
        public int amount;
        public bool extraOnly, whileSource;
        internal override void Validate(DuelAbility a, List<Card> data, Dictionary<int, Card> index)
        {
            if (kind == RuleKind.None || (kind == RuleKind.Restrict || kind == RuleKind.PairBoost) != (allow != null) ||
                kind == RuleKind.PairBoost && amount == 0 ||
                ((kind == RuleKind.BattleLoss || kind == RuleKind.SendOthers) && a.target == null))
                throw new JsonSerializationException("Invalid rule " + a.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ApplyRule(this, player, source);
    }

    [Serializable]
    public sealed class LinkWithTargetAction : CardAction
    {
        internal override void Validate(DuelAbility a, List<Card> data, Dictionary<int, Card> index)
        {
            base.Validate(a, data, index);
            if (use != Use.Choose || choice.zone != CardZone.ExtraDeck || a.target == null)
                throw new JsonSerializationException("Targeted Link requires a target and an Extra Deck choice.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.LinkPair(slot);
    }

    public sealed partial class DuelState
    {
        private int stamp;
        private bool normalUsed;
        private uint randomState = 137;
        private readonly List<(int player, int source, int revision, RuleAction rule)> restrictions =
            new List<(int, int, int, RuleAction)>();
        private readonly HashSet<(int, int)> specialUsed = new HashSet<(int, int)>();
        private readonly HashSet<(int, int)> procedureUsed = new HashSet<(int, int)>();
        private IReadOnlyList<int> groupChoice;

        private int RandomIndex(int count)
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return (int)(randomState % (uint)count);
        }

        private void Shuffle(int player)
        {
            var indices = new List<int>();
            for (int i = 0; i < deck.Count; i++) if (Controller(deck[i]) == player) indices.Add(i);
            for (int i = indices.Count - 1; i > 0; i--)
            {
                int j = indices[RandomIndex(i + 1)], k = indices[i];
                (deck[j], deck[k]) = (deck[k], deck[j]);
            }
        }

        // Deck construction stays independent of card names and file paths.
        public void AddDeck(int player, uint seed, int openingHand = 0)
        {
            if ((uint)player > 1 || chain.Count != 0 || Turn != 1 || stamp != 0)
                throw new InvalidOperationException("Deck setup must precede play.");
            int available = 0;
            foreach (var card in catalog.data) if (card.recipe == null) available += card.copies;
            if (openingHand < 0 || openingHand > available) throw new ArgumentOutOfRangeException(nameof(openingHand));
            foreach (var c in cards) if (c.owner == player) throw new InvalidOperationException("Player already set up.");
            randomState = seed == 0 ? 137 : seed;
            foreach (var card in catalog.data)
                for (int i = 0; i < card.copies; i++)
                    Add(card.id, player, card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
            Shuffle(player);
            for (int i = 0; i < deck.Count && openingHand > 0;)
            {
                int slot = deck[i];
                if (Controller(slot) != player) { i++; continue; }
                var c = cards[slot];
                c.zone = CardZone.Hand;
                cards[slot] = c;
                deck.RemoveAt(i);
                openingHand--;
            }
        }

        private bool HasCards(int player, CardZone zone = CardZone.None)
        {
            foreach (var card in cards)
                if (card.player == player && (zone == CardZone.None ? Field(card.zone) : card.zone == zone)) return true;
            return false;
        }

        private bool CanOpen(int player, int slot) => !Finished && ActivePlayer == player &&
            CurrentPhase == Phase.Main && chain.Count == 0 && Has(slot) &&
            Controller(slot) == player && Zone(slot) == CardZone.Hand;

        public bool TrySet(int player, int slot)
        {
            if (!CanOpen(player, slot) || !HasBackRowSpace(player) ||
                (cards[slot].card.type != "Spell Card" && cards[slot].card.type != "Trap Card")) return false;
            events.Clear();
            return Move(slot, CardZone.BackRow, MoveReason.Set);
        }

        private int TributeCount(int slot) => cards[slot].card.level < 5 ? 0 : cards[slot].card.level < 7 ? 1 : 2;
        public int MonsterPosition(int slot) => Zone(slot) == CardZone.Monster ? cards[slot].position : -1;

        // Main columns 0..4 use the same physical perspective as back rows. 5 and 6 are shared.
        // Remove the entire material group before checking which arrows remain.
        private int Placement(int player, bool extra, bool link, IReadOnlyList<int> leaving = null, int requested = -1)
        {
            if (requested < -1 || requested > 6) return -1;
            // Arrows constrain summons from the Extra Deck only. Returns and revivals use main zones.
            link &= extra;
            int occupied = 0, pointed = 0;
            bool ownsExtra = false;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.zone != CardZone.Monster) continue;
                bool leaves = false;
                if (leaving != null)
                    for (int j = 0; j < leaving.Count; j++) if (leaving[j] == i) { leaves = true; break; }
                if (leaves) continue;
                bool shared = c.position >= 5;
                if (shared || player == c.player) occupied |= 1 << c.position;
                if (shared && player == c.player) ownsExtra = true;
                if (!link || !c.up || !shared && player != c.player) continue;
                int arrows = c.card.linkMarkers;
                int origin = shared ? (c.position == 5 ? 1 : 3) : c.position;
                int offset = shared ? (player == c.player ? 0 : 6) : 3;
                for (int d = -1; d <= 1; d++)
                {
                    int column = origin + (c.player == 0 ? d : -d);
                    if ((uint)column < 5 && (arrows & (1 << (offset + d + 1))) != 0) pointed |= 1 << column;
                }
            }
            int free = ~occupied & ((link ? pointed : 31) | (extra && !ownsExtra ? 96 : 0));
            if (requested >= 0) return (free & (1 << requested)) == 0 ? -1 : requested;
            if (link && (free & 96) != 0) return (free & 32) != 0 ? 5 : 6;
            for (int i = 0; i < 7; i++) if ((free & (1 << i)) != 0) return i;
            return -1;
        }

        public bool CanNormalSummon(int player, int slot)
        {
            if (!CanOpen(player, slot) || normalUsed || !cards[slot].card.type.Contains("Monster") ||
                cards[slot].card.level <= 0 || cards[slot].card.recipe != null) return false;
            int needed = TributeCount(slot);
            if (needed == 0 && Placement(player, false, false) < 0) return false;
            foreach (var c in cards) if (c.zone == CardZone.Monster && c.player == player) needed--;
            return needed <= 0;
        }

        public bool TryNormalSummon(int player, int slot, IReadOnlyList<int> tributes = null)
        {
            if (!CanNormalSummon(player, slot) || TributeCount(slot) != (tributes?.Count ?? 0)) return false;
            for (int i = 0; i < TributeCount(slot); i++)
                if (!Has(tributes[i]) || Controller(tributes[i]) != player || Zone(tributes[i]) != CardZone.Monster ||
                    i == 1 && tributes[0] == tributes[1]) return false;
            if (Placement(player, false, false, tributes) < 0) return false;
            events.Clear();
            for (int i = 0; i < TributeCount(slot); i++)
                Move(tributes[i], CardZone.Graveyard, MoveReason.Tribute);
            normalUsed = true;
            return Move(slot, CardZone.Monster, MoveReason.Normal);
        }

        // Enumerate complete groups from the current position. No combinations are cached across branches.
        public void CollectSummons(int player, List<SummonOffer> result)
        {
            result.Clear();
            var slots = new List<int>();
            var definitions = new List<Card>();
            for (int s = 0; s < Count; s++)
            {
                bool normal = CanNormalSummon(player, s);
                if (!normal && !CanStartSummon(player, s) && !PendingFusion(player, s)) continue;
                var recipe = cards[s].card.recipe;
                int min = normal ? TributeCount(s) : recipe.min;
                int max = normal ? min : recipe.max;
                bool recycle = PendingChoice && chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step]
                    is FusionAction { recycleGrave: true };
                Search(0);
                void Search(int start)
                {
                    if (slots.Count >= min && (normal ? Placement(player, false, false, slots) >= 0 :
                        recipe.Matches(definitions) && Placement(player, true, recipe.kind == MaterialKind.Link, slots) >= 0))
                        result.Add(new SummonOffer(s, normal, slots.ToArray()));
                    if (slots.Count == max) return;
                    for (int k = start; k < Count; k++)
                    {
                        if (normal ? Controller(k) != player || Zone(k) != CardZone.Monster :
                            !MaterialValid(player, s, k, recipe, recycle)) continue;
                        slots.Add(k);
                        definitions.Add(cards[k].card);
                        Search(k + 1);
                        slots.RemoveAt(slots.Count - 1);
                        definitions.RemoveAt(definitions.Count - 1);
                    }
                }
            }
        }

        private bool CanSpecial(int player, Card card, CardZone from)
        {
            if (card.onceSpecial && specialUsed.Contains((player, card.id))) return false;
            foreach (var r in restrictions)
            {
                if (r.player != player || r.rule.extraOnly && from != CardZone.ExtraDeck) continue;
                if (r.rule.whileSource && (!StillHere(r.source, r.revision) ||
                    Zone(r.source) != CardZone.Monster || !cards[r.source].up)) continue;
                if (!r.rule.allow.Matches(card)) return false;
            }
            return true;
        }

        private bool SpecialCandidate(int player, int slot)
        {
            var c = cards[slot];
            return (c.card.recipe == null || c.proper) && CanSpecial(player, c.card, c.zone) &&
                Placement(player, false, false) >= 0;
        }

        private bool LinkPairValid(Link link, int summon)
        {
            if (!StillHere(link.source, link.sourceVersion) || !StillHere(link.target, link.targetVersion) ||
                Zone(link.source) != CardZone.Monster || Zone(link.target) != CardZone.Monster ||
                !cards[link.target].up || Controller(link.target) == link.player) return false;
            var card = cards[summon].card;
            return card.recipe?.kind == MaterialKind.Link && CanSpecial(link.player, card, CardZone.ExtraDeck) &&
                !procedureUsed.Contains((link.player, card.id)) &&
                card.recipe.Matches(new[] { cards[link.source].card, cards[link.target].card }) &&
                Placement(link.player, true, true, new[] { link.source, link.target }) >= 0;
        }

        internal bool LinkPair(int summon)
        {
            var link = chain[chain.Count - 1];
            if (!LinkPairValid(link, summon)) return false;
            Move(link.source, CardZone.Graveyard, MoveReason.Move);
            Move(link.target, CardZone.Graveyard, MoveReason.Move);
            return Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, extraMaterial: true);
        }

        private bool HasOtherBoost(Link link, RuleAction rule)
        {
            for (int i = 0; i < Count; i++)
                if (i != link.source && Controller(i) == link.player && Zone(i) == CardZone.Monster &&
                    cards[i].up && rule.allow.Matches(cards[i].card)) return true;
            return false;
        }

        internal bool ApplyRule(RuleAction rule, int player, int source)
        {
            var link = chain[chain.Count - 1];
            switch (rule.kind)
            {
                case RuleKind.Restrict:
                    restrictions.Add((player, source, cards[source].revision, rule));
                    return true;
                case RuleKind.SendOthers:
                    if (!StillHere(link.target, link.targetVersion)) return false;
                    for (int i = 0; i < Count; i++)
                        if (i != link.target && Field(Zone(i))) Move(i, CardZone.Graveyard, MoveReason.Move);
                    return true;
                case RuleKind.StopAttack: return NegateAttack();
                case RuleKind.BattleLoss:
                    return StillHere(link.target, link.targetVersion) &&
                        Modify(link.target, source, new ModifyAction { change = Change.Attack,
                            amount = -link.eventAmount, duration = Duration.UntilLeaves });
                case RuleKind.PairBoost:
                    if (!StillHere(source, link.sourceVersion)) return false;
                    for (int i = 0; i < Count; i++)
                        if (i != source && Controller(i) == player && Zone(i) == CardZone.Monster &&
                            cards[i].up && rule.allow.Matches(cards[i].card))
                        {
                            var boost = new ModifyAction { change = Change.Attack, amount = rule.amount };
                            return Modify(i, source, boost) && Modify(source, source, boost);
                        }
                    return false;
                case RuleKind.Remain: return true;
                default: return false;
            }
        }

        private static bool Includes(DuelAbility ability, ResponseKind category)
        {
            if (category == ResponseKind.Any) return true;
            foreach (var step in ability.steps)
            {
                bool summon = step is ZoneAction { reason: MoveReason.Summon } ||
                    step is FusionAction || step is TributeTokenAction;
                if (category == ResponseKind.SpecialSummon && summon) return true;
                if (category != ResponseKind.DeckAccess) continue;
                if (step is DrawAction || step is ExchangeAction) return true;
                if (step is ZoneAction move && move.choice != null && move.choice.Includes(CardZone.Deck) &&
                    (summon || move.to == CardZone.Graveyard || move.to == CardZone.Hand)) return true;
            }
            return false;
        }

        private bool Exists(CardQuery query, int player, int source)
        {
            for (int i = 0; i < Count; i++) if (Matches(query, player, source, i, false)) return true;
            return false;
        }

        private bool Meets(int player, int source, DuelAbility a)
        {
            var c = cards[source];
            if (a.opponentTurn && ActivePlayer == player || a.emptyField && HasCards(player) ||
                a.requireFaceUp && !c.up || a.requireProcedure && !c.procedure ||
                a.requireExtraMaterial && !c.extraMaterial || a.requireEquip && EquippedRating(source) <= 0 ||
                a.opponentSummons > SummonCount(1 - player) ||
                a.requiresAlso != null && !Exists(a.requiresAlso, player, source) ||
                a.absent != null && Exists(a.absent, player, source) || !WatchAvailable(player, a)) return false;
            if (a.play && (c.zone == CardZone.Hand ? !HasBackRowSpace(player) :
                c.up || c.card.type == "Trap Card" && c.setTurn == Turn)) return false;
            if (a.selfBanish && !CanMove(source, CardZone.Banished, MoveReason.Banish)) return false;
            if (a.timing == Timing.Response)
            {
                var top = chain[chain.Count - 1];
                if (a.opponentResponse && top.player == player || !Includes(top.ability, a.response)) return false;
                if (a.priorTag != null && (chain.Count < 2 || chain[chain.Count - 2].player != player ||
                    cards[chain[chain.Count - 2].source].card.tags?.Contains(a.priorTag) != true)) return false;
            }
            foreach (var step in a.steps)
                if (step is EquipAction && !HasBackRowSpace(player) ||
                    step is ZoneAction { use: Use.Source, reason: MoveReason.Summon } && !SpecialCandidate(player, source))
                    return false;
            return true;
        }
    }
}
