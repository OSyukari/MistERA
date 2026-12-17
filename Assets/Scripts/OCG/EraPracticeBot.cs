using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;
using Row = System.ValueTuple<string, string, System.Action>;

namespace MistEra.Duels
{
    public sealed partial class EraDuelHost
    {
        // One authoritative list per decision. Never give the UI the bot's hand,
        // search choices or callbacks. Revision changes invalidate stale buttons.
        int practiceRevision = -1;
        List<Row> humanRows;
        List<Move> humanMoves;
        Move automaticMove;
        readonly CardsDB practiceDeck;
        Task<Move> responding;
        StringBuilder responseTrace, priorityTrace;
        List<Move> botOffers;
        ComboHint botLine;
        int plannedTurn = -1, nextCommand, expectedJournal;
        Phase plannedPhase;
        bool plannedSecondMain;

        // Only the phone thread writes the duel journal. Keep worker checkpoints
        // separate from the decision trace, which isn't safe to read until completion.
        sealed class PlanProgress
        {
            internal readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            readonly StringBuilder pending = new StringBuilder();
            string stage = "queued";
            long since;
            internal long nextPoll = 2000;

            internal void FirstRoute()
            {
                lock (pending)
                    pending.AppendLine($"AI +{clock.ElapsedMilliseconds}ms first executable route");
            }

            internal void Mark(string name)
            {
                lock (pending)
                {
                    stage = name;
                    since = clock.ElapsedMilliseconds;
                    pending.AppendLine($"AI +{since}ms {stage}");
                }
            }

            internal void Drain(StringBuilder log, string status)
            {
                lock (pending)
                {
                    long now = clock.ElapsedMilliseconds;
                    log.Append(pending).AppendLine($"AI {status} +{now}ms | {stage} for {now-since}ms");
                    pending.Clear();
                    nextPoll = now + 2000;
                }
            }
        }

        PlanProgress planProgress;

        void ReportPlan(Task task, bool final)
        {
            var progress = planProgress;
            if (final) planProgress = null;
            if (progress == null || journal == null ||
                !final && progress.clock.ElapsedMilliseconds < progress.nextPoll) return;
            progress.Drain(journal, final ? task.Status.ToString() : "waiting");
            if (task.IsFaulted) journal.AppendLine(task.Exception.GetBaseException().ToString());
            FlushDiagnostics();
        }

        bool CanPlanTurn => automaticMove.kind != Kind.Invalid && automaticMove.kind != Kind.Review &&
            state.ActivePlayer == 1 && inspectingSeat != 0 && !state.PendingChoice &&
            state.ChainCount == 0 && !state.EraBattle &&
            (state.CurrentPhase == Phase.Main || state.CurrentPhase == Phase.Battle);

        // A worker publishes immutable routes. Only the phone advances the prefix
        // and inspects actual offers. No worker ever reads the live duel.
        sealed class LivePlan
        {
            readonly System.Collections.Concurrent.ConcurrentQueue<ComboHint> incoming = new();
            internal readonly List<ComboHint> routes = new();
            internal readonly CancellationTokenSource stop = new();
            internal Task worker;
            internal PlanProgress progress;
            bool firstPublished;
            volatile Move[] prefix = Array.Empty<Move>();

            internal bool Compatible(IReadOnlyList<Move> moves)
            {
                var played = prefix;
                for (int i = 0; i < played.Length && i < moves.Count; i++)
                {
                    var proposed = moves[i];
                    var actual = played[i];
                    // MatchesOffer deliberately ignores placement and accepts
                    // permutations of a group. A committed prefix must be exact.
                    if (!proposed.MatchesOffer(actual) || proposed.column != actual.column ||
                        !proposed.columns.AsSpan().SequenceEqual(actual.columns) ||
                        !proposed.materials.AsSpan().SequenceEqual(actual.materials)) return false;
                }
                return true;
            }

            internal void Publish(ComboHint hint)
            {
                if (stop.IsCancellationRequested || !Compatible(hint.moves)) return;
                incoming.Enqueue(hint);
                if (!firstPublished && hint.moves.Count > 0)
                {
                    firstPublished = true;
                    progress?.FirstRoute();
                }
            }

