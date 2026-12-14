using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal int LiveLastPlayer => chain[^1].player;
        internal int LiveSource => chain[^1].source;
        internal string LiveTop => BoardName(cards[LiveSource].card.id) + " · " + chain[^1].ability.id;
        internal string LiveOutcome
        {
            get
            {
                var link = chain[^1];
                if (link.activationNegated) return "Activation negated";
                if (link.effectNegated || link.step == 0 && StillHere(link.source, link.sourceVersion) &&
                    (HasChange(link.source, Change.Silence) || ColumnMuted(link.source))) return "Effect negated";
                if (link.ability.continuous && !StillHere(link.source, link.sourceVersion)) return "Source left play";
                return "Resolved";
            }
        }
        internal void CloseLiveWindow() => events.Clear();

        // Hints only decide whether a human sees the full legal response list.
        // The two masks distinguish events caused by the seat and its opponent.
        [Flags]
        private enum Hint { None = 0, Summon = 1, MainEnd = 2, End = 4, Hand = 8, Draw = 16, Damage = 32 }

        // SetHintTiming groups for the fast effects in the shipped catalog.
        // Chain links and attack declarations always prompt regardless of these masks.
        private static Hint OpposingHints(int id) => id switch
        {
            95515789 or 72272462 or 1498449 or 7375867 or 42302563 or 36609519 or 9205574 or
                4731783 or 20938824 or 21744288 or 95245544 or 59851535 or 64756282 or 58139997 => Hint.MainEnd,
            33854624 or 6637331 or 60242223 or 6763530 or 44146295 or 51409648 or 38811586 or
                5431722 or 69932023 or 93672138 or 21848500 or 72444406 or 30271097 or 6195332 or
                28331069 or 90448279 or 34433770 or 76072561 or 80801743 or 23151193 or 3496543 or
                39491690 or 85065943 or 84523092 or 70226289 => Hint.Summon | Hint.End,
            80208225 or 85976588 or 13597785 or 59581480 or 56651978 => Hint.Summon | Hint.MainEnd | Hint.End,
            12375297 or 2463794 or 27204311 or 97268402 or 30983281 or 78397661 or 41165831 or
                67680512 or 5800323 => Hint.Summon | Hint.MainEnd,
            28803166 or 93453053 or 26077387 or 55072170 or 94553671 => Hint.End,
            32991300 => Hint.MainEnd | Hint.End,
            23434538 or 84192580 or 42141493 or 10045474 or 93723936 or 21522601 => Hint.Summon,
            43262273 => Hint.Hand,
            32756828 => Hint.Summon | Hint.MainEnd,
            24092792 => Hint.End,
            20508881 => Hint.Draw | Hint.End,
            24299458 => Hint.Summon | Hint.Damage,
            _ => Hint.None
        };

        internal bool PromptOnTiming(int player, bool leavingPhase, List<Program.LiveMove> moves)
        {
            if (ChainCount > 0) return true;
            Hint mine = Hint.None, other = Hint.None;
            if (leavingPhase && CurrentPhase == Phase.Main) other |= Hint.MainEnd;
            foreach (var e in events)
            {
                if (e.kind == DuelEvent.Attack) return true;
                Hint hint = e.kind switch
                {
                    DuelEvent.Special or DuelEvent.Summoned => Hint.Summon,
                    DuelEvent.PhaseStart when CurrentPhase == Phase.End => Hint.End,
                    DuelEvent.PhaseStart when CurrentPhase == Phase.Draw => Hint.Draw,
                    DuelEvent.DamageStepStart or DuelEvent.BeforeCalculation => Hint.Damage,
                    _ when e.to == CardZone.Hand => Hint.Hand,
                    _ => Hint.None
                };
                // A borrowed monster returns to its owner's hand. The move event
                // otherwise identifies its previous controller.
                int recipient = hint == Hint.Hand ? Owner(e.slot) : e.player;
                if (recipient == player) mine |= hint;
                else other |= hint;
            }
            foreach (var move in moves)
            {
                if (move.kind != "activate") continue;
                var effect = ReactionAbility(move.play.activation);
                if (effect.timing != Timing.Fast || effect.on != DuelEvent.None ||
                    effect.delayedSearch || effect.phase == Phase.End) return true;
                int id = cards[move.source].card.id;
                if ((OpposingHints(id) & other) != 0) return true;
                if (id == 24299458 && (mine & Hint.Damage) != 0 ||
                    id == 20508881 && (mine & Hint.Draw) != 0 ||
                    id == 24092792 && (mine & Hint.End) != 0 ||
                    id == 21522601 && CurrentDamageStep == DamageStep.Calculation) return true;
            }
            return false;
        }
        internal int LiveOrder(int slot) => deck.IndexOf(slot);
        internal string LiveStatus(int slot)
        {
            var c = cards[slot];
            var facts = new List<string>();
            if (Field(c.zone) && MutedForBoard(slot)) facts.Add("Effects negated");
            if (c.zone == CardZone.Monster)
            {
                if (c.card.linkRating > 0) facts.Add("Link · attack only");
                if (c.entered == Turn) facts.Add("Summoned this turn");
                if (Doomed(slot)) facts.Add("Destroyed at the end of the Damage Step");
                if (c.changed == Turn) facts.Add("Position changed this turn");
                if (attackers.Contains((slot,c.revision))) facts.Add("Attacked this turn");
            }
            if (c.zone == CardZone.BackRow && !c.up && c.setTurn == Turn) facts.Add("Set this turn");
            if (c.zone == CardZone.Hand && c.player == ActivePlayer && normalUsed && c.card.type.Contains("Monster"))
                facts.Add("Normal Summon used");
            if (c.zone is CardZone.Hand or CardZone.ExtraDeck or CardZone.Graveyard or CardZone.Banished &&
                c.card.type.Contains("Monster") && !CanSpecial(c.player,c.card,c.zone)) facts.Add("Special Summon restricted");
            if (c.card.onceProcedure && procedureUsed.Contains((c.player,c.card.id))) facts.Add("Summoning procedure used");
            if (c.card.onceSpecial && specialUsed.Contains((c.player,c.card.id))) facts.Add("Special Summon used");
            foreach (var effect in c.card.abilities)
                if (effect.limit != Limit.None && used.Contains(Key(slot,c.player,effect)))
                    facts.Add(effect.id + (effect.limit == Limit.NameChain ? " used this chain" : " used this turn"));
            return string.Join(" · ",facts);
        }
    }
}

