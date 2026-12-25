using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Card = CardsDB.CardInfo;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal static DuelState CalculatorOpening(CardsDB db, IReadOnlyList<int> hand, int turn = 1)
        {
            var sample = new DeckAnalysis(db).Opening(hand);
            // The supplied hand already includes any draw for going second.
            sample.Turn = turn;
            sample.OpeningProjection = true;
            return sample;
        }

        // Hypothetical slots leave every named search target in the deck.
        internal void AddAnyCard()
        {
            int slot = Count;
            cards.Add(new Copy { card = AnonymousCard, zone = CardZone.Hand, position = -1, parent = -1 });
            EquipmentAdded(slot);
        }

        // Like Duel Lab's planning sample, keep card slots and known deck
        // composition, but give the search no knowledge of actual draw order.
        internal DuelState CalculatorSample()
        {
            var sample = CalculatorSampleFor(ActivePlayer);
            // A set card's existence and position are public. It can be targeted
            // as a card, without disclosing or guessing the printed definition.
            for (int i = 0; i < sample.Count; i++)
            {
                var copy = sample.cards[i];
                if (copy.card != AnonymousCard || !Field(copy.zone) || copy.player == ActivePlayer) continue;
                copy.card = HiddenFieldCard;
                sample.cards[i] = copy;
            }
            return sample;
        }

        private static readonly Card HiddenFieldCard = new Card { type = "Unknown" };

#if UNITY_5_3_OR_NEWER
        internal const int CalculatorTargetId = int.MinValue + 1;
        private static readonly Card TargetMonster = new Card {
            id = CalculatorTargetId, name = "Placeholder", type = "Effect Monster" };
        private static readonly Card TargetBackRow = new Card {
            id = CalculatorTargetId, name = "Placeholder", type = "Spell Card" };

        // Only called on an opponent-turn preview fork. Placing a target is
        // neither a summon nor a play and must not produce events or triggers.
        internal bool AddCalculatorTargets(int owner, int monsters, int backRows, DuelAbility effect)
        {
            bool special = effect.target?.special == true || effect.secondTarget?.special == true;
            foreach (var step in effect.steps)
                if (step is CardAction { choice: { special: true } } card && card.choice.side != Side.Mine)
                    special = true;
            for (int i = 0; i < monsters + backRows; i++)
            {
                bool monster = i < monsters;
                int position = monster ? Placement(owner, false, false) : -1;
                if (monster ? position < 0 : !HasBackRowSpace(owner)) return false;
                int slot = Count;
                cards.Add(new Copy { card = monster ? TargetMonster : TargetBackRow,
                    zone = monster ? CardZone.Monster : CardZone.BackRow,
                    owner = owner, player = owner, position = position, parent = -1, up = true,
                    special = monster && special });
                EquipmentAdded(slot);
            }
            return true;
        }