            internal void Advance(Move move)
            {
                move.fusionPool = null;
                var previous = prefix;
                var updated = new Move[previous.Length + 1];
                previous.CopyTo(updated, 0);
                updated[previous.Length] = move;
                prefix = updated;
            }

            internal void Collect()
            {
                while (incoming.TryDequeue(out var line)) routes.Add(line);
                for (int i = routes.Count - 1; i >= 0; i--)
                {
                    var line = routes[i];
                    if (!Compatible(line.moves) || line.moves.Count < prefix.Length ||
                        line.moves.Count == prefix.Length && line.lab.opponentTurn == null)
                        routes.RemoveAt(i);
                }
            }
        }

        LivePlan livePlan;
        int pacedRevision = -1;
        double due;
        CancellationTokenSource responseStop;

        void StopLivePlan()
        {
            var plan = livePlan;
            if (plan == null) return;
            livePlan = null;
            plan.stop.Cancel();
            ReportPlan(plan.worker, true);
            botLine = null;
            plannedTurn = -1;
        }

        internal void StopPracticePlanning()
        {
            StopLivePlan();
            pacedRevision = -1;
            if (responding == null) return;
            responseStop.Cancel();
            responding = null;
            practiceRevision = -1;
        }

        void StartLivePlan()
        {
            var plan = livePlan = new LivePlan();
            plannedTurn = state.Turn;
            expectedJournal = Save.moves.Count;
            nextCommand = 0;
            var sample = state.CalculatorSampleFor(1);
            var deck = practiceDeck;
            var goals = GoalsFor(1);
            var progress = planProgress = journal == null ? null : new PlanProgress();
            plan.progress = progress;
            journal?.AppendLine($"AI queued | turn {state.Turn} {state.CurrentPhase} command={expectedJournal+1} goals={goals.Count}");
            FlushDiagnostics();
            var token = plan.stop.Token;
            plan.worker = Task.Run(() => PlanTurnCore(sample, deck, goals, null, progress, plan), token);
        }

        static bool BetterLive(ComboHint a, ComboHint b)
        {
            if (b == null) return true;
            var x = a.lab;
            var y = b.lab;
            if (x.Tier.immediate != y.Tier.immediate) return x.Tier.immediate > y.Tier.immediate;
            if ((x.opponentTurn != null) != (y.opponentTurn != null)) return x.opponentTurn != null;
            if (x.damageMode != y.damageMode) return x.Tier.immediate == 1 ? x.damageMode : !x.damageMode;
            if (x.opponentTurn != null)
            {
                int order = x.CompareObjective(y).order;
                if (order != 0) return order < 0;
            }
            else
            {
                if (x.damageMode && x.damage != y.damage) return x.damage > y.damage;
                int order = a.boardValue.CompareTo(b.boardValue);
                if (order != 0) return order > 0;
            }
            if (a.HasTarget != b.HasTarget) return a.HasTarget;
            return a.moves.Count < b.moves.Count;
        }

        void SelectLiveRoute()
        {
            livePlan.Collect();
            ComboHint best = null;
            var routes = livePlan.routes;
            for (int i = routes.Count - 1; i >= 0; i--)
            {
                botLine = routes[i];
                if (!StillExpected()) routes.RemoveAt(i);
                else if (BetterLive(botLine, best)) best = botLine;
            }
            botLine = best;
        }

        static bool Strategic(Move offer) => offer.kind is Kind.Normal or Kind.Summon or Kind.SummonDefense
            or Kind.Activate or Kind.Attack or Kind.Position or Kind.Set;