internal sealed partial class Program
{
    internal sealed record LiveMove(string kind, string label, int source = -1, int target = -1,
        string zone = null, int position = -1, ComboPlay play = null, Decision? pick = null, Func<DuelState,bool> apply = null,
        string stance = null);
    private record LiveLog(string label, string[] details);
    private enum Window { Open, Trigger, Fast, Resolve, Damage, ChangePhase, Trim }

    // Each stored point owns a settled fork including chain links, the chooser,
    // declaration and outstanding priority. No cached move delegates are saved.
    private sealed class LivePoint(DuelState initial)
    {
        internal DuelState state = initial;
        internal int actor = initial.ActivePlayer;
        internal string prompt, result;
        internal LiveLog entry;
        private Window window;
        private int priority, passes, attacker = -1, defender = -1;
        private string next;
        private int[] arrivals = [];
        private int placed = -1;
        internal bool CanCalculate => Settled && state.CurrentPhase is Phase.Main or Phase.Battle &&
            (window == Window.Open || window == Window.Trigger && actor == state.ActivePlayer);
        internal bool Settled => state.ChainCount == 0 && attacker < 0 && arrivals.Length == 0 &&
            window is Window.Open or Window.Fast or Window.Trigger && result == null;

        private void Enter(Window w, int player = -1)
        {
            window = w;
            passes = 0;
            priority = player < 0 ? state.ActivePlayer : player;
        }

        private void Pass()
        {
            priority ^= 1;
            if (++passes < 2) return;
            if (window == Window.Trigger)
                Enter(Window.Fast, state.ChainCount > 0 ? 1 - state.LiveLastPlayer : state.ActivePlayer);
            else if (state.ChainCount > 0) Enter(Window.Resolve);
            else
            {
                state.CloseLiveWindow();
                Enter(attacker >= 0 ? Window.Damage : next != null ? Window.ChangePhase : Window.Open);
            }
        }

        private static bool IsTrigger(DuelState s, LiveMove move) =>
            move.kind == "activate" && s.ReactionAbility(move.play.activation).timing == Timing.Trigger;

        // Only an explicit pass in an optional response window can be automated.
        // Store it as an ordinary command so seeking and replay never consult UI settings.
        internal int TimingPass(List<LiveMove> moves) =>
            window is Window.Trigger or Window.Fast && moves.Count > 1 && moves[^1].kind == "pass"
                ? moves.Count - 1 : -1;

        internal bool TimingAuto(List<LiveMove> moves) =>
            window == Window.Trigger || state.PromptOnTiming(actor, next != null, moves);

        private List<int> Hand() => Enumerable.Range(0, state.Count)
            .Where(i => state.Controller(i) == state.ActivePlayer && state.Zone(i) == CardZone.Hand).ToList();

