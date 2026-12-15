using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{

public sealed partial class DuelState
{
    internal int ScriptAttacker => attacking;
    internal bool HasScenarioCards(int[] ids)
    {
        foreach (int id in ids)
            if (!catalog.data.Exists(card => card.id == id)) return false;
        return true;
    }
    internal bool ForcedAttacker(int slot) => cards.Read(slot).machine.forcedTurn == Turn;
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
    internal bool CalculatorChoice(CardQuery query, int player, int source, int slot)
        => Matches(query, player, source, slot, false);

    // A simultaneous trigger can share the window of an optional draw. Check
    // against that actual window before the draw supplies any new payment,
    // while respecting the limits already committed to the draw.
    internal DuelState BeforeResponseDraw(DuelState window)
    {
        var copy = window.Fork();
        copy.used.UnionWith(used);
        return copy;
    }
#endif
}

public sealed partial class EraDuelHost
{
    internal sealed partial class OpponentTurnPlanner
    {
        public bool phased { get; private set; }
        public bool completed { get; private set; }
        public bool survived { get; private set; }
        public int prevented { get; private set; }
        public int damageTaken { get; private set; }
        internal bool availableOnly { get; private set; }
        internal bool emptyBoard { get; private set; }
        internal double potential { get; private set; }
        CancellationToken cancellation;
        sealed partial class Node
        {
            internal int stopped, taken;
            internal double potential;
            internal int resources;
        }

        // Fixture slots are used only to choose the opponent's commands.
        // Both sides pay normal costs. A failed action never replaces a card.
        int starter = -1, tract = -1, lurrie = -1, requiem = -1, password = -1;
        static readonly int[] scenarioCards = { 14558128, 97651498, 37582948, 36326160, 73810864, 98567237,
            2463794, 60764609, 61976639 };
        void Prepare()
        {
            // A custom catalog may lack the example engine. Retain the public
            // attackers and phase windows without adding a partial combo.
            if (!start.HasScenarioCards(scenarioCards)) return;
            int Add(int id, CardZone zone = CardZone.Hand) => start.Add(id, 1-player, zone);
            Add(14558128, CardZone.Deck);
            lurrie = Add(97651498, CardZone.Deck);
            Add(37582948, CardZone.Deck);
            starter = Add(36326160);
            Add(73810864);
            tract = Add(98567237);
            requiem = Add(2463794, CardZone.ExtraDeck);
            Add(60764609);
            password = Add(61976639);
        }

        internal static OpponentTurnPlanner Phased(EraBoardEvaluation evaluator, DuelState board,
            CancellationToken token, int budget = 1536)
            => Plan(evaluator, board, token, budget, false);

#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
        internal static OpponentTurnPlanner Available(EraBoardEvaluation evaluator, DuelState board,
            CancellationToken token) => Plan(evaluator, board, token, 1536, true);
#endif

        static OpponentTurnPlanner Plan(EraBoardEvaluation evaluator, DuelState board,
            CancellationToken token, int budget, bool availableOnly)
        {
            token.ThrowIfCancellationRequested();
            var plan = new OpponentTurnPlanner(evaluator, board, true)
                { phased = true, cancellation = token, availableOnly = availableOnly };
            if (availableOnly)
            {
                plan.emptyBoard = true;
                for (int i = 0; i < plan.start.Count; i++)
                    if (plan.start.Controller(i) != plan.player && OnField(plan.start, i))
                    {
                        plan.emptyBoard = false;
                        break;
                    }
            }
            else if (!plan.start.Finished) plan.Prepare();
            plan.Run(budget);
            if (plan.replayed)
            {
                plan.completed = true;
                plan.survived = plan.best.state.Life(plan.player) > 0;
                plan.prevented = plan.best.stopped;
                plan.damageTaken = plan.best.taken;
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                if (plan.emptyBoard)
                {
                    plan.potential = plan.Reserve(plan.best, plan.reserved, out int uses);
                    plan.availableUses = uses;
                    plan.units += plan.potential * DeckAnalysis.BoardResult.FullUse;
                }
#endif
                plan.lethal = plan.survived && plan.best.state.Life(1-plan.player) == 0;
                if (!plan.start.Finished)
                    plan.steps.Insert(0, new Step { action = "Phase", effect = "Your End Phase",
                        targets = Array.Empty<int>(), payments = Array.Empty<int>(), results = Array.Empty<string>() });
            }
            plan.evaluator = null;
            return plan;
        }

        void ConsiderEnd(Node n)
        {
            var s = n.state;
            if (!s.Finished && (s.ActivePlayer == player || s.CurrentPhase != Phase.End ||
                s.PendingChoice || s.ChainCount != 0 || s.EraBattle)) return;
            if (availableOnly)
            {
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                if (emptyBoard) n.potential = Reserve(n, null, out _);
#endif
                for (int i = 0; i < s.Count; i++)
                    if (s.Controller(i) == player && (OnField(s, i) || s.Zone(i) == CardZone.Hand)) n.resources++;
            }
            (bool, bool, double, int, int, int, int) Score(Node x) =>
                (x.state.Life(player) > 0, x.state.Life(1-player) == 0,
                    x.units + x.potential * DeckAnalysis.BoardResult.FullUse, -x.taken, x.damage, x.resources, -x.depth);
            if (best == null || Score(n).CompareTo(Score(best)) > 0) best = n;
        }

#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
        readonly List<(int source, int ability, double value)> reserved = new();
        internal int availableUses { get; private set; }
        internal int responseCount
        {
            get
            {
                int count = availableUses;
                for (var n = best; n != null; n = n.parent)
                    if (n.provider >= 0) count++;
                return count;
            }
        }
        internal IEnumerable<(int card, int ability)> AvailableEffects
        {
            get
            {
                foreach (var option in reserved)
                    yield return (start.EraCard(option.source).id, option.ability);
            }
        }

        // Price remaining options once on the same branch that actually paid
        // for our own effects. No hypothetical activation goes into the replay.
        double Reserve(Node end, List<(int source, int ability, double value)> trace, out int uses)
        {
            uses = 0;
            if (end.state.Finished || end.command.move.kind != Kind.Phase ||
                end.parent?.state.CurrentPhase != Phase.Main) return 0;
            var main = end.parent;
            var state = main.state;
            if (evaluator.simulatedOpening)
                return state.CalculatorCapacity(player, out uses, trace, reservesOnly: true);
            double value = state.CalculatorCapacity(player, out uses, trace);
            if (main.command.move.kind != Kind.Resolve || main.parent.state.ChainCount != 1 ||
                main.parent.command.move.kind != Kind.Activate) return value;
            var link = main.parent.state.ResponseLink(0);
            if (link.player != player || link.negated || link.ability.timing != Timing.Trigger ||
                link.ability.cost != null || link.ability.steps.Count != 1 || link.ability.steps[0] is not DrawAction)
                return value;
            var prior = state.BeforeResponseDraw(main.parent.parent.state);
            double simultaneous = prior.CalculatorCapacity(player, out int simultaneousUses);
            if (simultaneous <= value) return value;
            uses = simultaneousUses;
            if (trace == null) return simultaneous;
            trace.Clear();
            return prior.CalculatorCapacity(player, out uses, trace);
        }

        // Legal offers still come from the engine. Try the smallest number of
        // inert opposing cards that satisfies this particular effect. Add them
        // to the selected branch only, never to the shared position.
        List<(int monsters, int backRows)> AddTargetOffers(Node node, List<Activation> offers)
        {
            var s = node.state;
            List<(int, int)> additions = null;
            List<Activation> candidates = null;
            bool FieldQuery(CardQuery q) => q != null && q.side != Side.Mine &&
                (q.Includes(CardZone.Monster) || q.Includes(CardZone.BackRow));
            bool Enemy(int i)
            {
                if (i < 0 || s.Controller(i) == player || !OnField(s, i)) return false;
                // A silenced placeholder may still be on the field. It already
                // accounts for one interruption and cannot stand in for a new one.
                for (var prior = node; prior != null; prior = prior.parent)
                    if (prior.affected == i || prior.additional?.Contains(i) == true) return false;
                return true;
            }
            int original = offers.Count;
            for (int source = 0; source < s.Count; source++)
            {
                if (s.Controller(source) != player || s.Zone(source) is CardZone.Deck or CardZone.None) continue;
                var abilities = s.EraCard(source).abilities;
                for (int index = 0; index < abilities.Count; index++)
                {
                    var a = abilities[index];
                    if (a.timing == Timing.Main || a.ownTurn || a.timing == Timing.Response && s.ChainCount == 0 ||
                        a.from != s.Zone(source) && a.alternateFrom != s.Zone(source) ||
                        a.phase != Phase.Any && a.phase != s.CurrentPhase) continue;
                    int required = (FieldQuery(a.target) ? 1 : 0) + (FieldQuery(a.secondTarget) ? 1 : 0);
                    CardQuery choice = null;
                    bool area = false, monsterOnly = false;
                    foreach (var step in a.steps)
                    {
                        if (step is DogmaAction { kind: DogmaKind.SummonAndBanishTargets } group && FieldQuery(group.targets))
                            required = group.count;
                        if (step is CardAction card && FieldQuery(card.choice) && card.use is Use.Choose or Use.All)
                            choice = card.choice;
                        if (step is RuleAction { kind: RuleKind.Silvera or RuleKind.SilenceOpponents })
                            monsterOnly = area = true;
                        if (step is SilenceGroupAction or TributeTokenAction ||
                            step is RuleAction { kind: RuleKind.SendOthers or RuleKind.ClearOthers })
                            area = true;
                    }
                    if (required == 0 && choice == null && !area) continue;
                    bool supplied = false;
                    // Never manufacture an unbounded sequence of targets for
                    // one repeatable ability or refill a still-usable target.
                    for (var prev = node; prev.parent != null; prev = prev.parent)
                        if (prev.command.placeholders != default && prev.command.move.slot == source &&
                            prev.command.move.abilityIndex == index) { supplied = true; break; }
                    for (int i = 0; !supplied && i < original; i++)
                    {
                        var offer = offers[i];
                        if (offer.source != source || offer.abilityIndex != index) continue;
                        supplied = Enemy(offer.target) || Enemy(offer.secondTarget) ||
                            offer.targets != null && Array.Exists(offer.targets, Enemy);
                        if (required == 0)
                            for (int j = 0; !supplied && j < s.Count; j++)
                                supplied = Enemy(j) && (area ? !monsterOnly || s.Zone(j) == CardZone.Monster :
                                    s.CalculatorChoice(choice, player, source, j));
                    }
                    if (supplied) continue;
                    for (int count = 1; !supplied && count <= Math.Max(1, required); count++)
                    for (int back = 0; !supplied && back <= count; back++)
                    {
                        var fork = s.Fork();
                        if (!fork.AddCalculatorTargets(1 - player, count - back, back, a)) continue;
                        if (required == 0 && choice != null && !fork.CalculatorChoice(choice, player, source, s.Count))
                            continue;
                        candidates ??= new List<Activation>();
                        fork.CollectOffers(player, candidates, source, source + 1);
                        foreach (var offer in candidates)
                        {
                            if (offer.abilityIndex != index) continue;
                            if (required > 0)
                            {
                                int used = 0;
                                for (int j = s.Count; j < fork.Count; j++)
                                    if (offer.target == j || offer.secondTarget == j ||
                                        offer.targets != null && Array.IndexOf(offer.targets, j) >= 0) used++;
                                if (used != count) continue;
                            }
                            supplied = true;
                            offers.Add(offer);
                            (additions ??= new List<(int, int)>()).Add((count - back, back));
                        }
                    }
                }
            }
            return additions;
        }
#endif

        void Track(Node n, List<string> results, bool countDamage)
        {
            var before = n.parent.state;
            n.stopped = n.parent.stopped;
            n.taken = n.parent.taken;
            if (!countDamage) return;
            int loss = Math.Max(0, before.Life(player) - n.state.Life(player));
            n.taken += loss;
            if (loss > 0) results?.Add($"Took {loss} damage");
            if (before.EraBattle && !n.state.EraBattle && before.CurrentDamageStep == DamageStep.None)
                n.stopped++;
        }

        Node Advance(Node parent, Command command, Step step, DuelState after)
        {
            var before = parent.state;
            var move = command.move;
            // There is no modeled enemy deck in an opening. A normal NextTurn
            // would fabricate a draw or a deck-out victory.
            if (availableOnly && move.kind == Kind.NextTurn) after.BeginPhase(Phase.Draw, true);
            else if (move.kind == Kind.Damage)
            {
                if (!after.AdvanceDamageStep() && !after.PendingChoice) return null;
            }
            else
            {
                try { Play(after, move, before.PendingChoice ? before.ChoosingPlayer : before.ActivePlayer, null); }
                catch (InvalidDataException) { return null; }
            }
            var n = new Node { parent = parent, command = command, state = after, depth = parent.depth + 1,
                units = parent.units, draws = parent.draws, damage = parent.damage };
            var messages = step == null ? null : new List<string>();
            Track(n, messages, true);
            int hit = move.kind == Kind.Damage ? Math.Max(0, before.Life(1-player) - after.Life(1-player)) : 0;
            n.damage += hit;
            if (step != null)
            {
                step.damage = hit;
                step.opponent = !before.PendingChoice || before.ChoosingPlayer != player;
                step.action = move.kind.ToString();
                step.card = move.slot < 0 ? 0 : after.VisibleId(player, move.slot);
                step.targets = Cards(before, null, move.target >= 0 && move.kind == Kind.Attack ? move.target : -1);
                step.payments = Cards(before, move.materials, -1);
                step.results = messages.ToArray();
                if (move.kind is Kind.Phase or Kind.NextTurn)
                {
                    step.action = "Phase";
                    step.effect = "Opponent " + (after.CurrentPhase == Phase.Main ?
                        after.EraSecondMain ? "Main Phase 2" : "Main Phase 1" : after.CurrentPhase + " Phase");
                }
                if (move.kind == Kind.Damage)
                    step.effect = after.EraBattle ? after.CurrentDamageStep.ToString() : "Battle finished";
            }
            return n;
        }

        Move Script(DuelState s, List<Activation> enemy)
        {
            if (s.ActivePlayer == player) return new Move(Kind.NextTurn);
            if (s.EraBattle) return new Move(Kind.Damage);
            if (starter >= 0 && s.CurrentPhase == Phase.Main)
            {
                int actor = s.ActivePlayer;
                if (!s.EraSecondMain && s.Zone(starter) == CardZone.Hand && s.Fork().TryNormalSummon(actor, starter, null))
                    return new Move(Kind.Normal, starter);
                foreach (var a in enemy)
                {
                    var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (s.EraSecondMain ? a.source == password && effect.id == "find" :
                        a.source == tract && effect.id == "find" || a.source == requiem && effect.id == "summon")
                        return new Move(a, effect.id);
                }
                if (!s.EraSecondMain && s.Zone(lurrie) == CardZone.Monster && s.Zone(requiem) == CardZone.ExtraDeck &&
                    s.Fork().TrySummon(actor, requiem, new[] { lurrie }))
                    return new Move(Kind.Summon, requiem, materials: new[] { lurrie });
            }
            if (s.CurrentPhase == Phase.Battle)
            {
                for (int i = 0; i < s.Count; i++)
                {
                    if (s.Controller(i) == player || s.Zone(i) != CardZone.Monster) continue;
                    var payments = s.AttackPayments(i);
                    if (payments?.Count == 0) continue;
                    int payment = payments?[0] ?? -1;
                    if (s.Fork().DeclareAttack(i, -1, payment))
                        return new Move(Kind.Attack, i, -1, payment < 0 ? null : new[] { payment });
                    int target = -1, power = s.ForcedAttacker(i) ? int.MaxValue : s.Attack(i);
                    for (int j = 0; j < s.Count; j++)
                    {
                        if (s.Controller(j) != player || s.Zone(j) != CardZone.Monster) continue;
                        int defense = (s.EraDefending(j) ? s.VisibleDefense(1-player, j) : s.VisibleAttack(1-player, j)) ?? 0;
                        if (defense > power || !s.Fork().DeclareAttack(i, j, payment)) continue;
                        target = j;
                        power = defense;
                    }
                    if (target >= 0) return new Move(Kind.Attack, i, target, payment < 0 ? null : new[] { payment });
                }
            }
            if (s.CurrentPhase == Phase.End) return default;
            return new Move(Kind.Phase, target: (int)(s.CurrentPhase switch {
                Phase.Draw => Phase.Standby, Phase.Standby or Phase.Battle => Phase.Main,
                Phase.Main when !s.EraSecondMain && !emptyBoard => Phase.Battle, _ => Phase.End }));
        }

        IEnumerable<Command> PhasedOffers(Node n, bool search)
        {
            var s = n.state;
            if (s.Finished)
            {
                if (search) Consider(n);
                yield break;
            }
            if (s.PendingChoice)
            {
                var picks = Picks(s);
                if (s.ChoosingPlayer != player)
                    picks = picks.OrderByDescending(m => lurrie >= 0 && m.slot == lurrie).Take(1);
                foreach (var pick in picks) yield return new Command(pick);
                yield break;
            }
            var resolve = new Command(new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady });
            if (n.resolving)
            {
                yield return resolve;
                yield break;
            }
            var mine = new List<Activation>();
            var enemy = new List<Activation>();
            s.CollectActivations(player, mine);
            s.CollectActivations(1-player, enemy);
            int original = mine.Count;
            List<(int monsters, int backRows)> additions = null;
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
            if (availableOnly && emptyBoard && evaluator.simulatedOpening && s.ActivePlayer != player)
                additions = AddTargetOffers(n, mine);
#endif
            DuelAbility Effect(Activation a) => s.EraCard(a.source).abilities[a.abilityIndex];
            Command Activate(Activation a, int index) => new(new Move(a, Effect(a).id),
                placeholders: index < original ? default : additions[index - original]);
            foreach (bool mandatory in new[] { true, false })
            {
                foreach (var offers in s.ActivePlayer == player ? new[] { mine, enemy } : new[] { enemy, mine })
                {
                    bool forced = false;
                    // Before spending the branch budget on friendly targets, try
                    // the trigger against a fresh eligible opposing card.
                    int offset = offers == mine && additions != null ? original : 0;
                    for (int k = 0; k < offers.Count; k++)
                    {
                        int i = (k + offset) % offers.Count;
                        var a = offers[i];
                        var effect = Effect(a);
                        if (effect.timing != Timing.Trigger || effect.mandatory != mandatory) continue;
                        if (offers == enemy && !mandatory && a.source != starter && a.source != lurrie) continue;
                        yield return Activate(a, offers == mine ? i : -1);
                        if (offers == enemy) yield break;
                        forced |= mandatory;
                    }
                    if (forced) yield break;
                }
            }
            for (int i = 0; i < mine.Count; i++)
                if (Effect(mine[i]).timing == Timing.Response) yield return Activate(mine[i], i);

            bool chain = s.ChainCount > 0;
            Move next = chain ? default : Script(s, enemy);
            bool advanceFirst = chain ? s.ResponseLink(s.ChainCount-1).player == player :
                s.ActivePlayer == player || s.CurrentPhase is Phase.Draw or Phase.Standby ||
                next.kind is Kind.Normal or Kind.Summon or Kind.Activate;
            if (!chain && next.kind == Kind.Invalid && search) Consider(n);
            if (advanceFirst) yield return chain ? resolve : new Command(next);
            foreach (int i in Enumerable.Range(0, mine.Count).Where(i => Effect(mine[i]).timing == Timing.Fast)
                .OrderByDescending(i => i >= original ? 4 : Priority(s, mine[i].target)))
                yield return Activate(mine[i], i);
            if (!advanceFirst && (chain || next.kind != Kind.Invalid)) yield return chain ? resolve : new Command(next);
        }

#if UNITY_EDITOR && !DUEL_BRIDGE
        internal static void CheckAvailable(CardsDB deck)
        {
            var board = new DuelState(deck);
            var pass = Available(new EraBoardEvaluation(deck, board, opening: true, calculator: true), board, default);
            if (!pass.completed || !pass.emptyBoard || pass.lethal || pass.damageTaken != 0 ||
                pass.steps.Any(step => step.action != "Phase" || step.effect == "Opponent Battle Phase") ||
                pass.best.state.Count != board.Count)
                throw new InvalidDataException("Opening calculator invented an opponent or a deck-out.");

            int ki = board.Add(9205574, 0, CardZone.Monster);
            int lil = board.Add(36609519, 0, CardZone.Monster);
            int sunny = board.Add(93672138, 0, CardZone.ExtraDeck);
            int top = board.Add(14558128, 0, CardZone.Deck);
            if (!board.TrySummon(0, sunny, new[] {ki, lil}))
                throw new InvalidDataException("Could not set up turn projection.");
            var plan = Available(new EraBoardEvaluation(deck, board), board, default);
            if (!plan.completed || !plan.emptyBoard || plan.potential <= 0 || plan.disruption != plan.potential ||
                plan.steps.Any(step => step.opponent && step.action != "Phase") ||
                !plan.steps.Any(step => step.effect == "pair" && step.action == "Activate") ||
                !plan.steps.Any(step => step.results?.Contains("Draw Any card") == true) ||
                board.Zone(sunny) != CardZone.Monster || board.Zone(top) != CardZone.Deck)
                throw new InvalidDataException("Own revival and draw should preserve an available destruction.");

            CheckProjectedEffects(pass, false);
            CheckProjectedEffects(plan, true);

            static void CheckProjectedEffects(OpponentTurnPlanner projection, bool hasEffects)
            {
                var expected = projection.reserved.Select(option =>
                    (projection.start.EraCard(option.source).id, option.ability)).ToArray();
                if ((expected.Length > 0) != hasEffects)
                    throw new InvalidDataException("Unexpected reserved effects in projection fixture.");
                var score = new Outlook();
                projection.ApplyTo(ref score, new DisruptionProfile());
                if (projection.start != null || projection.best != null ||
                    !projection.AvailableEffects.SequenceEqual(expected) ||
                    !projection.AvailableEffects.SequenceEqual(expected))
                    throw new InvalidDataException("Expanding or reopening a scored projection lost its effects.");
            }

            var opening = Available(new EraBoardEvaluation(deck, board, opening: true, calculator: true), board, default);
            if (!opening.completed || !opening.emptyBoard || opening.damageTaken != 0 || opening.lethal ||
                opening.steps.Any(step => step.opponent && step.action != "Phase") ||
                !opening.steps.Any(step => step.action == "Activate" && step.effect == "destroy" &&
                    step.targets.Length == 1 && step.targets[0] == DuelState.CalculatorTargetId) ||
                !opening.steps.Any(step => step.results?.Contains("Draw Any card") == true) ||
                opening.best.state.Count != board.Count + 1 || opening.best.state.Zone(board.Count) != CardZone.Graveyard ||
                opening.responseCount != 1 || opening.potential != 0 ||
                board.Zone(sunny) != CardZone.Monster || board.Zone(top) != CardZone.Deck)
                throw new InvalidDataException("The opening must resolve one destruction against exactly one placeholder.");

            var actual = new DuelState(deck);
            actual.Add(36326160, 1, CardZone.Monster);
            var battle = Available(new EraBoardEvaluation(deck, actual), actual, default);
            if (!battle.completed || battle.emptyBoard || battle.damageTaken <= 0 ||
                battle.steps.Count(step => step.action == "Attack") != 1 || battle.best.state.Count != actual.Count)
                throw new InvalidDataException("Existing attacker should remain the only opponent.");
        }
#endif
#if UNITY_EDITOR || DUEL_BRIDGE
        internal static void CheckPhases(CardsDB deck)
        {
            var s = new DuelState(deck);
            var evaluator = new EraBoardEvaluation(deck, s);
            var pass = Phased(evaluator, s, default);
            if (!pass.completed || pass.damageTaken != 2800 || pass.steps.Count(x => x.action == "Attack") != 3 ||
                !pass.steps.Any(x => x.card == 61976639 && x.action == "Activate") ||
                !pass.steps.Where(x => x.action == "Phase")
                .Select(x => x.effect).SequenceEqual(new[] { "Your End Phase", "Opponent Draw Phase",
                    "Opponent Standby Phase", "Opponent Main Phase 1", "Opponent Battle Phase",
                    "Opponent Main Phase 2", "Opponent End Phase" }))
                throw new InvalidDataException("Incomplete scripted opponent turn.");
            if (Phased(evaluator, s, default, 1).completed)
                throw new InvalidDataException("An incomplete prefix qualified for phased ranking.");
            var weak = new DuelState(deck, 400, 8000);
            var loss = Phased(new EraBoardEvaluation(deck, weak), weak, default);
            if (!loss.completed || loss.survived || loss.damageTaken != 400 ||
                loss.steps.Any(x => x.effect == "Opponent End Phase"))
                throw new InvalidDataException("Duel did not stop at lethal battle damage.");
            var channel = new DuelState(deck);
            channel.Add(35487920, 0, CardZone.BackRow);
            channel.Add(36326160, 0, CardZone.Monster);
            var block = Phased(new EraBoardEvaluation(deck, channel), channel, default);
            if (!block.completed || block.prevented != 1 || block.disruption != 1 ||
                !block.steps.Any(x => x.effect == "stop" && x.action == "Activate"))
                throw new InvalidDataException($"Expected one attack stop, got {block.prevented}, {block.disruption}.");
            int trap = s.Add(10045474, 0, CardZone.Hand);
            if (!s.TrySet(0, trap)) throw new InvalidDataException("Cannot set test trap.");
            var plan = Phased(new EraBoardEvaluation(deck, s), s, default);
            if (!plan.completed || plan.disruption <= 0 ||
                !plan.steps.Any(x => x.action == "Activate" && x.card == 10045474 && !x.opponent) ||
                s.Zone(trap) != CardZone.BackRow || s.ActivePlayer != 0)
                throw new InvalidDataException("Set trap did not resolve on a disposable fork.");
        }
#endif
    }
}
}