        // Poll once per frame. One revision owns one deadline, including UI rebuilds.
        // The time source is unscaled and injected so Editor checks use the same path.
        internal bool PollPracticeMove(double now)
        {
            if (!BotSeat || Busy || Finished) return false;
            PracticeOptions(false);
            if (plannedTurn != state.Turn || state.ActivePlayer != 1) StopLivePlan();
            if (automaticMove.kind == Kind.Invalid) return false;
            if (pacedRevision != revision)
            {
                pacedRevision = revision;
                if (CanPlanTurn)
                {
                    if (livePlan != null && nextCommand > 0)
                    {
                        SelectLiveRoute();
                        if (botLine == null) StopLivePlan();
                    }
                    if (livePlan == null) StartLivePlan();
                }
                // Allow a fresh root extra time to rank the opening. Follow-ups
                // can draw on the ongoing search, including during short prompts.
                double strategicDelay = CanPlanTurn && nextCommand == 0 ? 5 : 1;
                double delay = automaticMove.kind switch
                {
                    Kind.Accept or Kind.Decline or Kind.Protect => 0.35,
                    Kind.Resolve or Kind.Damage or Kind.Review or Kind.NextTurn or Kind.Phase => 0,
                    _ => strategicDelay
                };
                if (botOffers != null && botOffers.Exists(Strategic))
                    delay = strategicDelay;
                due = now + delay;
            }
            if (livePlan != null && planProgress != null)
                ReportPlan(livePlan.worker, livePlan.worker.IsCompleted);
            if (now < due) return true;

            if (livePlan != null && automaticMove.kind != Kind.Review && inspectingSeat != 0)
                SelectLiveRoute();
            int prior = nextCommand;
            var selected = PhaseReturned ? automaticMove : PlannedBotMove(automaticMove, true);
            if (ReviewPhase(selected) || ReviewExtension(selected)) return false;
            if (livePlan != null && selected.kind != Kind.Review)
            {
                if (nextCommand > prior)
                {
                    livePlan.Advance(selected);
                    journal?.AppendLine($"AI {(prior == 0 ? "live step" : "reused")} {nextCommand} of {botLine.moves.Count} | {selected.kind} strategic={Strategic(selected)} candidates={livePlan.routes.Count}");
                }
                else StopLivePlan();
            }
            journal?.AppendLine($"Automatic command {Save.moves.Count+1}: {DescribeDecisionMove(state, selected)}");
            Commit(selected);
            if (Finished || plannedTurn != state.Turn) StopLivePlan();
            return false;
        }

        // Synchronous journal and parity checks use the full reference search.
        void PrepareJournalPlan()
        {
            if (!CanPlanTurn) return;
            if (botLine != null)
            {
                if (plannedTurn == state.Turn && StillExpected()) return;
                InvalidateTurn(plannedTurn != state.Turn ? "turn changed" : mismatch);
            }
            if (plannedTurn == state.Turn && plannedPhase == state.CurrentPhase &&
                plannedSecondMain == state.EraSecondMain) return;
            plannedTurn = state.Turn;
            plannedPhase = state.CurrentPhase;
            plannedSecondMain = state.EraSecondMain;
            expectedJournal = Save.moves.Count;
            nextCommand = 0;
            botLine = PlanTurnWithTrace(state.CalculatorSampleFor(1), practiceDeck, GoalsFor(1), journal);
        }

        static ComboHint PlanTurn(DuelState root, CardsDB deck, List<DuelDecks.Goal> goals) =>
            PlanTurnWithTrace(root, deck, goals, null);

        static ComboHint PlanTurnWithTrace(DuelState root, CardsDB deck, List<DuelDecks.Goal> goals, StringBuilder trace)
            => PlanTurnCore(root, deck, goals, trace, null);

