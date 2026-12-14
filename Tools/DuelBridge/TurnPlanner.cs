using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

internal sealed partial class Program
{
    private sealed record BattleRoute(ComboLine main, TurnAction[] attacks, int damage, int removed, int draws,
        bool finished, bool verified);

    internal static int AttackPotential(DuelState origin, DuelState main)
    {
        var battle = main.Fork();
        PrepareAttackers(origin,battle);
        int power = origin.Life(1) - battle.Life(1);
        foreach (int slot in Monsters(battle,0))
            if (!battle.InDefense(slot)) power += battle.Attack(slot);
        return power;
    }

    private static void PrepareAttackers(DuelState origin, DuelState start)
    {
        foreach (int slot in Monsters(start, 0))
        {
            if (!start.InDefense(slot)) continue;
            if (!start.ChangeStance(slot, false))
                start.ChooseAttack(slot, origin.Revision(slot));
        }
    }

    // MP1 search supplies positions, never post-End-Phase projections. Search actual
    // battle orders from each retained position and rebuild the selected orders
    // from the original checkpoint with only the necessary attackers committed.
    private static List<ComboLine> WholeTurn(Scenario scenario, List<ComboLine> mains,
        Action<DuelState> setup, Func<DuelState,bool> probe, List<string> notes, bool live = false)
    {
        var origin = scenario.State;
        if (origin.Turn == 1 || origin.InSecondMain) return mains;
        bool midBattle = origin.CurrentPhase == Phase.Battle;
        var choices = new List<ComboLine>();
        var routes = new List<BattleRoute>();
        int tried = 0, incomplete = 0, unsupported = 0;
        int perBoard = Math.Min(96, scenario.Budget);
        foreach (var main in mains)
        {
            if (!midBattle)
            {
                choices.Add(main); // End MP1 without entering battle.
                if (main.position.Finished) continue;
                var safe = main.position.Fork();
                var actions = new List<ComboPlay>(main.plays);
                Defend(safe, actions);
                if (actions.Count != main.plays.Count)
                    choices.Add(Join(actions, safe, main.unknown, main.board));
            }

            var start = main.position.Fork();
            if (!midBattle)
            {
                PrepareAttackers(origin,start);
                if (!new TurnAction(TurnKind.Battle).Apply(start)) continue;
            }
            var path = new List<TurnAction>();
            int remaining = perBoard;
            void Visit(DuelState state, int draws, bool verified, List<int> unseen)
            {
                if (state.Life(0) == 0) return;
                if (path.Count > 0 || midBattle)
                    routes.Add(new BattleRoute(main, path.ToArray(), (live ? origin : start).Life(1) - state.Life(1),
                        Removed(start, state).Length, draws, state.Finished, verified));
                if (state.Finished || remaining <= 0) return;
                // Replay the attack up to the relevant window. Treat's targets must
                // be evaluated before the losing monster is sent to the graveyard.
                void ExploreTriggers(int attacker, int target, DamageStep window)
                {
                    var paused = state.Fork();
                    if (!paused.Fight(attacker, target, out string detail, out bool certain, out int damage, window) ||
                        paused.CurrentDamageStep != window) return;
                    var attack = new TurnAction(TurnKind.Attack, attacker, target, Detail: detail,
                        Verified: certain, Damage: damage, PauseAt: window);
                    var hidden = unseen.Concat(Drawn(state, paused, attack.Play())).ToList();
                    var offers = new List<Activation>();
                    var masked = paused.AnonymousFork(hidden);
                    masked.CollectActivations(0, offers);
                    foreach (var a in offers)
                    {
                        var effect = masked.ScenarioCard(a.source).abilities[a.abilityIndex];
                        if (effect.timing != Timing.Trigger || effect.mandatory ||
                            hidden.Contains(a.source) || hidden.Contains(a.cost)) continue;
                        var trigger = new ComboPlay { kind = PlayKind.Activate, cardId = paused.VisibleId(0,a.source),
                            source = a.source, activation = a };
                        var probeState = paused.Fork();
                        if (!trigger.Start(probeState)) continue;
                        var picks = new List<int>();
                        if (probeState.ResolveTop()) picks.Add(-1);
                        else if (probeState.PendingChoice) probeState.CollectChoices(0, picks);
                        if (picks.Count == 0) unsupported++;
                        foreach (int pick in picks)
                        {
                            if (remaining-- <= 0) return;
                            var play = new ComboPlay { kind = trigger.kind, cardId = trigger.cardId,
                                source = a.source, activation = a, choices = pick < 0 ? [] :
                                    [new Decision(pick, selectedId:probeState.ChoiceId(0,pick))] };
                            var follow = paused.Fork();
                            var response = new TurnAction(TurnKind.Trigger, Summon:play);
                            if (!response.Apply(follow)) { unsupported++; continue; }
                            var gained = Drawn(paused, follow, play);
                            path.Add(attack);
                            path.Add(response);
                            Visit(follow, draws + hidden.Count - unseen.Count + gained.Length,
                                verified && certain, hidden.Concat(gained).ToList());
                            path.RemoveRange(path.Count - 2, 2);
                        }
                    }
                }
                bool early = false, after = false;
                for (int i = 0; i < state.Count; i++)
                {
                    if (state.Controller(i) != 0 || unseen.Contains(i)) continue;
                    foreach (var a in state.ScenarioCard(i).abilities)
                    {
                        if (a.from != state.Zone(i)) continue;
                        early |= a.on == DuelEvent.DamageStepStart;
                        after |= a.on is DuelEvent.BattleDamage or DuelEvent.Battled or DuelEvent.AfterCalculation;
                    }
                }
                int[] targets = Monsters(state, 1).Append(-1).ToArray();
                foreach (int attacker in Monsters(state, 0).OrderByDescending(state.Attack))
                {
                    if (state.InDefense(attacker)) continue;
                    foreach (int target in targets)
                    {
                        if (target < 0 && targets.Length > 1 && state.ScenarioCard(attacker).id != 8491308) continue;
                        if (remaining-- <= 0) return;
                        tried++;
                        if (early && target >= 0) ExploreTriggers(attacker, target, DamageStep.Start);
                        if (after) ExploreTriggers(attacker, target, DamageStep.AfterCalculation);
                        var branch = state.Fork();
                        if (!branch.Fight(attacker, target, out string detail, out bool certain, out int damage)) continue;
                        if (!certain) incomplete++;
                        var action = new TurnAction(TurnKind.Attack, attacker, target, Detail: detail, Verified: certain, Damage:damage);
                        var drawn = Drawn(state, branch, action.Play());
                        path.Add(action);
                        Visit(branch, draws + drawn.Length, verified && certain, unseen.Concat(drawn).ToList());
                        path.RemoveAt(path.Count - 1);
                    }
                }
            }
            Visit(start, 0, origin.BattleUncertainty(1) == null, main.unknown);
            // Enter BP without an attack to access MP2. No invented attack is
            // required when a card cares about reaching the second Main Phase.
            if (!midBattle && main.plays.Count == 0)
                routes.Add(new BattleRoute(main, [], 0, 0, 0, false, true));
        }

        var ranked = routes.OrderByDescending(r => r.finished && r.verified)
            .ThenByDescending(r => live ? r.damage : r.draws + r.removed)
            .ThenByDescending(r => live ? r.removed : r.damage)
            .ThenBy(r => r.attacks.Length + r.main.plays.Count).ToList();
        // Keep a sample from each MP1 board before filling spare battle slots.
        var keep = ranked.DistinctBy(r => r.main).Concat(ranked.Where(r => r.attacks.Length == 0))
            .Concat(ranked).Distinct().Take(28);
        int extensions = 0;
        foreach (var route in keep)
        {
            if (!RebuildBattle(scenario, route, out var state, out var plays, out var hidden))
            {
                notes.Add("Battle replay diverged. Candidate omitted.");
                continue;
            }
            if (state.Finished)
            {
                choices.Add(Join(plays, state, hidden, new BoardResult()));
                continue;
            }
            var mp2 = new TurnAction(TurnKind.SecondMain).Play();
            if (!mp2.Replay(state)) continue;
            plays.Add(mp2);
            var stop = state.Fork();
            var stopPlays = new List<ComboPlay>(plays);
            Defend(stop, stopPlays);
            choices.Add(Join(stopPlays, stop, hidden,
                scenario.Graph.EvaluateBoard(stop, setup, probe, hidden, 2048,live)));
            if (extensions >= 10) continue;
            extensions++;
            var report = scenario.Graph.Diagnose(state, setup, probe, null, null, hidden.ToArray(),
                12, 8, Math.Min(400, scenario.Budget), 2048, 8,live);
            foreach (var tail in report.lines.Where(l => l.plays.Count > 0).Take(4))
            {
                var full = plays.Concat(tail.plays).ToList();
                var end = tail.position.Fork();
                if (!end.Finished) Defend(end, full);
                choices.Add(Join(full, end, tail.unknown, tail.board));
            }
        }
        notes.Add($"Battle · {tried} declarations tested, {incomplete} uncertain. Up to {perBoard} trials per MP1 board. " +
            $"MP2 · {extensions} searches, depth 12, width 8, up to {Math.Min(400,scenario.Budget)} branches each.");
        if (unsupported > 0) notes.Add($"{unsupported} unsupported damage-trigger prompts were omitted.");
        return choices;
    }