#endif

        internal DuelState CalculatorSampleFor(int viewer)
        {
            var sample = Fork();
            sample.deck.Sort();
            sample.ShuffleOpening(137);
            sample.Shuffle(1);
            for (int i = 0; i < Count; i++)
                if (Controller(i) != viewer && VisibleId(viewer, i) == 0)
                    sample.MaskCalculatorCard(i);
            return sample;
        }

        internal void MaskCalculatorCard(int slot)
        {
            // Spent material slots carry no private information. Masking one would change
            // the next generated slot index and make a planned payment diverge from replay.
            if (cards.Read(slot).card == materialToken) return;
            IgnoreBoardDraw(Controller(slot), slot);
            var copy = cards[slot];
            copy.originalAttack = copy.originalDefense = copy.copiedName = copy.eraActorId = 0;
            copy.eraOriginal = null;
            cards[slot] = copy;
        }
    }

    public sealed partial class EraDuelHost
    {
#if !DUEL_BRIDGE
        internal bool CanCalculateCombo => !Busy && !Finished && Viewer == state.ActivePlayer &&
            !state.PendingChoice && state.ChainCount == 0 && !state.EraBattle &&
            (state.CurrentPhase == Phase.Main || state.CurrentPhase == Phase.Battle);
#endif

        internal sealed class ComboHint
        {
            internal OpeningProgress exploration;
            internal BoardRanking lab;
            internal int projectedLife;
            internal int hand, damage, power, layout, monsters, grave, actions, summons, disruptions;
            internal readonly List<Card> field = new List<Card>();
            internal EraDuelHost host;
            internal long revision;
            internal int player;
            internal DuelDecks.Goal goal;
            internal int endboardIndex = -1;
            internal string similarityKey;
            internal bool HasTarget => goal != null;
            internal EraBoardEvaluation.Value boardValue;
            internal bool TargetMatches(DuelState state) => goal == null || goal.Matches(state, player);
            internal readonly List<Move> moves = new List<Move>();
            internal readonly List<DuelState> beforeMoves = new List<DuelState>();
            internal readonly List<ComboStep> steps = new List<ComboStep>();
        }

        // Store definition references only. Localization is done on the UI thread.
        internal sealed class ComboStep
        {
            internal string action;
            internal Card card;
            internal int effect;
            internal readonly List<ComboPlacement> arrivals = new List<ComboPlacement>();
            internal readonly List<Card> payment = new List<Card>();
            internal readonly List<Card> targets = new List<Card>();
        }

        internal sealed class ComboPlacement
        {
            internal int column;
            internal bool opponent, free, backRow;
            internal Card card;
        }

        static bool TryPlanPlacement(DuelState parent, int player, DuelDecks.Goal goal,
            ref Move move, out DuelState after, int[] preferred = null)
        {
            int branches = 0;
            move.columns = null;
            move.column = null;
            after = ComboProjection.Project(parent, player, goal, ref move, ref branches,
                1400, CancellationToken.None, out _, preferred);
            return after != null;
        }

        static DuelDecks.Goal[] SingleGoal(DuelDecks.Goal goal) => goal == null ? null : new[] { goal };

#if !DUEL_BRIDGE
        internal Task<List<ComboHint>> CalculateComboAsync(CancellationToken cancellation) =>
            CalculateGoalAsync(cancellation, null);

        // Resolve Unity paths on the main thread. Headless reference checks opt
        // into a temporary directory explicitly and never use the user's cache.
#if UNITY_EDITOR
        internal static string TestKnowledgeDirectory;
#endif
        static string PlayerKnowledge(Action<int> progress)
        {
            if (progress == null) return null;
#if UNITY_EDITOR
            if (!UnityEngine.Application.isPlaying) return TestKnowledgeDirectory;
#endif
            return Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "ComboKnowledge");
        }

        internal Task<List<ComboHint>> CalculatePhasedGoalAsync(CancellationToken token, DuelDecks.Goal goal,
            Action<int> progress, string preset)
            => CalculateLiveAsync(token, SingleGoal(goal), progress, preset, false);

        internal Task<List<ComboHint>> CalculatePhasedEndboardsAsync(CancellationToken token,
            IReadOnlyList<DuelDecks.Goal> goals, Action<int> progress, string preset)
            => CalculateLiveAsync(token, goals, progress, preset, true);

        Task<List<ComboHint>> CalculateLiveAsync(CancellationToken token,
            IReadOnlyList<DuelDecks.Goal> goals, Action<int> progress, string preset, bool includeRegular)
        {
            if (!CanCalculateCombo) throw new InvalidOperationException("Not an open duel decision.");
            var root = state.CalculatorSample();
            var deck = plannerDecks[root.ActivePlayer];
            var boards = DuelDecks.Goal.SearchBoards(goals);
            int revision = Save.moves.Count;
            string directory = preset == "standard" ? PlayerKnowledge(progress) : null;
            return ComboAcceleration.Run(() =>
            {
                var objective = preset == "standard" ? null : new DisruptionSearch(deck, root, preset, phased: true, calculator: true);
                var hints = SearchCalculator(root, token, boards, this, revision, deck, includeRegular,
                    knowledgeDirectory: directory, objective: objective);
                if (objective != null) BoardRanking.Assign(hints);
                return hints;
            }, token, progress);
        }

        // Caller supplies an already masked live snapshot. No opening witnesses
        // or scripted response steps are included in the executable journal.
        internal static List<ComboHint> SearchPhased(DuelState root, CardsDB deck, DuelDecks.Goal goal,
            string preset, CancellationToken token)
            => SearchLivePhased(root, deck, goal, preset, token, null, null);

        // Only practice supplies an incremental consumer. Reference searches
        // retain the original training, passes and deterministic ranking.
        internal static List<ComboHint> SearchLivePhased(DuelState root, CardsDB deck, DuelDecks.Goal goal,
            string preset, CancellationToken token, Action<string> checkpoint, Action<ComboHint> publish,
            Func<IReadOnlyList<Move>, bool> compatible = null, IReadOnlyList<DuelDecks.Goal> guidance = null)
            => SearchLiveBoards(root, deck, DuelDecks.Goal.SearchBoards(SingleGoal(goal)), preset, token,
                checkpoint, publish, compatible, DuelDecks.Goal.SearchBoards(guidance));

        static List<ComboHint> SearchLiveBoards(DuelState root, CardsDB deck, IReadOnlyList<DuelDecks.Goal> boards,
            string preset, CancellationToken token, Action<string> checkpoint, Action<ComboHint> publish,
            Func<IReadOnlyList<Move>, bool> compatible, IReadOnlyList<DuelDecks.Goal> guidance)
        {
            token.ThrowIfCancellationRequested();
            var objective = new DisruptionSearch(deck, root, preset, phased: true);
            var hints = ComboProjection.Search(root, token, boards, null, 0, deck, objective.evaluator,
                liveObjective: objective, checkpoint: checkpoint, publish: publish, compatible: compatible, guidance: guidance);
            checkpoint?.Invoke("assign rankings");
            BoardRanking.Assign(hints);
            return hints;
        }

        internal Task<List<ComboHint>> CalculateGoalAsync(CancellationToken cancellation, DuelDecks.Goal goal) =>
            CalculateGoalWithProgressAsync(cancellation, goal, null);

        internal Task<List<ComboHint>> CalculateGoalWithProgressAsync(CancellationToken cancellation,
            DuelDecks.Goal goal, Action<int> progress)
            => CalculatePhasedGoalAsync(cancellation, goal, progress, "standard");

