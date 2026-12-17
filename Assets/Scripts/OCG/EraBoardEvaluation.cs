using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
    // Only the Max Disruption preset requests a trace. The probe owns the
    // physical slots, and publishes no slot numbers or simulated duel states.
    internal sealed class DisruptionProfile
    {
        internal string key;
        internal bool incomplete;
        internal int protection, flexibility;
        internal readonly List<object> contributions = new List<object>();

        internal sealed class Trace
        {
            // Keep compatible uses together on each physical provider until the
            // final sort. Two effects sharing one body differ from two sources.
            internal readonly Dictionary<int, HashSet<string>> alternatives = new();
            internal readonly List<(int provider, int card, string role, string signature, double units)> chosen = new();

            internal void Observe(DuelState board, DeckAnalysis.BoardEvidence item)
            {
                int source = item.provider;
                var key = new System.Text.StringBuilder();
                key.Append(board.EraCard(source).id).Append(':').Append((int)board.Zone(source))
                    .Append(':').Append((int)item.kind).Append(':').Append(item.committedCopies)
                    .Append(':').Append(item.targets?.Length ?? 1)
                    .Append(':').Append(item.flexible ? 1 : 0);
                if (board.Zone(source) is CardZone.Monster or CardZone.BackRow)
                    key.Append(board.ProtectedFromTargeting(source) ? 'T' : '-')
                        .Append(board.ResponseDestructionGuard(source) ? 'D' : '-');
                // Distinguish the initial capacity of an alternative from the
                // remaining payments on the selected path after other effects.
                if (item.kind == PieceRole.Negate && BoardRanking.RepeatableNegate(board, item.activation))
                    key.Append('A').Append(board.RemainingDetachCosts(board.Controller(source), item.activation));
                if (item.route == null)
                    Effect(item.activation, board.EraCard(item.source));
                else
                    foreach (var step in item.route.steps)
                    {
                        if (step.afterOpponentAction) key.Append('W');
                        Effect(step.activation, step.ability.source);
                    }
                item.response = key.ToString();
                if (!alternatives.TryGetValue(source, out var options))
                    alternatives.Add(source, options = new HashSet<string>(StringComparer.Ordinal));
                options.Add(item.response);

                void Effect(Activation activation, CardsDB.CardInfo card)
                {
                    // Card + ability index identifies the authored costs, targets
                    // and shared limit in this deck. Include actual payments and
                    // available group capacity even when the probe lacks targets.
                    var effect = card.abilities[activation.abilityIndex];
                    key.Append('/').Append(card.id).Append(':').Append(activation.abilityIndex)
                        .Append(':').Append((int)effect.response).Append(':').Append((int)effect.limit);
                    if (effect.steps.Exists(step => step is SilenceGroupAction) && activation.source < board.Count)
                        key.Append('G').Append(board.ResponseCapacity(activation.source));
                    if (activation.costs != null)
                    {
                        var costs = new List<string>();
                        foreach (int slot in activation.costs) costs.Add(Payment(slot));
                        costs.Sort(StringComparer.Ordinal);
                        key.Append('C').AppendJoin(',', costs);
                    }
                    else if (activation.cost >= 0) key.Append('C').Append(Payment(activation.cost));

                    string Payment(int slot)
                    {
                        // Pay from the zone required at activation. The same
                        // discard may have started the probe in deck or hand.
                        if (effect.cost != null && effect.cost.filter == null)
                            return ((int)effect.cost.zone) + ".0";
                        if ((uint)slot >= board.Count) return "new";
                        // A generic discard or detach does not depend on the
                        // printed name of an otherwise interchangeable resource.
                        int id = effect.cost?.filter == null ? 0 : board.EraCard(slot).id;
                        return ((int)board.Zone(slot)) + "." + id;
                    }
                }
            }

            internal void Choose(DuelState board, List<DeckAnalysis.BoardEvidence> path)
            {
                chosen.Clear();
                foreach (var item in path)
                {
                    string role = item.kind switch {
                        PieceRole.TemporaryRemoval => "Temporary removal",
                        PieceRole.Remove => "Removal",
                        _ => item.kind.ToString()
                    };
                    if (item.reserves > 0) role += " ×" + (1 + item.reserves);
                    if (item.kind == PieceRole.Silence && board.ResponseCapacity(item.provider) > 1)
                        role += " · up to " + board.ResponseCapacity(item.provider) + " targets";
                    if (board.Zone(item.provider) is CardZone.Monster or CardZone.BackRow)
                    {
                        if (board.ProtectedFromTargeting(item.provider)) role += " · targeting protection";
                        if (board.ResponseDestructionGuard(item.provider)) role += " · destruction protection";
                    }
                    chosen.Add((item.provider, board.EraCard(item.provider).id, role,
                        item.response + "R" + item.reserves, item.previewUnits));
                }
            }
        }

        internal static DisruptionProfile From(DeckAnalysis.BoardResult board, DuelState main)
        {
            var profile = new DisruptionProfile();
            profile.Read(board, main);
            return profile;
        }

        internal void Read(DeckAnalysis.BoardResult board, DuelState main)
        {
            var best = board.preview ?? board;
            protection = best.protectedControl;
            flexibility = best.flexibleUses;
            var trace = board.responses;
            incomplete = board.incomplete || trace == null && !main.Finished && main.CurrentPhase != Phase.End;
            contributions.Clear();
            var providers = new List<string>();
            if (trace != null)
            {
                foreach (var pair in trace.alternatives)
                {
                    var options = new List<string>(pair.Value);
                    var paid = new List<string>();
                    foreach (var use in trace.chosen)
                    {
                        if (use.provider != pair.Key) continue;
                        paid.Add(use.signature);
                        contributions.Add(new { card = use.card, role = use.role,
                            value = use.units / DeckAnalysis.BoardResult.FullUse });
                    }
                    options.Sort(StringComparer.Ordinal);
                    paid.Sort(StringComparer.Ordinal);
                    providers.Add(string.Join(";", options) + "=" + string.Join(";", paid));
                }
            }
            providers.Sort(StringComparer.Ordinal);
            key = protection + ":" + flexibility + "|" + string.Join("|", providers);
        }
    }
