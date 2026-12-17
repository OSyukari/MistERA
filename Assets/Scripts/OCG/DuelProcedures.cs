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
        internal readonly FusionPool pool;
        internal SummonOffer(int slot, bool normal, int[] materials, FusionPool pool = null)
        {
            this.slot = slot;
            this.normal = normal;
            this.materials = materials;
            this.pool = pool;
        }
    }

    // Compact representation of the legal groups for an open-ended Fusion:
    // a legal pair plus any number of distinct, eligible additional partners.
    // Contains only slot numbers, never the duel state or concealed identities.
    internal sealed class FusionPool
    {
        readonly List<int[]> pairs = new List<int[]>();
        readonly HashSet<int> partners = new HashSet<int>();
        internal readonly List<int> options = new List<int>();
        internal int Maximum { get; private set; }

        internal FusionPool(DuelState state, MaterialRole partner, List<int> eligible,
            List<SummonOffer> offers, int start, int maximum)
        {
            for (int i = start; i < offers.Count; i++) pairs.Add(offers[i].materials);
            foreach (int slot in eligible)
                if (state.RoleAllowed(partner, slot) &&
                    partner.Matches(state.EraCard(slot), state.IsTuner(slot), state.EraGender(slot), true))
                    partners.Add(slot);
            foreach (var pair in pairs)
            {
                int count = partners.Count;
                if (!partners.Contains(pair[0])) count++;
                if (!partners.Contains(pair[1])) count++;
                Maximum = Math.Max(Maximum, Math.Min(maximum, count));
            }
            foreach (int slot in eligible)
                if (Fits(Array.Empty<int>(), slot)) options.Add(slot);
        }

        internal bool Fits(IReadOnlyList<int> selected, int add = -1)
        {
            if (selected == null) return false;
            int count = selected.Count + (add >= 0 ? 1 : 0);
            if (count > Maximum) return false;
            // Only the fixed material can be outside the repeatable role.
            int fixedSlot = -1;
            for (int i = 0; i < count; i++)
            {
                int slot = i == selected.Count ? add : selected[i];
                if (slot < 0) return false;
                for (int j = 0; j < i; j++) if (selected[j] == slot) return false;
                if (partners.Contains(slot)) continue;
                if (fixedSlot >= 0) return false;
                fixedSlot = slot;
            }
            foreach (var pair in pairs)
            {
                if (fixedSlot >= 0 && pair[0] != fixedSlot && pair[1] != fixedSlot) continue;
                bool first = pair[0] == add, second = pair[1] == add;
                for (int i = 0; i < selected.Count && !(first && second); i++)
                {
                    first |= selected[i] == pair[0];
                    second |= selected[i] == pair[1];
                }
                if (first && second || add >= 0 && count + (first ? 0 : 1) + (second ? 0 : 1) <= Maximum)
                    return true;
            }
            return false;
        }
    }

    public enum RuleKind { None, Restrict, SendOthers, BattleLoss, StopAttack, Remain, PairBoost,
        DestroyFieldSource, BlockDeckToHand, BoostTeam, BanishSource, LifeGapBoost, ScheduleSearch, SilenceOpponents,
        ClearOthers, ShuffleTargets, BoostXyz, CrystalBoost, Berserker,
        Pittore, Patronus, Scroll, Verre, Binder, Silvera, GrantTuner, Poplar, Gwc, ForestLock,
        DoubleAndAttackPerMaterial }

    [Serializable]
    public sealed class RuleAction : DuelAction
    {
        public RuleKind kind;
        public CardFilter allow;
        public List<MaterialKind> allowKinds;
        public int amount;
        // blockAll forbids every Special Summon. includeNormal also forbids
        // Normal Summons and is registered when the ability is activated.
        public bool extraOnly, deckOrExtra, throughNextTurn, whileSource, blockAll, includeNormal, opponent;
        internal override void Validate(DuelAbility a, List<Card> data, Dictionary<int, Card> index)
        {
            if (kind == RuleKind.None || (kind == RuleKind.Restrict ? allow == null && !blockAll :
                    (kind == RuleKind.PairBoost) != (allow != null)) ||
                (includeNormal || opponent) && kind != RuleKind.Restrict ||
                blockAll && (kind != RuleKind.Restrict || deckOrExtra || allowKinds != null) ||
                (kind == RuleKind.DestroyFieldSource || kind == RuleKind.BanishSource) && a.timing != Timing.Response ||
                kind == RuleKind.BlockDeckToHand && a.on != DuelEvent.Added ||
                kind == RuleKind.ShuffleTargets && (a.detach != 1 || a.target == null) ||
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
        private readonly List<(int player, int source, int revision, int expires, RuleAction rule)> restrictions =
            new List<(int, int, int, int, RuleAction)>();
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
        public void AddDeck(int player, uint seed, int openingHand = 0) =>
            AddDeck(catalog, player, seed, openingHand);

        internal void AddDeck(CardsDB selected, int player, uint seed, int openingHand)
        {
            if ((uint)player > 1 || chain.Count != 0 || Turn != 1 || stamp != 0)
                throw new InvalidOperationException("Deck setup must precede play.");
            int available = 0;
            foreach (var card in selected.data) if (card.recipe == null) available += card.copies;
            if (openingHand < 0 || openingHand > available) throw new ArgumentOutOfRangeException(nameof(openingHand));
            foreach (var c in cards) if (c.owner == player) throw new InvalidOperationException("Player already set up.");
            randomState = seed == 0 ? 137 : seed;
            foreach (var card in selected.data)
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
            if (!CanOpen(player, slot) || !CanPlaceSpellTrap(player, slot) ||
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
            int occupied = DisabledZones(player), pointed = 0;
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
            if (!CanOpen(player, slot) || normalUsed || !BlueArchiveCanNormal(player) || !cards[slot].card.type.Contains("Monster") ||
                cards[slot].card.level <= 0 || cards[slot].card.recipe != null || cards[slot].card.specialOnly ||
                NormalSummonLocked(player)) return false;
            int needed = TributeCount(slot);
            if (needed == 0 && Placement(player, false, false) < 0) return false;
            foreach (var c in cards) if (c.zone == CardZone.Monster && c.player == player && c.crownedTurn != Turn &&
                !c.card.noTribute) needed--;
            return needed <= 0;
        }

        public bool TryNormalSummon(int player, int slot, IReadOnlyList<int> tributes = null, int position = -1)
        {
            if (!CanNormalSummon(player, slot) || TributeCount(slot) != (tributes?.Count ?? 0)) return false;
            for (int i = 0; i < TributeCount(slot); i++)
                if (!Has(tributes[i]) || Controller(tributes[i]) != player || Zone(tributes[i]) != CardZone.Monster ||
                    Crowned(tributes[i]) ||
                    i == 1 && tributes[0] == tributes[1]) return false;
            int destination = Placement(player, false, false, tributes, position);
            if (destination < 0) return false;
            events.Clear();
            for (int i = 0; i < TributeCount(slot); i++)
                Move(tributes[i], CardZone.Graveyard, MoveReason.Tribute);
            normalUsed = true;
            return Move(slot, CardZone.Monster, MoveReason.Normal, position: destination);
        }

        // Enumerate complete groups from the current position. No combinations are cached across branches.
        public void CollectSummons(int player, List<SummonOffer> result)
        {
            result.Clear();
            var slots = new List<int>();
            var eligible = new List<int>();
            var definitions = new List<Card>();
            if (hasEra) CollectGoblinProcedures(player,result);
            CollectBlueArchiveProcedures(player, result);
            for (int s = 0; s < Count; s++)
            {
                if (CanStartVidolium(player, s))
                {
                    CollectVidolium(player, s, result);
                    continue;
                }
                bool normal = CanNormalSummon(player, s);
                if (!normal && !CanStartSummon(player, s) && !PendingFusion(player, s)) continue;
                if (!normal && chain.Count == 0 && MachineFusion(s))
                {
                    CollectMachineContacts(player, s, result);
                    continue;
                }
                var recipe = cards[s].card.recipe;
                if (!normal && recipe.kind == MaterialKind.Xyz && chain.Count == 0)
                    for (int i = 0; i < Count; i++)
                        if (CanOverlay(player, s, i)) result.Add(new SummonOffer(s, false, new[] { i }));
                int min = normal ? TributeCount(s) : recipe.min;
                int max = normal ? min : recipe.max;
                var fusion = PendingFusionAction;
                if (fusion != null && fusion.maxMaterials > 0) max = Math.Min(max, fusion.maxMaterials);
                if (min > max) continue;
                bool recycle = fusion != null && fusion.recycleGrave;
                bool banish = fusion != null && fusion.banishMaterials;
                bool useDeck = fusion != null && fusion.useDeck;
                bool recycleFB = fusion != null && fusion.recycleFieldBanished;
                // Individual eligibility is independent of the partial group.
                // Keep ascending slot order and check group constraints below.
                eligible.Clear();
                if (max > 0)
                    for (int k = 0; k < Count; k++)
                    {
                        if (normal ? Controller(k) != player || Zone(k) != CardZone.Monster || Crowned(k) || cards[k].card.noTribute :
                            !MaterialValid(player, s, k, recipe, recycle, banish, useDeck, recycleFB)) continue;
                        eligible.Add(k);
                    }
                if (eligible.Count < min) continue;
                // Preserve all small offers. For a large open recipe enumerate only
                // the legal base pairs, never the power set of eligible Dragons.
                if (!normal && recipe.repeatPartners)
                    max = fusion != null && fusion.maxMaterials > 0 ?
                        Math.Min(eligible.Count, fusion.maxMaterials) : eligible.Count;
                int firstOffer = result.Count;
                bool incremental = !normal && recipe.repeatPartners && max > 8;
                Search(0);
                if (incremental && result.Count > firstOffer)
                {
                    var pool = new FusionPool(this, recipe.roles[1], eligible, result, firstOffer, max);
                    var representative = result[firstOffer];
                    result.RemoveRange(firstOffer, result.Count - firstOffer);
                    result.Add(new SummonOffer(s, false, representative.materials, pool));
                }
                void Search(int start)
                {
                    if (!normal && !recipe.CheckOutsideHand(this, slots)) return;
                    if (slots.Count >= min && (normal ? Placement(player, false, false, slots) >= 0 :
                        recipe.Matches(definitions, this, slots) && BlueArchiveRecipeGroupValid(s, slots) &&
                        CanSpecial(player, cards[s].card, CardZone.ExtraDeck, slots) &&
                        Placement(player, true, recipe.kind == MaterialKind.Link, slots) >= 0))
                        result.Add(new SummonOffer(s, normal, slots.ToArray()));
                    if (slots.Count == max || incremental && slots.Count == min) return;
                    for (int index = start; index < eligible.Count; index++)
                    {
                        int k = eligible[index];
                        slots.Add(k);
                        definitions.Add(cards[k].card);
                        Search(index + 1);
                        slots.RemoveAt(slots.Count - 1);
                        definitions.RemoveAt(definitions.Count - 1);
                    }
                }
            }
        }

        private bool CanSpecial(int player, Card card, CardZone from, IReadOnlyList<int> leaving = null,
            bool ignoreUnique = false)
        {
            if (from == CardZone.ExtraDeck && DogmaLocked(player)) return false;
            if (!AllowsSpecialFrom(player, card, from, leaving, ignoreUnique) || !BlueArchiveCanSpecial(player, card, from)) return false;
            if (from == CardZone.ExtraDeck && card.attribute == CardAttribute.DARK && (forestLock & (1 << player)) != 0) return false;
            if (from != CardZone.ExtraDeck && (card.id == 75147529 || card.id == 98462037)) return false;
            if (from == CardZone.ExtraDeck && card.recipe?.kind != MaterialKind.Synchro &&
                CenterEffect(player, ElfnotePatron, CardZone.Monster)) return false;
            if (card.id == CrimsonLubellion && ControlsCardId(player, CrimsonLubellion)) return false;
            if (card.onceSpecial && specialUsed.Contains((player, card.id))) return false;
            foreach (var r in restrictions)
            {
                if (r.player != player || r.rule.extraOnly && from != CardZone.ExtraDeck ||
                    r.rule.deckOrExtra && from != CardZone.Deck && from != CardZone.ExtraDeck) continue;
                if (r.rule.whileSource && (!StillHere(r.source, r.revision) ||
                    Zone(r.source) != CardZone.Monster || !cards[r.source].up)) continue;
                // A lock paid at activation never forbids the summon of the effect that paid it.
                if (ResolvingRestriction(r)) continue;
                if (r.rule.blockAll || !r.rule.allow.Matches(card) ||
                    r.rule.allowKinds != null && !r.rule.allowKinds.Contains(card.recipe?.kind ?? MaterialKind.None)) return false;
            }
            return true;
        }

        private bool ResolvingRestriction((int player, int source, int revision, int expires, RuleAction rule) r)
        {
            if (!resolving || chain.Count == 0) return false;
            var top = chain[chain.Count - 1];
            return r.source == top.source && r.revision == top.sourceVersion && top.ability.steps.Contains(r.rule);
        }

        private bool NormalSummonLocked(int player)
        {
            for (int i = 0; i < restrictions.Count; i++)
                if (restrictions[i].player == player && restrictions[i].rule.includeNormal) return true;
            return false;
        }

        private bool SpecialCandidate(int player, int slot) => EligibleSpecialSummon(player, slot) &&
            Placement(player, false, false) >= 0;

        private bool EligibleSpecialSummon(int player, int slot)
        {
            var c = cards[slot];
            if (ToonProcedure(c.card.id) && !c.proper && c.zone is CardZone.Graveyard or CardZone.Banished)
                return false;
            if (c.card.ownEffectOnly || DogmaRitual(slot) && !c.proper) return false;
            return c.card.id != Vidolium && (c.card.recipe == null || c.proper) && CanSpecial(player, c.card, c.zone);
        }

        private bool LinkPairValid(Link link, int summon)
        {
            if (Crowned(link.source) || Crowned(link.target)) return false;
            if (!TriMaterialAllowed(link.player, link.source) || !TriMaterialAllowed(link.player, link.target)) return false;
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
                case RuleKind.DoubleAndAttackPerMaterial:
                    if (!StillHere(source, link.sourceVersion) || Zone(source) != CardZone.Monster ||
                        !FaceUp(source)) return false;
                    int materials = 0;
                    foreach (var material in cards)
                        if (material.zone == CardZone.Attached && material.parent == source) materials++;
                    if (!Modify(source, source, new ModifyAction { change = Change.Attack, amount = Attack(source) }))
                        return false;
                    return materials == 0 || Modify(source, source,
                        new ModifyAction { change = Change.ExtraAttacks, amount = materials });
                case RuleKind.ClearOthers: return ClearOtherCards(link);
                case RuleKind.CrystalBoost: return BoostCrystal(source);
                case RuleKind.Pittore:
                case RuleKind.Patronus:
                case RuleKind.Scroll:
                case RuleKind.Verre: return WitchRule(rule.kind, player, source);
                case RuleKind.Binder:
                case RuleKind.Gwc:
                case RuleKind.Silvera:
                case RuleKind.GrantTuner:
                case RuleKind.Poplar:
                case RuleKind.ForestLock: return ForestRule(rule.kind, player, source);
                case RuleKind.Berserker: return BerserkerReward(source);
                case RuleKind.ShuffleTargets: return ShuffleTargets(link);
                case RuleKind.BoostXyz:
                    boostedXyz |= 1 << player;
                    return true;
                case RuleKind.SilenceOpponents:
                    bool silenced = false;
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) == 1 - player && Zone(i) == CardZone.Monster && cards[i].up &&
                            Modify(i, source, turnSilence)) silenced = true;
                    return silenced;
                case RuleKind.ScheduleSearch:
                    var search = cards[source];
                    search.searchTurn = Turn;
                    search.searchPlayer = player;
                    cards[source] = search;
                    return true;
                case RuleKind.BoostTeam: return BoostTeam(player, source, rule.amount);
                case RuleKind.LifeGapBoost:
                    return StillHere(source, link.sourceVersion) && Modify(source, source, new ModifyAction {
                        change = Change.Attack, amount = Math.Abs(life[0] - life[1]), duration = Duration.UntilLeaves });
                case RuleKind.BanishSource:
                    var respondingTo = chain[chain.Count - 2];
                    return StillHere(respondingTo.source, respondingTo.sourceVersion) &&
                        Move(respondingTo.source, CardZone.Banished, MoveReason.Banish);
                case RuleKind.BlockDeckToHand:
                    deckToHandBlocked = true;
                    return true;
                case RuleKind.DestroyFieldSource:
                    var prior = chain[chain.Count - 2];
                    return StillHere(prior.source, prior.sourceVersion) &&
                        Move(prior.source, CardZone.Graveyard, MoveReason.Destroy);
                case RuleKind.Restrict:
                    restrictions.Add((rule.opponent ? 1 - player : player, source, cards[source].revision, rule.throughNextTurn ? Turn + 1 : Turn, rule));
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
            if (ability.copiedFrom > 0) return false;
            foreach (var step in ability.steps)
            {
                bool summon = step is ZoneAction { reason: MoveReason.Summon } ||
                    step is DogmaAction { kind: DogmaKind.SummonAndBanishTargets or DogmaKind.Ritual or DogmaKind.ChooseRecovery } ||
                    step is BrandedAction { kind: BrandedKind.Split or BrandedKind.Tribute or BrandedKind.SplitOrDefend or
                        BrandedKind.SummonToBothFields or BrandedKind.TokensPerCost or BrandedKind.SummonDefenseOrAdd or
                        BrandedKind.SummonOrAdd } ||
                    step is OverlayAction { kind: OverlayChoice.Photon } ||
                    step is StrikerAction { kind: StrikerKind.Deploy or StrikerKind.Linkage or StrikerKind.Link
                        or StrikerKind.Pair or StrikerKind.Shark or StrikerKind.Donate } ||
                    step is FusionAction || step is TributeTokenAction || step is TokenAction ||
                    step is ElfnoteAction { kind: ElfnoteKind.Patron or ElfnoteKind.Revive or ElfnoteKind.Call } ||
                    step is LabrynthAction { kind: LabrynthKind.CooclockRecover or LabrynthKind.ServantFollowUp or LabrynthKind.AriasDeploy };
                if (category == ResponseKind.SpecialSummon && summon) return true;
                if (category != ResponseKind.DeckAccess) continue;
                if (step is BrandedAction { kind: BrandedKind.SelectFromDeck }) return true;
                if (step is DogmaAction { kind: DogmaKind.SendForRevival or DogmaKind.SearchBySentAttack or DogmaKind.SearchFiltered } ||
                    step is DogmaAction { kind: DogmaKind.Ritual, choice: { also: { } zones } } && zones.Contains(CardZone.Deck)) return true;
                if (step is OverlayAction { kind: OverlayChoice.Photon }) return true;
                if (step is StrikerAction { kind: StrikerKind.Pair }) return true;
                if (step is TacticsAction { kind: Tactic.Thrust or Tactic.Branded or Tactic.Typhoon }) return true;
                if (step is ElfnoteAction { kind: ElfnoteKind.Patron }) return true;
                if (step is DrawAction || step is ExchangeAction ||
                    step is LabrynthAction { kind: LabrynthKind.ServantFollowUp }) return true;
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

        private bool Meets(int player, int source, DuelAbility a, bool capacity = false)
        {
            var c = cards[source];
            if (a.opponentControlsMoreMonsters)
            {
                int difference = 0;
                foreach (var monster in cards)
                    if (monster.zone == CardZone.Monster) difference += monster.player == player ? -1 : 1;
                if (difference <= 0) return false;
            }
            if (a.steps[0] is RuleAction { kind: RuleKind.CrystalBoost } && !CrystalBattle(source) ||
                a.steps[0] is RuleAction { kind: RuleKind.Berserker } && !BerserkerBattle(source)) return false;
            if (a.onceFaceUp && c.usedFaceUp || a.sentThisTurn && c.sentTurn != Turn ||
                a.notSentThisTurn && c.sentTurn == Turn ||
                a.detach > 0 && a.cost.attachedToSelf && !HasAttachments(source, a.detach) ||
                a.afterTributeNegate && c.revivalTurn != Turn) return false;
            if (a.opponentTurn && ActivePlayer == player || a.emptyField && HasCards(player) ||
                a.requireFaceUp && !c.up || a.requireProcedure && !c.procedure ||
                a.requireExtraMaterial && !c.extraMaterial || a.requireEquip && EquippedRating(source) <= 0 ||
                a.opponentSummons > SummonCount(1 - player) ||
                a.requiresAlso != null && !Exists(a.requiresAlso, player, source) ||
                a.absent != null && Exists(a.absent, player, source) || !WatchAvailable(player, a)) return false;
            if (a.requireAroused && !IsAroused(source)) return false;
            if (a.play && (c.zone == CardZone.Hand ? !CanPlaceSpellTrap(player, source) :
                c.up ||
                c.activateRequirement != null && !Exists(c.activateRequirement, player, source) ||
                c.card.type == "Trap Card" && c.setTurn == Turn && !a.allowSetTurn && !c.setTurnFree &&
                !(c.setTurnRequirement != null && Exists(c.setTurnRequirement, player, source)) &&
                !CanUseCooclock(player, source) && !BlueArchiveSetTurnAllowed(player, source))) return false;
            if (a.selfBanish && !CanMove(source, CardZone.Banished, MoveReason.Banish)) return false;
            if (a.selfTribute && !CanMove(source, CardZone.Graveyard, MoveReason.Tribute)) return false;
            if (a.selfToGrave && !CanMove(source, CardZone.Graveyard, MoveReason.Move)) return false;
            if (capacity && a.priorTag != null) return false;
            if (!capacity && a.timing == Timing.Response)
            {
                var top = chain[chain.Count - 1];
                if (a.opponentResponse && top.player == player) return false;
                if (c.card.id == ToonTerror && !top.ability.play && !top.wasSet &&
                    !cards[top.source].card.type.Contains("Monster")) return false;
                if (a.response == ResponseKind.FieldDestruction)
                {
                    if (!WouldDestroyField(top)) return false;
                }
                else if (a.response == ResponseKind.Monster)
                {
                    if (top.source == source || !cards[top.source].card.type.Contains("Monster") ||
                        top.ability.from == CardZone.BackRow ||
                        a.responseGender != null && !CardFilter.MatchesEraGender(a.responseGender, EraGender(top.source)))
                        return false;
                }
                else if (!Includes(top.ability, a.response)) return false;
                if (a.steps[0] is RuleAction { kind: RuleKind.BanishSource } &&
                    (!StillHere(top.source, top.sourceVersion) ||
                     !CanMove(top.source, CardZone.Banished, MoveReason.Banish))) return false;
                if (a.steps[0] is RuleAction { kind: RuleKind.DestroyFieldSource } &&
                    (top.ability.play || !StillHere(top.source, top.sourceVersion) ||
                     !CanMove(top.source, CardZone.Graveyard, MoveReason.Destroy))) return false;
                if (a.steps[0] is ZoneAction { temporaryPair: true })
                    foreach (var pending in chain)
                        if (pending.source == source && pending.sourceVersion == c.revision) return false;
                if (a.priorTag != null && (chain.Count < 2 || chain[chain.Count - 2].player != player ||
                    cards[chain[chain.Count - 2].source].card.tags?.Contains(a.priorTag) != true)) return false;
            }
            foreach (var step in a.steps)
                if (step is EquipAction && (c.card.id == ComicHandId
                        ? Placement(player, false, false) < 0 || c.zone != CardZone.BackRow && !HasBackRowSpace(player)
                        : !HasBackRowSpace(player)) ||
                    step is EquipMonsterAction && !HasBackRowSpace(player) ||
                    step is TemporaryAction { allFaceDownExtra: true } && !HasFaceDownExtraToBanish() ||
                    step is ZoneAction { use: Use.Source, reason: MoveReason.Summon } && a.payAs != MoveReason.Tribute &&
                        !a.properProcedure && !SpecialCandidate(player, source) ||
                    step is TokenAction token && (Placement(player, false, false) < 0 ||
                        !CanSpecial(player, catalog.GetDefinition(token.token), CardZone.None)))
                    return false;
            return true;
        }
    }
}
