using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal int LiveTopActor => chain.Count == 0 ? -1 : LiveLastPlayer;
        internal bool DeclaredAttackLive => attackLive;
        internal static int OtherColumn(int n) => n < 0 ? n : n < 5 ? 4 - n : 11 - n;

        // Discovery and board evaluation are expressed from seat zero. A private
        // fork keeps physical slot IDs stable so actions can be matched back to
        // legal offers on the authoritative board without copying a result back.
        internal DuelState(DuelState source, CardsDB secondDeck) : this(source)
        {
            if (ActivePlayer != 1 || ChainCount != 0 || PendingChoice || resolving || attackLive ||
                CurrentDamageStep != DamageStep.None)
                throw new InvalidOperationException("Expected an open second-seat position.");
            catalog = secondDeck;
            ActivePlayer = 0;
            static int FlipBits(int mask) => ((mask & 1) << 1) | ((mask & 2) >> 1);
            for (int i = 0; i < Count; i++)
            {
                var copy = cards[i];
                copy.player ^= 1;
                copy.owner ^= 1;
                copy.revealed = FlipBits(copy.revealed);
                copy.position = OtherColumn(copy.position);
                copy.card = catalog.GetDefinition(copy.card.id);
                cards[i] = copy;
                columns[i] = OtherColumn(columns[i]);
            }
            directBlocks = FlipBits(directBlocks);
            mutedColumns = 0;
            for (int n = 0; n < 5; n++)
                if ((source.mutedColumns & (1 << n)) != 0) mutedColumns |= 1 << OtherColumn(n);
            static void Swap<T>(T[] values) => (values[0], values[1]) = (values[1], values[0]);
            Swap(life);
            Swap(summoned);
            Swap(delayedDraws);
            Swap(batches);
            static void Rotate<T>(List<T> list, Func<T,T> convert)
            {
                for (int i = 0; i < list.Count; i++) list[i] = convert(list[i]);
            }
            static Occurrence Flip(Occurrence e) { e.player ^= 1; return e; }
            Rotate(events, Flip);
            Rotate(triggerWindow, Flip);
            Rotate(returning, r => (r.slot, r.revision, r.player ^ 1, r.special));
            Rotate(restrictions, r => (r.player ^ 1, r.source, r.revision, r.rule));
            Rotate(watches, w => (w.player ^ 1, w.action));
            Rotate(watchedUses, w => (w.player ^ 1, w.group));
            used.Clear();
            foreach (var (p, key, name, limit) in source.used) used.Add((p ^ 1, key, name, limit));
            specialUsed.Clear();
            foreach (var (p, id) in source.specialUsed) specialUsed.Add((p ^ 1, id));
            procedureUsed.Clear();
            foreach (var (p, id) in source.procedureUsed) procedureUsed.Add((p ^ 1, id));
        }
    }
}

internal sealed partial class Scenario
{
    internal Scenario(Scenario origin, CardsDB secondDeck, DuelState normalized)
    {
        var start = origin.State;
        var hand = Enumerable.Range(0, start.Count)
            .Where(i => start.Controller(i) == 1 && start.Zone(i) == CardZone.Hand)
            .Select(i => start.VisibleId(1, i)).ToArray();
        input = origin.input with { Hand = hand };
        Revision = origin.Revision;
        Graph = new DeckAnalysis(secondDeck);
        State = normalized;
        Unseen = [];
        MissingCards = [];
        Targets = [];
    }
}

internal sealed partial class Program
{
    internal sealed partial class LiveBot
    {
        private CardsDB secondDeck;
        private Scenario second;
        private IReadOnlyList<ComboPlay> route;
        private int next, turn, source = -1;
        private int routeChecks;
        private const int MaxRouteChecks = 12;
        private Decision[] choices = [];
        private int[] attackers = [];

        // Explanations observe the chosen branch. The planner never consults
        // this metadata, including on a subsequent decision in the same turn.
        internal BotReason LastReason { get; private set; }
        private string objective, outcome, reset;
        private string[] projections = [];
        private string choiceObjective, choiceReason;
        private JsonElement? rankings;

        internal void Invalidate(string reason)
        {
            // An existing chain link may still resolve and need its prescribed picks.
            route = null;
            reset = reason;
        }

        private int Record(int index, string strategy, string reason, string rule, string replan = null,
            JsonElement? evaluation = null)
        {
            LastReason = new BotReason(strategy,reason,rule,replan,evaluation ?? rankings);
            return index;
        }

        private void ExplainSearch(Report report)
        {
            var lines = report.lines;
            var policy = report.policies[0];
            rankings = JsonSerializer.SerializeToElement(new {
                policy = policy.name, probe = report.diagnostics.FirstOrDefault(),
                lines = lines.Select((line,i) => new {
                    rank = i+1, line.title, line.actions, line.lethal, line.combat, line.damage, line.incumbent,
                    line.cleared, line.responses, line.fastCards, hand = line.hand.Length,
                    line.outlook, line.demonstrated,
                    line.recycled, line.exposed, line.firstRemoval, line.draws,
                    life = line.steps[^1].state.life, line.met,
                    opening = line.actions > 0 ? line.steps[1].label : "Pass",
                    comparison = i == 0 ? "Selected by search" : policy.reasons[0][i]
                })
            });
            if (lines.Count == 0)
            {
                objective = "No verified continuation";
                outcome = "Search returned no verified line.";
                return;
            }
            var first = lines[0];
            projections = first.steps.Select((step,i) =>
                i == 0 ? "" : ProjectedChange(first.steps[i-1].state,step.state,first.draws.Contains(i))).ToArray();
            objective = first.lethal ? "Pursue verified lethal" :
                first.cleared + first.responses > 0 ? "Build control" : "Follow the verified combo";
            string difference = lines.Count == 1 ? "Only one line returned." : policy.reasons[0][1];
            outcome = $"{first.combat}. Projected {first.cleared} opposing cards cleared, " +
                $"{first.outlook.disruptionValue:F2} effective disruption from {first.outlook.sources} sources " +
                $"({first.outlook.uses} uses including {first.outlook.repeatNegations} reserve uses), " +
                $"{first.outlook.responseDraws} opponent-turn draws and {first.outlook.netCards:+0;-0;0} net cards after costs. " +
                (first.outlook.incomplete ? "Defense probe incomplete. " : "") + difference;
        }