        static ComboHint PlanTurnCore(DuelState root, CardsDB deck, List<DuelDecks.Goal> goals, StringBuilder trace, PlanProgress progress, LivePlan live = null)
        {
            Action<string> checkpoint = progress == null ? null : progress.Mark;
            var boards = DuelDecks.Goal.SearchBoards(goals);
            var targets = boards.FindAll(board => board.Requirements.Count != 0);
            trace?.AppendLine($"AI turn {root.Turn} | {root.CurrentPhase} | P2 LP {root.Life(1)} | alternatives reaching final ranking only");
            var attack = root.Turn > 1 ? Search("damage") : null;
            if (attack?.lab.Tier.immediate == 1)
            {
                trace?.AppendLine("Selected damage plan for an immediate win.");
                return attack;
            }
            var control = Search("disruption");
            trace?.AppendLine(control != null ? "Selected disruption plan (no immediate damage win)." :
                attack != null ? "No disruption plan. Using damage plan." : "No ranked plan. Using priority fallback.");
            return control ?? attack;

            ComboHint Search(string preset)
            {
                ComboHint best = null;
                int count = 0, winner = 0;
                bool stop = false, avoidBattle = false;
                trace?.AppendLine($"Search {preset} | projected end LP and zones are observations, incoming damage is opponent-turn only");
                Consider(null);
                if (targets.Count != 0) Consider(targets);
                trace?.AppendLine($"Winner #{winner} of {count} | end now ranked={stop} | line without attack ranked={avoidBattle}");
                return best;

                void Consider(List<DuelDecks.Goal> requested)
                {
                    progress?.Mark($"search {preset} layouts={requested?.Count ?? 0}");
                    var lines = live == null
                        ? SearchLiveBoards(root, deck, requested, preset, CancellationToken.None, checkpoint, null, null, null)
                        : SearchLiveBoards(root, deck, requested, preset, live.stop.Token, checkpoint, live.Publish, live.Compatible, boards);
                    progress?.Mark($"compare {preset} lines={lines.Count}");
                    foreach (var line in lines)
                    {
                        Rank(line);
                        // The same disruption can be reached before or after
                        // attacking. Both can be grouped under one result.
                        if (line.lab.variations != null)
                            foreach (var variation in line.lab.variations) Rank(variation);
                    }
                }

                void Rank(ComboHint line)
                {
                    live?.Publish(line);
                    var comparison = best == null ? (order: -1, reason: "first candidate") : line.lab.CompareObjective(best.lab);
                    int order = comparison.order;
                    string reason = comparison.reason;
                    if (order == 0)
                    {
                        order = best.HasTarget.CompareTo(line.HasTarget);
                        reason = "deck goal";
                    }
                    if (order == 0)
                    {
                        order = line.moves.Count.CompareTo(best.moves.Count);
                        reason = order == 0 ? "tie, keep earlier" : "fewer moves";
                    }
                    if (trace != null)
                    {
                        var board = line.lab;
                        var reply = board.opponentTurn;
                        trace.Append($"  #{++count} goal={line.goal?.Name ?? "-"} outcome={board.Tier.outcome} immediate={board.Tier.immediate} damage={board.damage}")
                            .AppendLine($" disruption={reply?.disruption} incoming={reply?.damageTaken} protection={board.profile?.protection} flexibility={board.profile?.flexibility} moves={line.moves.Count}");
                        bool attacks = false;
                        for (int i = 0; i < line.moves.Count; i++)
                        {
                            var move = line.moves[i];
                            attacks |= move.kind == Kind.Attack;
                            trace.Append("    ").AppendLine(DescribeDecisionMove(line.beforeMoves[i], move));
                        }
                        stop |= line.moves.Count == 0;
                        avoidBattle |= !attacks;
                        trace.AppendLine($"    Projected P2 LP={line.projectedLife} grave=[{string.Join(",",board.zones.grave)}] banished=[{string.Join(",",board.zones.banished)}]");
                        trace.AppendLine($"    {(order < 0 ? "lead" : "reject")} vs #{winner} by {reason}");
                    }
                    if (order < 0) { best = line; winner = count; }
                }
            }
        }

        string mismatch;
        void InvalidateTurn(string reason)
        {
            journal?.AppendLine($"Discard plan before step {nextCommand+1}: {reason}");
            botLine = null;
            plannedTurn = -1;
        }

