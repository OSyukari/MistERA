using System;
using System.Collections.Generic;
using System.Threading;
using static MistEra.Duels.DeckAnalysis;
using Goal = MistEra.Duels.DuelDecks.Goal;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;
using Pass = MistEra.Duels.ComboTraining.Pass;

namespace MistEra.Duels
{
    internal sealed class OpeningProgress
    {
        public long explored { get; set; }
        public int pending { get; set; }
        public int boards { get; set; }
        public long newExplored { get; set; }
        public int newBoards { get; set; }
        public double percent { get; set; }
        public double previousPercent { get; set; }
        public bool limited { get; set; }
        public bool resumed { get; set; }
        public bool saved { get; set; }
    }

    // A state is identified conservatively by its exact opening and physical decisions.
    // Equal-looking boards can have different costs, once-per-turn flags or legal moves.
    internal sealed partial class OpeningStudy
    {
        internal readonly OpeningMemory memory;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
        internal DisruptionSearch objective;
        internal List<OpeningMemory.Winner> shared;
        internal IEnumerable<OpeningMemory.Winner> Witnesses()
        {
            foreach (var w in memory.winners) yield return w;
            if (shared != null) foreach (var w in shared) yield return w;
        }
#endif
        internal readonly string hand;
        internal readonly List<int> pending = new List<int>();
        internal readonly bool resumed;
        internal const int Capacity = 65536;
        readonly long before, total;
        internal bool depthFirst;
        internal bool unfinished;
        readonly HashSet<string> boards = new HashSet<string>();
        int discoveries;

        internal OpeningStudy(OpeningMemory memory, string hand)
            : this(memory, hand, false) { }

        internal OpeningStudy(OpeningMemory memory, string hand, bool depthFirst)
        {
            this.memory = memory;
            this.hand = hand;
            this.depthFirst = depthFirst;
            foreach (var w in memory.winners) boards.Add(w.board);
            if (hand == null) return;
            var nodes = memory.nodes;
            int limit = OpeningMemory.MaxNodes;
#if UNITY_5_3_OR_NEWER
            before = memory.retired;
            resumed = memory.completedHands.Contains(hand);
#endif
            total = before + nodes.Count;
            var matches = new bool[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.done) before++;
                matches[i] = n.parent < 0 ? n.hand == hand : matches[n.parent];
                if (!matches[i]) continue;
                resumed = true;
                if (!n.done) pending.Add(i);
            }
            if (!resumed && nodes.Count < limit)
            {
                pending.Add(nodes.Count);
                nodes.Add(new OpeningMemory.Node { parent = -1, hand = hand });
            }
            else if (!resumed) unfinished = memory.limited = true;
        }

        internal void Remember(string opening, string board, IReadOnlyList<ComboPlay> plays)
        {
            if (plays.Count == 0 || plays.Count > ComboTraining.Depth) return;
            var winners = memory.winners;
            int i = winners.FindIndex(w => w.hand == opening && w.board == board);
            if (i >= 0 && winners[i].plays.Length <= plays.Count) return;
            if (i >= 0) winners.RemoveAt(i);
            if (winners.Count >= 128)
            {
                memory.limited = true;
                winners.RemoveAt(0);
            }
            var copy = new ComboPlay[plays.Count];
            for (int j = 0; j < copy.Length; j++) copy[j] = plays[j];
            winners.Add(new OpeningMemory.Winner { hand = opening, board = board, plays = copy });
            if (boards.Add(board)) discoveries++;
        }

        static double Rate(long count, long known) => known == 0 ? 0 : 100.0 * count / known;