        // Report immediate consequences from this line's existing replay.
        // A projection can fail after a response, so keep it distinct from the
        // actual state change captured when each chain link resolves.
        private static string ProjectedChange(Frame before, Frame after, bool draws)
        {
            var changes = new List<string>();
            if (draws) changes.Add("draw");
            void Delta(string label, int change)
            {
                if (change != 0) changes.Add($"{label} {change:+0;-0}");
            }
            void Count(string label, Func<Tile,bool> filter) =>
                Delta(label,after.cards.Count(filter) - before.cards.Count(filter));
            Count("hand",c => c.player == 0 && c.zone == "Hand");
            Count("monsters",c => c.player == 0 && c.zone == "Monster");
            Count("back row",c => c.player == 0 && c.zone == "BackRow");
            Count("opposing field",c => c.player == 1 && c.zone is "Monster" or "BackRow");
            Delta("LP",after.life[0] - before.life[0]);
            Delta("opposing LP",after.life[1] - before.life[1]);
            return changes.Count == 0 ? "" : " Projected step changes include " + string.Join(", ",changes) + ".";
        }

        private Scenario Perspective(Scenario origin, DuelState state, int player)
        {
            if (player == 0) return origin.After(state, "Live turn", []);
            if (secondDeck == null)
            {
                secondDeck = TwinDeck();
                foreach (var c in secondDeck.data) c.copies = 0;
                var initial = origin.State;
                for (int i = 0; i < initial.Count; i++)
                    if (initial.Owner(i) == 1 && initial.ScenarioCard(i).type != "Token")
                        secondDeck.GetDefinition(initial.ScenarioCard(i).id).copies++;
                second = new Scenario(origin, secondDeck, new DuelState(state, secondDeck));
                return second;
            }
            return second.After(new DuelState(state, secondDeck), "Live turn", []);
        }

        internal int Choose(Scenario origin, DuelState state, int player, List<LiveMove> moves)
        {
            if (moves.Count == 0) throw new InvalidOperationException("Missing legal actions.");
            rankings = null;
            LastReason = null;
            if (turn != state.Turn)
            {
                reset = turn == 0 ? null : "Turn changed.";
                turn = state.Turn;
                routeChecks = 0;
                route = null;
                choices = [];
                attackers = [];
            }
            if (moves[0].kind == "position")
            {
                int index = moves.FindIndex(m => AttackOption(m) == attackers.Contains(m.source));
                if (state.ScenarioCard(moves[0].source).linkRating > 0 && moves.All(AttackOption))
                    return Record(Math.Max(0,index),"Place a Link monster",
                        "Link monsters require Attack Position. Use the first legal zone. The bot did not score columns.",
                        "link-placement");
                if (index < 0) return Fallback("No legal position matched the planned attacker list.");
                bool attack = AttackOption(moves[index]);
                return Record(index,attack ? "Keep a planned attacker available" : "Limit battle exposure",
                    (attack ? "This monster is on the planned attacker list." : "This monster is absent from the planned attacker list.") +
                    " Use the first legal zone with the preferred stance.","position");
            }
            if (state.PendingChoice)
                return ChoosePrompt(state, player, moves);
            // These offers expire within the attack. Even after LP changes,
            // neither seat has an open position to feed to the turn planner.
            if (state.CurrentDamageStep != DamageStep.None)
                return Respond(state, player, moves);
            if (moves[0].kind == "discard")
            {
                int index = moves.FindIndex(m => moves.Any(other => m.source != other.source &&
                    state.VisibleId(player,m.source) == state.VisibleId(player,other.source)));
                return index < 0 ? Fallback("No duplicate discard was available.") :
                    Record(index,"Keep distinct cards","Discard the first card with another copy available.","duplicate");
            }
            bool open = moves.Any(m => m.kind == "phase");
            bool trigger = moves.Any(m => m.kind == "activate" &&
                state.ReactionAbility(m.play.activation).timing == Timing.Trigger);
            if (trigger && player == state.ActivePlayer && state.ChainCount > 0 &&
                state.CurrentPhase is Phase.Main or Phase.Battle && !state.DeclaredAttackLive)
            {
                // Simultaneous triggers can return to us with either seat on top.
                // Only stack an exact planned activation. Its resolution order now
                // differs from sequential replay, so recheck after the chain.
                if (route != null && next < route.Count && route[next] is
                    { kind: PlayKind.Activate, turnAction: null } planned)
                {
                    int at = moves.FindIndex(m => m.kind == "activate" && SameActivation(m.play,planned));
                    if (at >= 0)
                    {
                        var fork = state.Fork();
                        if (moves[at].apply(fork) && fork.ChainCount == state.ChainCount + 1)
                        {
                            linkChoices[fork.ChainCount] = (state.Turn,planned.source,fork.LiveTop,planned.choices,true);
                            Invalidate("Stacked triggers resolve in reverse order.");
                            return Record(at,objective,"Use the exact planned trigger and cost.","continuation",reset);
                        }
                    }
                }
                int pass = moves.FindIndex(m => m.kind == "pass");
                if (pass >= 0) return Record(pass,"Preserve the planned resolution",
                    "Decline an extra trigger. Keep the planned costs and choices.","plan-pass");
                Invalidate("Mandatory trigger changed the resolution order.");
                return Fallback(reset,reset);
            }
            // Active-player fast effects may be used at the next open action.
            // Spending them here would bypass the selected Main Phase line.
            if (!open && !trigger && state.ChainCount == 0 && state.ActivePlayer == player)
            {
                int pass = moves.FindIndex(m => m.kind == "pass");
                if (pass >= 0) return Record(pass,"Defer fast effects",
                    "Wait for an open action window before spending an optional fast effect.","defer");
            }
            if (player == state.ActivePlayer && state.CurrentPhase is Phase.Main or Phase.Battle &&
                state.ChainCount == 0 && !state.DeclaredAttackLive && (open || trigger))
            {
                int selected = Plan(origin, state, player, moves, open);
                if (selected >= 0) return selected;
                int stop = moves.FindIndex(m => open ? m.kind == "phase" && m.zone == "End" : m.kind == "pass");
                if (stop >= 0) return Record(stop,"No matching route",reset,"plan-end",reset);
                return Fallback("The required action could not be matched to a verified route.",reset);
            }
            return Respond(state, player, moves);
        }