        bool StillExpected()
        {
            mismatch = "intervening non-review command";
            // Passing priority does not change the board. Any intervening
            // command must be accounted for by a fresh search once settled.
            for (int i = expectedJournal; i < Save.moves.Count; i++)
                if (Save.moves[i].kind != Kind.Review) return false;
            if (nextCommand == botLine.moves.Count)
            {
                mismatch = "new draw after planned line";
                if (nextCommand == 0) return true;
                var previous = botLine.beforeMoves[nextCommand - 1];
                for (int i = 0; i < previous.Count; i++)
                    if (previous.Zone(i) == CardZone.Deck && state.Controller(i) == 1 &&
                        state.Zone(i) == CardZone.Hand && !ComboProjection.Selected(previous, 1,
                            botLine.moves[nextCommand - 1], i)) return false;
                return true;
            }
            var expected = botLine.beforeMoves[nextCommand];
            mismatch = "context, chain, cards or negation changed";
            if (!state.SameComboContext(expected) || state.ChainCount != expected.ChainCount ||
                !state.SameComboCards(expected, botLine.moves[nextCommand]) ||
                state.TopActivationNegated || state.TopEffectNegated || state.Count != expected.Count) return false;
            // Newly revealed draws can change the optimal continuation even
            // if they would not be consumed by the next command.
            mismatch = "zone or visible identity changed";
            for (int i = 0; i < state.Count; i++)
                if (state.Zone(i) != expected.Zone(i) || state.VisibleId(1, i) != expected.VisibleId(1, i)) return false;
            return true;
        }

        Move PlannedBotMove(Move fallback, bool live = false)
        {
            Move Fallback(string reason)
            {
                journal?.AppendLine($"Automatic priority: {reason}").Append(priorityTrace);
                return fallback;
            }
            if (responding != null)
            {
                var task = responding;
                responding = null;
                if (live && task.Status != TaskStatus.RanToCompletion)
                {
                    responseStop.Cancel();
                    if (task.IsFaulted) journal?.AppendLine(task.Exception.GetBaseException().ToString());
                    return Fallback("response deadline or interrupted search");
                }
                var answer = task.GetAwaiter().GetResult();
                journal?.Append(responseTrace);
                responseTrace = null;
                if (answer.kind != Kind.Invalid)
                    foreach (var offer in botOffers)
                        if (offer.boardRevision == revision && answer.MatchesOffer(offer)) return offer;
                return Fallback("no valid matching live response");
            }
            if (fallback.kind == Kind.Review || state.ActivePlayer != 1 || inspectingSeat == 0)
                return Fallback("review or response window");
            if (!live) PrepareJournalPlan();
            if (botLine == null || plannedTurn != state.Turn) return Fallback("no current turn plan");
            var offers = botOffers;
            if (!StillExpected())
            {
                InvalidateTurn(mismatch);
                return Fallback(mismatch);
            }
            if (nextCommand == botLine.moves.Count)
            {
                botLine = null;
                // Preserve the selected final board. Do not skip a response,
                // unresolved choice, mandatory battle or human placement.
                if (state.PendingChoice || state.ChainCount != 0 || state.EraBattle ||
                    fallback.kind == Kind.Activate && BotPriority(fallback) >= 750) return Fallback("plan complete, pending resolution or priority activation");
                foreach (var offer in offers)
                    if (offer.kind == Kind.Phase && offer.target == (int)Phase.End &&
                        BoardPlacements(offer).Length == 0)
                    {
                        journal?.AppendLine("Plan complete. End turn to preserve selected board.");
                        return offer;
                    }
                return Fallback("plan complete, no automatic End Phase offer");
            }
            var command = botLine.moves[nextCommand];
            foreach (var offer in offers)
            {
                if (!command.MatchesOffer(offer)) continue;
                var candidate = offer;
                if (!PrepareComboMove(ref candidate, command, botLine)) break;
                nextCommand++;
                journal?.AppendLine($"Execute planned step {nextCommand}/{botLine.moves.Count}");
                expectedJournal = Save.moves.Count + 1;
                return candidate;
            }
            InvalidateTurn("planned command unavailable or placement could not be prepared");
            return Fallback("unavailable planned move");
        }