#endif

    public sealed partial class DuelState
    {
#if !DUEL_DIAGNOSTICS
        // Keep the acting deck's copies without changing either live seat.
        // The bridge already normalized the seat before entering the planner.
        internal DuelState(DuelState source, CardsDB deck) : this(source)
        {
            catalog = deck;
        }

        internal DuelState NpcProbeCopy()
        {
            var copy = Fork();
            copy.OpeningProjection = false;
            return copy;
        }

        internal int OpposingBattleDamage => !battleResult.interrupted && battleResult.recipient != ActivePlayer
            ? battleResult.amount : 0;

        // Do not turn an untested opposing response or private card into a
        // guaranteed victory. Use only the masked snapshot at each window.
        internal bool UnverifiedResponse()
        {
            int opponent = 1 - ActivePlayer;
            for (int i = 0; i < Count; i++)
            {
                if (Controller(i) != opponent) continue;
                var zone = Zone(i);
                if (zone == CardZone.None || zone == CardZone.Deck || zone == CardZone.ExtraDeck) continue;
                if (VisibleId(ActivePlayer, i) == 0)
                {
                    if (zone == CardZone.Hand || Field(zone)) return true;
                    continue;
                }
                for (int k = 0; k < cards[i].card.abilities.Count; k++)
                {
                    var effect = cards[i].card.abilities[k];
                    if (effect.timing != Timing.Fast && effect.timing != Timing.Response && effect.timing != Timing.Trigger) continue;
                    if (!Available(opponent, i, k, out _, out _)) continue;
                    if (effect.cost != null && !Exists(effect.cost, opponent, i)) continue;
                    if (effect.target != null && !Exists(effect.target, opponent, i)) continue;
                    return true;
                }
            }
            return false;
        }
#endif

        internal bool HasProbeZone(int player) => Placement(player, false, false) >= 0;
    }

    public sealed partial class DeckAnalysis
    {
        // One legal extension is enough. Multiple offers may spend the same cost.
        internal bool HasFollowUp(DuelState end)
        {
            if (end.Finished) return false;
            int player = end.ActivePlayer;
            var future = end.Fork();
            future.BeginPhase(Phase.Main, true);
            if (future.Finished) return false;
            future.BeginPhase(Phase.End);
            if (future.Finished) return false;
            future.BeginPhase(Phase.Main, true);
            if (future.Finished) return false;
            var offers = new List<Activation>();
            future.CollectActivations(player, offers);
            const PieceRole extension = PieceRole.Summon | PieceRole.Recover | PieceRole.Draw | PieceRole.Search;
            foreach (var offer in offers)
                if (pieces.TryGetValue(future.VisibleId(player, offer.source), out var piece) &&
                    (piece.abilities[offer.abilityIndex].roles & extension) != 0) return true;
            return false;
        }
    }

    // The bridge uses generated value equality to verify shorter equivalent
    // routes. Unity's C# version predates record structs.