        internal OpeningProgress Progress(bool saved)
        {
            int outstanding = 0;
            foreach (var node in memory.nodes) if (!node.done) outstanding++;
            long known = memory.nodes.Count;
#if UNITY_5_3_OR_NEWER
            known += memory.retired;
#endif
            long done = known - outstanding;
            var retained = new HashSet<string>();
            foreach (var w in memory.winners) retained.Add(w.board);
            return new OpeningProgress { explored = done, pending = outstanding,
                boards = retained.Count, newExplored = done - before, newBoards = discoveries,
                previousPercent = Rate(before, total), percent = Rate(done, known),
                resumed = resumed, saved = saved, limited = memory.limited || !saved };
        }
    }

    public sealed partial class DeckAnalysis
    {
        internal ComboReport ContinueOpening(DuelState root, OpeningStudy study, Action<DuelState> setup,
            Func<DuelState, bool> opponent, CancellationToken token, bool availableOnly)
        {
            return new ComboSearch(this, setup, opponent, ComboTraining.DefaultBudget,
                ComboTraining.ProbeBudget, ComboTraining.DisplayLimit, token)
                { planning = new Planning {
                    availableOnly = availableOnly,
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                    objective = study.objective, favorResponses = study.objective != null
#endif
                } }.Continue(root, study);
        }

        private sealed partial class ComboSearch
        {
            // Only unfiltered expansions earn credit. A node is committed with all
            // its children, or remains pending if the branch budget cuts it short.
            internal ComboReport Continue(DuelState root, OpeningStudy study)
            {
#if UNITY_5_3_OR_NEWER
                if (study.depthFirst) return ContinueDepthFirst(root, study);
#endif
                player = root.ActivePlayer;
                report.owner = graph;
                report.origin = root;
                var nodes = study.memory.nodes;
                var pending = study.pending;
                var frontier = new List<ComboLine>();
                var path = new Stack<ComboPlay>();
                int cursor = 0, examined = 0;
                const int width = 24;
                while (!report.budgetReached && examined < budget)
                {
                    cancellation.ThrowIfCancellationRequested();
                    // Fill spare seats from previously pruned siblings. Rebuild the
                    // exact masked history, never deserialize a live DuelState.
                    while (frontier.Count < width && cursor < pending.Count && examined < budget)
                    {
                        int index = pending[cursor++];
                        examined++;
                        path.Clear();
                        for (int i = index; nodes[i].parent >= 0; i = nodes[i].parent) path.Push(nodes[i].play);
                        var line = new ComboLine { position = root, plays = Array.Empty<ComboPlay>() };
                        foreach (var play in path)
                        {
                            var state = line.position.AnonymousFork(line.unknown).Fork();
                            if ((uint)play.source >= state.Count || !play.Replay(state))
                            {
                                study.memory.limited = true;
                                line = null;
                                break;
                            }
                            line = Child(line, play, state, play.choices);
                        }
                        if (line == null) continue;
                        Measure(line);
                        line.openingIndex = index;
                        frontier.Add(line);
                        if (line.plays.Count > 0) Evaluate(line);
                    }
                    if (frontier.Count == 0) break;
                    next.Clear();
                    foreach (var parent in frontier)
                    {
                        int start = next.Count;
                        int index = parent.openingIndex;
                        if (parent.plays.Count == ComboTraining.Depth)
                        {
                            // At the configured horizon there are no more in-scope actions.
                            nodes[index].done = true;
                            study.memory.limited = true;
                            continue;
                        }
                        report.unsupportedPrompt = false;
                        Expand(parent);
                        if (report.budgetReached || report.unsupportedPrompt ||
                            next.Count - start > OpeningMemory.MaxNodes - nodes.Count)
                        {
                            next.RemoveRange(start, next.Count - start);
                            if (!report.budgetReached) study.memory.limited = true;
                            if (report.budgetReached) break;
                            continue;
                        }
                        nodes[index].done = true;
                        for (int j = start; j < next.Count; j++)
                        {
                            var line = next[j];
                            line.openingIndex = nodes.Count;
                            nodes.Add(new OpeningMemory.Node { parent = index, play = line.plays[line.plays.Count - 1] });
                        }
                    }
                    frontier.Clear();
                    SelectCpu(frontier, width);
                    var selected = new HashSet<ComboLine>(frontier);
                    foreach (var child in next)
                        if (!selected.Contains(child)) pending.Add(child.openingIndex);
                    foreach (var line in frontier)
                        if (line.board == null) Evaluate(line);
                    ComboAcceleration.Current?.Report(report.branches, budget);
                }
                return report;
            }
        }

        public sealed partial class ComboLine
        {
            internal int openingIndex;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            internal string exampleKey;
#endif
            internal List<EraDuelHost.ComboProjection.Route> journal;
        }
    }

    public sealed partial class EraDuelHost
    {
        internal static partial class ComboProjection
        {
            internal sealed class Route
            {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                internal BoardRanking analysis;
                internal int firstGoal = int.MaxValue;
                internal IReadOnlyList<ComboPlay> witness;
#endif
                internal DuelState state;
                internal Route previous;
                internal Goal goal;
                internal Move move;
                internal List<ComboPlacement> arrivals;
                internal int layout, actions, firstDraw, order;
                internal EraBoardEvaluation.Value value;
                internal bool Settled => state.ChainCount == 0 && !state.PendingChoice && !state.EraBattle;
            }

            static int RankBoard(Route a, Route b)
            {
                int cmp = b.value.CompareTo(a.value);
                if (cmp == 0) cmp = a.actions.CompareTo(b.actions);
                return cmp != 0 ? cmp : a.order.CompareTo(b.order);
            }

            static bool Action(Kind kind) => kind != Kind.Resolve && kind != Kind.Damage &&
                kind != Kind.Accept && kind != Kind.Decline && kind != Kind.Phase;

            // A search action can produce multiple actual duel commands. Never
            // substitute an unknown draw for a cost during automatic execution.
            static Route Apply(Route parent, Move move, CancellationToken token)
            {
                int player = parent.state.ActivePlayer, branches = 0;
                if (!parent.state.SameComboCards(parent.state, move)) return null;
                var fork = Project(parent.state, player, parent.goal, ref move, ref branches, 1400, token, out var arrivals);
                if (fork == null || fork.Life(player) <= 0 || fork.SummonCount(player) > parent.goal?.MaxSummons)
                    return null;
                int depth = parent.actions + (Action(move.kind) ? 1 : 0);
                int firstDraw = parent.firstDraw;
                for (int i = 0; i < parent.state.Count; i++)
                    if (parent.state.Zone(i) == CardZone.Deck && fork.Zone(i) != CardZone.Deck &&
                        !Selected(parent.state, player, move, i) &&
                        // Fusion prompts identify the chosen summon via ChoiceId. The explicit
                        // deck materials are known too, unlike an unselected draw.
                        !(parent.state.OpeningProjection && move.kind == Kind.Accept && move.materials != null &&
                          parent.state.EraFusionChoice && Array.IndexOf(move.materials, i) >= 0))
                    {
                        if (firstDraw == 0 && fork.Zone(i) == CardZone.Hand && fork.Controller(i) == player)
                            firstDraw = depth;
                        fork.MaskCalculatorCard(i);
                    }
                return new Route { state = fork, previous = parent, move = move, arrivals = arrivals,
                    actions = depth, firstDraw = firstDraw, goal = parent.goal, layout = parent.layout };
            }

            static Move Command(DuelState before, ComboPlay play)
            {
                // A replay may have masked this slot as an unknown draw. Never look up
                // an effect on a different definition, even at the same physical index.
                if ((uint)play.source >= before.Count || before.EraCard(play.source).id != play.cardId)
                    return default;
                if (play.kind == PlayKind.Activate)
                {
                    if ((uint)play.activation.abilityIndex >= before.EraCard(play.source).abilities.Count)
                        return default;
                    return new Move(play.activation, before.EraCard(play.source).abilities[play.activation.abilityIndex].id);
                }
                return new Move(play.kind == PlayKind.Normal ? Kind.Normal :
                    play.kind == PlayKind.Set ? Kind.Set : play.kind == PlayKind.Position ? Kind.Position : Kind.Summon, play.source, materials: play.materials);
            }

            static Route Replay(Route cursor, Move expected, CancellationToken token)
            {
                if (expected.kind == Kind.Invalid) return null;
                foreach (var offer in Moves(cursor.state, true))
                {
                    if (!expected.MatchesOffer(offer)) continue;
                    var move = offer;
                    if (move.kind == Kind.Accept && move.slot < 0) move.materials = expected.materials;
                    return Apply(cursor, move, token);
                }
                return null;
            }

            static Route Translate(Route cursor, ComboLine line, CancellationToken token)
            {
                foreach (var play in line.plays)
                {
                    cursor = Replay(cursor, Command(cursor.state, play), token);
                    if (cursor == null) return null;
                    if (cursor.state.ChainCount != 0)
                    {
                        bool pair = cursor.state.BoardZeroReady;
                        cursor = Replay(cursor, new Move(Kind.Resolve) { choosePartners = pair }, token);
                        if (cursor == null) return null;
                        if (pair)
                        {
                            int[] group = null;
                            foreach (var choice in cursor.state.BoardGroups()) { group = choice; break; }
                            if (group == null) return null;
                            cursor = Replay(cursor, new Move(Kind.Accept, materials: group), token);
                            if (cursor == null) return null;
                        }
                    }
                    int i = 0;
                    while (i < play.choices.Length)
                    {
                        var d = play.choices[i++];
                        var move = new Move(d.slot < 0 && !d.accept ? Kind.Decline : Kind.Accept,
                            d.slot, materials: d.group) { setSearch = d.slot >= 0 && !d.accept };
                        // The host journals paired revivals as one physical selection.
                        if (d.slot >= 0 && d.group == null)
                        {
                            int count = 0;
                            foreach (var group in cursor.state.BoardGroups())
                            {
                                if (group.Length <= count || group.Length > play.choices.Length - i + 1) continue;
                                bool match = true;
                                for (int j = 0; j < group.Length; j++)
                                    if (play.choices[i - 1 + j].slot != group[j]) match = false;
                                if (match) { count = group.Length; move = new Move(Kind.Accept, materials: group); }
                            }
                            if (count > 0) i += count - 1;
                        }
                        cursor = Replay(cursor, move, token);
                        if (cursor == null) return null;
                    }
                    if (!cursor.Settled) return null;
                }
                return cursor;
            }

            static bool CanStop(Route route)
            {
                if (route == null || !route.Settled) return false;
                var state = route.state;
                var offers = new List<Activation>();
                state.CollectOffers(state.ActivePlayer, offers, 0, state.Count, mandatoryOnly: true);
                return !offers.Exists(a => state.EraCard(a.source).abilities[a.abilityIndex].mandatory);
            }

            internal static void Migrate(OpeningStudy study, OpeningMemory prior, CardsDB deck, CancellationToken token, int turn = 1)
            {
                if (prior != null)
                {
                    // An edit can make new actions legal at any depth. Keep verified
                    // lines across versions, never import an old completion flag.
                    var samples = new Dictionary<string, DuelState>();
                    foreach (var old in prior.winners)
                    {
                        token.ThrowIfCancellationRequested();
                        var plays = OpeningRemap.Map(old.plays, prior.slots, study.memory.slots, old.hand, old.hand);
                        if (plays == null) continue;
                        if (!samples.TryGetValue(old.hand, out var sample))
                        {
                            var cards = new List<int>();
                            if (old.hand.Length != 0)
                                foreach (string part in old.hand.Split(',')) cards.Add(int.Parse(part));
                            int any = cards.RemoveAll(id => id == 0);
                            try { sample = DuelState.CalculatorOpening(deck, cards, turn); }
                            catch (ArgumentException) { continue; }
                            for (int i = 0; i < any; i++) sample.AddAnyCard();
                            samples.Add(old.hand, sample);
                        }
                        var route = Translate(new Route { state = sample }, new ComboLine { plays = plays }, token);
                        if (CanStop(route))
                            study.Remember(old.hand, BoardExamples.Key(EraBoardEvaluation.ProjectEnd(route.state)), plays);
                    }
                }
            }

            internal sealed class CalculatorPass
            {
                internal int regularLimit;
                internal ComboReport continuation;
            }

            internal static List<ComboHint> Search(DuelState root, CancellationToken token, IReadOnlyList<Goal> boards,
                EraDuelHost host, int journal, CardsDB deck, EraBoardEvaluation evaluator = null, DeckCatalog catalog = null,
                string knowledgeDirectory = null, OpeningStudy study = null, DisruptionSearch liveObjective = null,
                Action<string> checkpoint = null, Action<ComboHint> publish = null,
                Func<IReadOnlyList<Move>, bool> compatible = null, IReadOnlyList<Goal> guidance = null,
                CalculatorPass calculator = null)
            {
                token.ThrowIfCancellationRequested();
                bool npc = evaluator != null;
                ComponentLibrary discoveries = null;
                var progress = ComboAcceleration.Current;
                int player = root.ActivePlayer, serial = 0;
                var result = new List<ComboHint>();
                bool targeted = boards?.Count > 0;
                bool perEndboard = targeted && calculator != null;
                int limit = calculator?.regularLimit ?? ComboTraining.DisplayLimit;
                evaluator ??= new EraBoardEvaluation(deck, root, playerPolicy: true, targeted: targeted, opening: catalog != null);
                EraBoardEvaluation.Value Evaluate(Route route) => npc
                    ? evaluator.Evaluate(route.state, route.firstDraw) : evaluator.EvaluatePlayer(route);
                var best = new Dictionary<string, Route>();
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                var objective = liveObjective ?? study?.objective;
                if (objective != null) evaluator = objective.evaluator;
                Route leading = null;
                int improvements = 0;
                // Only this worker reads the scratch journal, and the prefix
                // predicate consumes it synchronously without retaining it.
                var scratch = compatible == null ? null : new List<Move>();
                bool Compatible(Route route) => compatible == null || compatible(Commands(route, scratch));

                // Publish only a translated, settled command sequence. A preliminary
                // ranking never shares the final replay's mutable variations or ranks.
                void Publish(Route route)
                {
                    token.ThrowIfCancellationRequested();
                    var hint = Hint(route, root, null, 0, true);
                    hint.lab = route.analysis;
                    hint.damage = route.analysis.damage;
                    publish(hint);
                }
#endif
                var starts = new List<Route>();
                // Initial routes share the command frontier until exact placements diverge.
                // Indexes remain stable for the guide even if one cap is already exceeded.
                int layouts = targeted ? boards.Count : 1;
                for (int index = 0; index < layouts; index++)
                {
                    var board = targeted ? boards[index] : null;
                    if (root.SummonCount(player) > board?.MaxSummons) continue;
                    var initial = new Route { state = root, goal = board, layout = layouts == 1 ? 0 : index + 1 };
                    if (board != null && board.Matches(root, player)) Consider(initial);
                    else starts.Add(initial);
                }
                if (starts.Count > 0)
                {
                    bool adaptive = !npc && knowledgeDirectory != null;
                    if (adaptive) progress?.Begin(1, 4);
                    checkpoint?.Invoke(publish == null ? "component training" : "live deck graph");
                    var training = publish == null
                        ? EraComboComponents.Train(deck, root, token, catalog, adaptive ? knowledgeDirectory : null)
                        : EraComboComponents.Unfiltered(deck);
                    if (adaptive) discoveries = new ComponentLibrary(training.Graph);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                    var goalGuide = targeted || guidance?.Count > 0
                        ? new GoalGuide(training.Graph, targeted ? boards : guidance, targeted) : null;
#endif
                    int secondPass = 0;
                    if (root.CurrentPhase == Phase.Battle) Battle(starts);
                    else Main(starts, root.EraSecondMain);

                    void Main(List<Route> initial, bool second)
                    {
                        checkpoint?.Invoke(second ? "main 2 setup" : "main 1 setup");
                        var graph = training.Graph;
                        var origin = graph.ForPlanner(initial[0].state);
                        var combat = new List<Route>();
                        var planning = new Planning { live = catalog == null, setSpells = targeted,
                            availableOnly = evaluator.availableOnly };
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                        planning.objective = objective;
                        planning.guidance = goalGuide;
                        // Carry prior actions across the battle / Main 2 boundary.
                        // Hints are unordered, so walking the journal backwards is safe.
                        if (second && goalGuide?.HasHints == true)
                            for (var point = initial[0]; point.previous != null; point = point.previous)
                            {
                                var move = point.move;
                                if (move.kind != Kind.Activate) continue;
                                planning.priorHints = goalGuide.Advance(planning.priorHints, point.previous.state,
                                    player, new Activation(move.slot, move.abilityIndex, move.cost, move.target,
                                        0, move.secondTarget, move.materials, move.targets));
                            }
                        bool phased = objective?.phased == true && !second && origin.Turn > 1;
                        // One leader per depth gives the phone a usable continuation
                        // before the pass completes. Goal routes are already translated
                        // by ProjectPlay and must satisfy their layout before publication.
                        if (publish != null && !targeted)
                            planning.depthLeader = line =>
                            {
                                var route = Translate(initial[0], line, token);
                                if (!CanStop(route) || route.previous == null || !Compatible(route)) return;
                                route.analysis = new BoardRanking(objective.evaluator, route, line.order,
                                    player, objective.preset, preliminary: true);
                                Publish(route);
                            };
#endif
                        if (progress != null && !second && !targeted)
                            planning.probes = new System.Collections.Concurrent.ConcurrentDictionary<IReadOnlyList<ComboPlay>, BoardResult>();
                        var seen = new HashSet<ComboLine>();
                        var rankedLines = new List<ComboLine>();
                        var solvedLines = adaptive && targeted ? new List<ComboLine>() : null;
                        if (!second && !targeted && (catalog != null || objective != null))
                            planning.examples = new BoardExamples();
                        // One easy endboard must not suppress the unfiltered pass for another.
                        var unsolved = targeted ? new HashSet<Goal>() : null;
                        List<Route> pending = null;
                        if (targeted)
                        {
                            foreach (var start in initial) unsolved.Add(start.goal);
                            planning.initialize = line => line.journal = initial;
                            planning.bind = (_, line) => line.journal = pending;
                            planning.project = ProjectPlay;
                            planning.requested = (_, play) => initial.Exists(start =>
                                start.goal.Requirements.Exists(req => req.CardId == play.cardId));
                            planning.continueLine = line =>
                            {
                                var variants = line.journal;
                                for (int i = variants.Count - 1; i >= 0; i--)
                                {
                                    var route = variants[i];
                                    if (!route.goal.Matches(route.state, player)) continue;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                    if (objective != null && !CanStop(route)) continue;
#endif
                                    Consider(route);
                                    if (!second && study != null && solvedLines.Count < ComboTraining.DisplayLimit && CanStop(route))
                                        study.Remember(study.hand, BoardExamples.Key(EraBoardEvaluation.ProjectEnd(route.state)), line.plays);
                                    if (solvedLines != null && solvedLines.Count < ComboTraining.DisplayLimit &&
                                        !solvedLines.Contains(line)) solvedLines.Add(line);
                                    unsolved.Remove(route.goal);
                                    // A completed goal can still trigger an extension.
                                    // Keep it eligible while requiring every final
                                    // candidate to satisfy the goal on its own.
                                    if (objective?.phased != true) variants.RemoveAt(i);
                                }
                                return variants.Count != 0;
                            };
                        }

                        if (second) Run(Pass.Custom, 8, 400);
                        else
                        {
                            bool reused = false;
                            if (study != null)
                            {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                foreach (var winner in study.Witnesses())
#else
                                foreach (var winner in study.memory.winners)
#endif
                                {
                                    var plays = OpeningRemap.Map(winner.plays, study.memory.slots,
                                        study.memory.slots, winner.hand, study.hand);
                                    if (plays == null) continue;
                                    foreach (var start in initial)
                                    {
                                        var replay = Translate(start, new ComboLine { plays = plays }, token);
                                        if (!CanStop(replay) || start.goal?.Matches(replay.state, player) == false) continue;
                                        var field = BoardExamples.Key(EraBoardEvaluation.ProjectEnd(replay.state));
                                        if (field != winner.board) continue;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                        if (objective != null) replay.witness = plays;
                                        if (phased) combat.Add(replay);
#endif
                                        Consider(replay);
                                        unsolved?.Remove(start.goal);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                        if (winner.hand == study.hand && study.memory.winners.Contains(winner)) reused = true;
#else
                                        if (winner.hand == study.hand) reused = true;
#endif
                                    }
                                }
                            }
                            // Keep discovery and the 55k targeted fallback off the
                            // live path. Search the actual hand without an allowlist.
                            if (publish != null)
                                Run(Pass.Unfiltered, 12, ComboTraining.DefaultBudget);
                            else if (study == null || !study.depthFirst && (!study.resumed || !reused || unsolved?.Count > 0))
                                ComboTraining.RunPasses(ComboTraining.DefaultBudget, targeted, Run);
                            if (study != null)
                            {
                                progress?.Begin(72, origin.Turn > 1 ? 81 : 96);
                                // Advance the unrestricted learning frontier only once per calculation.
                                var extra = calculator?.continuation ?? graph.ContinueOpening(origin, study, evaluator.SetupAction, evaluator.ExtendAction,
                                    token, evaluator.availableOnly);
                                if (calculator != null) calculator.continuation = extra;
                                foreach (var line in extra.lines)
                                {
                                    Learn(line);
                                    if (!targeted) rankedLines.Add(line);
                                    else foreach (var start in initial)
                                    {
                                        var match = Translate(start, line, token);
                                        if (!CanStop(match) || !start.goal.Matches(match.state, player)) continue;
                                        Consider(match);
                                        study.Remember(study.hand, BoardExamples.Key(EraBoardEvaluation.ProjectEnd(match.state)), line.plays);
                                    }
                                }
                            }
                        }
                        if (solvedLines != null)
                            foreach (var line in solvedLines) Learn(line);

                        void Learn(ComboLine line)
                        {
                            token.ThrowIfCancellationRequested();
                            if (line.plays.Count > 0) discoveries.Add(origin, line, learning: true);
                        }
                        if (planning.examples != null)
                        {
                            var shown = new HashSet<string>();
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                            if (objective != null)
                            {
                                foreach (var line in objective.Candidates())
                                {
                                    token.ThrowIfCancellationRequested();
                                    if (!seen.Add(line)) continue;
                                    var candidate = Translate(initial[0], line, token);
                                    if (!CanStop(candidate)) continue;
                                    candidate.witness = line.plays;
                                    if (phased) combat.Add(candidate);
                                    Consider(candidate);
                                }
                            }
                            else
#endif
                            foreach (var line in planning.examples.Candidates(rankedLines))
                            {
                                if (line.plays.Count == 0 || !seen.Add(line)) continue;
                                var end = EraBoardEvaluation.ProjectEnd(line.position.AnonymousFork(line.unknown));
                                var key = BoardExamples.Key(end);
                                if (shown.Contains(key)) continue;
                                var route = Translate(initial[0], line, token);
                                if (route == null) continue;
                                shown.Add(key);
                                Consider(route);
                                study?.Remember(study.hand, BoardExamples.Key(EraBoardEvaluation.ProjectEnd(route.state)), line.plays);
                                if (shown.Count == limit) break;
                            }
                        }
                        if (!second && origin.Turn > 1)
                        {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                            if (phased)
                            {
                                if (compatible != null) combat.RemoveAll(route => !Compatible(route));
                                var entries = PhasedBattle.Select(combat, root, false, token);
                                entries.AddRange(initial);
                                Battle(entries);
                                return;
                            }
                            // The opening shortlist and recalled routes bypass Candidate.
                            if (catalog != null)
                            {
                                var seenFields = new HashSet<string>();
                                foreach (var board in best.Values)
                                    if (!board.state.Finished && seenFields.Add(Key(board) + "/" + board.state.Life(1-player)))
                                        combat.Add(board);
                                int Estimate(Route route) => Power(route.state) + root.Life(1-player) - route.state.Life(1-player);
                                combat.Sort((a,b) => Estimate(b).CompareTo(Estimate(a)));
                            }
                            else
#endif
                            combat.Sort((a,b) => Power(b.state).CompareTo(Power(a.state)));
                            if (combat.Count > 12) combat.RemoveRange(12, combat.Count - 12);
                            combat.AddRange(initial);
                            Battle(combat);
                        }

                        (int branches, int filtered, bool complete) Run(Pass pass, int width, int budget)
                        {
                            if (second)
                            {
                                progress?.Begin(88 + secondPass * 2, 90 + secondPass * 2);
                                secondPass++;
                            }
                            else if (pass == Pass.Learned) progress?.Begin(adaptive ? 4 : 55, adaptive ? 30 : 64);
                            else if (pass == Pass.Early) progress?.Begin(adaptive ? 30 : 64, adaptive ? 55 : 73);
                            else progress?.Begin(adaptive ? 55 : 73, study != null ? 72 : origin.Turn > 1 ? 81 : 96);
                            bool learned = pass == Pass.Learned || pass == Pass.Early;
                            // A cold request explores the actual position without an
                            // empty allowlist. Existing fallback passes remain available.
                            var guide = learned && (!adaptive || training.Library.Count != 0) ? training.Library : null;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                            // Keep a general material-development pass alongside
                            // response-focused passes so enablers can still surface.
                            planning.favorResponses = objective != null && pass != Pass.Learned;
#endif
                            checkpoint?.Invoke($"main {(second ? 2 : 1)} {pass} budget={budget}");
                            var report = graph.Plan(origin, planning, guide,
                                evaluator.SetupAction, evaluator.ExtendAction, pass == Pass.Early,
                                second ? 12 : ComboTraining.Depth, width, budget, token);
                            checkpoint?.Invoke($"evaluate {pass} branches={report.branches}");
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                            // The opening shortlist favors complete fields. An earlier
                            // leader can still have a live battle-phase extension.
                            if (phased && planning.examples != null)
                                foreach (var leader in report.depthLeaders)
                                {
                                    token.ThrowIfCancellationRequested();
                                    var entry = Translate(initial[0], leader, token);
                                    if (!CanStop(entry)) continue;
                                    entry.witness = leader.plays;
                                    combat.Add(entry);
                                }
#endif
                            if (adaptive)
                            {
                                foreach (var line in report.lines) Learn(line);
                                foreach (var line in report.depthLeaders)
                                    if (!report.lines.Contains(line)) Learn(line);
                            }
                            if (planning.examples != null) rankedLines.AddRange(report.lines);
                            else
                            {
                                foreach (var line in report.lines) Candidate(line);
                                foreach (var line in report.depthLeaders) Candidate(line);
                            }
                            return (report.branches, planning.filtered, unsolved?.Count == 0);
                        }

                        void Candidate(ComboLine line)
                        {
                            if (line.plays.Count == 0 || !seen.Add(line)) return;
                            if (targeted)
                            {
                                if (!second && origin.Turn > 1) combat.AddRange(line.journal);
                                return;
                            }
                            var route = Translate(initial[0], line, token);
                            if (route == null) return;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                            if (objective != null && !CanStop(route)) return;
#endif
                            Consider(route);
                            if (!second && origin.Turn > 1) combat.Add(route);
                        }

                        void ProjectPlay(ComboLine parent, ComboPlay play, Func<bool> spend,
                            Action<ComboLine, ComboPlay, DuelState, List<Decision>> complete)
                        {
                            // Keep one frontier entry for equal operations across layouts.
                            // Placement-dependent legal offers are rechecked on each board.
                            var groups = new List<(List<Route> paths, List<Decision> decisions)>();
                            foreach (var start in parent.journal)
                            {
                                var command = Command(start.state, play);
                                var first = Replay(start, command, token);
                                if (first != null) Resolve(first, new List<Decision>());
                                if (play.kind == PlayKind.Summon && start.state.EraCard(play.source).linkRating == 0 &&
                                    start.goal.Requirements.Exists(r => r.Position == DuelDecks.Position.Defense))
                                {
                                    command.kind = Kind.SummonDefense;
                                    var defense = Replay(start, command, token);
                                    if (defense != null) Resolve(defense, new List<Decision>());
                                }
                            }
                            foreach (var group in groups)
                            {
                                pending = group.paths;
                                complete(parent, play, graph.ForPlanner(pending[0].state).Fork(), group.decisions);
                            }

                            void Resolve(Route path, List<Decision> decisions)
                            {
                                if (path.Settled)
                                {
                                    foreach (var group in groups)
                                    {
                                        if (!SameDecisions(decisions, group.decisions) ||
                                            !SameField(group.paths[0].state, path.state)) continue;
                                        group.paths.Add(path);
                                        return;
                                    }
                                    groups.Add((new List<Route> { path }, new List<Decision>(decisions)));
                                    return;
                                }
                                foreach (var command in Moves(path.state, true))
                                {
                                    if (command.kind != Kind.Resolve && command.kind != Kind.Accept && command.kind != Kind.Decline) continue;
                                    bool choice = command.kind != Kind.Resolve;
                                    if (choice && !spend()) return;
                                    var next = Apply(path, command, token);
                                    if (next == null) continue;
                                    if (choice) decisions.Add(new Decision(command.slot, command.kind == Kind.Accept &&
                                        !command.setSearch, command.materials, command.slot < 0 ? 0 : path.state.ChoiceId(player, command.slot)));
                                    Resolve(next, decisions);
                                    if (choice) decisions.RemoveAt(decisions.Count - 1);
                                }
                            }
                        }
                    }

                    void Battle(List<Route> sources)
                    {
                        var follow = new List<Route>();
                        progress?.Begin(root.CurrentPhase == Phase.Battle ? 55 : 81, 88);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                        if (objective?.phased == true)
                        {
                            if (compatible != null) sources.RemoveAll(route => !Compatible(route));
                            checkpoint?.Invoke($"battle sources={sources.Count}");
                            ExplorePhased(sources, follow, Consider, progress, token);
                            if (compatible != null) follow.RemoveAll(route => !Compatible(route));
                            checkpoint?.Invoke($"select main 2 entries from {follow.Count}");
                            foreach (var entry in PhasedBattle.Select(follow, root, true, token))
                                if (Compatible(entry)) Main(new List<Route> { entry }, true);
                            return;
                        }
#endif
                        int visited = 0;
                        foreach (var start in sources)
                        {
                            int offset = visited++ * 96;
                            if (start.state.Finished) continue;
                            var battle = start.state.CurrentPhase == Phase.Battle ? start :
                                Replay(start, new Move(Kind.Phase, target: (int)Phase.Battle), token);
                            if (battle == null) continue;
                            int budget = 96;
                            Visit(battle);

                            void Visit(Route path)
                            {
                                token.ThrowIfCancellationRequested();
                                if (path.Settled && path.actions > start.actions &&
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                    (catalog == null || CanStop(path)) &&
#endif
                                    (path.goal == null || path.goal.Matches(path.state, player))) Consider(path);
                                if (path.state.Finished) return;
                                var moves = Moves(path.state, true);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                                if (catalog != null && !path.state.PendingChoice && path.state.ChainCount == 0)
                                    moves = System.Linq.Enumerable.OrderBy(moves, move => move.kind switch {
                                        Kind.Attack or Kind.Damage => 0, Kind.Phase => 1, _ => 2 });
#endif
                                foreach (var move in moves)
                                {
                                    if (--budget < 0) return;
                                    progress?.Report(offset + 96 - budget, sources.Count * 96);
                                    var child = Apply(path, move, token);
                                    if (child == null) continue;
                                    if (move.kind == Kind.Phase)
                                    {
                                        child.value = Evaluate(child);
                                        follow.Add(child);
                                    }
                                    else Visit(child);
                                }
                            }
                        }
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                        if (objective?.Damage == true)
                            follow.Sort((a,b) => a.state.Life(1-player) != b.state.Life(1-player)
                                ? a.state.Life(1-player).CompareTo(b.state.Life(1-player)) : RankBoard(a,b));
                        else
#endif
                        follow.Sort(RankBoard);
                        var seenBoards = new HashSet<string>();
                        foreach (var candidate in follow)
                        {
                            if (!seenBoards.Add(Key(candidate))) continue;
                            Main(new List<Route> { candidate }, true);
                            if (seenBoards.Count >= 4) break;
                        }
                    }
                }
                var ranked = new List<Route>(best.Values);
                progress?.Begin(96, 99);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (objective != null)
                {
                    if (compatible != null) ranked.RemoveAll(route => !Compatible(route));
                    checkpoint?.Invoke($"rank boards={ranked.Count}");
                    DisruptionSearch.Rank(ranked);
                    int originalCount = ranked.Count;
                    int remaining = ComboTraining.DisplayLimit;
                    for (int i = 0; i < originalCount && remaining > 0; i++)
                    {
                        var original = ranked[i];
                        foreach (var shortcut in ComboShortcuts(root, Commands(original)))
                        {
                            remaining--;
                            var cursor = new Route { state = root, goal = original.goal, layout = original.layout };
                            foreach (var move in shortcut)
                            {
                                cursor = Replay(cursor, move, token);
                                if (cursor == null) break;
                            }
                            if (CanStop(cursor) && Compatible(cursor) && cursor.actions < ranked[i].actions &&
                                cursor.state.Life(1-player) == original.state.Life(1-player) &&
                                original.goal?.Matches(cursor.state, player) != false && SameField(original.state, cursor.state))
                            {
                                cursor.order = objective.Advantage ? ++serial : original.order;
                                cursor.analysis = new BoardRanking(objective.evaluator, cursor, cursor.order, player, objective.preset, preliminary: objective.phased);
                                if (objective.Advantage && !cursor.analysis.profile.incomplete &&
                                    DisruptionSearch.GroupKey(cursor) != DisruptionSearch.GroupKey(original))
                                {
                                    // A shorter line can change either the peak or net cards.
                                    // Keep both until the final comparison has a stable peak.
                                    ranked.Add(cursor);
                                    if (remaining == 0) break;
                                    continue;
                                }
                                if (!cursor.analysis.profile.incomplete &&
                                    DisruptionSearch.CompareRoutes(cursor, ranked[i]) < 0)
                                {
                                    cursor.witness = original.witness;
                                    ranked[i] = cursor;
                                }
                            }
                            if (remaining == 0) break;
                        }
                    }
                    checkpoint?.Invoke($"opponent replay and grouping candidates={ranked.Count}");
                    result = DisruptionSearch.Group(ranked, route => Hint(route, root, host, journal, npc), study,
                        token, objective, compatible == null ? null : Compatible, calculator, perEndboard);
                    token.ThrowIfCancellationRequested();
                    if (discoveries != null && discoveries.Count > 0)
                        ComboKnowledge.Store(knowledgeDirectory, discoveries, token);
                    return result;
                }
#endif
                ranked.Sort(RankBoard);
#if UNITY_5_3_OR_NEWER
                // Standard uses the same legal response windows as the focused
                // presets, while retaining its own ordering and executable journal.
                void VerifyResponses(Route line)
                {
                    if (!evaluator.availableOnly || line.state.Finished) return;
                    var plan = OpponentTurnPlanner.Available(evaluator, line.state, token);
                    if (plan.completed) line.value = line.value.WithResponses(plan.responseCount);
                }
                if (evaluator.availableOnly)
                {
                    foreach (var candidate in ranked) VerifyResponses(candidate);
                    ranked.Sort(RankBoard);
                }
#endif
                // Preserve the strongest interaction boards, including ties, before
                // the display limit. Retain the player's order within each group.
                if (!evaluator.availableOnly && study != null && !targeted && ranked.Count > ComboTraining.DisplayLimit)
                {
                    var interaction = new EraBoardEvaluation(deck, root, calculator: evaluator.availableOnly);
                    double top = 0;
                    var leaders = new List<Route>();
                    for (int i = 0; i < ranked.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var value = interaction.Evaluate(ranked[i].state.NpcProbeCopy(), ranked[i].firstDraw);
                        if (value.EffectiveDisruption < top) continue;
                        if (value.EffectiveDisruption > top) leaders.Clear();
                        top = value.EffectiveDisruption;
                        leaders.Add(ranked[i]);
                    }
                    for (int i = 0; i < leaders.Count && i < ComboTraining.DisplayLimit; i++)
                    {
                        ranked.Remove(leaders[i]);
                        ranked.Insert(i, leaders[i]);
                    }
                }
#if DUEL_BRIDGE
                var labEvaluator = new EraBoardEvaluation(deck, root);
#endif
                int attempts = 0;
                var selected = perEndboard ? new HashSet<int>() : null;
                foreach (var line in ranked)
                {
                    token.ThrowIfCancellationRequested();
                    if (perEndboard && !selected.Add(line.goal.SearchIndex)) continue;
                    var verified = line;
                    if (attempts < 12)
                    {
                        foreach (var shortcut in ComboShortcuts(root, Commands(line)))
                        {
                            attempts++;
                            var cursor = new Route { state = root, goal = line.goal, layout = line.layout };
                            foreach (var move in shortcut)
                            {
                                cursor = Replay(cursor, move, token);
                                if (cursor == null) break;
                            }
                            if (cursor != null && cursor.Settled && cursor.actions < verified.actions &&
                                (line.goal == null || line.goal.Matches(cursor.state, player)) &&
                                SameField(line.state, cursor.state))
                            {
                                cursor.value = Evaluate(cursor);
#if UNITY_5_3_OR_NEWER
                                VerifyResponses(cursor);
#endif
                                if (RankBoard(cursor, verified) < 0) verified = cursor;
                            }
                            if (attempts >= 12) break;
                        }
                    }
                    result.Add(Hint(verified, root, host, journal, npc));
                    if (calculator != null) result[result.Count - 1].similarityKey = Key(verified, true);
#if DUEL_BRIDGE
                    result[result.Count - 1].lab = new BoardRanking(labEvaluator, verified, line.order, player);
#endif
                    progress?.Report(result.Count, Math.Min(ranked.Count, limit));
                    if (npc || result.Count == limit) break;
                }
                result.Sort((a,b) => {
                    int cmp = b.boardValue.CompareTo(a.boardValue);
                    if (cmp == 0) cmp = a.actions.CompareTo(b.actions);
                    return cmp != 0 ? cmp : a.layout.CompareTo(b.layout);
                });
                token.ThrowIfCancellationRequested();
                if (discoveries != null && discoveries.Count != 0)
                    ComboKnowledge.Store(knowledgeDirectory, discoveries, token);
                return result;

                int Power(DuelState s)
                {
                    int total = 0;
                    for (int i = 0; i < s.Count; i++)
                        if (s.Controller(i) == player && s.Zone(i) == CardZone.Monster && !s.EraDefending(i))
                            total += s.VisibleAttack(player, i) ?? 0;
                    return total;
                }

                string Key(Route route, bool ignoreLayout = false)
                {
                    var state = EraBoardEvaluation.ProjectEnd(route.state);
                    var cards = new List<(int side, int zone, int card, int facing)>();
                    for (int i = 0; i < state.Count; i++)
                    {
                        var zone = state.Zone(i);
                        if (zone != CardZone.Monster && zone != CardZone.BackRow &&
                            (zone != CardZone.Hand || state.Controller(i) != player)) continue;
                        cards.Add((state.Controller(i), (int)zone, state.VisibleId(player, i),
                            zone == CardZone.Hand ? 0 : !state.FaceUp(i) ? 1 : state.EraDefending(i) ? 2 : 3));
                    }
                    cards.Sort();
                    return (ignoreLayout ? 0 : route.layout) + ":" + string.Join("/", cards);
                }

                void Consider(Route candidate)
                {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                    if (objective != null)
                    {
                        if (!Compatible(candidate)) return;
                        candidate.order = ++serial;
                        if (objective.phased && candidate.goal != null)
                        {
                            candidate.firstGoal = candidate.actions;
                            for (var earlier = candidate.previous; earlier != null; earlier = earlier.previous)
                                candidate.firstGoal = Math.Min(candidate.firstGoal, earlier.firstGoal);
                        }
                        candidate.analysis = new BoardRanking(objective.evaluator, candidate, candidate.order, player, objective.preset, preliminary: objective.phased);
                        // Include battle wins and newly satisfied layouts promptly,
                        // without streaming thousands of projected goal variants.
                        if (publish != null && candidate.previous != null &&
                            (improvements < ComboTraining.DisplayLimit || candidate.analysis.Tier.immediate == 1) &&
                            (leading == null || !Compatible(leading) || DisruptionSearch.CompareRoutes(candidate, leading) < 0))
                        {
                            leading = candidate;
                            improvements++;
                            Publish(candidate);
                        }
                        var field = BoardExamples.Key(EraBoardEvaluation.ProjectEnd(candidate.state));
                        string variant = Key(candidate) + "|" + field + "|" + DisruptionSearch.GroupKey(candidate);
                        // Attacking can leave every card in the same zone.
                        // Preserve both LP totals until the opponent replay has
                        // tested survival, disruption and actual combat damage.
                        if (objective.phased)
                            variant += "|" + candidate.state.Life(player) + "/" + candidate.state.Life(1-player);
                        if (!best.TryGetValue(variant, out var existing) ||
                            DisruptionSearch.CompareRoutes(candidate, existing) < 0) best[variant] = candidate;
                        return;
                    }
#endif
                    candidate.value = Evaluate(candidate);
                    candidate.order = ++serial;
                    var key = npc ? "" : Key(candidate);
                    if (!best.TryGetValue(key, out var prior) || RankBoard(candidate, prior) < 0) best[key] = candidate;
                }
            }

            static bool SameDecisions(List<Decision> left, List<Decision> right)
            {
                if (left.Count != right.Count) return false;
                for (int i = 0; i < left.Count; i++)
                    if (left[i].slot != right[i].slot || left[i].accept != right[i].accept ||
                        !left[i].group.AsSpan().SequenceEqual(right[i].group)) return false;
                return true;
            }

            static List<Move> Commands(Route line, List<Move> moves = null)
            {
                moves ??= new List<Move>();
                moves.Clear();
                for (; line.previous != null; line = line.previous) moves.Add(line.move);
                moves.Reverse();
                return moves;
            }

            static bool SameField(DuelState a, DuelState b)
            {
                for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
                {
                    bool Field(DuelState s) => i < s.Count && (s.Zone(i) == CardZone.Monster || s.Zone(i) == CardZone.BackRow);
                    if (!Field(a) && !Field(b)) continue;
                    if (!Field(a) || !Field(b) || a.Zone(i) != b.Zone(i) || a.Controller(i) != b.Controller(i) ||
                        a.EraCard(i).id != b.EraCard(i).id || a.FaceUp(i) != b.FaceUp(i) ||
                        (a.Zone(i) == CardZone.Monster
                            ? a.EraDefending(i) != b.EraDefending(i) || a.MonsterPosition(i) != b.MonsterPosition(i)
                            : a.Column(i) != b.Column(i))) return false;
                }
                return true;
            }

            static ComboHint Hint(Route route, DuelState root, EraDuelHost host, int journal, bool npc)
            {
                int player = root.ActivePlayer;
                var state = EraBoardEvaluation.ProjectEnd(route.state);
                var hint = new ComboHint { player = player, goal = route.goal, host = host, revision = journal,
                    endboardIndex = route.goal?.SearchIndex ?? -1,
                    boardValue = route.value, layout = route.layout, actions = route.actions,
                    disruptions = route.value.Disruptions, summons = route.state.SummonCount(player),
                    projectedLife = state.Life(player), damage = root.Life(1-player) - state.Life(1-player) };
                for (int i = 0; i < state.Count; i++)
                {
                    if (state.Controller(i) != player) continue;
                    var zone = state.Zone(i);
                    if (zone == CardZone.Hand) hint.hand++;
                    if (zone == CardZone.Graveyard) hint.grave++;
                    if (zone == CardZone.Monster)
                    {
                        hint.monsters++;
                        if (!state.EraDefending(i)) hint.power += state.VisibleAttack(player, i) ?? 0;
                    }
                    if (zone == CardZone.Monster || zone == CardZone.BackRow)
                        hint.field.Add(state.VisibleId(player, i) == 0 ? null : state.EraCard(i));
                }
                var path = new Stack<Route>();
                for (var point = route; point.previous != null; point = point.previous) path.Push(point);
                foreach (var point in path)
                {
                    hint.moves.Add(point.move);
                    hint.beforeMoves.Add(point.previous.state);
                    if (npc) continue;
                    var step = Describe(point.previous.state, point.move);
                    if (step != null) hint.steps.Add(step);
                    if (point.arrivals != null && hint.steps.Count > 0)
                        hint.steps[hint.steps.Count - 1].arrivals.AddRange(point.arrivals);
                }
                return hint;
            }
        }
    }
}