        List<Row> PracticeOptions(bool unused)
        {
            if (Busy || Finished) return new List<Row>();
            if (practiceRevision == revision) return humanRows;
            automaticMove = default;
            priorityTrace = null;
            botOffers = null;
            responding = null;
            var moves = new List<Move>();
            var rows = Collect(moves);
            if (ReviewingPhase)
                for (int i = moves.Count - 1; i >= 0; i--)
                    if (moves[i].kind == Kind.Activate && PreviousEvent(moves[i].slot, moves[i].abilityIndex))
                    {
                        rows.RemoveAt(i);
                        moves.RemoveAt(i);
                    }
            int player = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            int review = moves.FindIndex(m => m.kind == Kind.Review);
            int resume = PhaseReturned ? moves.FindIndex(ResumePhase) : -1;
            if (resume >= 0 && player == 1)
            {
                automaticMove = moves[resume];
            }
            else if (review >= 0 && player == state.ActivePlayer &&
                (moves.Count == 1 || OtherSeatCanRespond(player)))
            {
                automaticMove = moves[review];
            }
            else if (player == 1)
            {
                botOffers = moves;
                automaticMove = SelectBotMove(moves);
                if (state.ActivePlayer != 1 && moves.Count > (state.PendingChoice ? 2 : 1))
                {
                    var sample = state.CalculatorSampleFor(player);
                    var trace = responseTrace = journal == null ? null : new StringBuilder();
                    responseStop = new CancellationTokenSource();
                    var token = responseStop.Token;
                    responding = Task.Run(() => OpponentTurnPlanner.SelectLive(sample, player, moves, trace, token), token);
                }
                // The turn player closes the response window. A summon by
                // the human's resolving link still belongs to the human.
                if ((automaticMove.kind == Kind.Resolve || automaticMove.kind == Kind.Phase ||
                    automaticMove.kind == Kind.NextTurn) &&
                    BoardPlacements(automaticMove).Length > 0)
                {
                    int index = moves.IndexOf(automaticMove);
                    humanRows = new List<Row> { rows[index] };
                    humanMoves = new List<Move> { automaticMove };
                    automaticMove = default;
                    practiceRevision = revision;
                    return humanRows;
                }
            }
            else if (review >= 0)
            {
                if (player == state.ActivePlayer)
                {
                    rows.RemoveAt(review);
                    moves.RemoveAt(review);
                }
                else if (moves.Count == 1)
                    automaticMove = moves[review];
                else
                    rows[review] = (Word("Pass"), Word("Pass"), rows[review].Item3);
            }
            humanRows = player == 0 && automaticMove.kind == Kind.Invalid ? rows : new List<Row>();
            humanMoves = humanRows == rows ? moves : null;
            practiceRevision = revision;
            return humanRows;
        }

        // One move per phone tick, including priority changes. Both a pass and
        // a switch of seats are journaled, so resuming cannot reopen the window.
        public bool StepBot()
        {
            if (!BotSeat || Busy || Finished) return false;
            PracticeOptions(false);
            if (automaticMove.kind == Kind.Invalid) return false;
            var selected = PlannedBotMove(automaticMove);
            journal?.AppendLine($"Automatic command {Save.moves.Count+1}: {DescribeDecisionMove(state, selected)}");
            Commit(selected);
            return true;
        }

        bool OtherSeatCanRespond(int active)
        {
            int n = Save.moves.Count;
            if (n > 0 && Save.moves[n-1].kind == Kind.Review) return false;
            if (LiveTiming && active == 1 && (n == 0 || !CanInterrupt(0, false))) return false;
            // A reaction played by the non-turn player returns priority to the
            // turn player. Do not immediately ask the respondent a second time.
            var candidates = new List<Activation>();
            state.CollectActivations(1-active, candidates);
            if (n > 1 && Save.moves[n-1].kind == Kind.Activate && Save.moves[n-2].kind == Kind.Review &&
                state.EraChainSource >= 0 && state.Controller(state.EraChainSource) != active)
                // A simultaneous trigger (for example the second Twin) still
                // belongs to the original event before the chain resolves.
                return active == 0 && candidates.Exists(a =>
                    state.EraCard(a.source).abilities[a.abilityIndex].timing == Timing.Trigger);
            return candidates.Count != 0;
        }

