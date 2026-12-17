using System;
using System.Collections.Generic;
using System.IO;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal (int player, int source, DuelAbility ability, bool negated) ResponseLink(int index)
        {
            var link = chain[index];
            return (link.player, link.source, link.ability, link.activationNegated || link.effectNegated);
        }

        internal bool DestroyedDuring(DuelState before, int slot)
        {
            for (int i = before.events.Count; i < events.Count; i++)
                if (events[i].slot == slot && events[i].kind == DuelEvent.Destroyed) return true;
            return false;
        }
    }

    public sealed partial class EraDuelHost
    {
        // Offline only. The opponent offers a public summon effect, passes optional
        // responses and takes the first legal scenario pick. Runs on disposable forks.
        internal sealed partial class OpponentTurnPlanner
        {
            internal sealed class Step
            {
                public string action { get; set; }
                public string effect { get; set; }
                public int card { get; set; }
                public int damage { get; set; }
                public bool opponent { get; set; }
                public int[] targets { get; set; }
                public int[] payments { get; set; }
                public string[] results { get; set; }
            }

            public List<Step> steps { get; } = new List<Step>();
            public bool partial { get; set; }
            public bool replayed { get; set; }
            public bool lethal { get; set; }
            public int damage { get; set; }
            public double disruption => units / DeckAnalysis.BoardResult.FullUse;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            internal CardAdvantage? cardAdvantage;
            int? openingHand;
#endif
            double units;
            EraBoardEvaluation evaluator;
            DuelState start;
            readonly int player;
            readonly bool earlyWindow, lateWindow;
            Node best;

            readonly struct Command
            {
                internal readonly Move move;
                internal readonly bool scenario;
                internal readonly (int monsters, int backRows) placeholders;
                internal Command(Move move, bool scenario = false, (int monsters, int backRows) placeholders = default)
                {
                    this.move = move;
                    this.scenario = scenario;
                    this.placeholders = placeholders;
                }
            }

            sealed partial class Node
            {
                internal DuelState state;
                internal Node parent;
                internal Command command;
                internal bool resolving, extend, lethal;
                internal List<int> additional;
                internal int damage, depth, draws, affected = -1, provider = -1;
                internal string role;
                internal double units, credit;
            }

            OpponentTurnPlanner(EraBoardEvaluation evaluator, DuelState board, bool throughEnd = false)
            {
                this.evaluator = evaluator;
                player = board.ActivePlayer;
                start = EraBoardEvaluation.ProjectEnd(board);
                if (throughEnd || start.Finished) return;
                // The scripted opponent plays during Main. Include other phase
                // windows when the deck has effects specific to those phases.
                for (int i = 0; i < start.Count; i++)
                {
                    if (start.Controller(i) != player) continue;
                    foreach (var a in start.EraCard(i).abilities)
                    {
                        if (a.ownTurn || a.timing == Timing.Main) continue;
                        earlyWindow |= a.phase == Phase.Draw || a.phase == Phase.Standby;
                        lateWindow |= a.phase == Phase.End || a.phase == Phase.Battle;
                    }
                }
                start.BeginPhase(earlyWindow ? Phase.Draw : Phase.Main, true);
                if (!start.Finished && !earlyWindow) evaluator.SetupAction?.Invoke(start);
            }

            internal static OpponentTurnPlanner Search(EraBoardEvaluation evaluator, DuelState board, int budget = 384
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                , int? openingHand = null
#endif
                )
            {
                var plan = new OpponentTurnPlanner(evaluator, board);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                plan.openingHand = openingHand;
#endif
                plan.Run(budget);
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (openingHand.HasValue)
                    plan.cardAdvantage = plan.replayed
                        ? CardAdvantage.Measure(plan.best.state, plan.player, openingHand.Value, plan.best.draws) : null;
#endif
                plan.evaluator = null;
                return plan;
            }

            Node Root() => new Node { state = start.Fork(), extend = evaluator.ExtendAction != null };

            void Run(int budget)
            {
                // Suspend the sibling iterator while following a command. The bound
                // is total work, independent of trigger depth or number of chains.
                var stack = new Stack<(Node node, IEnumerator<Command> choices)>();
                void Visit(Node n) => stack.Push((n, Offers(n, true).GetEnumerator()));
                Visit(Root());
                while (stack.Count > 0)
                {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                    if (phased) cancellation.ThrowIfCancellationRequested();
#endif
                    var frame = stack.Peek();
                    if (!frame.choices.MoveNext())
                    {
                        stack.Pop().choices.Dispose();
                        continue;
                    }
                    if (budget-- <= 0) { partial = true; break; }
                    var next = Apply(frame.node, frame.choices.Current, null);
                    if (next != null) Visit(next);
                }
                while (stack.Count > 0) stack.Pop().choices.Dispose();
                if (best == null || !Replay())
                {
                    steps.Clear();
                    best = null;
                    partial = true;
                    return;
                }
                units = best.units;
                damage = best.damage;
                lethal = best.lethal;
                replayed = true;
            }

            bool Replay()
            {
                var path = new Stack<Command>();
                for (var n = best; n.parent != null; n = n.parent) path.Push(n.command);
                var node = Root();
                foreach (var expected in path)
                {
                    Node after = null;
                    foreach (var offer in Offers(node, false))
                    {
                        if (expected.scenario != offer.scenario || expected.placeholders != offer.placeholders ||
                            !expected.move.MatchesOffer(offer.move)) continue;
                        var step = new Step();
                        after = Apply(node, offer, step);
                        steps.Add(step);
                        break;
                    }
                    if (after == null) return false;
                    node = after;
                }
                if (node.state.PendingChoice || !node.state.Finished && node.state.ChainCount != 0 ||
                    node.units != best.units || node.damage != best.damage || node.lethal != best.lethal) return false;
                best = node;
                return true;
            }

            void Consider(Node n)
            {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (phased) { ConsiderEnd(n); return; }
#endif
                if (n.state.Life(player) <= 0) return;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (openingHand.HasValue)
                {
                    // Establish this board's strongest playable disruption first.
                    // Apply the tolerance across boards after all replays finish.
                    int order = best == null ? 1 : (n.lethal, n.units).CompareTo((best.lethal, best.units));
                    if (order > 0)
                    {
                        best = n;
                        cardAdvantage = null;
                    }
                    else if (order == 0)
                    {
                        cardAdvantage ??= CardAdvantage.Measure(best.state, player, openingHand.Value, best.draws);
                        var candidate = CardAdvantage.Measure(n.state, player, openingHand.Value, n.draws);
                        if ((candidate.net, n.damage, n.draws, -n.depth)
                            .CompareTo((cardAdvantage.Value.net, best.damage, best.draws, -best.depth)) > 0)
                        {
                            cardAdvantage = candidate;
                            best = n;
                        }
                    }
                    return;
                }
#endif
                if (best == null || (n.lethal, n.units, n.damage, n.draws, -n.depth)
                    .CompareTo((best.lethal, best.units, best.damage, best.draws, -best.depth)) > 0)
                    best = n;
            }

            // Try productive targets before friendly destruction, and groups
            // enabling more on-summon triggers before a lone revival. Preserve
            // every alternative and the original order among equal choices.
            int Priority(DuelState s, int slot)
            {
                if (slot < 0 || slot >= s.Count) return 0;
                if (s.Controller(slot) != player) return s.MutedForBoard(slot) ? 1 : 4;
                if (OnField(s, slot)) return -1;
                if (s.Zone(slot) != CardZone.Graveyard) return 0;
                foreach (var effect in s.EraCard(slot).abilities)
                    if (effect.timing == Timing.Trigger && effect.from == CardZone.Monster &&
                        (effect.on == DuelEvent.Special || effect.on == DuelEvent.Summoned)) return 3;
                return 1;
            }

            IEnumerable<Move> Picks(DuelState s)
            {
                var picks = ComboProjection.PendingMoves(s);
                if (s.ChoosingPlayer != player || s.PendingOpening)
                {
                    foreach (var pick in picks) yield return pick;
                    yield break;
                }
                using var it = picks.GetEnumerator();
                var batch = new List<(int priority, int index, Move move)>();
                while (it.MoveNext())
                {
                    var m = it.Current;
                    int priority = Priority(s, m.slot);
                    if (m.materials != null)
                        foreach (int slot in m.materials) priority += Priority(s, slot);
                    batch.Add((-priority, batch.Count, m));
                    if (batch.Count == 32) break;
                }
                batch.Sort((a,b) => a.priority != b.priority ? a.priority.CompareTo(b.priority) : a.index.CompareTo(b.index));
                foreach (var entry in batch) yield return entry.move;
                if (batch.Count == 32) while (it.MoveNext()) yield return it.Current;
            }

            IEnumerable<Command> Offers(Node n, bool search)
            {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (phased)
                {
                    foreach (var command in PhasedOffers(n, search)) yield return command;
                    yield break;
                }
#endif
                var s = n.state;
                if (s.Finished)
                {
                    if (search) Consider(n);
                    yield break;
                }
                if (s.PendingChoice)
                {
                    foreach (var pick in Picks(s))
                    {
                        yield return new Command(pick);
                        if (s.ChoosingPlayer != player) yield break;
                    }
                    yield break;
                }
                var resolve = new Command(new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady });
                if (n.resolving)
                {
                    yield return resolve;
                    yield break;
                }

                // Trigger priority precedes fast responses. Opposing optional
                // effects pass. Mandatory turn-player triggers go first.
                var offers = new List<Activation>();
                s.CollectOffers(1 - player, offers, 0, s.Count, true);
                foreach (var a in offers)
                {
                    var ability = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (ability.timing != Timing.Trigger) continue;
                    yield return new Command(new Move(a, ability.id));
                    yield break;
                }
                offers.Clear();
                s.CollectActivations(player, offers);
                for (int i = 1; i < offers.Count; i++)
                {
                    var item = offers[i];
                    int j = i;
                    while (j > 0 && Priority(s, offers[j-1].target) < Priority(s, item.target))
                    {
                        offers[j] = offers[j-1];
                        j--;
                    }
                    offers[j] = item;
                }
                bool forced = false;
                foreach (var a in offers)
                {
                    var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (effect.timing == Timing.Trigger && effect.mandatory) forced = true;
                }
                bool open = !forced && s.ChainCount == 0;
                bool early = s.CurrentPhase == Phase.Draw || s.CurrentPhase == Phase.Standby;
                if (open && !early && search) Consider(n);
                foreach (var a in offers)
                {
                    var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (effect.timing == Timing.Trigger && effect.mandatory == forced)
                        yield return new Command(new Move(a, effect.id));
                }
                if (forced) yield break;
                if (open && early)
                    yield return new Command(new Move(Kind.Phase, target: (int)(s.CurrentPhase == Phase.Draw ?
                        Phase.Standby : Phase.Main)));
                if (open && s.CurrentPhase == Phase.Main && n.extend)
                    yield return new Command(new Move(Kind.Activate), true);
                foreach (var a in offers)
                {
                    var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (effect.timing == Timing.Response) yield return new Command(new Move(a, effect.id));
                }
                if (s.ChainCount != 0) yield return resolve;
                foreach (var a in offers)
                {
                    var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (effect.timing == Timing.Fast) yield return new Command(new Move(a, effect.id));
                }
                if (open && lateWindow && !early && s.CurrentPhase != Phase.End)
                    yield return new Command(new Move(Kind.Phase,
                        target: (int)(s.CurrentPhase == Phase.Main ? Phase.Battle : Phase.End)));
            }

            Node Apply(Node parent, Command command, Step step)
            {
                var before = parent.state;
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                if (command.placeholders != default)
                {
                    before = before.Fork();
                    if (!before.AddCalculatorTargets(1 - player, command.placeholders.monsters,
                        command.placeholders.backRows,
                        before.EraCard(command.move.slot).abilities[command.move.abilityIndex])) return null;
                }
#endif
                var after = before.Fork();
                var m = command.move;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (phased && before.ChainCount == 0 && m.kind != Kind.Activate)
                    return Advance(parent, command, step, after);
#endif
                bool activate = m.kind == Kind.Activate;
                if (m.kind == Kind.Phase)
                {
                    after.BeginPhase((Phase)m.target);
                    if (!after.Finished && after.CurrentPhase == Phase.Main) evaluator.SetupAction?.Invoke(after);
                    if (step != null)
                    {
                        step.action = after.CurrentPhase + " Phase";
                        step.opponent = true;
                        step.payments = step.targets = Array.Empty<int>();
                        step.results = Array.Empty<string>();
                    }
                    return new Node { state = after, command = command, parent = parent, depth = parent.depth + 1,
                        extend = parent.extend, units = parent.units, draws = parent.draws, damage = parent.damage };
                }
                if (command.scenario)
                {
                    if (!evaluator.ExtendAction(after)) return null;
                }
                else
                {
                    int actor = activate ? (evaluator == null ? player : before.Controller(m.slot)) :
                        before.PendingChoice ? before.ChoosingPlayer : before.ActivePlayer;
                    try { Play(after, m, actor, null); }
                    catch (InvalidDataException) { return null; }
                }
                if (activate && after.ChainCount != before.ChainCount + 1 ||
                    !activate && !after.Finished && !after.PendingChoice && before.ChainCount == after.ChainCount)
                    return null;
                var linkState = activate ? after : before;
                var link = linkState.ResponseLink(linkState.ChainCount - 1);
                var n = new Node { state = after, command = command, parent = parent,
                    depth = parent.depth + 1, extend = parent.extend && !command.scenario,
                    resolving = !activate && after.ChainCount > 0, units = parent.units,
                    draws = parent.draws, damage = parent.damage };
                var results = step == null ? null : new List<string>();
                if (step != null)
                {
                    step.action = m.kind.ToString();
                    step.opponent = (before.PendingChoice ? before.ChoosingPlayer : link.player) != player;
                    step.card = linkState.VisibleId(player, link.source);
                    step.effect = link.ability.id;
                    step.payments = command.scenario ? new[] { step.card } :
                        activate ? Cards(before, m.materials, m.cost) : Array.Empty<int>();
                    step.targets = activate ? Cards(before, m.targets, m.target, m.secondTarget) :
                        m.kind == Kind.Accept ? Cards(before, m.materials, m.slot) : Array.Empty<int>();
                    if (link.negated) results.Add("Negated");
                }

                for (int i = 0; i < before.Count; i++)
                {
                    if (before.Zone(i) != CardZone.Deck || after.Zone(i) == CardZone.Deck ||
                        ComboProjection.Selected(before, link.player, m, i) ||
                        m.kind == Kind.Accept && m.materials != null && before.EraFusionChoice &&
                        Array.IndexOf(m.materials, i) >= 0) continue;
                    if (after.Zone(i) == CardZone.Hand && after.Controller(i) == player)
                    {
                        n.draws++;
                        results?.Add("Draw Any card");
                    }
                    after.MaskCalculatorCard(i);
                }

                if (!activate)
                {
                    // LP paid on activation is never burn. A passive can also
                    // inflict damage when the scripted summon resolves.
                    int lost = Math.Max(0, before.Life(1-player) - after.Life(1-player));
                    n.damage += lost;
                    if (step != null) step.damage = lost;
                    n.lethal = after.Life(1-player) == 0 && after.Life(player) > 0 && lost > 0;
                    if (link.player == player && !link.negated)
                    {
                        int below = before.ChainCount - 2;
                        if (below >= 0 && before.ResponseLink(below).player != player &&
                            !before.ResponseLink(below).negated && after.ResponseLink(below).negated)
                        {
                            Credit(n, link.source, link.ability, before.ResponseLink(below).source, "Negate");
                            results?.Add("Negate opposing link");
                            if (evaluator?.ExtendAction != null) n.extend = true;
                        }
                        for (int i = 0; i < before.Count; i++)
                        {
                            if (before.Controller(i) == player || !OnField(before, i)) continue;
                            string role;
                            if (!OnField(after, i) || after.Controller(i) == player)
                                role = after.DestroyedDuring(before, i) ? "Destroy" :
                                    after.Zone(i) == CardZone.Banished ? "Banish" : "Remove";
                            else if (availableOnly && before.FaceUp(i) && !after.FaceUp(i)) role = "FlipDown";
                            else if (!before.MutedForBoard(i) && after.MutedForBoard(i)) role = "Silence";
                            else continue;
                            results?.Add(role + " · " + (before.VisibleId(player, i) == 0 ? "Hidden card" : before.EraCard(i).name));
                            if (n.provider < 0) Credit(n, link.source, link.ability, i, role);
                            else if (n.affected != i) (n.additional ??= new List<int>()).Add(i);
                        }
                    }
                }
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                if (phased)
                {
                    if (!activate && link.player == player && !link.negated && before.EraBattle && !after.EraBattle)
                    {
                        if (n.provider < 0) Credit(n, link.source, link.ability, before.ScriptAttacker, "Stop attack");
                        results?.Add("Attack stopped");
                    }
                    Track(n, results, !activate);
                }
#endif
                if (step != null) step.results = results.ToArray();
                return n;
            }

            int[] Cards(DuelState state, int[] group, int first, int second = -1)
            {
                if (group != null) return Array.ConvertAll(group, Id);
                if (first < 0) return Array.Empty<int>();
                return second < 0 ? new[] { Id(first) } : new[] { Id(first), Id(second) };
                int Id(int slot) => slot < 0 ? 0 : state.PendingChoice && state.ChoosingPlayer == player &&
                    state.ChoiceId(player, slot) != 0 ? state.ChoiceId(player, slot) : state.VisibleId(player, slot);
            }

            static bool OnField(DuelState s, int i) =>
                s.Zone(i) == CardZone.Monster || s.Zone(i) == CardZone.BackRow;

            void Credit(Node n, int source, DuelAbility ability, int victim, string role)
            {
                if (source >= start.Count) return;
                int repeats = 0;
                for (var prev = n.parent; prev != null; prev = prev.parent)
                {
                    if (prev.affected == victim || prev.additional?.Contains(victim) == true) return;
                    if (prev.provider == source) repeats++;
                }
                // Several prompts may belong to one resolving effect. A later
                // pick in that link adds coverage, never a second activation.
                for (var prev = n.parent; prev.parent != null && prev.state.PendingChoice; prev = prev.parent)
                    if (prev.provider == source)
                    {
                        (n.additional ??= new List<int>()).Add(victim);
                        return;
                    }
                var index = start.EraCard(source).abilities.IndexOf(ability);
                if (index < 0) return;
                bool negate = role == "Negate";
                var activation = new Activation(source, index, -1, -1, 0);
                var weight = start.DisruptionWeight(activation, negate);
                bool geometric = negate && ability.limit == Limit.None &&
                    ability.cost is { attachedToSelf: true, zone: CardZone.Attached };
                n.credit = geometric ? DeckAnalysis.BoardResult.FullUse * Math.Pow(.5, repeats) / weight.copies :
                    (repeats == 0 ? weight.units : DeckAnalysis.BoardResult.RepeatUse) / weight.copies;
                n.units += n.credit;
                n.provider = source;
                n.affected = victim;
                n.role = role;
            }

#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            static bool Flexible(Node result, int player)
            {
                // Locate the activation that owns this resolution, even if
                // choices and intervening links separate it from the outcome.
                int level = result.parent.state.ChainCount;
                for (var n = result.parent; n.parent != null; n = n.parent)
                {
                    var m = n.command.move;
                    if (n.state.ChainCount != level || m.kind != Kind.Activate) continue;
                    return m.slot == result.provider && DeckAnalysis.HasRevivalAlternative(n.parent.state, player,
                        new Activation(m.slot, m.abilityIndex, m.cost, m.target, 0));
                }
                return false;
            }

            internal void ApplyTo(ref Outlook score, DisruptionProfile profile)
            {
                score.disruptionUnits = units;
                score.control = score.removal = score.repeatNegations = score.extraTargets = 0;
                score.protectedControl = score.flexibility = 0;
                score.responseDraws = best?.draws ?? 0;
                score.responseHandDelta = 0;
                var sources = new HashSet<int>();
                profile.contributions.Clear();
                var signature = new List<string>();
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                // The calculator expands results after this method releases the simulation.
                if (reserved.Count != 0) AvailableEffects = new (int, int)[reserved.Count];
                for (int i = 0; i < reserved.Count; i++)
                {
                    var (slot, ability, value) = reserved[i];
                    sources.Add(slot);
                    var card = start.EraCard(slot).id;
                    AvailableEffects[i] = (card, ability);
                    signature.Add(card + "/Available/" + ability + "/" + value);
                    profile.contributions.Add(new { card, role = "Available", value });
                }
#endif
                for (var n = best; n != null; n = n.parent)
                {
                    score.extraTargets += n.additional?.Count ?? 0;
                    if (n.provider < 0) continue;
                    int card = start.EraCard(n.provider).id;
                    bool first = sources.Add(n.provider);
                    if (n.role == "Negate" || n.role == "Silence" || n.role == "Stop attack") score.control++;
                    else score.removal++;
                    if (n.role == "Negate" && !first) score.repeatNegations++;
                    if (Flexible(n, player)) score.flexibility++;
                    if (OnField(start, n.provider) && start.ProtectedFromTargeting(n.provider))
                        score.protectedControl++;
                    signature.Add(card + "/" + n.role + "/" + n.credit);
                    profile.contributions.Add(new { card, role = n.role, value = n.credit / DeckAnalysis.BoardResult.FullUse });
                }
                if (best != null)
                    for (int i = 0; i < start.Count; i++)
                    {
                        if (start.Controller(i) == player && start.Zone(i) == CardZone.Hand) score.responseHandDelta--;
                        if (best.state.Controller(i) == player && best.state.Zone(i) == CardZone.Hand) score.responseHandDelta++;
                    }
                score.sources = sources.Count;
                score.incomplete = partial;
                profile.protection = score.protectedControl;
                profile.flexibility = score.flexibility;
                profile.incomplete |= !replayed;
                signature.Sort(StringComparer.Ordinal);
                profile.key += "|" + partial + "|" + damage + "|" + score.flexibility + "|" +
                    score.extraTargets + "|" + string.Join(";", signature);
                // In a bounded search only collapse identical verified plays.
                // A complete proof and a partial search never share a group.
                if (partial)
                {
                    var replay = new System.Text.StringBuilder();
                    foreach (var step in steps)
                        replay.Append('|').Append(step.action).Append('/').Append(step.card).Append('/').Append(step.effect)
                            .Append('/').AppendJoin(',', step.payments).Append('/').AppendJoin(',', step.targets);
                    profile.key += replay.ToString();
                }
                profile.contributions.Reverse();
                best = null;
                start = null;
            }
#endif
        }
    }
}