        private static bool AttackOption(LiveMove m) => m.label.EndsWith(" · Attack", StringComparison.Ordinal);
        private int Fallback(string reason, string replan = null) =>
            Record(0,"First legal option",reason + " Use the first legal option.","fallback",replan);

        private static List<ComboPlay> CompetingSummons(DuelState state, ComboPlay step, List<LiveMove> moves)
        {
            var planned = step.turnAction?.Summon ?? step;
            if (planned.kind != PlayKind.Summon || planned.materials is not { Length: > 0 } ||
                state.Zone(planned.source) != CardZone.ExtraDeck) return null;
            List<ComboPlay> alternatives = null;
            foreach (var move in moves)
            {
                var other = move.play;
                if (other?.kind != PlayKind.Summon || other.cardId == planned.cardId ||
                    state.Zone(other.source) != CardZone.ExtraDeck ||
                    other.materials.Length != planned.materials.Length ||
                    !other.materials.All(slot => Array.IndexOf(planned.materials,slot) >= 0) ||
                    alternatives?.Any(p => p.cardId == other.cardId) == true) continue;
                (alternatives ??= []).Add(other);
            }
            // Replay the cached route separately, but give its first summon
            // the same fresh continuation budget as every competitor.
            if (alternatives != null) alternatives.Insert(0,planned);
            return alternatives;
        }

