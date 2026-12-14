using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    // Bridge-only access. Hidden definitions and physical deck indices never leave this process.
    public sealed partial class DuelState
    {
        internal bool BoardDown(int i) => !cards[i].up && Zone(i) is CardZone.Monster or CardZone.BackRow;
        internal bool BoardPending(int i) => returning.Exists(r => r.slot == i && StillHere(i, r.revision));
        internal string BoardName(int id) => id == 0 ? "Unknown" : catalog.GetDefinition(id).name;
        internal bool MatchesCheckpoint(DuelState other) =>
            cards.SequenceEqual(other.cards) && deck.SequenceEqual(other.deck) &&
            life.SequenceEqual(other.life) && columns.SequenceEqual(other.columns) &&
            equipment.SequenceEqual(other.equipment) && returning.SequenceEqual(other.returning) &&
            events.SequenceEqual(other.events) && modifiers.SequenceEqual(other.modifiers) &&
            Turn == other.Turn && ActivePlayer == other.ActivePlayer && CurrentPhase == other.CurrentPhase &&
            InSecondMain == other.InSecondMain &&
            secondMain == other.secondMain && xyzBattled == other.xyzBattled && boostedXyz == other.boostedXyz &&
            patronBoost == other.patronBoost && patronAttackOnly == other.patronAttackOnly &&
            monsterActions == other.monsterActions && mainMonsterActions == other.mainMonsterActions &&
            deckToHandBlocked == other.deckToHandBlocked &&
            (banishAtEnd == null ? other.banishAtEnd == null :
                other.banishAtEnd != null && banishAtEnd.SequenceEqual(other.banishAtEnd)) &&
            (strikerReturns == null ? other.strikerReturns == null :
                other.strikerReturns != null && strikerReturns.SequenceEqual(other.strikerReturns)) &&
            chain.SequenceEqual(other.chain) && PendingChoice == other.PendingChoice &&
            triggerWindow.SequenceEqual(other.triggerWindow) && used.SetEquals(other.used) &&
            resolving == other.resolving && cleanup.SequenceEqual(other.cleanup) && stamp == other.stamp &&
            normalUsed == other.normalUsed && randomState == other.randomState &&
            restrictions.SequenceEqual(other.restrictions) && specialUsed.SetEquals(other.specialUsed) &&
            procedureUsed.SetEquals(other.procedureUsed) && mutedColumns == other.mutedColumns &&
            directBlocks == other.directBlocks && watches.SequenceEqual(other.watches) &&
            watchedUses.SequenceEqual(other.watchedUses) && summoned.SequenceEqual(other.summoned) &&
            delayedDraws.SequenceEqual(other.delayedDraws) && attackers.SequenceEqual(other.attackers) &&
            batches.SequenceEqual(other.batches) && batchDepth == other.batchDepth &&
            attacking == other.attacking && defending == other.defending && attackRevision == other.attackRevision &&
            CurrentDamageStep == other.CurrentDamageStep && battleResult.Equals(other.battleResult) &&
            forestLock == other.forestLock && openingVictim == other.openingVictim &&
            openingDecided == other.openingDecided && openingProtected == other.openingProtected &&
            (!PendingOpening || interruptedChoice == other.interruptedChoice && interruptedAccept == other.interruptedAccept) &&
            defendRevision == other.defendRevision && attackLive == other.attackLive && trimmingComplete == other.trimmingComplete;
    }
}

internal sealed partial class Program
{
    private record Tile(int slot, int player, string zone, string name, bool hidden, bool down,
        int? attack, int? parent, int position, bool pending, int? defense, string stance, string reason, bool protectedBattle, int id);
    private record Frame(int turn, string phase, int active, int[] life, Tile[] cards);
    private record Step(string label, string detail, Frame state, object move = null);
    private record Candidate(string title, string summary, bool met, List<Step> steps,
        bool[] satisfied, string[] available, string[] demonstrated, int[] draws,
        string[] removals, string[] spent, string[] hand, int[] replan, int fastCards, int firstRemoval, int cleared,
        int damage, bool lethal, string combat, int exposed, int recycled)
    {
        public int actions => steps.Count - (steps[^1].state.phase == "End" ? 2 : 1);
        public int responses => demonstrated.Length;
        internal Outlook outlook;
        internal bool incumbent;
        internal bool shorterEquivalent;

        internal bool ShorterEquivalentOf(Candidate plan)
        {
            if (actions >= plan.actions || outlook != plan.outlook || lethal != plan.lethal) return false;
            var end = steps[^1].state;
            var goal = plan.steps[^1].state;
            return end.life.SequenceEqual(goal.life) && end.cards.SequenceEqual(goal.cards);
        }
    }
    private record Report(string name, string deck, uint seed, string version, string[] targets,
        List<Candidate> lines, List<string> diagnostics, Policy[] policies, string token);