        Move SelectBotMove(List<Move> moves)
        {
            // Apply Duel Lab's response priorities to the Unity host's legal
            // offers. Score public information only. Stable ties follow deck order.
            int best = int.MinValue;
            priorityTrace = journal == null ? null : new StringBuilder("Priority scores (highest, first on ties)\n");
            Move selection = default;
            foreach (var move in moves)
            {
                int score = BotPriority(move);
                priorityTrace?.AppendLine($"  {score} {DescribeDecisionMove(state, move)}");
                if (score <= best) continue;
                best = score;
                selection = move;
            }
            return selection;
        }

        int BotPriority(Move move)
        {
            int s = move.slot;
            switch (move.kind)
            {
                case Kind.Activate:
                    var effect = state.EraCard(s).abilities[move.abilityIndex];
                    if (effect.mandatory) return 2000;
                    if (effect.timing == Timing.Trigger) return 900;
                    // Do not negate our own effect or indefinitely chain a
                    // repeatable quick effect to itself.
                    if (state.EraChainSource >= 0 && state.Controller(state.EraChainSource) == 1) return -1;
                    if (UsedThisTurn(move)) return -1;
                    if (effect.timing == Timing.Response) return 800;
                    if (effect.on == DuelEvent.Attack) return 750;
                    int target = move.target;
                    int threat = target >= 0 && state.Controller(target) == 0 ?
                        Power(state.VisibleAttack(1,target) ?? 0) : 0;
                    return 320 + threat;
                case Kind.Accept:
                    if (s < 0 && move.materials != null)
                    {
                        int score = 100 + move.materials.Length * 1000;
                        foreach (int member in move.materials)
                            if (state.ChoiceId(1, member) != 0 || state.BoardGroupVisible(1, member))
                                score += Power(state.EraCard(member).atk);
                        return score;
                    }
                    if (s < 0 || state.ChoiceId(1,s) == 0) return 100;
                    return 100 + Power(state.EraCard(s).atk);
                case Kind.Decline: return 1;
                case Kind.Resolve:
                case Kind.Damage: return 250;
                case Kind.Normal:
                case Kind.Summon:
                    if (UsedThisTurn(move)) return -1;
                    var card = state.EraCard(s);
                    int cost = 0;
                    if (move.materials != null)
                        foreach (int material in move.materials)
                            if (state.Zone(material) == CardZone.Monster && state.Controller(material) == 1)
                                cost += Math.Max(0, state.VisibleAttack(1,material) ?? 0);
                    // Avoid exchanging a stronger field solely for a weaker body.
                    return cost > card.atk && state.Turn > 1 && !state.EraSecondMain
                        ? -1 : 450 + Power(card.atk);
                case Kind.Set:
                    return state.EraCard(s).type == "Trap Card" ? 210 : 160;
                case Kind.Attack:
                    int atk = state.VisibleAttack(1,s) ?? 0;
                    if (move.target < 0) return 700 + Power(atk);
                    int defender = move.target;
                    if (state.VisibleId(1,defender) == 0) return 350 + Power(atk);
                    int opposing = (state.EraDefending(defender) ? state.VisibleDefense(1,defender)
                        : state.VisibleAttack(1,defender)) ?? 0;
                    if (atk <= opposing && !state.MachineMustAttack()) return -1;
                    return 550 + Power(opposing);
                case Kind.Phase:
                    return (Phase)move.target == Phase.Battle ? 90 : 50;
                case Kind.NextTurn: return 50;
                case Kind.Review: return 0;
                default: return int.MinValue;
            }
        }

        static int Power(int value) => Math.Min(100, Math.Max(0, value / 50));

        bool UsedThisTurn(Move candidate)
        {
            for (int i = Save.moves.Count-1; i >= 0; i--)
            {
                var previous = Save.moves[i];
                if (previous.kind == Kind.NextTurn) break;
                if (previous.kind == candidate.kind && previous.slot == candidate.slot &&
                    previous.abilityIndex == candidate.abilityIndex) return true;
            }
            return false;
        }
    }
}