        private int Plan(Scenario origin, DuelState state, int player, List<LiveMove> moves, bool open)
        {
            var scenario = Perspective(origin, state, player);
            var normalized = scenario.State;
            string replan = null;
            bool completed = open && state.CurrentPhase == Phase.Main && route != null && next >= route.Count;
            var alternatives = open && state.CurrentPhase == Phase.Main && route != null && !completed
                ? CompetingSummons(normalized,route[next],moves) : null;
            if (completed)
            {
                if (routeChecks >= MaxRouteChecks)
                    return Record(moves.FindIndex(m => m.kind == "phase" && m.zone == "End"),
                        "Finish the turn","Reached the per-turn route extension limit.","plan-end");
                routeChecks++;
                route = null;
                reset = "Completed route. Compare continuations with passing from the current board.";
            }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool fresh = route == null || alternatives != null;
                if (fresh)
                {
                    var incumbent = alternatives == null ? null : route.Skip(next).ToList();
                    next = 0;
                    replan = alternatives == null ? reset : "Compare Extra Deck summons using the same materials.";
                    reset = null;
                    var report = Search(scenario, false, lines => route = lines.FirstOrDefault()?.plays,
                        incumbent,alternatives);
                    // A new plan can itself start at a material fork. Compare once,
                    // preserving the original search if its route cannot be rebuilt.
                    if (alternatives == null && open && state.CurrentPhase == Phase.Main &&
                        route is { Count: > 0 } && CompetingSummons(normalized,route[0],moves) is { } first)
                    {
                        ComboLine winner = null;
                        var comparison = Search(scenario,false,lines => winner = lines.FirstOrDefault(),
                            route.ToList(),first);
                        if (comparison.lines.Any(line => line.incumbent))
                        {
                            report = comparison;
                            route = winner.plays;
                            replan = (replan == null ? "" : replan + " ") + "Compare opening summons using the same materials.";
                        }
                    }
                    if (alternatives != null && !report.lines.Any(line => line.incumbent))
                    {
                        alternatives = null;
                        route = null;
                        reset = "The existing summon route could not be verified. Search all legal continuations.";
                        continue;
                    }
                    ExplainSearch(report);
                    if (completed && route is { Count: > 0 })
                    {
                        var pass = report.lines.Find(line => line.actions == 0);
                        if (pass == null || CompareRoutes(report.lines[0],pass).order >= 0)
                        {
                            route = null;
                            outcome = "Could not verify an improvement over passing.";
                        }
                    }
                }
                var step = route != null && next < route.Count ? route[next] : null;
                if (step == null)
                {
                    int end = !open ? moves.FindIndex(m => m.kind == "pass") :
                        moves.FindIndex(m => m.kind == "phase" && m.zone == "End");
                    return Record(end,open ? "Finish the turn" : "Pass the trigger window",
                        "No further action remains in the chosen line. " + outcome,"plan-end",replan);
                }
                var play = step.turnAction?.Summon ?? step;
                var after = normalized.Fork();
                if (step.Replay(after))
                {
                    int index = Match(moves, step, play, after, player, out bool alternateZone);
                    if (index >= 0)
                    {
                        next++;
                        source = play.source;
                        choices = play.choices;
                        attackers = step.turnAction?.Attackers ?? [];
                        // Never carry a projected continuation past new observations.
                        bool attack = step.turnAction?.Kind == TurnKind.Attack;
                        bool draw = !attack && Drawn(normalized, after, play).Length != 0;
                        if (attack || draw || Removed(normalized, after).Length != 0)
                        {
                            route = null;
                            reset = attack ? "Attack" : draw ? "Projected draw" : "Projected opposing removal";
                            replan = (replan == null ? "" : replan + " ") + reset + " requires a new search at the next planning window.";
                            reset += " invalidated the prior continuation.";
                        }
                        string zone = alternateZone ? " The projected zone was unavailable, so use the first matching placement." : "";
                        choiceObjective = objective;
                        choiceReason = $"The choice matches the planned effect resolution at step {next}.{projections[next]} {outcome}";
                        string action = moves[index].kind switch {
                            "attack" => "Attack the planned target",
                            "phase" => "Advance to the planned phase",
                            "stance" => "Change to the planned position",
                            _ when moves[index].target >= 0 => "Use the planned target",
                            _ => "Follow the verified route"
                        };
                        return Record(index,objective,$"{action} at step {next}.{zone}{projections[next]} {outcome}",
                            fresh ? "search" : "continuation",replan);
                    }
                    if (!open) return Record(moves.FindIndex(m => m.kind == "pass"),"Preserve the planned line",
                        "The next planned action is unavailable in this trigger window. " + outcome,"plan-pass",replan);
                }
                reset = "The projected step could not be replayed or matched to a legal move.";
                route = null;
                if (fresh) break;
            }
            return -1;
        }

        private static bool SameActivation(ComboPlay left, ComboPlay right)
        {
            var a = left.activation;
            var b = right.activation;
            return left.source == right.source && a.abilityIndex == b.abilityIndex && a.cost == b.cost &&
                a.target == b.target && a.secondTarget == b.secondTarget;
        }