    private static IEnumerable<int> Monsters(DuelState state, int player) =>
        Enumerable.Range(0, state.Count).Where(i => state.Controller(i) == player && state.Zone(i) == CardZone.Monster);

    private static void Defend(DuelState state, List<ComboPlay> moves)
    {
        foreach (var slot in Monsters(state, 0))
            if (state.ChangeStance(slot, true))
                moves.Add(new TurnAction(TurnKind.Change, slot, Defense:true).Play());
    }

    private static ComboLine Join(List<ComboPlay> plays, DuelState state, IEnumerable<int> hidden, BoardResult board)
    {
        var line = new ComboLine { position = state, board = board, plays = plays };
        line.unknown.AddRange(hidden);
        return line;
    }

    private static bool RebuildBattle(Scenario scenario, BattleRoute route, out DuelState state,
        out List<ComboPlay> moves, out List<int> hidden)
    {
        var s = state = scenario.State.Fork();
        moves = new List<ComboPlay>();
        hidden = new List<int>(route.main.unknown);
        var required = route.attacks.Where(a => a.Kind == TurnKind.Attack).Select(a => a.Slot).Distinct().ToArray();
        foreach (var action in route.main.plays)
        {
            var before = s.Fork();
            if (!action.Replay(s)) return false;
            var commit = required.Where(i => s.Revision(i) == route.main.position.Revision(i) &&
                s.Revision(i) != before.Revision(i) && s.InDefense(i)).ToArray();
            if (commit.Length == 0) { moves.Add(action); continue; }
            var deployment = new TurnAction(TurnKind.Deploy, Summon:action, Attackers:commit).Play();
            s = state = before;
            if (!deployment.Replay(s)) return false;
            moves.Add(deployment);
        }
        if (s.CurrentPhase == Phase.Main)
        {
            foreach (int slot in required)
            {
                if (!s.InDefense(slot)) continue;
                var change = new TurnAction(TurnKind.Change, slot).Play();
                if (!change.Replay(s)) return false;
                moves.Add(change);
            }
            var enter = new TurnAction(TurnKind.Battle).Play();
            if (!enter.Replay(s)) return false;
            moves.Add(enter);
        }
        foreach (var attack in route.attacks)
        {
            var before = s.Fork();
            var move = attack.Play();
            if (!move.Replay(s)) return false;
            hidden.AddRange(Drawn(before, s, move));
            moves.Add(move);
        }
        return true;
    }
}