    private static Frame Snapshot(DuelState s, IReadOnlyCollection<int> unknown, string[] modes = null)
    {
        var tiles = new List<Tile>();
        int anonymous = -1;
        // Do not reveal a random draw by leaving a gap in an ordered list of deck slots.
        foreach (int i in Enumerable.Range(0, s.Count).OrderBy(s.Controller).ThenBy(s.Zone))
        {
            var zone = s.Zone(i);
            if (zone == CardZone.None) continue;
            int id = unknown.Contains(i) || zone == CardZone.Deck ? 0 : s.VisibleId(0, i);
            if (modes != null && zone != CardZone.Deck)
            {
                int owner = s.Controller(i);
                id = s.VisibleId(modes[owner] == "player" ? owner : 1-owner, i);
            }
            int host = Math.Max(s.AttachedTo(i), s.EquippedTo(i));
            bool monster = id != 0 && zone == CardZone.Monster;
            tiles.Add(new Tile(id == 0 && modes == null ? anonymous-- : i, s.Controller(i), zone.ToString(), s.BoardName(id),
                id == 0, s.BoardDown(i), id != 0 && zone == CardZone.Monster ? s.VisibleAttack(0, i) : null,
                host < 0 ? null : host, zone == CardZone.BackRow ? s.Column(i) : s.MonsterPosition(i), s.BoardPending(i),
                monster && s.ScenarioCard(i).linkRating == 0 ? s.VisibleDefense(0, i) : null,
                monster ? (s.InDefense(i) ? "Defense" : "Attack") : null,
                modes != null && id != 0 ? s.LiveStatus(i) : monster ? s.PositionReason(i) : null,
                monster && s.BattleProtected(i), id));
        }
        return new Frame(s.Turn, s.PhaseLabel, s.ActivePlayer,
            new[] { s.Life(0), s.Life(1) }, tiles.OrderBy(t => t.slot).ToArray());
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DeckAnalysis, ComponentLibrary> training = new();
    private static ComponentLibrary Train(Scenario scenario)
    {
        var graph = scenario.Graph;
        // Match the bridge's component training inputs. Neither search sees target predicates.
        int primary = graph.Pieces.Where(p => p.card.recipe == null)
            .OrderByDescending(p => p.card.level is > 0 and <= 4 && p.abilities.Any(a =>
                a.definition.on == DuelEvent.Summoned && (a.roles & PieceRole.Summon) != 0))
            .ThenByDescending(p => (p.roles & PieceRole.Search) != 0).First().card.id;
        var library = graph.CompileComponents(graph.Discover(new[] { primary }, Setup, Extend));
        if (scenario.OpeningHand.Length > 0 && (!scenario.OpeningHand.Contains(primary) || library.Count == 0))
            library.Merge(graph.CompileComponents(graph.Discover(scenario.OpeningHand, Setup, Extend, width:36, budget:12000)));
        return library;
    }

    // A fixed, public test position on an isolated opponent-turn fork. The
    // tribute leaves two targets and a chainable summon for the defense probe.
    private static void LiveSetup(DuelState s)
    {
        int free = 5;
        for (int i = 0; i < s.Count; i++)
            if (s.Controller(i) == 1 && s.Zone(i) == CardZone.Monster && s.MonsterPosition(i) < 5) free--;
        if (free <= 0) return;
        if (free == 5) s.Add(36326160,1,CardZone.Monster);
        if (free >= 4) s.Add(73810864,1,CardZone.Monster);
        s.Add(60764609,1,CardZone.Deck);
        s.Add(2463794,1,CardZone.Monster);
    }

    private static bool LiveExtend(DuelState s)
    {
        if (s.Count == 0 || s.VisibleId(0,s.Count-1) != 2463794 || s.Controller(s.Count-1) != 1) return false;
        // After a successful negate, supply another independent summon window
        // on the probe fork only. Keep all paid costs and used effect limits.
        if (s.Zone(s.Count-1) == CardZone.Graveyard)
        {
            if (!s.LivePlacements(1,s.Count-1,CardZone.Monster).Any()) return false;
            s.Add(2463794,1,CardZone.Monster);
        }
        return s.Zone(s.Count-1) == CardZone.Monster && s.TryActivate(1,s.Count-1,0,s.Count-1);
    }

    // Try spending the original material directly instead of first making
    // a monster that is itself consumed. Every later action must still replay.
    private static IEnumerable<ComboLine> Shortcuts(Scenario scenario, ComboLine line)
    {
        var plays = line.plays;
        if (plays.Count < 2 || plays.Any(p => p.turnAction != null) || scenario.Unseen.Length != 0) yield break;
        int budget = 12;
        var offers = new List<SummonOffer>();
        var effects = new List<Activation>();
        bool Mandatory(DuelState state)
        {
            effects.Clear();
            state.CollectActivations(0,effects);
            return effects.Any(a => state.ReactionAbility(a).mandatory);
        }
        for (int skip = 0; skip + 1 < plays.Count; skip++)
        {
            var bridge = plays[skip];
            if (bridge.kind != PlayKind.Summon || bridge.materials is not { Length: > 0 } ||
                scenario.State.Zone(bridge.source) != CardZone.ExtraDeck) continue;
            int use = skip + 1;
            while (use < plays.Count && plays[use].source != bridge.source &&
                !(plays[use].materials?.Contains(bridge.source) ?? false)) use++;
            if (use == plays.Count || plays[use].kind != PlayKind.Summon ||
                plays[use].source == bridge.source) continue;
            var target = plays[use];
            var state = scenario.State.Fork();
            bool valid = true;
            for (int i = 0; i < use; i++)
            {
                if (i == skip) continue;
                var before = state.Fork();
                if ((i > skip && Mandatory(state)) || !plays[i].Replay(state) ||
                    Drawn(before,state,plays[i]).Length != 0) { valid = false; break; }
            }
            if (!valid || Mandatory(state)) continue;
            offers.Clear();
            state.CollectSummons(0,offers);
            foreach (var offer in offers)
            {
                if (offer.slot != target.source || offer.normal ||
                    !offer.materials.All(m => bridge.materials.Contains(m) || target.materials.Contains(m))) continue;
                if (budget-- == 0) yield break;
                var direct = new ComboPlay { kind = PlayKind.Summon, source = target.source,
                    cardId = target.cardId, materials = offer.materials };
                var end = state.Fork();
                if (!direct.Replay(end)) continue;
                var hidden = new List<int>();
                valid = true;
                for (int i = use + 1; i < plays.Count; i++)
                {
                    var before = end.Fork();
                    if (Mandatory(end.AnonymousFork(hidden)) || !plays[i].Replay(end)) { valid = false; break; }
                    hidden.AddRange(Drawn(before,end,plays[i]));
                }
                if (!valid || !hidden.SequenceEqual(line.unknown) || end.Finished || Mandatory(end.AnonymousFork(hidden))) continue;
                // Include temporary absences and scheduled returns in the comparison.
                var wanted = line.position.AnonymousFork(line.unknown).Fork();
                var actual = end.AnonymousFork(hidden).Fork();
                wanted.BeginPhase(Phase.End);
                actual.BeginPhase(Phase.End);
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (wanted.Controller(i) != 0 ||
                        wanted.Zone(i) is not (CardZone.Monster or CardZone.BackRow or CardZone.Attached)) continue;
                    if (actual.Controller(i) != 0 || actual.Zone(i) != wanted.Zone(i) ||
                        actual.EquippedTo(i) != wanted.EquippedTo(i) || actual.AttachedTo(i) != wanted.AttachedTo(i))
                    { valid = false; break; }
                }
                if (!valid) continue;
                var shorter = plays.ToList();
                shorter[use] = direct;
                shorter.RemoveAt(skip);
                yield return Join(shorter,end,hidden,scenario.Graph.EvaluateBoard(end,LiveSetup,LiveExtend,hidden,2048,true));
            }
        }
    }