        internal List<LiveMove> Offers()
        {
            var s = state;
            if (s.Finished) result = s.Life(0) == s.Life(1) ? "Draw" : $"Player {(s.Life(0) > 0 ? 1 : 2)} wins";
            if (result != null) { actor = -1; prompt = result; return []; }
            if (arrivals.Length > 0)
            {
                actor = s.Controller(arrivals[0]);
                prompt = s.ScenarioCard(arrivals[0]).linkRating > 0 ? "Choose monster zone" : "Choose battle position";
                return LivePositions(s, arrivals[0], arrivals[0] == placed);
            }
            if (s.PendingChoice)
            {
                actor = s.ChoosingPlayer;
                prompt = $"CL{s.ChainCount} · Choose for {s.LiveTop}";
                var choices = Legal(s, actor, false);
                if (choices.Count == 0) throw new InvalidOperationException("Unresolved choice for " + s.LiveTop);
                return choices;
            }
            while (window is Window.Trigger or Window.Fast)
            {
                actor = priority;
                var options = Legal(s, actor, false);
                options.RemoveAll(m => m.kind != "activate" || IsTrigger(s,m) != (window == Window.Trigger) ||
                    s.ReactionAbility(m.play.activation).timing == Timing.Main);
                if (options.Count == 0) { Pass(); continue; }
                if (options.Any(m => s.ReactionAbility(m.play.activation).mandatory))
                {
                    prompt = "Mandatory trigger";
                    if (s.CurrentDamageStep != DamageStep.None) prompt = s.DamageLabel + " · " + prompt;
                    options.RemoveAll(m => !s.ReactionAbility(m.play.activation).mandatory);
                    return options;
                }
                prompt = window == Window.Trigger ? "Trigger effects" :
                    s.ChainCount > 0 ? $"Respond to CL{s.ChainCount} · {s.LiveTop}" :
                    next != null ? "Before " + PhaseName(next) : attacker >= 0 ? "Attack response" : "Fast effect window";
                options.Add(new("pass","Pass"));
                if (s.CurrentDamageStep != DamageStep.None) prompt = s.DamageLabel + " · " + prompt;
                return options;
            }
            actor = -1;
            if (window == Window.Resolve)
            {
                prompt = $"Resolve CL{s.ChainCount} · {s.LiveTop}";
                return [new("resolve", prompt, s.LiveSource)];
            }
            if (window == Window.Damage)
            {
                prompt = s.CurrentDamageStep == DamageStep.None ? "Resolve battle" : "Continue · " + s.DamageLabel;
                return [new("damage", prompt, attacker, defender)];
            }
            if (window == Window.ChangePhase)
            {
                if (next == "Draw" && Hand().Count > 6) Enter(Window.Trim);
                else
                {
                    prompt = PhaseName(next);
                    return [new("phase", prompt, zone:next)];
                }
            }
            actor = s.ActivePlayer;
            if (window == Window.Trim)
            {
                prompt = "Discard to six cards";
                return Hand().Select(i => new LiveMove("discard","Discard " + s.BoardName(s.VisibleId(actor,i)),i,
                    zone:"Graveyard", apply:x => x.Move(i,CardZone.Graveyard,MoveReason.Discard))).ToList();
            }
            prompt = "Choose an action";
            var moves = Legal(s, actor, s.CurrentPhase is Phase.Main or Phase.Battle);
            moves.RemoveAll(m => IsTrigger(s,m));
            void PhaseMove(string name) => moves.Add(new("phase", PhaseName(name), zone:name));
            switch (s.CurrentPhase)
            {
                case Phase.Draw: PhaseMove("Standby"); break;
                case Phase.Standby: PhaseMove("MP1"); break;
                case Phase.Main:
                    if (s.Turn > 1 && !s.InSecondMain) PhaseMove("BP");
                    PhaseMove("End"); break;
                case Phase.Battle: PhaseMove("MP2"); PhaseMove("End"); break;
                case Phase.End: PhaseMove("Draw"); break;
            }
            return moves;
        }

        private static string PhaseName(string phase) => phase switch {
            "BP" => "Battle Phase", "MP1" => "Main Phase 1", "MP2" => "Main Phase 2",
            "End" => "End Phase", "Draw" => "Next turn · Draw Phase", _ => "Standby Phase"
        };

        private void ChangePhase()
        {
            var phase = next;
            next = null;
            state.BeginPhase(phase switch {
                "MP1" or "MP2" => Phase.Main, "Standby" => Phase.Standby,
                "Draw" => Phase.Draw, "BP" => Phase.Battle, _ => Phase.End
            }, phase == "Draw");
            if (phase == "Draw")
            {
                StartDraw(state);
                if (state.LiveDeckOut) result = $"Deck out · Player {2-state.ActivePlayer} wins";
            }
            Enter(Window.Trigger);
        }

