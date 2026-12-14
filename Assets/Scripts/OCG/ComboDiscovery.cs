using System;
using System.Collections.Generic;
using System.Text;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        public enum PlayKind { Normal, Summon, Activate, Set }

        public readonly struct Decision
        {
            public readonly int slot;
            public readonly bool accept;
            public readonly int[] group;
            internal readonly int selectedId;
            internal Decision(int slot, bool accept = true, int[] group = null, int selectedId = 0)
            {
                this.slot = slot;
                this.accept = accept;
                this.group = group;
                this.selectedId = selectedId;
            }
        }

        public sealed class ComboPlay
        {
#if DUEL_DIAGNOSTICS
            internal TurnAction turnAction;
#endif
            public PlayKind kind;
            public int source, cardId;
            public Activation activation;
            public int[] materials;
            public Decision[] choices = Array.Empty<Decision>();

            internal bool Start(DuelState s)
            {
                int p = s.ActivePlayer;
                if (s.VisibleId(p, source) != cardId) return false;
                switch (kind)
                {
                    case PlayKind.Normal: return s.TryNormalSummon(p, source, materials);
                    case PlayKind.Summon: return s.TrySummon(p, source, materials);
                    case PlayKind.Set: return s.TrySet(p, source);
                    default: return source == activation.source && s.TryActivate(p, activation);
                }
            }

            public bool Replay(DuelState s)
            {
#if DUEL_DIAGNOSTICS
                if (turnAction != null) return turnAction.Apply(s);
#endif
                if (s.ChainCount != 0 || !Start(s)) return false;
                if (s.ChainCount != 0 && !s.ResolveTop() && !s.PendingChoice) return false;
                foreach (var d in choices)
                {
                    if (!s.PendingChoice || (!s.ResolveTop(d.slot, d.accept, d.group) && !s.PendingChoice)) return false;
                }
                return s.ChainCount == 0;
            }
        }

        public sealed class ComboLine
        {
            public IReadOnlyList<ComboPlay> plays { get; internal set; }
            public DuelState position { get; internal set; }
            public BoardResult board { get; internal set; }
            public int hand, field, attack, protection;
            public int interruptions => board.removals + board.negations + board.silences;
            public int draws => unknown.Count;
            internal readonly List<int> unknown = new List<int>();
            internal int priority, order, readiness;
#if DUEL_DIAGNOSTICS
            internal int firstGain, firstDraw, attackPotential;
            internal Program.Outlook outlook;
#endif
            internal List<ComponentMatch> progress;
            internal string key, shape;
            public bool IsUnseenDraw(int slot) => unknown.Contains(slot);
        }

        public sealed class ComboReport
        {
            internal DeckAnalysis owner;
            internal DuelState origin;
            public readonly List<ComboLine> lines = new List<ComboLine>();
            public readonly List<ComboLine> depthLeaders = new List<ComboLine>();
            public int branches, evaluated, pruned;
            public bool budgetReached, depthReached, unsupportedPrompt;
            public ComboLine best => lines.Count == 0 ? null : lines[0];
        }

        // The fixture is constructed from a multiset, with no live opponent data or real deck order.
        public DuelState Opening(IReadOnlyList<int> hand, uint seed = 137)
        {
            if (hand == null) throw new ArgumentNullException(nameof(hand));
            var chosen = new Dictionary<int, int>();
            foreach (int id in hand)
            {
                chosen.TryGetValue(id, out int n);
                if (!pieces.TryGetValue(id, out var piece) || piece.card.recipe != null || n >= piece.card.copies)
                    throw new ArgumentException("Unavailable opening copy " + id);
                chosen[id] = n + 1;
            }
            var state = new DuelState(catalog);
            foreach (var card in catalog.data)
            {
                chosen.TryGetValue(card.id, out int n);
                for (int i = 0; i < card.copies; i++)
                    state.Add(card.id, 0, i < n ? CardZone.Hand :
                        card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
            }
            state.ShuffleOpening(seed);
            return state;
        }

        public ComboReport Discover(IReadOnlyList<int> hand, Action<DuelState> setup, Func<DuelState, bool> play,
            int depth = 23, int width = 144, int budget = 55000, int retain = 12, int defenseBudget = 2048,
            uint seed = 137)
        {
            if (depth < 0 || width < 1 || budget < 1 || retain < 1 || defenseBudget < 1)
                throw new ArgumentOutOfRangeException();
            return new ComboSearch(this, setup, play, budget, defenseBudget, retain).Run(Opening(hand, seed), depth, width);
        }

        private sealed partial class ComboSearch
        {
            private readonly DeckAnalysis graph;
            private readonly Action<DuelState> setup;
            private readonly Func<DuelState, bool> opponent;
            private readonly int budget, defenseBudget, retain;
            private readonly ComboReport report = new ComboReport();
            private readonly List<ComboLine> next = new List<ComboLine>();
            private readonly List<SummonOffer> summons = new List<SummonOffer>();
            private readonly List<Activation> activations = new List<Activation>();
            private readonly List<Activation> stoppingOffers = new List<Activation>();
            private readonly Dictionary<string, ComboLine> representatives = new Dictionary<string, ComboLine>();
            private readonly StringBuilder key = new StringBuilder();
            private readonly HashSet<int> namedMaterials = new HashSet<int>();
            private int sequence;
#if !DUEL_DIAGNOSTICS
            private const bool liveRoutes = false;
#endif

            internal ComboSearch(DeckAnalysis graph, Action<DuelState> setup, Func<DuelState, bool> opponent,
                int budget, int defenseBudget, int retain)
            {
                this.graph = graph;
                this.setup = setup;
                this.opponent = opponent;
                this.budget = budget;
                this.defenseBudget = defenseBudget;
                this.retain = retain;
                foreach (var piece in graph.Pieces)
                {
                    var recipe = piece.card.recipe;
                    if (recipe == null) continue;
                    foreach (var role in recipe.roles)
                        if (role.min > 0 && role.anyOf?.Count == 1 && role.anyOf[0].cardId.HasValue)
                            namedMaterials.Add(role.anyOf[0].cardId.Value);
                }
            }

            internal ComboReport Run(DuelState opening, int depth, int width, ComponentLibrary library = null,
                IReadOnlyList<int> unseen = null)
            {
                components = library;
                report.owner = graph;
                report.origin = opening.Fork();
                var root = new ComboLine { position = opening, plays = Array.Empty<ComboPlay>() };
                if (unseen != null)
                    foreach (int slot in unseen)
                    {
                        if ((uint)slot >= (uint)opening.Count || opening.Controller(slot) != 0 ||
                            root.IsUnseenDraw(slot))
                            throw new ArgumentException("Expected distinct player-zero draw slots.", nameof(unseen));
                        root.unknown.Add(slot);
                    }
                Measure(root);
                Evaluate(root);
                var frontier = new List<ComboLine> { root };
                List<ComboLine> checkpoint = null;
                int restart = 0;
                RunPass(0);
                // Preserve the original frontier when an alternative payment first
                // opens a trigger. Spend only the remaining budget on this fork.
                if (checkpoint != null && !report.budgetReached)
                {
                    paymentFocus = true;
                    frontier = checkpoint;
                    RunPass(restart);
                }
                return report;

                void RunPass(int from)
                {
                    for (int d = from; d < depth && frontier.Count != 0 && !report.budgetReached; d++)
                    {
                        next.Clear();
                        foreach (var parent in frontier)
                        {
                            Expand(parent);
                            if (report.budgetReached) break;
                        }
                        // A visible board is a diversity key, never a proof that two positions are equivalent.
                        // Keep the strongest examples first and fill spare seats with alternative histories.
                        next.Sort((a, b) => a.priority != b.priority ? b.priority.CompareTo(a.priority) : a.order.CompareTo(b.order));
                        if (hasPaymentAlternative && checkpoint == null)
                        {
                            checkpoint = new List<ComboLine>(frontier);
                            restart = d;
                        }
                        frontier.Clear();
                        representatives.Clear();
                        // Reserve part of the frontier for developed interaction pieces. They often
                        // have fewer immediately available extensions than a board full of starters.
                        var developed = new List<ComboLine>();
                        foreach (var line in next) if (line.readiness > 0) developed.Add(line);
                        developed.Sort((a,b) =>
                        {
                            int gap = (b.readiness + b.priority).CompareTo(a.readiness + a.priority);
                            return gap == 0 ? a.order.CompareTo(b.order) : gap;
                        });
                        foreach (var line in developed)
                        {
                            if (frontier.Count >= width / 3) break;
                            if (representatives.ContainsKey(line.shape)) continue;
                            representatives.Add(line.shape, line);
                            frontier.Add(line);
                        }
                        foreach (var line in next)
                        {
                            if (frontier.Count >= width) break;
                            if (representatives.ContainsKey(line.shape)) continue;
                            representatives.Add(line.shape, line);
                            frontier.Add(line);
                        }
                        if (frontier.Count < width)
                        {
                            representatives.Clear();
                            foreach (var line in frontier) representatives[line.key] = line;
                            foreach (var line in next)
                            {
                                if (frontier.Count >= width) break;
                                if (representatives.ContainsKey(line.key)) continue;
                                representatives.Add(line.key, line);
                                frontier.Add(line);
                            }
                        }
                        report.pruned += next.Count - frontier.Count;
                        foreach (var line in frontier)
                            if (line.board == null) Evaluate(line);
                        ComboLine leader = null;
                        foreach (var line in next)
                        {
                            if (line.board != null && (leader == null || Compare(line, leader) < 0)) leader = line;
                        }
                        if (leader != null)
                        {
                            int index = report.depthLeaders.FindIndex(x => x.plays.Count == leader.plays.Count);
                            if (index < 0) report.depthLeaders.Add(leader);
                            else if (Compare(leader, report.depthLeaders[index]) < 0) report.depthLeaders[index] = leader;
                        }
                    }
                    report.depthReached |= frontier.Count > 0 && !report.budgetReached;
                }
            }

            private bool Spend()
            {
                if (report.branches >= budget) { report.budgetReached = true; return false; }
                report.branches++;
                return true;
            }

            private void Expand(ComboLine parent)
            {
                var s = parent.position.AnonymousFork(parent.unknown);
                if (s.Finished) return;
                s.CollectActivations(0, activations);
                bool mandatory = HasMandatory(parent, activations);
                foreach (var offer in activations)
                {
                    if (report.budgetReached) return;
                    if (parent.IsUnseenDraw(offer.source) ||
                        parent.IsUnseenDraw(offer.target) || parent.IsUnseenDraw(offer.secondTarget)) continue;
                    int id = s.VisibleId(0, offer.source);
                    var a = graph[id].abilities[offer.abilityIndex].definition;
                    if (parent.IsUnseenDraw(offer.cost) &&
                        (s.Zone(offer.cost) != CardZone.Hand || a.cost.filter != null ||
                         a.cost.zone != CardZone.Hand || a.payAs != MoveReason.Discard)) continue;
                    if (mandatory && !a.mandatory) continue;
                    Explore(parent, s, new ComboPlay { kind = PlayKind.Activate, source = offer.source,
                        cardId = id, activation = offer });
                }
                if (mandatory || report.budgetReached) return;
                s.CollectSummons(0, summons);
                foreach (var offer in summons)
                {
                    if (report.budgetReached) return;
                    if (parent.IsUnseenDraw(offer.slot)) continue;
                    Explore(parent, s, new ComboPlay { kind = offer.normal ? PlayKind.Normal : PlayKind.Summon,
                        cardId = s.VisibleId(0, offer.slot), source = offer.slot, materials = offer.materials });
                }
                for (int i = 0; i < s.Count && !report.budgetReached; i++)
                {
                    if (s.Controller(i) != 0 || s.Zone(i) != CardZone.Hand || parent.IsUnseenDraw(i)) continue;
                    int id = s.VisibleId(0, i);
                    if (graph[id].card.type == "Trap Card")
                        Explore(parent, s, new ComboPlay { kind = PlayKind.Set, cardId = id, source = i });
                }
            }

            private void Explore(ComboLine parent, DuelState masked, ComboPlay move)
            {
                if (components != null && !components.Allows(move)
#if DUEL_DIAGNOSTICS
                    && observer?.IncludeTrigger(masked, move) != true
#endif
                    )
                {
#if DUEL_DIAGNOSTICS
                    observer?.Filtered(move);
#endif
                    return;
                }
                if (!Spend()) return;
                var s = masked.Fork();
                if (!move.Start(s) || (s.ChainCount != 0 && !s.ResolveTop() && !s.PendingChoice))
                {
#if DUEL_DIAGNOSTICS
                    observer?.Rejected(move);
#endif
                    return;
                }
                Resolve(parent, move, s, new List<Decision>());
            }

            private void Resolve(ComboLine parent, ComboPlay move, DuelState s, List<Decision> decisions)
            {
                if (!s.PendingChoice)
                {
                    if (s.ChainCount == 0 && !s.Finished) Complete(parent, move, s, decisions);
#if DUEL_DIAGNOSTICS
                    else if (liveRoutes && s.ChainCount == 0 && s.Life(1) == 0 && s.Life(0) > 0)
                        Complete(parent, move, s, decisions);
#endif
                    return;
                }
                if (s.PendingHallowed)
                {
                    var picks = new List<int>();
                    s.CollectChoices(0, picks);
                    foreach (int summon in picks)
                        foreach (var group in s.HallowedGroups(summon))
                            Choose(new Decision(summon, group: group, selectedId: s.ChoiceId(0, summon)));
                    return;
                }
                if (s.PendingAction is SilenceGroupAction)
                {
                    // Silencing allied cards is not an opening objective.
                    report.unsupportedPrompt = true;
                    return;
                }
                if (s.PendingDropletCount > 1)
                {
                    var choices = new List<int>();
                    s.CollectChoices(0, choices);
                    var group = new int[s.PendingDropletCount];
                    Select(0, 0);
                    void Select(int start, int count)
                    {
                        if (report.budgetReached) return;
                        if (count == group.Length) { Choose(new Decision(-1, group: (int[])group.Clone())); return; }
                        for (int i = start; i <= choices.Count - group.Length + count; i++)
                        {
                            group[count] = choices[i];
                            Select(i + 1, count + 1);
                        }
                    }
                }
                else if (s.PendingAction is FusionAction or StrikerAction { kind: StrikerKind.Link })
                {
                    var offers = new List<SummonOffer>();
                    s.CollectSummons(0, offers);
                    foreach (var offer in offers)
                    {
                        if (report.budgetReached) return;
                        bool hidden = false;
                        foreach (int slot in offer.materials) hidden |= Hidden(slot);
                        if (!hidden) Choose(new Decision(offer.slot, true, offer.materials, s.VisibleId(0, offer.slot)));
                    }
                }
                else
                {
                    var slots = new List<int>();
                    s.CollectChoices(0, slots);
                    var seen = new HashSet<(int, CardZone)>();
                    foreach (int slot in slots)
                    {
                        if (report.budgetReached) return;
                        if (Hidden(slot)) continue;
                        // Identical private search copies are interchangeable until one leaves the deck.
                        var zone = s.Zone(slot);
                        if ((zone == CardZone.Deck || zone == CardZone.ExtraDeck) && !seen.Add((s.ChoiceId(0, slot), zone))) continue;
                        Choose(new Decision(slot, selectedId: s.ChoiceId(0, slot)));
                        if (s.PendingSearchChoice) Choose(new Decision(slot, false, selectedId: s.ChoiceId(0, slot)));
                    }
                    if (slots.Count == 0 && s.MaySkip) Choose(new Decision(-1));
                }
                if (s.MaySkip) Choose(new Decision(-1, false));

                bool Hidden(int slot)
                {
                    if (parent.IsUnseenDraw(slot)) return true;
                    if (slot >= parent.position.Count || parent.position.Zone(slot) != CardZone.Deck ||
                        s.Zone(slot) != CardZone.Hand) return false;
                    // A search selected its copy explicitly. A random draw did not.
                    foreach (var previous in decisions) if (previous.slot == slot) return false;
                    return true;
                }

                void Choose(Decision d)
                {
                    if (!Spend()) return;
                    var chosen = s.Fork();
                    bool done = chosen.ResolveTop(d.slot, d.accept, d.group);
                    if (!done && !chosen.PendingChoice)
                    {
#if DUEL_DIAGNOSTICS
                        observer?.Rejected(move);
#endif
                        return;
                    }
                    decisions.Add(d);
                    Resolve(parent, move, chosen, decisions);
                    decisions.RemoveAt(decisions.Count - 1);
                }
            }

            private void Complete(ComboLine parent, ComboPlay move, DuelState s, List<Decision> decisions)
            {
                s.RestoreDrawDefinitions(parent.position, parent.unknown);
                var moves = new List<ComboPlay>(parent.plays);
                moves.Add(new ComboPlay { kind = move.kind, source = move.source, cardId = move.cardId,
                    activation = move.activation, materials = move.materials, choices = decisions.ToArray() });
                var line = new ComboLine { position = s, plays = moves, order = ++sequence };
                line.unknown.AddRange(parent.unknown);
                for (int i = 0; i < parent.position.Count; i++)
                {
                    if (s.Controller(i) != 0 || parent.position.Zone(i) != CardZone.Deck || s.Zone(i) != CardZone.Hand) continue;
                    bool selected = false;
                    foreach (var d in decisions) if (d.slot == i) selected = true;
                    if (!selected) line.unknown.Add(i);
                }
#if DUEL_DIAGNOSTICS
                line.firstDraw = parent.firstDraw;
                // A continuation after a prior draw (e.g. MP2) shares its
                // first draw with every sibling. Do not rank a second draw as first.
                if (parent.draws == 0 && line.draws > 0) line.firstDraw = moves.Count;
                if (liveRoutes && s.Finished)
                {
                    line.board = new BoardResult();
                    line.key = "terminal";
                    Retain(line);
                    return;
                }
#endif
                Measure(line);
                if (components != null)
                {
                    components.Advance(parent, line);
                    if (move.kind == PlayKind.Activate && move.activation.costId > 0 &&
                        s.AnonymousFork(line.unknown).HasPaymentTrigger(move.activation.cost))
                    {
                        hasPaymentAlternative = true;
                        if (paymentFocus) line.priority += 16;
                    }
                }
#if DUEL_DIAGNOSTICS
                observer?.Consider(parent, line);
#endif
                // A free trigger can consume its own extension bonus. Score the
                // result before pruning when it adds a field card without trading
                // away attack or hand size.
                if (move.kind == PlayKind.Activate && line.field > parent.field &&
                    (liveRoutes && s.Turn == 1 || line.attack >= parent.attack) && line.hand >= parent.hand)
                {
                    var ability = graph[move.cardId].abilities[move.activation.abilityIndex].definition;
                    if (ability.timing == Timing.Trigger && ability.cost == null)
                    {
                        if (paymentFocus)
                        {
                            // An optional gain can be inserted between two learned
                            // steps. Keep the previous continuation available too.
                            line.priority = Math.Max(line.priority, parent.priority + 2);
                            if (parent.progress != null)
                            {
                                if (line.progress == null) line.progress = new List<ComponentMatch>();
                                line.progress.AddRange(parent.progress);
                            }
                        }
                        Evaluate(line);
                    }
                }
                next.Add(line);
            }

            // Only a heuristic for deciding which continuations to explore.
            private void Measure(ComboLine line)
            {
                var s = line.position.AnonymousFork(line.unknown);
                int extensions = s.ExtensionValue(line.unknown);
                if (s.HasPendingReturns)
                {
                    s = s.Fork();
                    s.BeginPhase(Phase.End);
                }
                key.Clear();
                int potential = 0, material = 0, reserve = 0;
                for (int i = 0; i < s.Count; i++)
                {
                    if (s.Controller(i) != 0) continue;
                    CardZone z = s.Zone(i);
                    if (z == CardZone.Deck || z == CardZone.ExtraDeck) continue;
                    if (z == CardZone.Hand) line.hand++;
                    if (line.IsUnseenDraw(i)) continue;
                    int id = s.VisibleId(0, i);
                    if (!graph.pieces.TryGetValue(id, out var piece))
                    {
                        // Tokens can be controlled without a printed copy in this deck.
                        if (Field(z))
                        {
                            key.Append(id).Append('/').Append((int)z).Append(',');
                            line.field++;
                            if (z == CardZone.Monster)
                            {
                                material++;
                                line.attack += s.VisibleAttack(0, i) ?? 0;
                            }
                        }
                        continue;
                    }
                    if (namedMaterials.Contains(id) && (z == CardZone.Monster || z == CardZone.Graveyard))
                        reserve += 9;
                    if (z == CardZone.Graveyard)
                    {
                        // A properly summoned monster can become material again via revival.
                        if (s.RevivalHistory(i)) reserve += Math.Min(4, piece.card.linkRating);
                        continue;
                    }
                    key.Append(id).Append('/').Append((int)z).Append(',');
                    if (!Field(z)) continue;
                    line.field++;
                    if (z == CardZone.Monster)
                    {
                        line.attack += s.VisibleAttack(0, i) ?? 0;
                        material += Math.Max(1, piece.card.linkRating);
                        if (piece.card.recipe != null && (piece.roles & (PieceRole.Silence | PieceRole.Negate)) != 0)
                        {
                            reserve += 10;
                            line.readiness += 32;
                            if (!liveRoutes && s.ProtectedFromTargeting(i)) line.readiness += 8;
                        }
                        if (!liveRoutes && s.ProtectedFromTargeting(i)) reserve += 5;
                        if (piece.card.recipe != null && (piece.roles & PieceRole.Remove) != 0)
                            line.readiness += liveRoutes && s.Turn == 1 ? 6 : Math.Min(8, piece.card.atk / 400);
                    }
                    foreach (var node in graph[id].abilities)
                    {
                        var a = node.definition;
                        if (a.timing == Timing.Main || a.ownTurn || a.from != z && a.alternateFrom != z) continue;
                        if (node.removalDistance > 0 || (node.roles & (PieceRole.Negate | PieceRole.Silence)) != 0)
                        { potential++; break; }
                    }
                }
                line.shape = key.Append('?').Append(line.draws).ToString();
                for (int i = 0; i < s.Count; i++)
                    if (s.Controller(i) == 0 && s.Zone(i) == CardZone.Graveyard && !line.IsUnseenDraw(i))
                        key.Append('/').Append(s.VisibleId(0, i));
                line.key = key.ToString();
                // Keep extension potential in the beam, but no turn-one ATK
                // or generic reward for moving cards into occupied zones.
                line.priority = (liveRoutes ? 0 : 2 * line.field) + 6 * line.hand + 2 * potential +
                    3 * material + extensions + reserve + (liveRoutes && s.Turn == 1 ? 0 : line.attack / 900);
            }

            private bool HasMandatory(ComboLine line, List<Activation> offers)
            {
                foreach (var offer in offers)
                    if (!line.IsUnseenDraw(offer.source) &&
                        graph[line.position.VisibleId(0, offer.source)].abilities[offer.abilityIndex].definition.mandatory)
                        return true;
                return false;
            }

            private void Evaluate(ComboLine line)
            {
                var masked = line.position.AnonymousFork(line.unknown);
                masked.CollectActivations(0, stoppingOffers);
                if (HasMandatory(line, stoppingOffers)) return;
                var end = masked.Fork();
                end.BeginPhase(Phase.End);
                line.field = line.attack = line.protection = 0;
                for (int i = 0; i < end.Count; i++)
                {
                    if (end.Controller(i) != 0 || !Field(end.Zone(i))) continue;
                    line.field++;
                    if (end.Zone(i) != CardZone.Monster) continue;
                    line.attack += end.VisibleAttack(0, i) ?? 0;
                    if (end.ProtectedFromTargeting(i)) line.protection++;
                }
#if DUEL_DIAGNOSTICS
                line.board = graph.EvaluateBoard(masked, setup, opponent, line.unknown, defenseBudget,liveRoutes);
                if (liveRoutes) line.outlook = Program.EvaluateLive(graph,report.origin,end,line.board,line.firstDraw);
#else
                line.board = graph.EvaluateBoard(masked, setup, opponent, line.unknown, defenseBudget);
#endif
                report.evaluated++;
#if DUEL_DIAGNOSTICS
                observer?.Evaluated(line, masked, end);
#endif
                Retain(line);
            }

            private void Retain(ComboLine line)
            {
                int same = report.lines.FindIndex(previous => previous.key == line.key);
                if (same >= 0)
                {
                    if (Compare(line, report.lines[same]) >= 0) return;
                    report.lines.RemoveAt(same);
                }
                report.lines.Add(line);
                report.lines.Sort(Compare);
                if (report.lines.Count > retain) report.lines.RemoveAt(retain);
            }

            private int Compare(ComboLine a, ComboLine b)
            {
#if DUEL_DIAGNOSTICS
                if (liveRoutes) return Diagnostics.CompareLive(a,b);
#endif
                int c = b.interruptions.CompareTo(a.interruptions);
                if (c == 0) c = b.protection.CompareTo(a.protection);
                if (c == 0) c = (b.attack >= 8000).CompareTo(a.attack >= 8000);
                if (c == 0) c = b.board.provenSources.Count.CompareTo(a.board.provenSources.Count);
                if (c == 0) c = b.board.effectKinds.CompareTo(a.board.effectKinds);
                if (c == 0) c = (b.hand + b.field).CompareTo(a.hand + a.field);
                if (c == 0) c = b.hand.CompareTo(a.hand);
                if (c == 0) c = b.attack.CompareTo(a.attack);
                if (c == 0) c = a.plays.Count.CompareTo(b.plays.Count);
                return c == 0 ? a.order.CompareTo(b.order) : c;
            }
        }
    }

    public sealed partial class DuelState
    {
        // Unknown cards retain their slots, so completely unrestricted discard costs work.
        // A private simulation copy carries no effects, tags, stats or name for them.
        private static readonly CardsDB.CardInfo AnonymousCard = new CardsDB.CardInfo { type = "Unknown" };

        internal DuelState AnonymousFork(List<int> unknown)
        {
            if (unknown.Count == 0) return this;
            var fork = Fork();
            foreach (int slot in unknown)
            {
                var c = fork.cards[slot];
                c.card = AnonymousCard;
                fork.cards[slot] = c;
            }
            return fork;
        }

        internal void RestoreDrawDefinitions(DuelState original, List<int> slots)
        {
            foreach (int slot in slots)
            {
                var c = cards[slot];
                c.card = original.cards[slot].card;
                cards[slot] = c;
            }
        }

        internal bool ProtectedFromTargeting(int slot) => !CanTarget(1 - Controller(slot), slot);
        internal bool RevivalHistory(int slot) => cards[slot].proper;
        internal bool HasPendingReturns => returning.Count > 0;

        // Preserve temporary dips in field count when an active effect can replace
        // materials, reuse the graveyard, or bring another engine online.
        internal int ExtensionValue(List<int> unknown)
        {
            int value = 0;
            for (int slot = 0; slot < Count; slot++)
            {
                var c = cards[slot];
                if (c.player != ActivePlayer || c.zone == CardZone.Deck || c.zone == CardZone.ExtraDeck ||
                    unknown.Contains(slot)) continue;
                for (int n = 0; n < c.card.abilities.Count; n++)
                {
                    if (!Available(ActivePlayer, slot, n, out var ability, out _)) continue;
                    if (ability.cost != null && !Exists(ability.cost, ActivePlayer, slot)) continue;
                    if (ability.target != null && !Exists(ability.target, ActivePlayer, slot)) continue;
                    int best = 0;
                    foreach (var step in ability.steps)
                    {
                        if (step is CardAction {use: Use.Choose} action && !Exists(action.choice, ActivePlayer, slot))
                            continue;
                        if (step is FusionAction) best = Math.Max(best, 12);
                        if (step is DrawAction) best = Math.Max(best, 8);
                        if (step is ZoneAction move)
                        {
                            if (move.reason == MoveReason.Summon)
                                best = Math.Max(best, ability.pairedSummon ? 13 : 8);
                            if (move.choice != null && move.choice.Includes(CardZone.Deck) &&
                                (move.to == CardZone.Graveyard || move.to == CardZone.Hand ||
                                 move.to == CardZone.BackRow))
                                best = Math.Max(best, 6);
                        }
                    }
                    value += best;
                }
            }
            return value;
        }

        internal void ShuffleOpening(uint seed)
        {
            randomState = seed == 0 ? 137u : seed;
            Shuffle(0);
        }
    }
}