    private static Report Search(Scenario scenario, bool cache = false, Action<ComboLine[]> receive = null,
        List<ComboPlay> incumbent = null, List<ComboPlay> alternatives = null)
    {
        var initial = scenario.State.Fork();
        var notes = new List<string>();
        var library = training.GetValue(scenario.Graph, _ => Train(scenario));
        bool live = receive != null;
        bool occupied = (!live && scenario.Targets.Length == 0) || Enumerable.Range(0, initial.Count).Any(i => initial.Controller(i) == 1 &&
            initial.Zone(i) is CardZone.Monster or CardZone.BackRow);
        string probe = live ? "Requiem summon with two field targets where space permits" :
            occupied ? "the supplied field without an added play" : "Lil-la plus Frost";
        Action<DuelState> setup = live ? LiveSetup : occupied ? null : Setup;
        Func<DuelState,bool> extend = live ? LiveExtend : occupied ? null : Extend;
        notes.Add($"Learned {library.Count} components offline. Responses tested against {probe}, up to 2048 probe branches.");
        List<ComboLine> mains = initial.CurrentPhase == Phase.Battle
            ? [Join([], initial, scenario.Unseen, new BoardResult())]
            : Diagnostics.Run(scenario,library,setup,extend,notes,live);
        var selected = WholeTurn(scenario,mains,setup,extend,notes,live);
        if (alternatives != null)
        {
            // Keep the unrestricted search above so the bot can delay or skip the summon.
            // Give each competing summon its own continuation search. Prefix the
            // summon again so verification and resource accounting share one root.
            foreach (var summon in alternatives)
            {
                var after = initial.Fork();
                if (!summon.Replay(after)) continue;
                var branch = scenario.After(after,"After competing Extra Deck summon",[]);
                var routes = new List<ComboLine>();
                foreach (var line in Diagnostics.Run(branch,library,setup,extend,notes,live))
                    routes.Add(Join([summon,..line.plays],line.position,line.unknown,line.board));
                selected.AddRange(WholeTurn(scenario,routes,setup,extend,notes,live));
            }
        }
        ComboLine planned = null;
        if (incumbent != null)
        {
            var state = initial.Fork();
            var hidden = new List<int>(scenario.Unseen);
            bool valid = true;
            foreach (var step in incumbent)
            {
                var before = state.Fork();
                if (!step.Replay(state)) { valid = false; break; }
                hidden.AddRange(Drawn(before,state,step.turnAction?.Summon ?? step));
            }
            if (valid && (state.Finished || state.CurrentPhase == Phase.Main))
            {
                var board = state.Finished ? new BoardResult() :
                    scenario.Graph.EvaluateBoard(state,setup,extend,hidden,2048,live);
                planned = Join(incumbent,state,hidden,board);
                selected.Insert(0,planned); // Stable ordering preserves the route on ties.
            }
        }
        var verified = new List<(Candidate candidate, ComboLine line)>();
        foreach (var line in selected)
        {
            var candidate = Replay(scenario, line, notes, probe,live);
            if (candidate == null) continue;
            candidate.incumbent = line == planned;
            verified.Add((candidate, line));
        }
        if (planned != null && verified.Count > 0 && verified[0].candidate.incumbent)
            foreach (var item in verified)
                item.candidate.shorterEquivalent = item.candidate.ShorterEquivalentOf(verified[0].candidate);
        var preference = live ? Comparer<Candidate>.Create((a,b) => CompareRoutes(a,b).order) : Preference(false);
        var ordered = verified.OrderBy(pair => pair.candidate, preference).ToList();
        if (live && ordered.Count > 0 && ordered[0].candidate.outlook.extraSpent > 0)
        {
            var best = ordered[0];
            foreach (var shortcut in Shortcuts(scenario,best.line))
            {
                var candidate = Replay(scenario,shortcut,notes,probe,true);
                if (candidate == null || candidate.outlook.extraSpent >= ordered[0].candidate.outlook.extraSpent ||
                    CompareRoutes(candidate,best.candidate).order >= 0) continue;
                best = (candidate,shortcut);
            }
            if (best.line != ordered[0].line) ordered.Insert(0,best);
        }
        if (ordered.Count > 12)
        {
            // Retain comparable lines from both policies and both phase paths.
            var keep = new HashSet<ComboLine>();
            void Reserve(Func<Candidate,bool> match)
            {
                var choice = ordered.FirstOrDefault(pair => match(pair.candidate));
                if (choice.line != null) keep.Add(choice.line);
            }
            keep.Add(ordered[0].line);
            if (planned != null && verified.Any(pair => pair.line == planned)) keep.Add(planned);
            if (!live) keep.Add(verified.OrderBy(pair => pair.candidate, Preference(true)).First().line);
            Reserve(c => c.title == "Pass");
            Reserve(c => c.met);
            Reserve(c => !c.steps.Any(st => st.state.phase == "BP"));
            Reserve(c => c.steps.Any(st => st.state.phase == "MP2"));
            Reserve(c => c.replan.Any(n => c.steps[n].state.phase == "BP"));
            Reserve(c => c.cleared == 0 && c.met);
            Reserve(c => c.steps.Any(st => st.label.Contains(" attacks")));
            foreach (var pair in ordered.DistinctBy(p => (p.candidate.title, p.candidate.damage,
                p.candidate.exposed, p.candidate.lethal, p.candidate.recycled)).Concat(ordered))
            {
                if (keep.Count == 12) break;
                keep.Add(pair.line);
            }
            notes.Add($"Showing {keep.Count} of {ordered.Count} verified turn alternatives.");
            ordered.RemoveAll(pair => !keep.Contains(pair.line));
        }
        var results = ordered.Select(p => p.candidate).ToList();
        receive?.Invoke(ordered.Select(p => p.line).ToArray());
        string token = cache ? Remember(scenario, ordered.Select(p => p.line).ToArray()) : null;
        if (!scenario.State.MatchesCheckpoint(initial)) throw new InvalidOperationException("Search changed the checkpoint.");
        for (int i = 0; i < scenario.Targets.Length; i++)
        {
            var witness = results.FirstOrDefault(r => r.satisfied[i]);
            notes.Add(scenario.Targets[i] + " · " + (witness == null ? "Unknown within search limits" :
                $"Verified in line {results.IndexOf(witness) + 1} after {witness.actions} actions"));
        }
        if (scenario.Targets.Length > 0 && !results.Any(r => r.met)) notes.Add("Combined target remains unknown within search limits.");
        notes.Add(live ? "Compare replayed wins, net damage from turn two, visible threats removed and compatible control." :
            "Compare completed goals first. Count opposing cards still cleared at End Phase plus proven responses. A set card has unknown value. Fast hand effects are potential options only.");
        notes.Add("Only a replayed win against the supplied position counts as lethal. Hidden opposing responses or unsupported battle windows leave it unverified.");
        return new Report(scenario.Name, scenario.Deck, scenario.Seed, "P12 · component format 1",
            scenario.Targets, results, notes, live ? [Rank(results, false, true)] : [Rank(results, false), Rank(results, true)], token);
    }