        private static int Match(List<LiveMove> moves, ComboPlay step, ComboPlay play, DuelState after, int player,
            out bool alternateZone)
        {
            alternateZone = false;
            switch (step.turnAction?.Kind)
            {
                case TurnKind.Battle: return moves.FindIndex(m => m.kind == "phase" && m.zone == "BP");
                case TurnKind.SecondMain: return moves.FindIndex(m => m.kind == "phase" && m.zone == "MP2");
                case TurnKind.Change: return moves.FindIndex(m => m.kind == "stance" && m.source == step.turnAction.Slot);
                case TurnKind.Attack: return moves.FindIndex(m => m.kind == "attack" &&
                    m.source == step.turnAction.Slot && m.target == step.turnAction.Target);
            }
            int at = after.Zone(play.source) == CardZone.BackRow ? after.Column(play.source) : after.MonsterPosition(play.source);
            if (player == 1) at = DuelState.OtherColumn(at);
            int fallback = -1;
            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                var p = m.play;
                if (p == null || p.kind != play.kind || p.source != play.source) continue;
                if (p.kind == PlayKind.Activate)
                {
                    if (SameActivation(p,play))
                    {
                        if (at < 0 || m.position == at) return i;
                        if (fallback < 0) fallback = i;
                    }
                    continue;
                }
                if (!(p.materials ?? []).SequenceEqual(play.materials ?? [])) continue;
                if (m.kind == "summon" && after.ScenarioCard(play.source).linkRating == 0 &&
                    AttackOption(m) == after.InDefense(play.source)) continue;
                if (at < 0 || m.position == at) return i;
                if (fallback < 0) fallback = i;
            }
            alternateZone = fallback >= 0 && moves[fallback].position >= 0;
            return fallback;
        }

        private int ChoosePrompt(DuelState state, int player, List<LiveMove> moves)
        {
            if (TryLinkChoice(state,moves,out int chosen)) return chosen;
            if (source == state.BoardChainSource)
                for (int j = 0; j < choices.Length; j++)
                {
                    var expected = choices[j];
                    int index = moves.FindIndex(m => m.pick is Decision pick && pick.slot == expected.slot &&
                        pick.accept == expected.accept && (pick.group ?? []).SequenceEqual(expected.group ?? []));
                    if (index < 0) continue;
                    choices = choices[(j + 1)..];
                    return Record(index,choiceObjective,choiceReason,"planned-choice");
                }
            route = null;
            reset = "No planned choice matched this prompt.";
            if (state.PendingAction is SilenceGroupAction)
            {
                var scores = moves.Select((m,index) => new {index, group = m.pick?.group,
                    score = m.pick?.group?.Sum(n => state.Controller(n) == player ? -100 : state.MutedForBoard(n) ? -1 : 1) ?? 0}).ToArray();
                var best = scores.MaxBy(x => x.score);
                return Record(best.index,"Silence opposing effects",
                    "Maximize the group score. Each active opposing target adds 1, each muted opponent costs 1 and each friendly target costs 100. Ties keep the first option.",
                    "silence-group",reset,JsonSerializer.SerializeToElement(new {best.score,options = scores}));
            }
            int preferred = moves.FindIndex(m => m.pick is Decision pick && pick.accept &&
                (pick.slot < 0 || state.Controller(pick.slot) != player ||
                 state.PendingAction is not ZoneAction { reason: MoveReason.Destroy }));
            if (preferred < 0) return Fallback("No acceptable prompt choice passed the targeting rule.",reset);
            return Record(preferred,"Resolve an unplanned effect",
                "Take the first accepted choice that avoids directly selecting a friendly card for destruction.",
                "prompt",reset);
        }

        // A counter-response can add another link before the original link's
        // choices are requested. Keep both separate from the combo's choices.
        private readonly Dictionary<int,(int turn, int source, string link, Decision[] picks, bool combo)> linkChoices = [];

        private bool TryLinkChoice(DuelState state, List<LiveMove> moves, out int selected)
        {
            selected = -1;
            int depth = state.ChainCount;
            if (!linkChoices.Remove(depth, out var plan) || plan.turn != state.Turn ||
                plan.source != state.LiveSource || plan.link != state.LiveTop) return false;
            // Forced choices may have been executed without consulting the bot.
            for (int i = 0; i < plan.picks.Length; i++)
            {
                var expected = plan.picks[i];
                int index = moves.FindIndex(m => m.pick is Decision pick && pick.slot == expected.slot &&
                    pick.accept == expected.accept && (pick.group ?? []).SequenceEqual(expected.group ?? []));
                if (index < 0) continue;
                if (i + 1 < plan.picks.Length)
                    linkChoices[depth] = (plan.turn, plan.source, plan.link, plan.picks[(i + 1)..],plan.combo);
                selected = plan.combo ? Record(index,objective,"Use the stacked trigger's planned choice.","planned-choice") :
                    Record(index,"Resolve the tactical response",
                    "Use the legal choice from the best completed response probe.","response-choice");
                return true;
            }
            return false;
        }

        // Resolve the offered link and any immediate removal it enables on
        // private forks. Never commit future trigger targets or prompt picks.
        private readonly record struct Position(int result, int defended, int cleared, int pressure,
            int capacity, int cards, int followUp, int hand, int battleMargin, int timing)
        {
            internal bool BetterThan(Position other) =>
                (result,defended,cleared,pressure,capacity,cards,followUp,hand,battleMargin,timing).CompareTo(
                (other.result,other.defended,other.cleared,other.pressure,other.capacity,other.cards,
                    other.followUp,other.hand,other.battleMargin,other.timing)) > 0;
        }

        // Resolve known lower links only while they require no further decisions.
        // A hidden choice ends the projection at the last completed link.
        private static DuelState ProjectLinks(DuelState state)
        {
            while (!state.Finished && state.ChainCount > 0)
            {
                var next = state.Fork();
                if (!next.ResolveTop()) break;
                state = next;
            }
            return state;
        }

        private static Position Forecast(DuelState before,DuelState state,int player,int timing,DuelAbility effect = null)
        {
            bool stopped = before.LiveTopActor == 1-player && before.LiveOutcome == "Resolved" &&
                state.ChainCount == before.ChainCount && state.LiveOutcome != "Resolved";
            var end = ProjectLinks(state);
            bool battle = before.CurrentDamageStep != DamageStep.None;
            if (battle && before.VisibleCombatants(player)) end = end.ProjectBattle();
            int result = end.Life(player) == 0 ? -1 : end.Life(1-player) == 0 ? 1 : 0;
            int cleared = 0, pressure = 0, cards = 0, hand = 0;
            for (int i = 0; i < end.Count; i++)
            {
                bool own = end.Controller(i) == player;
                bool field = end.Zone(i) is CardZone.Monster or CardZone.BackRow;
                if (i < before.Count && before.Controller(i) != player &&
                    before.Zone(i) is CardZone.Monster or CardZone.BackRow &&
                    !before.DisposedByChain(i) && (own || !field)) cleared++;
                if (!field && end.Zone(i) != CardZone.Hand) continue;
                cards += own ? 1 : -1;
                if (!own)
                {
                    if (field) pressure -= end.VisibleThreat(player,i);
                    continue;
                }
                if (!field) hand++;
            }
            int capacity = end.ReactionReserve(before,player,out int followUp);
            bool defended = stopped || effect?.on == DuelEvent.Attack ||
                before.Threatens(state,player,before.LiveTopActor == 1-player);
            return new(result,defended ? 1 : 0,cleared,pressure,capacity,cards,followUp,hand,
                battle ? end.Life(player) - end.Life(1-player) : 0,timing);
        }

        private static (Position? outcome,string reason,Decision[] picks) ProbeResponse(
            DuelState before, DuelState activated, int player, DuelAbility effect)
        {
            int remaining = 256;
            Position? best = null;
            string reason = "No complete response within the choice limit.";
            Decision[] picks = [];
            var path = new List<Decision>();
            if (activated.ChainCount > before.ChainCount) activated.ResolveTop();
            Visit(activated);
            return (best,reason,picks);

            void Visit(DuelState fork, bool follow = false)
            {
                while (follow && !fork.PendingChoice && !fork.Finished && fork.ChainCount > 0)
                    if (!fork.ResolveTop() && !fork.PendingChoice) return;
                if (fork.PendingChoice)
                {
                    if (fork.ChoosingPlayer != player) return;
                    foreach (var choice in LiveChoices(fork,player))
                    {
                        if (remaining-- <= 0) break;
                        var next = fork.Fork();
                        if (!choice.apply(next)) continue;
                        if (!follow) path.Add(choice.pick.Value);
                        Visit(next,follow);
                        if (!follow) path.RemoveAt(path.Count - 1);
                    }
                    return;
                }
                if (!fork.Finished && fork.ChainCount != before.ChainCount) return;
                if (!follow && fork.ChainCount == 0 && !fork.Finished && fork.ActivePlayer != player &&
                    StackTriggers(fork,0)) return;
                var (value,detail) = Score(before,fork,player,effect);
                var outcome = Forecast(before,fork,player,value,effect);
                if (best == null || outcome.BetterThan(best.Value))
                {
                    best = outcome;
                    reason = follow ? "After resolving follow-up triggers, " + detail : detail;
                    picks = path.ToArray();
                }
            }

            // Try either trigger alone and both legal orders. Stack before
            // resolving so a drawn card cannot influence the next activation.
            bool StackTriggers(DuelState fork,int depth)
            {
                var offers = new List<Activation>();
                fork.CollectActivations(player,offers);
                bool mandatory = offers.Any(a => fork.ReactionAbility(a) is { timing:Timing.Trigger, mandatory:true });
                if (depth == 2) return mandatory;
                foreach (var a in offers)
                {
                    var trigger = fork.ReactionAbility(a);
                    if (trigger.timing != Timing.Trigger || mandatory && !trigger.mandatory ||
                        !mandatory && (a.source >= before.Count || before.Revision(a.source) == fork.Revision(a.source))) continue;
                    if (remaining-- <= 0) break;
                    var after = fork.Fork();
                    if (!after.TryActivate(player, a)) continue;
                    if (after.ChainCount > 0 && !after.Finished && StackTriggers(after,depth+1)) continue;
                    Visit(after,true);
                }
                return mandatory;
            }
        }

        // Probe each legal response. Only public board changes and
        // the responding player's own options contribute to its score.
        private int Respond(DuelState state, int player, List<LiveMove> moves)
        {
            int best = moves.FindIndex(m => m.kind == "pass");
            if (best < 0) best = moves.FindIndex(m => m.kind == "phase" && m.zone == "End");
            if (best < 0) best = moves.FindIndex(m => m.kind == "phase");
            bool fallback = best < 0;
            best = Math.Max(0,best);
            string detail = null;
            var options = new List<object>();
            int score = 0;
            var pass = Forecast(state,state,player,0);
            Position? winning = null;
            Decision[] winningPicks = [];
            string winningLink = null;
            for (int i = 0; i < moves.Count; i++)
            {
                var move = moves[i];
                if (move.kind != "activate") continue;
                var a = move.play.activation;
                var effect = state.ReactionAbility(a);
                void Explain(string reason, Position? outcome = null) => options.Add(new {
                    index = i, effect = effect.id, move.source, a.cost, a.target, a.secondTarget, score = outcome?.timing, outcome, reason
                });
                if (state.ActivePlayer == player && state.ChainCount == 0 &&
                    state.CurrentPhase is Phase.Draw or Phase.Standby or Phase.End &&
                    effect.timing != Timing.Trigger && effect.phase != state.CurrentPhase)
                { Explain("Skip off-phase fast effect."); continue; }
                if (state.LiveTopActor == player && effect.timing != Timing.Trigger)
                { Explain("Skip optional response to own chain link."); continue; }
                if (effect.steps[0] is WatchAction && state.ActivePlayer == player)
                { Explain("Reserve watch effect for the opposing turn."); continue; }
                if (effect.steps[0] is WatchAction && state.CurrentPhase == Phase.End)
                { Explain("Reserve the watch for a full opposing turn."); continue; }
                var fork = state.Fork();
                if (!move.apply(fork))
                { Explain("Activation failed in the probe."); continue; }
                string link = fork.ChainCount > state.ChainCount ? fork.LiveTop : null;
                var (projection,reason,picks) = ProbeResponse(state,fork,player,effect);
                Explain(reason,projection);
                if (projection is not Position outcome || !fallback && outcome.result < pass.result) continue;
                // Preserve timing discipline. Do not cash in a disruption just
                // to put bodies on the field in an otherwise idle window.
                if (!fallback && outcome.result == pass.result)
                {
                    if (state.CurrentDamageStep != DamageStep.None)
                    {
                        if (!outcome.BetterThan(pass)) continue;
                    }
                    else if (outcome.timing <= 0 && outcome.cleared <= pass.cleared &&
                        outcome.defended <= pass.defended && outcome.hand <= pass.hand) continue;
                    if (!outcome.BetterThan(pass) && effect.steps[0] is not WatchAction &&
                        effect.timing != Timing.Trigger && effect.phase != Phase.End) continue;
                }
                if (winning == null || outcome.BetterThan(winning.Value))
                {
                    best = i;
                    winning = outcome;
                    score = outcome.timing;
                    detail = reason;
                    winningPicks = picks;
                    winningLink = link;
                }
            }
            string replan = rankings.HasValue ? reset ?? "No planned move is available." : null;
            if (moves[best].kind == "activate")
            {
                route = null;
                int depth = state.ChainCount + 1;
                linkChoices.Remove(depth);
                if (winningPicks.Length > 0)
                    linkChoices[depth] = (state.Turn,moves[best].source,winningLink,winningPicks,false);
                reset = "Response activation invalidated the continuation.";
                replan = replan == null ? reset : replan + " " + reset;
            }
            var evaluation = JsonSerializer.SerializeToElement(new {score,pass,winning,options,search = rankings});
            if (winning is Position selected)
                return Record(best,"Compare projected positions",
                    $"Projected opposing cards cleared {selected.cleared}, cards in hand {selected.hand} and " +
                    $"{(double)selected.capacity / BoardResult.FullUse:F2} potential disruption remaining. {detail}.","response",replan,evaluation);
            if (fallback) return Record(best,"First legal option",
                "No positive response, pass or phase option. Use the first legal move.","fallback",replan,evaluation);
            return Record(best,moves[best].kind == "pass" ? "Pass the response window" : "Advance the phase",
                "No response justified acting now. Prefer passing, then End Phase, then the first phase option.",
                "response-default",replan,evaluation);
        }

        private static (int,string) Score(DuelState state, DuelState fork, int player, DuelAbility effect)
        {
            if (fork.Life(player) == 0) return (-1000,"lose the duel");
            if (fork.Life(1-player) == 0) return (1000,"win the duel");
            bool opposingLink = state.LiveTopActor == 1 - player && state.LiveOutcome == "Resolved";
            if (opposingLink && (fork.TopActivationNegated || fork.TopEffectNegated))
                return (100,"negate the top chain link");
            if (effect.on == DuelEvent.Attack) return (90,"respond to the attack");
            if (effect.on == DuelEvent.Battled && effect.steps[0] is ZoneAction
                { to: CardZone.Graveyard, choice.filter.tag: "Striker" })
                return state.StrikerSetup(fork, player);
            int value = 0;
            var factors = new List<string>();
            void Add(int points,string label)
            {
                value += points;
                factors.Add($"{label} {points:+0;-0}");
            }
            if (effect.steps[0] is WatchAction) Add(20,"watch");
            if (opposingLink && fork.LiveOutcome != "Resolved") Add(95,"stop the opposing chain link");
            if (fork.Life(1-player) < state.Life(1-player)) Add(8,"damage");
            bool threatened = state.Threatens(fork,player,opposingLink);
            for (int i = 0; i < state.Count; i++)
            {
                bool opponent = state.Controller(i) != player;
                if (!opponent && state.Zone(i) != CardZone.Hand && fork.Zone(i) == CardZone.Hand)
                    Add(12,"card gained");
                if (state.Zone(i) is not (CardZone.Monster or CardZone.BackRow))
                {
                    if (fork.Zone(i) == CardZone.Monster && fork.Controller(i) == player)
                    {
                        // A summon in response to an unrelated search gives no
                        // defensive benefit. Prefer real follow-up over a body.
                        if (effect.timing == Timing.Trigger || effect.phase == Phase.End || threatened)
                        {
                            Add(12 + fork.ScenarioCard(i).linkRating,"monster gained");
                            if (fork.ChainCount == 0 && fork.HasArrivalTrigger(player,i))
                                Add(10,"summon trigger available");
                        }
                    }
                    continue;
                }
                if (fork.Revision(i) != state.Revision(i))
                {
                    if (opponent && state.DisposedByChain(i)) continue;
                    Add(opponent ? 35 : -15,opponent ? "opposing field card changed" : "friendly field card changed");
                }
                else if (!opponent && !state.MutedForBoard(i) && fork.MutedForBoard(i))
                    Add(-100,"silenced friendly card");
            }
            return (value,factors.Count == 0 ? "no scored change" : string.Join(", ",factors));
        }
    }
}

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal bool VisibleCombatants(int player) =>
            (!StillHere(attacking, attackRevision) || VisibleId(player, attacking) != 0) &&
            (!StillHere(defending, defendRevision) || VisibleId(player, defending) != 0);

        // Compare a response with passing through the same remaining windows.
        // Never advance the authoritative position or predict a hidden choice.
        internal DuelState ProjectBattle()
        {
            if (Finished || ChainCount != 0 || CurrentDamageStep == DamageStep.None) return this;
            var projected = Fork();
            return projected.FinishProjectedBattle() ? projected : this;
        }

        internal (int,string) StrikerSetup(DuelState after, int player)
        {
            int sent = -1, remaining = 0;
            foreach (int i in deck)
            {
                if (Controller(i) != player) continue;
                if (after.Zone(i) == CardZone.Graveyard) sent = i;
                else remaining++;
            }
            if (sent < 0 || remaining == 0) return (0, "preserve the final draw");
            // Inspect only the selected card once it has become public.
            if (after.VisibleId(player,sent) == 26077387 && !GraveContains(player,26077387))
                return (3, "prepare Raye to return from the Graveyard");
            if (after.cards[sent].card.type == "Spell Card")
                return (2, "prepare a Sky Striker Spell for recovery");
            return (0, "no new Graveyard resource");
        }

        internal int VisibleThreat(int viewer,int slot)
        {
            if (VisibleId(viewer,slot) == 0) return 0;
            int pressure = Zone(slot) == CardZone.Monster ? Math.Max(0,Attack(slot)) : 0;
            if (!MutedForBoard(slot) && cards[slot].card.abilities.Count > 0) pressure++;
            return pressure;
        }

        // Estimate potential responses without inventing an opponent activation.
        // Count at most one mode per source plus payable detach reserves.
        internal int ReactionReserve(DuelState before,int player,out int future)
        {
            int total = 0, spare = 0, discards = 0;
            future = 0;
            var claimed = new HashSet<(int,int,string,Limit)>();
            for (int slot = 0; slot < Count; slot++)
            {
                if (Controller(slot) != player || Zone(slot) is not (CardZone.Hand or CardZone.Monster or CardZone.BackRow)) continue;
                bool hand = Zone(slot) == CardZone.Hand;
                if (hand) spare++;
                // Unknown draws are available as generic discards, never as
                // known hand traps or named follow-up cards.
                if (slot >= before.Count || before.Zone(slot) == CardZone.Deck) continue;
                int units = ReserveMode(player,slot,out var mode,out bool later);
                if (later) future++;
                if (mode == null || mode.limit != Limit.None && !claimed.Add(Key(slot,player,mode))) continue;
                if (hand) spare--;
                else if (mode.cost is {zone:CardZone.Hand,self:false}) discards++;
                total += units;
            }
            // A generic discard and a hand response cannot spend the same card.
            return Math.Max(0,total - Math.Max(0,discards-spare)*BoardResult.FullUse);
        }

        private int ReserveMode(int player,int slot,out DuelAbility mode,out bool future)
        {
            mode = null;
            future = false;
            if (MutedForBoard(slot)) return 0;
            int best = 0;
            var abilities = cards[slot].card.abilities;
            for (int j = 0; j < abilities.Count; j++)
            {
                var a = abilities[j];
                if (a.from != Zone(slot) && a.alternateFrom != Zone(slot) ||
                    a.requireEquip && EquippedRating(slot) <= 0 || a.payLife > Life(player)) continue;
                if (a.timing == Timing.Main || a.ownTurn) { future = true; continue; }
                if (a.timing == Timing.Trigger || a.limit != Limit.None && used.Contains(Key(slot,player,a))) continue;
                if (a.timing == Timing.Fast && !Meets(player,slot,a) ||
                    a.requires != null && !Exists(a.requires,player,slot)) continue;
                if (a.pairedSummon && (a.steps[0] is not CardAction { choice.filter.anyTag:not null } pair ||
                    !HasRemovalPair(player,slot,pair))) continue;
                bool disruptive = a.pairedSummon;
                foreach (var step in a.steps)
                    if (step is NegateAction or SilenceGroupAction or ModifyAction { change:Change.Silence } or
                        ZoneAction { reason:MoveReason.Destroy } or ZoneAction { to:CardZone.Banished })
                        disruptive = true;
                if (!disruptive) continue;
                if (a.cost != null)
                {
                    int cost = 0;
                    while (cost < Count && !CostAllowed(a,player,slot,cost)) cost++;
                    if (cost == Count) continue;
                }
                var activation = new Activation(slot,j,-1,-1,0);
                var (units,copies) = DisruptionWeight(activation,a.timing == Timing.Response);
                int repeats = Math.Max(0,RemainingDetachCosts(player,activation)-1);
                int value = (units + repeats * BoardResult.RepeatUse) / copies;
                if (value > best) { best = value; mode = a; }
            }
            return best;
        }

        private bool HasRemovalPair(int player,int source,CardAction action)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!Matches(action.choice,player,source,i,false)) continue;
                bool removes = false;
                foreach (var a in cards[i].card.abilities)
                    if (a.timing == Timing.Trigger && a.on is DuelEvent.Special or DuelEvent.Summoned &&
                        (a.limit == Limit.None || !used.Contains(Key(i,player,a))) &&
                        a.steps.Any(s => s is ZoneAction { reason:MoveReason.Destroy }))
                    {
                        // The second revival is optional when a partner is
                        // already face-up and satisfies the trigger.
                        if (a.requires == null || Exists(a.requires,player,i)) return true;
                        removes = true;
                    }
                if (!removes) continue;
                for (int j = 0; j < Count; j++)
                    if (j != i && Matches(action.choice,player,source,j,false))
                        foreach (var tag in action.choice.filter.anyTag)
                            if (cards[j].card.tags.Contains(tag) && !cards[i].card.tags.Contains(tag)) return true;
            }
            return false;
        }

        internal bool Threatens(DuelState after, int player, bool opposingLink)
        {
            bool Escaped(int i) => i >= 0 && Controller(i) == player && Field(Zone(i)) &&
                Revision(i) != after.Revision(i);
            return attackLive && Escaped(defending) ||
                opposingLink && (Escaped(chain[^1].target) || Escaped(chain[^1].secondTarget));
        }

        internal bool DisposedByChain(int slot)
        {
            foreach (var link in chain)
                if (link.source == slot && link.ability.dispose && StillHere(slot,link.sourceVersion)) return true;
            return false;
        }

        internal bool HasArrivalTrigger(int player, int slot)
        {
            var offers = new List<Activation>();
            CollectActivations(player,offers);
            return offers.Any(a => a.source == slot && ReactionAbility(a).timing == Timing.Trigger &&
                ReactionAbility(a).on is DuelEvent.Special or DuelEvent.Summoned);
        }
    }
}