#if DUEL_DIAGNOSTICS
    internal record struct Outlook
#else
    internal struct Outlook
#endif
    {
        public int damage { get; set; }
        public int threats { get; set; }
        public int control { get; set; }
        public int removal { get; set; }
        public int protectedControl { get; set; }
        public bool followUp { get; set; }
        public int repeatNegations { get; set; }
        public bool incomplete { get; set; }
        public int gained { get; set; }
        public int spent { get; set; }
        public int responseDraws { get; set; }
        public int responseHandDelta { get; set; }
        public int flexibility { get; set; }
        public int extraTargets { get; set; }
        public int sources { get; set; }
        public int firstDraw { get; set; }
        public int extraSpent { get; set; }
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
        public double disruptionUnits { get; set; }
#else
        public int disruptionUnits { get; set; }
#endif

        public int uses => control + removal;
        public double disruptionValue => (double)disruptionUnits / DeckAnalysis.BoardResult.FullUse;
        public int netCards => gained - spent + responseHandDelta;
        public int resourceValue => 2 * netCards + protectedControl + flexibility + (followUp ? 1 : 0);

        // Both callers supply the masked End Phase fork, including delayed
        // returns. Control and removal must come from a single payable path.
        internal static Outlook EvaluateLive(DeckAnalysis graph, DuelState initial, DuelState end,
            DeckAnalysis.BoardResult board, int firstDraw)
        {
            int player = initial.ActivePlayer, opponent = 1 - player;
            var value = new Outlook {
                damage = initial.Turn > 1 ? initial.Life(opponent) - end.Life(opponent) : 0,
                control = board.control, removal = board.removals, protectedControl = board.protectedControl,
                followUp = graph.HasFollowUp(end), repeatNegations = board.repeatNegations, incomplete = board.incomplete,
                responseDraws = board.responseDraws, responseHandDelta = board.responseHandDelta,
                flexibility = board.flexibleUses, extraTargets = board.extraTargets,
                sources = board.disruptionSources, firstDraw = firstDraw, disruptionUnits = board.disruptionUnits
            };
            for (int i = 0; i < end.Count; i++)
            {
                bool held = false;
                if (i < initial.Count)
                {
                    if (OpposingField(initial, i) && !OpposingField(end, i) && Threat(i)) value.threats++;
                    if (initial.Controller(i) == player)
                    {
                        held = initial.Zone(i) == CardZone.Hand;
                        if (initial.Zone(i) == CardZone.ExtraDeck &&
                            (end.Zone(i) == CardZone.Graveyard || end.Zone(i) == CardZone.Banished)) value.extraSpent++;
                    }
                }
                bool retained = end.Controller(i) == player && end.Zone(i) == CardZone.Hand;
                if (retained && !held) value.gained++;
                if (held && !retained) value.spent++;
            }
            return value;

            bool OpposingField(DuelState state, int slot) => state.Controller(slot) == opponent &&
                (state.Zone(slot) == CardZone.Monster || state.Zone(slot) == CardZone.BackRow);

            bool Threat(int slot)
            {
                if (initial.VisibleId(player, slot) == 0 || initial.MutedForBoard(slot)) return false;
                var zone = initial.Zone(slot);
                if (zone == CardZone.Monster && initial.VisibleAttack(player, slot) > 0) return true;
                foreach (var ability in initial.EraCard(slot).abilities)
                    if (ability.from == zone || ability.alternateFrom == zone) return true;
                return false;
            }
        }

        internal static (int order, string reason) CompareOutlook(Outlook a, Outlook b, bool breakTies = true)
        {
            if (a.damage != b.damage) return (b.damage.CompareTo(a.damage), "opposing LP lost to combat and effects");
            if (a.threats != b.threats) return (b.threats.CompareTo(a.threats), "visible threats removed");
            if (a.disruptionUnits != b.disruptionUnits)
                return (b.disruptionUnits.CompareTo(a.disruptionUnits), "effective disruption after coverage, repeats and shared copies");
            if (a.sources != b.sources) return (b.sources.CompareTo(a.sources), "distinct disruption sources");
            if (a.firstDraw != b.firstDraw)
                return ((a.firstDraw == 0 ? int.MaxValue : a.firstDraw).CompareTo(
                    b.firstDraw == 0 ? int.MaxValue : b.firstDraw), "earlier own-turn draw");
            if (a.resourceValue != b.resourceValue)
                return (b.resourceValue.CompareTo(a.resourceValue), "resources, flexibility and protected uses");
            if (a.extraSpent != b.extraSpent)
                return (a.extraSpent.CompareTo(b.extraSpent), "fewer Extra Deck cards spent");
            int primaryA = a.control - a.repeatNegations, primaryB = b.control - b.repeatNegations;
            if (breakTies && primaryA != primaryB) return (primaryB.CompareTo(primaryA), "primary negations and silences");
            return (0,null);
        }
    }

    // Default player suggestions and Duel Lab's optional concise ordering use
    // the same replay evidence. Live NPCs keep their strategic Outlook policy.
    internal struct PlayerOutlook
    {
        internal bool lethal, unverified, met, targeted;
        internal int actions, cleared, responses, firstRemoval, fastCards, hand, field;
        internal int turn, life, exposed, recycled, damage, firstDraw;

        internal static (int order, string reason) Compare(PlayerOutlook a, PlayerOutlook b, bool concise)
        {
            if (a.lethal != b.lethal) return (a.lethal ? -1 : 1, "verified lethal");
            if (a.lethal) return (a.actions.CompareTo(b.actions), a.actions == b.actions ? null : "earlier lethal");
            if (a.unverified != b.unverified) return (a.unverified ? 1 : -1, "avoiding an unverified finish");
            if (a.met != b.met) return (a.met ? -1 : 1, "completing the preset goals");
            int evidence = (b.cleared + b.responses).CompareTo(a.cleared + a.responses);
            if (evidence != 0) return (evidence, "opposing cards cleared plus proven responses");
            if (a.cleared != b.cleared) return (b.cleared.CompareTo(a.cleared), "opposing cards still cleared at End Phase");
            if (concise && a.actions != b.actions) return (a.actions.CompareTo(b.actions), "fewer actions");
            static int Step(int index) => index == 0 ? int.MaxValue : index;
            if (a.firstRemoval != b.firstRemoval)
                return (Step(a.firstRemoval).CompareTo(Step(b.firstRemoval)), "earlier opposing removal");
            if (a.fastCards != b.fastCards) return (b.fastCards.CompareTo(a.fastCards), "distinct fast or response cards kept in hand");
            if (!a.targeted)
            {
                int retained = (b.hand + b.field).CompareTo(a.hand + a.field);
                if (retained != 0) return (retained, "cards retained in hand and on the field");
            }
            if (a.hand != b.hand) return (b.hand.CompareTo(a.hand), "cards kept in hand");
            if (a.turn >= 2)
            {
                if (a.life != b.life) return (b.life.CompareTo(a.life), "remaining LP");
                if (a.exposed != b.exposed) return (a.exposed.CompareTo(b.exposed), "fewer exposed monsters");
                if (a.recycled != b.recycled) return (b.recycled.CompareTo(a.recycled), "resource recycling");
                if (a.damage != b.damage) return (b.damage.CompareTo(a.damage), "battle damage");
            }
            if (a.firstDraw != b.firstDraw)
                return (Step(a.firstDraw).CompareTo(Step(b.firstDraw)), "earlier first draw");
            if (!concise && a.actions != b.actions) return (a.actions.CompareTo(b.actions), "fewer actions");
            return (0, null);
        }
    }

    internal sealed class EraBoardEvaluation
    {
        const int KiSikil = 36326160, LilLa = 73810864, Engraver = 60764609, Requiem = 2463794;

        internal readonly struct Value : IComparable<Value>
        {
            readonly Outlook outlook;
            readonly int outcome, exposed;
            readonly PlayerOutlook? suggestion;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            internal Outlook LabOutlook => outlook;
            internal int LabOutcome => outcome;
            internal int LabExposed => exposed;
#endif
            internal int Disruptions => suggestion?.responses ?? outlook.uses;
            internal double EffectiveDisruption => outlook.disruptionValue;

            internal Value WithResponses(int count)
            {
                if (!suggestion.HasValue) return this;
                var score = suggestion.Value;
                score.responses = count;
                return new Value(score);
            }

            internal Value(PlayerOutlook score) : this()
            {
                suggestion = score;
            }

            internal Value(Outlook outlook, int outcome, int exposed) : this()
            {
                this.outlook = outlook;
                this.outcome = outcome;
                this.exposed = exposed;
            }

            // Positive means better. Preserve the caller's preset and length tie-breaks.
            public int CompareTo(Value other)
            {
                if (suggestion.HasValue && other.suggestion.HasValue)
                    return -PlayerOutlook.Compare(suggestion.Value, other.suggestion.Value, false).order;
                if (outcome != other.outcome) return outcome.CompareTo(other.outcome);
                if (outcome > 0) return 0;
                int order = Outlook.CompareOutlook(outlook, other.outlook).order;
                return order == 0 ? other.exposed.CompareTo(exposed) : -order;
            }
        }

        internal static DuelState ProjectEnd(DuelState state)
        {
            var end = state.Fork();
            if (!end.Finished && end.CurrentPhase == Phase.Battle) end.BeginPhase(Phase.Main);
            if (!end.Finished && end.CurrentPhase != Phase.End) end.BeginPhase(Phase.End);
            return end;
        }

#if !DUEL_DIAGNOSTICS
        readonly CardsDB deck;
        readonly DuelState root;
        readonly DeckAnalysis graph;
        internal readonly Action<DuelState> SetupAction;
        internal readonly Func<DuelState, bool> ExtendAction;

        readonly bool opening, targeted;
        internal readonly bool availableOnly;
        internal readonly bool simulatedOpening;
        internal EraBoardEvaluation(CardsDB npcDeck, DuelState root, bool playerPolicy = false,
            bool targeted = false, bool opening = false, bool calculator = false)
        {
            deck = npcDeck;
            this.root = root;
            graph = new DeckAnalysis(deck);
            this.opening = opening && playerPolicy;
            this.targeted = targeted;
#if UNITY_5_3_OR_NEWER
            // Only training fixtures and bot policies may manufacture opposing plays.
            availableOnly = calculator || playerPolicy;
            simulatedOpening = availableOnly && (opening || root.OpeningProjection);
            if (availableOnly) return;
#endif
            if (this.opening)
            {
                const int frost = 54257392;
                if (deck.data.Exists(c => c.id == LilLa) && deck.data.Exists(c => c.id == frost &&
                    c.abilities.Count > 0 && c.abilities[0].id == "extend"))
                {
                    SetupAction = s => {
                        if (!s.HasProbeZone(s.ActivePlayer)) return;
                        s.Add(LilLa, s.ActivePlayer, CardZone.Monster);
                        s.Add(frost, s.ActivePlayer, CardZone.Hand);
                    };
                    ExtendAction = s => s.Count > 0 && s.Controller(s.Count - 1) == s.ActivePlayer &&
                        s.EraCard(s.Count - 1).id == frost && s.TryActivate(s.ActivePlayer, s.Count - 1, 0);
                }
            }
            else if (deck.data.Exists(c => c.id == KiSikil) && deck.data.Exists(c => c.id == LilLa) &&
                deck.data.Exists(c => c.id == Engraver && c.tags?.Contains("Fiendsmith") == true) &&
                deck.data.Exists(c => c.id == Requiem && c.abilities.Count > 0 && c.abilities[0].id == "summon"))
            {
                SetupAction = Setup;
                ExtendAction = Extend;
            }
        }

        DeckAnalysis.BoardResult Probe(DuelState main, out DuelState end
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            , bool profile = false
#endif
            )
        {
            end = new DuelState(main, deck);
            if (!end.Finished && end.CurrentPhase == Phase.Battle) end.BeginPhase(Phase.Main);
            var board = new DeckAnalysis.BoardResult();
            if (!end.Finished && end.CurrentPhase != Phase.End)
            {
                board = graph.EvaluateBoard(end, SetupAction, ExtendAction, null, 2048, live: !opening
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                    , profile: profile, availableOnly: availableOnly
#endif
                    );
                end.BeginPhase(Phase.End);
            }
            return board;
        }

#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
        internal (Value current, Value preview) EvaluateLab(DuelState main, int firstDraw, DisruptionProfile profile = null)
        {
            var board = Probe(main, out var end, profile != null);
            profile?.Read(board, main);
            var current = Evaluate(end, firstDraw, board);
            if (board.preview == null) return (current, current);
            board.preview.incomplete = board.incomplete;
            return (current, Evaluate(end, firstDraw, board.preview));
        }
#endif
        internal Value Evaluate(DuelState main, int firstDraw)
        {
            var board = Probe(main, out var end);
            return Evaluate(end, firstDraw, board);
        }

        internal Value EvaluatePlayer(EraDuelHost.ComboProjection.Route route)
        {
            int player = root.ActivePlayer;
            var board = Probe(route.state, out var end);
            var value = new PlayerOutlook {
                // Unity sends only replay-verified completions to the ranking stage.
                met = true, targeted = targeted, turn = root.Turn, life = end.Life(player),
                unverified = end.Life(0) == 0 || end.Life(1) == 0,
                responses = board.evidence.Count + board.availableUses, actions = route.actions, firstDraw = route.firstDraw
            };
            bool Opposing(DuelState state, int slot) => state.Controller(slot) != player &&
                (state.Zone(slot) == CardZone.Monster || state.Zone(slot) == CardZone.BackRow);
            HashSet<int> fast = null;
            for (int i = 0; i < end.Count; i++)
            {
                if (i < root.Count && Opposing(root, i) && !Opposing(end, i)) value.cleared++;
                if (end.Controller(i) != player) continue;
                var zone = end.Zone(i);
                if (zone == CardZone.Monster || zone == CardZone.BackRow)
                {
                    value.field++;
                    if (zone == CardZone.Monster && !end.EraDefending(i)) value.exposed++;
                }
                if (zone != CardZone.Hand) continue;
                value.hand++;
                int id = end.VisibleId(player, i);
                if (id == 0) continue;
                foreach (var effect in end.EraCard(i).abilities)
                {
                    if (effect.from != CardZone.Hand || effect.timing != Timing.Fast && effect.timing != Timing.Response) continue;
                    (fast ??= new HashSet<int>()).Add(id);
                    break;
                }
            }
            value.fastCards = fast?.Count ?? 0;
            bool certain = end.Life(1 - player) == 0 && value.life > 0;
            HashSet<int> recycled = null;
            // Resolution and choice commands belong to the preceding action.
            // Compare only its start and finish, so intermediate costs do not
            // double count cards returned within the very same action.
            for (var point = route; point.previous != null;)
            {
                var after = point.state;
                int action = point.actions;
                do
                {
                    var beforeCommand = point.previous.state;
                    if (beforeCommand.CurrentDamageStep == DamageStep.Calculation &&
                        point.move.kind == EraDuelSave.Kind.Damage) value.damage += point.state.OpposingBattleDamage;
                    if (certain && beforeCommand.UnverifiedResponse()) certain = false;
                    point = point.previous;
                }
                while (point.previous != null && point.actions == action);
                var before = point.state;
                for (int i = 0; i < before.Count; i++)
                {
                    if (Opposing(before, i) && !Opposing(after, i)) value.firstRemoval = action;
                    if (before.Controller(i) != player || after.Controller(i) != player ||
                        before.Zone(i) != CardZone.Graveyard && before.Zone(i) != CardZone.Banished) continue;
                    switch (after.Zone(i))
                    {
                        case CardZone.Hand:
                        case CardZone.Monster:
                        case CardZone.BackRow:
                        case CardZone.ExtraDeck:
                        case CardZone.Deck:
                            (recycled ??= new HashSet<int>()).Add(i);
                            break;
                    }
                }
            }
            value.recycled = recycled?.Count ?? 0;
            value.lethal = certain && value.damage > 0;
            return new Value(value);
        }

        internal Value Evaluate(DuelState end, int firstDraw, DeckAnalysis.BoardResult board)
        {
            int player = root.ActivePlayer, exposed = 0;
            if (root.Turn > 1)
                for (int i = 0; i < end.Count; i++)
                    if (end.Controller(i) == player && end.Zone(i) == CardZone.Monster && !end.EraDefending(i)) exposed++;
            int outcome = end.Life(player) == 0 ? -1 : end.Finished && end.Life(1 - player) == 0 ? 1 : 0;
            return new Value(Outlook.EvaluateLive(graph, root, end, board, firstDraw), outcome, exposed);
        }
#endif

        // Fixed public scenario, installed only on disposable opponent-turn forks.
        internal static void Setup(DuelState state)
        {
            int opponent = state.ActivePlayer, free = 5;
            for (int i = 0; i < state.Count; i++)
                if (state.Controller(i) == opponent && state.Zone(i) == CardZone.Monster &&
                    state.MonsterPosition(i) < 5) free--;
            if (free <= 0) return;
            if (free == 5) state.Add(KiSikil, opponent, CardZone.Monster);
            if (free >= 4) state.Add(LilLa, opponent, CardZone.Monster);
            state.Add(Engraver, opponent, CardZone.Deck);
            state.Add(Requiem, opponent, CardZone.Monster);
        }

        internal static bool Extend(DuelState state)
        {
            int slot = state.Count - 1, opponent = state.ActivePlayer;
            if (slot < 0 || state.VisibleId(1 - opponent, slot) != Requiem || state.Controller(slot) != opponent)
                return false;
            // A fresh summon window preserves paid costs and effect limits.
            if (state.Zone(slot) == CardZone.Graveyard)
            {
                if (!state.HasProbeZone(opponent)) return false;
                slot = state.Add(Requiem, opponent, CardZone.Monster);
            }
            return state.Zone(slot) == CardZone.Monster && state.TryActivate(opponent, slot, 0, slot);
        }
    }
}