        internal LivePoint After(LiveMove move, bool debug, bool legacy = false)
        {
            var point = (LivePoint)MemberwiseClone();
            point.state = state.Fork();
            point.Apply(state, move, debug, legacy);
            return point;
        }

        private void Apply(DuelState before, LiveMove move, bool debug, bool legacy)
        {
            var s = state;
            string label = (debug ? "Debug · " : actor < 0 ? "" : $"P{actor+1} · ") + move.label;
            if (!debug && move.kind == "set") label = $"P{actor+1} · Set card · Back row {move.position+1}";
            if (!debug && move.kind == "choice" && move.source >= 0 && before.Zone(move.source) == CardZone.Hand)
                label = $"P{actor+1} · Choose from hand";
            var details = new List<string>();
            if (!debug && before.PendingAction is RuleAction { kind: RuleKind.Verre })
                s.HandCardConfirmed += (_, id) => details.Add("Revealed · " + s.BoardName(id));
            void Execute()
            {
                if (move.apply == null || !move.apply(s)) throw new InvalidOperationException("Move rejected · " + move.label);
            }
            if (debug)
            {
                Execute();
                next = null;
                s.CloseLiveWindow();
                Enter(Window.Open);
            }
            else switch (move.kind)
            {
                case "replacement":
                    Execute();
                    break;
                case "position":
                    Execute();
                    arrivals = arrivals[1..];
                    break;
                case "pass": Pass(); break;
                case "phase":
                    if (window == Window.ChangePhase)
                    {
                        ChangePhase();
                        label = $"Turn {s.Turn} · P{s.ActivePlayer+1} · {s.PhaseLabel}";
                    }
                    else
                    {
                        next = move.zone;
                        label = $"P{actor+1} · Request {move.label}";
                        Enter(Window.Fast, 1-actor);
                        passes = 1;
                    }
                    break;
                case "resolve":
                case "choice":
                    if (move.kind == "resolve")
                    {
                        if (!s.ResolveTop() && !s.PendingChoice) throw new InvalidOperationException("Resolution failed.");
                    }
                    else Execute();
                    if (s.PendingChoice) details.Add("Awaiting a choice · " + s.LiveTop);
                    else
                    {
                        details.Add($"CL{before.ChainCount} · {before.LiveTop} · {before.LiveOutcome}");
                        if (s.ChainCount == 0) { details.Add("Chain end"); Enter(Window.Trigger); }
                        else Enter(Window.Resolve);
                    }
                    break;
                case "activate":
                    Execute();
                    next = null;
                    if (s.ChainCount > before.ChainCount)
                    {
                        if (before.ChainCount == 0) details.Add("Chain start");
                        label = $"CL{s.ChainCount} · " + label;
                        if (window != Window.Trigger) Enter(Window.Fast, 1-actor);
                    }
                    else Enter(Window.Trigger);
                    break;
                case "damage":
                    // Empty windows require no clicks. Offers passes an empty trigger/fast
                    // window for each player, stopping at the first actual decision.
                    do
                    {
                        details.Add(s.NextBattleWindow(attacker, defender));
                        if (s.CurrentDamageStep == DamageStep.None)
                        {
                            attacker = defender = -1;
                            Enter(Window.Open);
                            break;
                        }
                        Enter(Window.Trigger);
                        Offers();
                    } while (window == Window.Damage);
                    break;
                case "discard":
                    Execute();
                    if (Hand().Count <= 6) Enter(Window.Trigger);
                    break;
                default:
                    Execute();
                    if (move.kind == "attack") { attacker = move.source; defender = move.target; }
                    Enter(Window.Trigger);
                    break;
            }
            if (!debug && move.kind is "activate" or "resolve" or "choice")
            {
                // Inherent summons selected their destination at activation.
                placed = move.kind == "activate" && move.zone == "Monster" ? move.source : -1;
                arrivals = LiveArrivals(before,s).Where(i => !legacy || s.ScenarioCard(i).linkRating == 0).ToArray();
            }
            for (int p = 0; p < 2; p++)
                if (s.Life(p) != before.Life(p)) details.Add($"P{p+1} LP {before.Life(p)} → {s.Life(p)}");
            for (int i = 0; i < s.Count; i++)
            {
                var from = i < before.Count ? before.Zone(i) : CardZone.None;
                if (from == s.Zone(i) && i < before.Count && before.Controller(i) == s.Controller(i)) continue;
                int p = s.Controller(i);
                var name = s.BoardName(s.VisibleId(1-p,i));
                details.Add($"P{p+1} · {name} · {from} → {s.Zone(i)}");
            }
            if (result != null) details.Add(result);
            entry = new LiveLog(label,details.ToArray());
        }
    }
}