#endif
        internal static Task<List<ComboHint>> CalculateOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, DuelDecks.Goal goal, CancellationToken cancellation) =>
            CalculateOpeningWithProgressAsync(catalog, draft, hand, goal, cancellation, null);

        internal static Task<List<ComboHint>> CalculateOpeningWithProgressAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, DuelDecks.Goal goal, CancellationToken cancellation, Action<int> progress)
            => CalculateTrackedOpeningAsync(catalog, draft, hand, goal, cancellation, progress, draft.Name, null);

        static readonly SemaphoreSlim openingWriter = new SemaphoreSlim(1, 1);
        // Temporary deck edits never replace the last saved deck's frontier.
        // Keep draft exploration separate until the deck file is committed.
        // The same editable deck can be calculated in several modes and turns.
        // A completed prefix must never suppress another policy's search.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DuelDecks.Draft,
            Dictionary<string, List<OpeningMemory>>> editing = new();

        static List<OpeningMemory> Versions(DuelDecks.Draft draft, string directory)
        {
            var modes = editing.GetOrCreateValue(draft);
            if (!modes.TryGetValue(directory, out var versions))
                modes.Add(directory, versions = new List<OpeningMemory>());
            return versions;
        }

        static void RestoreDraft(OpeningMemory target, List<OpeningMemory> versions)
        {
            var version = versions.Find(v => v.fingerprint == target.fingerprint);
            if (version == null) return;
            target.nodes.Clear();
#if UNITY_5_3_OR_NEWER
            target.retired = version.retired;
            target.completedHands.Clear();
            target.completedHands.UnionWith(version.completedHands);
#endif
            foreach (var n in version.nodes)
                target.nodes.Add(new OpeningMemory.Node { hand = n.hand, parent = n.parent, play = n.play, done = n.done });
            target.winners.Clear();
            target.winners.AddRange(version.winners);
            target.limited = version.limited;
        }

        internal static Task CommitOpeningEditAsync(DeckCatalog catalog, DuelDecks.Draft draft, string identity)
        {
#if DUEL_BRIDGE
            string directory = PlayerCalculator.KnowledgeDirectory;
#else
            string directory = PlayerKnowledge(_ => { });
#endif
            string json = draft.Json();
            if (string.IsNullOrEmpty(directory)) return Task.CompletedTask;
            return Task.Run(() =>
            {
                openingWriter.Wait();
                try
                {
                    var deck = catalog.FromDraftJson(json);
                    var modes = editing.GetOrCreateValue(draft);
                    var paths = new HashSet<string>(modes.Keys) { directory };
                    foreach (var path in paths)
                    {
                        var memory = OpeningMemory.Load(path, deck, CancellationToken.None, identity);
                        var versions = Versions(draft, path);
                        if (versions.Count == 0 && memory.prior == null) { modes.Remove(path); continue; }
                        RestoreDraft(memory, versions);
                        var study = new OpeningStudy(memory, null);
                        int turn = Path.GetFileName(path) == "Turn2" ? 2 : 1;
                        ComboProjection.Migrate(study, memory.prior, deck, CancellationToken.None, turn);
                        foreach (var version in versions)
                            if (version.fingerprint != memory.fingerprint)
                                ComboProjection.Migrate(study, version, deck, CancellationToken.None, turn);
                        if (memory.Save(CancellationToken.None)) modes.Remove(path);
                    }
                    if (modes.Count == 0) editing.Remove(draft);
                }
                finally { openingWriter.Release(); }
            });
        }

        internal static Task<List<ComboHint>> CalculatePhasedOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, DuelDecks.Goal goal, CancellationToken cancellation, Action<int> progress,
            string identity, Action<OpeningProgress> coverage, bool unsaved, string preset, int turn)
            => CalculateRankedOpeningAsync(catalog, draft, hand, SingleGoal(goal), cancellation, progress,
                identity, coverage, unsaved, preset, turn, false);

        internal static Task<List<ComboHint>> CalculatePhasedEndboardsOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, IReadOnlyList<DuelDecks.Goal> goals, CancellationToken cancellation, Action<int> progress,
            string identity, Action<OpeningProgress> coverage, bool unsaved, string preset, int turn)
            => CalculateRankedOpeningAsync(catalog, draft, hand, goals, cancellation, progress,
                identity, coverage, unsaved, preset, turn, true);

        static async Task<List<ComboHint>> CalculateRankedOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, IReadOnlyList<DuelDecks.Goal> goals, CancellationToken cancellation, Action<int> progress,
            string identity, Action<OpeningProgress> coverage, bool unsaved, string preset, int turn, bool includeRegular)
        {
            var hints = await SearchOpeningAsync(catalog, draft, draft.Json(), hand, goals, cancellation, progress,
                identity, coverage, unsaved, preset, turn, preset != "standard", null, includeRegular: includeRegular).ConfigureAwait(false);
            if (preset != "standard") BoardRanking.Assign(hints);
            return hints;
        }

        internal static Task<List<ComboHint>> CalculateTrackedOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            IReadOnlyList<int> hand, DuelDecks.Goal goal, CancellationToken cancellation, Action<int> progress,
            string identity, Action<OpeningProgress> coverage, bool unsaved = false,
            string preset = "standard", int turn = 1, bool phased = false)
            => SearchOpeningAsync(catalog, draft, draft.Json(), hand, SingleGoal(goal), cancellation, progress,
                identity, coverage, unsaved, preset, turn, phased, null);

        static Task<List<ComboHint>> SearchOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft, string json,
            IReadOnlyList<int> hand, IReadOnlyList<DuelDecks.Goal> goals, CancellationToken cancellation, Action<int> progress,
            string identity, Action<OpeningProgress> coverage, bool unsaved,
            string preset, int turn, bool phased, Action<OpeningStudy, OpeningProgress> afterSearch,
            int deferred = 0, bool includeRegular = false)
        {
            var target = DuelDecks.Goal.SearchBoards(goals);
            var opening = new List<int>(hand);
            opening.Sort();
            var handKey = string.Join(",", opening);
#if DUEL_BRIDGE
            string directory = progress == null ? null : PlayerCalculator.KnowledgeDirectory;
#else
            string directory = PlayerKnowledge(progress);
#endif
            if (phased && !string.IsNullOrEmpty(directory)) directory = Path.Combine(directory, "Phased");
            bool focused = preset != "standard";
            return ComboAcceleration.Run(() =>
            {
                var deck = catalog.FromDraftJson(json);
                int any = opening.RemoveAll(id => id == 0);
                var sample = DuelState.CalculatorOpening(deck, opening, turn);
                for (int i = 0; i < any; i++) sample.AddAnyCard();
                cancellation.ThrowIfCancellationRequested();
                if (focused && string.IsNullOrEmpty(directory))
                    return SearchCalculator(sample, cancellation, target, null, 0, deck, includeRegular, catalog: catalog,
                        study: new OpeningStudy(OpeningMemory.Load(null, deck, cancellation), handKey)
                            { objective = new DisruptionSearch(deck, sample, preset, phased, calculator: true) }, knowledgeDirectory: "");
                if (string.IsNullOrEmpty(directory))
                    return SearchCalculator(sample, cancellation, target, null, 0, deck, includeRegular, catalog: catalog,
                        knowledgeDirectory: directory);
                openingWriter.Wait(cancellation);
                try
                {
                    var progressDirectory = DisruptionSearch.DirectoryFor(directory, preset, turn);
                    var memory = OpeningMemory.Load(progressDirectory, deck, cancellation, identity);
                    var versions = unsaved ? Versions(draft, progressDirectory) : null;
                    if (unsaved) RestoreDraft(memory, versions);
                    var study = new OpeningStudy(memory, handKey, afterSearch != null);
#if UNITY_5_3_OR_NEWER
                    study.deferred = deferred;
#endif
                    if (focused) study.objective = new DisruptionSearch(deck, sample, preset, phased, calculator: true);
                    // Share positive evidence only. One preset's completed prefixes
                    // must never suppress exploration under another objective.
                    if (focused
#if DUEL_BRIDGE
                        || preset == "standard"
#endif
                       ) study.shared = DisruptionSearch.Shared(directory, progressDirectory, deck, cancellation, identity);
                    if (!study.resumed)
                    {
                        ComboProjection.Migrate(study, memory.prior, deck, cancellation, turn);
                        if (unsaved) foreach (var version in versions)
                            if (version.fingerprint != memory.fingerprint)
                                ComboProjection.Migrate(study, version, deck, cancellation, turn);
                    }
                    var hints = SearchCalculator(sample, cancellation, target, null, 0, deck, includeRegular, catalog: catalog,
                        knowledgeDirectory: directory, study: study);
                    cancellation.ThrowIfCancellationRequested();
#if UNITY_5_3_OR_NEWER
                    study.Compact(cancellation);
#endif
                    if (unsaved)
                    {
                        memory.prior = null;
                        versions.RemoveAll(v => v.fingerprint == memory.fingerprint);
                        if (versions.Count == 4) versions.RemoveAt(0);
                        versions.Add(memory);
                    }
                    var stats = study.Progress(!unsaved && memory.Save(cancellation));
#if !DUEL_BRIDGE
                    // Draft knowledge is retained in memory until the deck is saved.
                    stats.limited = memory.limited;
#endif
                    foreach (var hint in hints) hint.exploration = stats;
                    afterSearch?.Invoke(study, stats);
                    coverage?.Invoke(stats);
                    return hints;
                }
                finally { openingWriter.Release(); }
            }, cancellation, progress);
        }

        // Keep the unrestricted search first so a saved goal's witnesses cannot
        // suppress ordinary exploration. Both passes use the same masked state,
        // opening transaction and cancellation token, but independent objectives.
        static List<ComboHint> SearchCalculator(DuelState root, CancellationToken token,
            List<DuelDecks.Goal> boards, EraDuelHost host, int revision, CardsDB deck, bool includeRegular,
            DeckCatalog catalog = null, string knowledgeDirectory = null, OpeningStudy study = null,
            DisruptionSearch objective = null)
        {
            List<ComboHint> Search(List<DuelDecks.Goal> targets, ComboProjection.CalculatorPass pass) =>
                ComboProjection.Search(root, token, targets, host, revision, deck, catalog: catalog,
                    knowledgeDirectory: knowledgeDirectory, study: study, liveObjective: objective, calculator: pass);

            if (!includeRegular || boards.Count == 0) return Search(boards, null);

            var pass = new ComboProjection.CalculatorPass { regularLimit = ComboTraining.DisplayLimit + boards.Count };
            ComboAcceleration.Current?.BeginCalculatorPass(0);
            var regular = Search(null, pass);
            token.ThrowIfCancellationRequested();
            ComboAcceleration.Current?.BeginCalculatorPass(1);
            objective ??= study?.objective;
            if (objective != null)
                objective = new DisruptionSearch(deck, root, objective.preset, objective.phased, calculator: true);
            var results = Search(boards, pass);
            token.ThrowIfCancellationRequested();

            var represented = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hint in results)
                if (hint.similarityKey != null) represented.Add(hint.similarityKey);
            int remaining = ComboTraining.DisplayLimit;
            foreach (var hint in regular)
            {
                if (represented.Contains(hint.similarityKey)) continue;
                results.Add(hint);
                if (--remaining == 0) break;
            }
            if (objective?.Advantage == true)
            {
                // Compare both sets against one peak per outcome. Using each
                // search's own tolerance here would make rank comparisons asymmetric.
                var peaks = new Dictionary<(int, int), double>();
                foreach (var hint in results)
                    if (hint.lab.disruptionPeak is double peak)
                        peaks[hint.lab.Tier] = Math.Max(peaks.GetValueOrDefault(hint.lab.Tier), peak);
                foreach (var hint in results)
                    if (peaks.TryGetValue(hint.lab.Tier, out double peak)) hint.lab.disruptionPeak = peak;
            }
            return results;
        }

        static partial class ComboProjection
        {
            // Replay each prefix from the parent. Later arrivals can depend on
            // the chosen Link arrows or share an EMZ with the opposite seat.
            internal static DuelState Project(DuelState parent, int player, DuelDecks.Goal goal,
                ref Move move, ref int branches, int limit, CancellationToken token,
                out List<ComboPlacement> arrivals, int[] preferred = null)
            {
                arrivals = null;
                bool place = goal != null && move.kind != Kind.Attack && move.kind != Kind.Damage &&
                    move.kind != Kind.Position;
                if (place && move.kind == Kind.Activate)
                {
                    var ability = parent.EraCard(move.slot).abilities[move.abilityIndex];
                    place = !ability.toCenter && (ability.inherent || ability.play);
                }
                if (branches >= limit) return null;
                token.ThrowIfCancellationRequested();
                branches++;
                var fork = parent.Fork();
                var pick = place ? new DuelState.BoardPlacement
                    { viewer = player, calculator = true, requested = move.columns } : null;
                try { Play(fork, move, player, pick); }
                catch (InvalidDataException) { return null; }
                if (pick == null || pick.steps.Count == pick.Index)
                    return preferred == null || pick?.Index == preferred.Length ? fork : null;
                var next = pick.Next;
                if (next == null || preferred != null && preferred.Length <= pick.Index) return null;

                // A legal first placement may leave no slot for a later arrival.
                // Retry the other legal prefixes within this command's budget.
                int tried = 0;
                while (branches < limit)
                {
                    int column = Destination(next, goal, player, preferred?[pick.Index] ?? -1, tried, out bool free);
                    if (column < 0) break;
                    tried |= 1 << column;
                    var attempt = move;
                    Array.Resize(ref attempt.columns, pick.Index + 1);
                    attempt.columns[pick.Index] = column;
                    var result = Project(parent, player, goal, ref attempt, ref branches, limit,
                        token, out var remaining, preferred);
                    if (result == null) continue;
                    move = attempt;
                    if (preferred == null)
                    {
                        arrivals = remaining ?? new List<ComboPlacement>();
                        arrivals.Insert(0, new ComboPlacement {
                            opponent = next.seat != player, free = free, column = column, backRow = next.backRow,
                            card = fork.VisibleId(player, next.slot) == 0 ? null : fork.EraCard(next.slot)
                        });
                    }
                    return result;
                }
                return null;
            }

            static int Destination(DuelState.BoardLocation next, DuelDecks.Goal goal, int player,
                int preferred, int tried, out bool free)
            {
                var zone = next.backRow ? CardZone.BackRow : CardZone.Monster;
                bool Applies(DuelDecks.Requirement r) => r.Column >= 0 && r.Zone == zone &&
                    r.Controller(player) == next.seat && r.CardId == next.cardId;
                int reserved = 0, required = 0, allowed = 0;
                foreach (var r in goal.Requirements)
                {
                    if (r.Zone != zone || r.Column < 0) continue;
                    if (Applies(r)) required |= 1 << r.Column;
                    else if (r.Controller(player) == next.seat || !next.backRow && r.Column >= 5)
                        reserved |= 1 << r.Column;
                }
                foreach (var r in goal.Placements)
                {
                    if (r.Zone != zone || r.Column < 0) continue;
                    if (Applies(r)) allowed |= 1 << r.Column;
                    else if (r.Controller(player) == next.seat || !next.backRow && r.Column >= 5)
                        reserved |= 1 << r.Column;
                }
                // Explicit intermediate rules constrain each matching arrival.
                // A final column is a preference until the settled-state check:
                // an extra copy of the same card can be used as material.
                int result = -1, best = -1;
                foreach (int column in next.options)
                {
                    int bit = 1 << column;
                    if ((tried & bit) != 0 || allowed != 0 && (allowed & bit) == 0) continue;
                    int priority = column == preferred ? 3 : (required & bit) != 0 ? 2 :
                        (reserved & bit) != 0 ? 0 : 1;
                    if (priority > best) { result = column; best = priority; }
                }
                free = allowed == 0 && (result < 0 || (required & (1 << result)) == 0);
                if (preferred >= 0 && (required & (1 << preferred)) != 0 && result != preferred)
                    return -1;
                return result;
            }

            internal static bool Selected(DuelState before, int player, Move move, int slot)
            {
                if (move.kind == Kind.Accept && (move.slot == slot ||
                    move.materials != null && Array.IndexOf(move.materials, slot) >= 0))
                    return before.ChoiceId(player, slot) != 0 || before.BoardGroupVisible(player, slot);
                return move.kind == Kind.Activate && before.Controller(slot) == player &&
                    (move.cost == slot || move.materials != null && Array.IndexOf(move.materials, slot) >= 0);
            }

            internal static IEnumerable<Move> PendingMoves(DuelState s) => Moves(s, false, s.ChoosingPlayer);

            static IEnumerable<Move> Moves(DuelState s, bool targeted, int? chooser = null)
            {
                int p = chooser ?? s.ActivePlayer;
                if (s.PendingChoice)
                {
                    if (s.ChoosingPlayer != p) yield break;
                    bool grouped = false;
                    foreach (var group in s.BoardGroups())
                    {
                        grouped = true;
                        yield return new Move(Kind.Accept, materials: group);
                    }
                    if (!grouped)
                    {
                        var choices = new List<int>();
                        s.CollectChoices(p, choices);
                        if (!s.PendingOpening && s.PendingHallowed)
                        {
                            foreach (int slot in choices)
                                foreach (var group in s.HallowedGroups(slot))
                                    yield return new Move(Kind.Accept, slot, materials: group);
                        }
                        else if (!s.PendingOpening && (s.EraFusionChoice ||
                            s.PendingAction is StrikerAction { kind: StrikerKind.Link }))
                        {
                            var groups = new List<SummonOffer>();
                            s.CollectSummons(p, groups);
                            foreach (var g in groups)
                                if (choices.Contains(g.slot))
                                    yield return new Move(Kind.Accept, g.slot, materials: g.materials);
                        }
                        else foreach (int slot in choices)
                        {
                            yield return new Move(Kind.Accept, slot);
                            if (!s.PendingOpening && s.PendingSearchChoice)
                                yield return new Move(Kind.Accept, slot) { setSearch = true };
                        }
                        if (s.MaySkip && choices.Count == 0) yield return new Move(Kind.Accept);
                    }
                    if (s.MaySkip) yield return new Move(Kind.Decline);
                    yield break;
                }

                var offers = new List<Activation>();
                s.CollectActivations(p, offers);
                bool mandatory = offers.Exists(a => s.EraCard(a.source).abilities[a.abilityIndex].mandatory);
                if (!mandatory)
                {
                    var other = new List<Activation>();
                    s.CollectActivations(1-p, other);
                    if (other.Exists(a => s.EraCard(a.source).abilities[a.abilityIndex].mandatory)) yield break;
                }
                if (!mandatory && s.ChainCount > 0)
                {
                    yield return new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady };
                    yield break;
                }
                foreach (var a in offers)
                {
                    var ability = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (ability.mandatory == mandatory && s.VisibleId(p, a.source) != 0)
                        yield return new Move(a, ability.id);
                }
                if (mandatory) yield break;
                if (s.EraBattle)
                {
                    yield return new Move(Kind.Damage);
                    yield break;
                }
                if (s.CurrentPhase == Phase.Battle)
                {
                    for (int i = 0; i < s.Count; i++)
                    {
                        if (s.Controller(i) != p || s.Zone(i) != CardZone.Monster) continue;
                        var payments = s.AttackPayments(i);
                        for (int k = 0; k < (payments?.Count ?? 1); k++)
                        {
                            int[] cost = payments == null ? null : new[] { payments[k] };
                            yield return new Move(Kind.Attack, i, -1, cost);
                            for (int j = 0; j < s.Count; j++)
                                if (s.Controller(j) != p && s.Zone(j) == CardZone.Monster && s.VisibleId(p, j) != 0)
                                    yield return new Move(Kind.Attack, i, j, cost);
                        }
                    }
                    if (!s.MachineMustAttack()) yield return new Move(Kind.Phase, target: (int)Phase.Main);
                    yield break;
                }

                var summons = new List<SummonOffer>();
                s.CollectSummons(p, summons);
                foreach (var g in summons)
                    if (s.VisibleId(p, g.slot) != 0)
                    {
                        yield return new Move(g.normal ? Kind.Normal : Kind.Summon, g.slot, materials:g.materials);
                        if (targeted && !g.normal && s.EraCard(g.slot).linkRating == 0)
                            yield return new Move(Kind.SummonDefense, g.slot, materials:g.materials);
                    }
                if (s.Turn > 1 && !s.EraSecondMain) yield return new Move(Kind.Phase, target:(int)Phase.Battle);
                for (int i = 0; i < s.Count; i++)
                    if (targeted && s.EraCanChangePosition(i))
                        yield return new Move(Kind.Position, i);
                    else if (s.Controller(i) == p && s.Zone(i) == CardZone.Hand &&
                        (s.EraCard(i).type == "Trap Card" || targeted && s.EraCard(i).type == "Spell Card"))
                        yield return new Move(Kind.Set, i);
            }

            static ComboStep Describe(DuelState s, Move move)
            {
                if (move.kind == Kind.Damage || move.kind == Kind.Resolve) return null;
                Card Name(int i) => i >= 0 && (s.VisibleId(s.ActivePlayer, i) != 0 ||
                    s.ChoiceId(s.ActivePlayer, i) != 0 || s.BoardGroupVisible(s.ActivePlayer, i) ||
                    s.Zone(i) == CardZone.Deck && s.Controller(i) == s.ActivePlayer &&
                    move.kind != Kind.Accept) ? s.EraCard(i) : null;
                var step = new ComboStep { card = Name(move.slot) };
                void Add(List<Card> list, int[] group, int individual)
                {
                    Card Item(int slot) => slot >= 0 && s.Zone(slot) == CardZone.Hand &&
                        s.Controller(slot) == s.ActivePlayer && s.EraCard(slot).id == 0 ? s.EraCard(slot) : Name(slot);
                    if (group != null) foreach (int member in group) list.Add(Item(member));
                    else if (individual >= 0) list.Add(Item(individual));
                }
                switch (move.kind)
                {
                    case Kind.Normal: step.action = "Normal summon"; break;
                    case Kind.Summon: step.action = "Special summon"; break;
                    case Kind.SummonDefense: step.action = "Summon DEF"; break;
                    case Kind.Position: step.action = "Change position"; break;
                    case Kind.Set: step.action = "Set"; break;
                    case Kind.Activate:
                        step.action = "Activate";
                        step.effect = DuelAbility.DisplayNumber(move.slot >= 0 ? s.EraCard(move.slot) : null, move.abilityIndex);
                        Add(step.payment, move.materials, move.cost);
                        Add(step.targets, move.targets, move.target);
                        if (move.targets == null && move.secondTarget >= 0) Add(step.targets, null, move.secondTarget);
                        break;
                    case Kind.Accept:
                        if (s.AnyHandChoice(move.slot)) step.card = s.EraCard(move.slot);
                        if (s.AnyDiscard(move.slot))
                        {
                            step.card = null;
                            step.action = "Calc discardAny";
                            break;
                        }
                        step.action = move.setSearch ? "Set" : move.slot >= 0 && step.card == null ?
                            "Top of deck" : move.slot < 0 && move.materials == null ? "Calc confirm" :
                            !s.PendingOpening && s.PendingAction is ZoneAction change ?
                            change.to == CardZone.Hand ? "Calc hand" : change.to == CardZone.Monster ?
                            "Special summon" : "Calc select" : "Calc select";
                        break;
                    case Kind.Decline: step.action = "Calc skip"; break;
                    case Kind.Phase: step.action = (Phase)move.target == Phase.Battle ? "Battle" : "Main 2"; break;
                    case Kind.Attack:
                        step.action = move.target < 0 ? "Direct attack" : "Board attack";
                        if (move.target >= 0) step.targets.Add(Name(move.target));
                        break;
                }
                if (move.kind == Kind.Attack || move.kind == Kind.Normal || move.kind == Kind.Summon || move.kind == Kind.SummonDefense ||
                    move.kind == Kind.Accept && move.slot >= 0 && move.materials != null)
                    Add(step.payment, move.materials, -1);
                else if (move.kind != Kind.Activate) Add(step.targets, move.materials, -1);
                return step;
            }
        }
    }
}