    private static Candidate Replay(Scenario scenario, ComboLine line, List<string> notes, string probe, bool live = false)
    {
        var s = scenario.State.Fork();
        var hidden = new List<int>(scenario.Unseen);
        var privateOpponent = Enumerable.Range(0, s.Count).Where(i =>
            s.Controller(i) == 1 && s.VisibleId(0, i) == 0).ToArray();
        Frame Projection(DuelState state) => Snapshot(state, hidden.Concat(privateOpponent).ToArray());
        var draws = new List<int>();
        var removals = new List<string>();
        var spent = new List<string>();
        int firstRemoval = 0, firstBattle = 0, damage = 0;
        var recycled = new HashSet<int>();
        bool certain = s.BattleUncertainty(1) == null;
        var steps = new List<Step> { new("Preset position", scenario.Description, Snapshot(s, hidden)) };
        foreach (var play in line.plays)
        {
            var turn = play.turnAction;
            var move = turn?.Summon ?? play;
            var before = s.Fork();
            if (s.CurrentPhase == Phase.Main && s.Turn > 1) certain &= s.BattleUncertainty(1) == null;
            string Name(int slot) => hidden.Contains(slot) || privateOpponent.Contains(slot) ? "Unknown" :
                before.BoardName(before.VisibleId(0, slot));
            var parts = new List<string>();
            var a = move.activation;
            bool effect = move.kind == PlayKind.Activate;
            var definition = effect ? scenario.Graph[move.cardId].abilities[a.abilityIndex].definition : null;
            string ability = definition?.id ?? "";
            string cost = effect && a.cost >= 0 ? before.BoardName(hidden.Contains(a.cost) ? 0 : a.costId) : null;
            if (definition?.selfBanish == true)
                cost = (cost == null ? "" : cost + " + ") + "banish " + Name(move.source);
            var targets = effect ? new[] { a.target, a.secondTarget }.Where(i => i >= 0).Select(Name).ToArray() : Array.Empty<string>();
            var materials = (move.materials ?? Array.Empty<int>()).Select(Name).ToArray();
            var choices = move.choices.Select(d => !d.accept ? "Decline" : d.group != null ?
                before.BoardName(d.selectedId) + " using " + string.Join(" + ", d.group.Select(Name)) :
                d.slot < 0 ? "Skip" : before.BoardName(d.selectedId)).ToArray();
            if (effect) parts.Add(ability);
            if (cost != null) parts.Add("Pay with " + cost);
            if (targets.Length > 0) parts.Add("Target " + string.Join(", ", targets));
            if (materials.Length > 0) parts.Add("Use " + string.Join(" + ", materials));
            if (choices.Length > 0) parts.Add("Choose " + string.Join(" → ", choices));
            if (!play.Replay(s))
            {
                notes.Add($"Replay diverged at action {steps.Count} ({move.kind}). Candidate omitted.");
                return null;
            }
            int step = steps.Count;
            for (int i = 0; i < before.Count; i++)
                if (before.Controller(i) == 0 && s.Controller(i) == 0 &&
                    before.Zone(i) is CardZone.Graveyard or CardZone.Banished &&
                    s.Zone(i) is CardZone.Hand or CardZone.Monster or CardZone.BackRow or CardZone.ExtraDeck or CardZone.Deck)
                    recycled.Add(i);
            if (turn?.Kind == TurnKind.Attack)
            {
                certain &= turn.Verified;
                damage += turn.Damage;
                if (!s.Finished && firstBattle == 0) firstBattle = step;
            }
            foreach (int slot in Drawn(before, s, move))
            {
                hidden.Add(slot);
                draws.Add(step);
            }
            foreach (int slot in Removed(before, s))
            {
                if (firstRemoval == 0) firstRemoval = step;
                removals.Add($"Step {step} · " + (before.VisibleId(0, slot) == 0 ? "Face-down card" : Name(slot)));
            }
            if (cost != null) spent.Add($"Step {step} · {cost}");
            if (materials.Length > 0) spent.Add($"Step {step} · " + string.Join(" + ", materials));
            foreach (var d in move.choices)
                if (d.group != null) spent.Add($"Step {step} · " + string.Join(" + ", d.group.Select(Name)));
            var kind = move.kind == PlayKind.Normal ? "Normal summon" : move.kind.ToString();
            if (turn != null && turn.Kind is not (TurnKind.Deploy or TurnKind.Trigger))
            {
                string label = turn.Kind switch {
                    TurnKind.Battle => "Battle Phase", TurnKind.SecondMain => "Main Phase 2",
                    TurnKind.Change => Name(turn.Slot) + (turn.Defense ? " to Defense" : " to Attack"),
                    _ => Name(turn.Slot) + (turn.Target < 0 ? " attacks directly" : " attacks " + Name(turn.Target))
                };
                steps.Add(new Step(label, turn.Detail, Projection(s), new { kind = turn.Kind.ToString() }));
                continue;
            }
            steps.Add(new Step(kind + " " + Name(move.source), string.Join(" · ", parts), Projection(s),
                new { kind, move.source, move.cardId, ability, cost, targets, materials, choices }));
        }
        if (!s.MatchesCheckpoint(line.position) || !hidden.SequenceEqual(line.unknown))
        {
            notes.Add($"Replay diverged after {line.plays.Count} actions. Candidate omitted.");
            return null;
        }
        var offers = new List<Activation>();
        if (!s.Finished) s.AnonymousFork(hidden).CollectActivations(0, offers);
        var available = offers.Select(a => s.BoardName(s.VisibleId(0, a.source)) + " · " +
            scenario.Graph[s.VisibleId(0, a.source)].abilities[a.abilityIndex].definition.id).Distinct().ToArray();
        var demonstrated = line.board.evidence.Select(e =>
            (e.source < s.Count ? s.BoardName(s.VisibleId(0, e.source)) : "Follow-up") + " · " + e.kind +
            (e.targets is { Length: > 1 } ? $" ({e.targets.Length} targets, one use)" : "") +
            (e.draws > 0 ? $" + draw {e.draws}" : "") +
            (e.flexible ? " (alternative revival)" : "")).ToArray();
        var end = s.Fork();
        if (!s.Finished) end.BeginPhase(Phase.End);
        var final = Projection(end);
        var satisfied = scenario.Check(s, end, hidden.ToArray());
        var returned = steps.Last().state.cards.Where(t => t.pending)
            .Select(t => t.name + " → " + final.cards.FirstOrDefault(c => c.slot == t.slot)?.zone).ToList();
        returned.Add("Main Phase offers: " + (available.Length == 0 ? "none" : string.Join(", ", available)));
        returned.Add("Proven vs " + probe + ": " + (demonstrated.Length == 0 ? "none" : string.Join(", ", demonstrated)));
        if (line.board.incomplete) returned.Add("Incomplete probe (branch limit or unsupported choice)");
        if (!s.Finished) steps.Add(new Step("End Phase", string.Join(" · ", returned), final));
        var field = final.cards.Where(t => t.player == 0 && t.zone is "Monster" or "BackRow").ToArray();
        string title = line.plays.Count == 0 ? "Pass" : field.Length == 0 ? "Empty field" :
            string.Join(" + ", field.Select(t => t.name));
        var hand = final.cards.Where(t => t.player == 0 && t.zone == "Hand").ToArray();
        int fastCards = hand.Where(t => !t.hidden).Select(t => end.VisibleId(0,t.slot)).Distinct().Count(id =>
            scenario.Graph[id].abilities.Any(a => a.definition.from == CardZone.Hand &&
                a.definition.timing is Timing.Response or Timing.Fast));
        int decision = draws.Append(firstRemoval).Append(firstBattle)
            .Where(n => n > 0 && !steps[n].state.life.Contains(0)).DefaultIfEmpty().Min();
        if (live) damage = scenario.State.Life(1) - s.Life(1);
        bool lethal = s.Life(1) == 0 && s.Life(0) > 0 && certain && damage > 0;
        string combat = lethal ? "Verified lethal against the supplied board" :
            live && !certain && s.Life(1) == 0 ? "Projected win · opposing responses remain unverified" :
            !steps.Any(x => x.state.phase == "BP") ? "No battle planned" :
            !certain ? "Unverified battle · possible opposing response" :
            $"Control · {damage} {(live ? "net damage" : "battle damage")} · {s.Life(1)} opposing LP left";
        return new Candidate(title, $"{line.plays.Count} actions · {hand.Length} in hand · {demonstrated.Length} proven responses",
            satisfied.All(x => x), steps, satisfied, available, demonstrated, draws.ToArray(), removals.ToArray(),
            spent.ToArray(), hand.Select(c => c.name).ToArray(), decision == 0 ? [] : [decision], fastCards, firstRemoval,
            Removed(scenario.State, end).Length, damage, lethal, combat,
            field.Count(c => c.stance == "Attack"), recycled.Count) {
                outlook = live ? EvaluateLive(scenario.Graph,scenario.State,end.AnonymousFork(hidden),line.board,
                    draws.FirstOrDefault()) : default
            };
    }
}
