using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hint = MistEra.Duels.EraDuelHost.ComboHint;
using Route = MistEra.Duels.EraDuelHost.ComboProjection.Route;
using Value = MistEra.Duels.EraBoardEvaluation.Value;

namespace MistEra.Duels
{

// The NPC and proposed policies see the exact same
// verified candidates, including any shorter replacements found during replay.
public sealed partial class EraDuelHost
{
    internal static partial class ComboProjection
    {
        internal static int CompareForLab(Route a, Route b) => RankBoard(a, b);
    }
}

internal sealed class BoardRanking
{
    internal sealed class Zones
    {
        public int?[] monsters { get; }
        public int?[] spells { get; }
        public int?[] grave { get; }
        public int?[] banished { get; }
        internal Zones(int?[] monsters, int?[] spells, int?[] grave, int?[] banished)
        {
            this.monsters = monsters;
            this.spells = spells;
            this.grave = grave;
            this.banished = banished;
        }
    }
    internal readonly Zones zones;
    internal int currentRank, newRank;
    internal string currentReason, newReason;
    readonly Route current, proposed;
    internal readonly DisruptionProfile profile;
    internal readonly EraDuelHost.OpponentTurnPlanner opponentTurn;
    internal readonly bool damageMode, advantageMode;
    internal double? disruptionPeak;
    internal (int outcome, int immediate) Tier => (proposed.value.LabOutcome, current.value.LabOutcome);
    internal readonly int damage, opponentLife;
    internal List<Hint> variations;

    internal BoardRanking(EraBoardEvaluation evaluator, Route route, int order, int player, string preset = "standard",
        bool preliminary = false, bool phased = false, System.Threading.CancellationToken token = default)
    {
        bool explain = preset != "standard";
        damageMode = preset == "damage";
        advantageMode = preset == "efficiency";
        var sample = route.state.NpcProbeCopy();
        if (explain) profile = new DisruptionProfile();
        var (value, preview) = evaluator.EvaluateLab(sample, route.firstDraw, profile);
        if (preliminary) route.value = Proposed(preview);
        else if (explain)
        {
            opponentTurn =
#if UNITY_5_3_OR_NEWER
                evaluator.availableOnly ? EraDuelHost.OpponentTurnPlanner.Available(evaluator, route.state, token) :
#endif
                phased ? EraDuelHost.OpponentTurnPlanner.Phased(evaluator, route.state, token)
                : EraDuelHost.OpponentTurnPlanner.Search(evaluator, route.state,
                openingHand: advantageMode ? CardAdvantage.OpeningHand(route, player) : null);
            var outlook = preview.LabOutlook;
            opponentTurn.ApplyTo(ref outlook, profile);
            if (phased) profile.key += "/" + opponentTurn.damageTaken + "/" + opponentTurn.prevented;
            if (opponentTurn.cardAdvantage is { } gain) profile.key += "/" + gain;
            preview = new Value(outlook, opponentTurn.lethal ? 1 :
                phased && opponentTurn.completed && !opponentTurn.survived ? -1 : preview.LabOutcome, preview.LabExposed);
            route.value = Proposed(preview);
        }
        current = new Route { value = value, actions = route.actions, order = order };
        proposed = new Route { value = Proposed(preview), actions = route.actions, order = order };
        var end = EraBoardEvaluation.ProjectEnd(route.state);
        opponentLife = end.Life(1 - player);
        damage = DamageDealt(route, opponentLife, 1 - player);
        zones = ReadZones(end, player);
    }

    // A gain such as Upstart Goblin changes the lethal threshold. It cannot
    // erase damage already dealt, or contribute a negative hit.
    static int DamageDealt(Route route, int life, int opponent)
    {
        int total = 0;
        for (var r = route; r != null; r = r.previous)
        {
            int before = r.state.Life(opponent);
            total += Math.Max(0, before - life);
            life = before;
        }
        return total;
    }

    // Both result selection and the New AI column use these same priorities.
    internal (int order, string reason) CompareObjective(BoardRanking other)
    {
        if (opponentTurn == null) return damageMode && damage != other.damage
            ? (other.damage.CompareTo(damage), "damage dealt this turn") : (0, null);
        if (proposed.value.LabOutcome != other.proposed.value.LabOutcome)
            return (other.proposed.value.LabOutcome.CompareTo(proposed.value.LabOutcome), "duel outcome");
        if (proposed.value.LabOutcome == 1 && current.value.LabOutcome != other.current.value.LabOutcome)
            return (other.current.value.LabOutcome.CompareTo(current.value.LabOutcome), "winning this turn");
        if (advantageMode)
        {
            var left = opponentTurn.cardAdvantage;
            var right = other.opponentTurn.cardAdvantage;
            if (left.HasValue != right.HasValue)
                return (right.HasValue.CompareTo(left.HasValue), "a verified response sequence");
            if (left.HasValue)
            {
                // Before ranking, only same-key candidates compete for a slot.
                double peak = disruptionPeak ?? other.disruptionPeak ?? double.PositiveInfinity;
                var verdict = CardAdvantage.Compare(peak, opponentTurn.disruption, left.Value.net,
                    other.opponentTurn.disruption, right.Value.net);
                if (verdict.order != 0) return verdict;
            }
            if (proposed.actions != other.proposed.actions)
                return (proposed.actions.CompareTo(other.proposed.actions), "fewer actions");
            return (proposed.order.CompareTo(other.proposed.order), "earlier search order");
        }
        if (!damageMode && !opponentTurn.phased) return (0, null);
        if (damageMode && damage != other.damage)
            return (other.damage.CompareTo(damage), "damage dealt this turn");
        int disruption = other.opponentTurn.disruption.CompareTo(opponentTurn.disruption);
        if (disruption != 0) return (disruption, "verified disruption");
        if (opponentTurn.phased && opponentTurn.damageTaken != other.opponentTurn.damageTaken)
            return (opponentTurn.damageTaken.CompareTo(other.opponentTurn.damageTaken), "less damage taken");
        if (opponentTurn.phased && damage != other.damage)
            return (other.damage.CompareTo(damage), "damage dealt this turn");
        if (opponentTurn.phased && profile.protection != other.profile.protection)
            return (other.profile.protection.CompareTo(profile.protection), "protected disruption");
        if (opponentTurn.phased && profile.flexibility != other.profile.flexibility)
            return (other.profile.flexibility.CompareTo(profile.flexibility), "flexible responses");
        return (0, null);
    }

    // Keep the final display order independent of the legacy resource score.
    // The bot can insert a saved goal preference before these stable ties.
    (int order, string reason) CompareDisplay(BoardRanking other)
    {
        var result = CompareObjective(other);
        if (result.order != 0 || opponentTurn?.phased != true) return result;
        if (proposed.actions != other.proposed.actions)
            return (proposed.actions.CompareTo(other.proposed.actions), "fewer actions");
        return (proposed.order.CompareTo(other.proposed.order), "earlier search order");
    }

    static Zones ReadZones(DuelState end, int player)
    {
        // Preserve physical copies, including masked cards. Board slots read left to
        // right, and the most recent cards are first in each pile.
        int?[] Cards(CardZone zone) => Enumerable.Range(0, end.Count)
            .Where(i => end.Controller(i) == player && end.Zone(i) == zone)
            .OrderBy(i => zone switch {
                CardZone.Monster => end.MonsterPosition(i),
                CardZone.BackRow => end.Column(i),
                _ => -end.BoardPileOrder(i)
            })
            .Select(i => end.VisibleId(player, i)).Select(id => id == 0 ? null : (int?)id).ToArray();
        return new Zones(Cards(CardZone.Monster), Cards(CardZone.BackRow),
            Cards(CardZone.Graveyard), Cards(CardZone.Banished));
    }

    internal static bool RepeatableNegate(DuelState board, Activation activation)
    {
        var effect = board.EraCard(activation.source).abilities[activation.abilityIndex];
        return effect.limit == Limit.None && effect.cost is { attachedToSelf: true, zone: CardZone.Attached };
    }

    // The resolved first negate already received a full use. Only the remaining
    // legal payments on this physical source earn 1/2, 1/4, 1/8, ... of a use.
    internal static double ReserveUnits(int remaining) =>
        DeckAnalysis.BoardResult.FullUse * (1 - Math.Pow(.5, remaining));

    internal object Score(bool preview = false)
    {
        var value = preview ? proposed.value : current.value;
        var o = value.LabOutlook;
        if (preview && damageMode) o.damage = damage;
        return new { outcome = value.LabOutcome, o.damage, o.threats, o.disruptionValue, o.disruptionUnits,
            o.control, o.removal, o.repeatNegations, o.sources, o.resourceValue, o.firstDraw, o.extraSpent,
            o.protectedControl, o.flexibility, o.followUp, o.netCards, o.incomplete };
    }

    // Retain outcome (including avoiding a loss) and all existing tie-breakers.
    // Neutralizing the two earlier comparisons makes disruption the first criterion
    // for ongoing games without maintaining another copy of the NPC comparator.
    static Value Proposed(Value value)
    {
        var outlook = value.LabOutlook;
        outlook.damage = outlook.threats = 0;
        return new Value(outlook, value.LabOutcome, value.LabExposed);
    }

    static string Reason(Route a, Route b)
    {
        if (a.value.LabOutcome != b.value.LabOutcome)
            return Math.Max(a.value.LabOutcome, b.value.LabOutcome) == 1 ? "winning the duel" : "avoiding defeat";
        if (a.value.LabOutcome <= 0)
        {
            var verdict = Outlook.CompareOutlook(a.value.LabOutlook, b.value.LabOutlook);
            if (verdict.order != 0) return verdict.reason;
            if (a.value.LabExposed != b.value.LabExposed) return "fewer exposed monsters";
        }
        return a.actions != b.actions ? "fewer actions" : "earlier search order";
    }

    internal static void Assign(List<Hint> hints)
    {
        Rank(false);
        Rank(true);
        void Rank(bool preview)
        {
            Route Key(int i) => preview ? hints[i].lab.proposed : hints[i].lab.current;
            var ids = Enumerable.Range(0, hints.Count).ToArray();
            (int order, string reason) Objective(int a, int b) =>
                preview ? hints[a].lab.CompareDisplay(hints[b].lab) : (0, null);
            Array.Sort(ids, (a,b) => {
                int order = Objective(a,b).order;
                return order != 0 ? order : EraDuelHost.ComboProjection.CompareForLab(Key(a), Key(b));
            });
            for (int i = 0; i < ids.Length; i++)
            {
                var report = hints[ids[i]].lab;
                string reason = "Only verified route";
                if (ids.Length > 1)
                {
                    bool ahead = i == 0;
                    int other = ids[ahead ? 1 : i - 1];
                    var decision = Objective(ids[i], other);
                    string why = decision.order != 0 ? decision.reason : Reason(Key(ids[i]), Key(other));
                    reason = $"{(ahead ? "Ahead of" : "Behind")} route {other + 1} on {why}";
                }
                if (preview) { report.newRank = i + 1; report.newReason = reason; }
                else { report.currentRank = i + 1; report.currentReason = reason; }
            }
        }
    }

#if UNITY_EDITOR || DUEL_BRIDGE
    internal static void Check(CardsDB deck)
    {
        OpponentTurnChecks.Check(deck);
        PhasedBattle.Check(deck);
        EraDuelHost.OpponentTurnPlanner.CheckPhases(deck);
#if UNITY_EDITOR
        DuelState.CheckCalculatorCapacity(deck);
        EraDuelHost.OpponentTurnPlanner.CheckAvailable(deck);
        EraDuelHost.OpponentTurnPlanner.CheckLiveResponses(deck);
#endif
        CardAdvantage.Check(deck);
        var initial = new DuelState(deck);
        int upstart = initial.Add(70368879, 0, CardZone.Hand);
        initial.Add(36326160, 0, CardZone.Deck);
        var gain = initial.Fork();
        if (!gain.TryActivate(0, upstart, 0) || !gain.ResolveTop() || gain.Life(1) != 9000)
            throw new InvalidDataException("Could not prepare opposing LP gain.");
        var gained = new Route { state = gain, previous = new Route { state = initial } };
        if (DamageDealt(gained, 9000, 1) != 0 || DamageDealt(gained, 7800, 1) != 1200)
            throw new InvalidDataException("Opposing recovery reduced damage dealt.");
        var xyz = new DuelState(deck);
        int engraver = xyz.Add(60764609, 0, CardZone.Monster);
        int lacrima = xyz.Add(46640168, 0, CardZone.Monster);
        int caesar = xyz.Add(79559912, 0, CardZone.ExtraDeck);
        if (!xyz.TrySummon(0, caesar, new[] { engraver, lacrima }))
            throw new InvalidDataException("Could not prepare Caesar.");
        var evaluator = new EraBoardEvaluation(deck, xyz);
        DisruptionProfile Profile(DuelState state)
        {
            var result = new DisruptionProfile();
            evaluator.EvaluateLab(state, 0, result);
            if (result.incomplete) throw new InvalidDataException("Unexpected partial probe in grouping fixture.");
            return result;
        }
        var full = Profile(xyz);
        var spare = xyz.Fork();
        spare.Add(60764609, 0, CardZone.Monster);
        if (Profile(spare).key != full.key || full.contributions.Count != 1)
            throw new InvalidDataException("A spare body split equivalent responses.");
        var equipped = new DuelState(deck);
        int desirae = equipped.Add(82135803, 0, CardZone.Monster);
        var disabled = Profile(equipped);
        bool Equip(int id) => equipped.TryActivate(0, equipped.Add(id, 0, CardZone.Graveyard), 1, target: desirae)
            && equipped.ResolveTop();
        if (!Equip(49867899))
            throw new InvalidDataException("Could not equip Sequence.");
        var protectedSilence = Profile(equipped);
        if (disabled.key == protectedSilence.key || protectedSilence.protection == 0 ||
            !Equip(2463794) ||
            Profile(equipped).key == protectedSilence.key)
            throw new InvalidDataException("Lost an equipment requirement, protection or target capacity.");
        var pair = evaluator.EvaluateLab(xyz, 0);
        if (pair.current.LabOutlook.disruptionValue != 1 || pair.preview.LabOutlook.disruptionValue != 1.5 ||
            pair.preview.LabOutlook.sources != 1 || pair.preview.LabOutlook.repeatNegations != 1 ||
            ReserveUnits(0) != 0 || ReserveUnits(2) != 225 || ReserveUnits(3) != 262.5)
            throw new InvalidDataException("Incorrect diminishing returns for repeat negation.");
        if (!xyz.Move(engraver, CardZone.Graveyard, MoveReason.Move))
            throw new InvalidDataException("Could not spend a material.");
        pair = evaluator.EvaluateLab(xyz, 0);
        if (pair.current.LabOutlook.disruptionUnits != 210 || pair.preview.LabOutlook.disruptionUnits != 300 ||
            Profile(xyz).key == full.key)
            throw new InvalidDataException("A single payable Caesar negate must receive one full use in preview.");
        if (!xyz.Move(lacrima, CardZone.Graveyard, MoveReason.Move) ||
            evaluator.EvaluateLab(xyz, 0).preview.LabOutlook.disruptionUnits != 0)
            throw new InvalidDataException("An unpaid negate was credited.");

        var board = new DuelState(deck);
        board.Add(36326160, 0, CardZone.Monster);
        board.Add(98567237, 0, CardZone.BackRow, false);
        board.Add(73810864, 0, CardZone.Graveyard);
        board.Add(73810864, 0, CardZone.Graveyard);
        board.Add(60764609, 0, CardZone.Banished);
        board.MaskCalculatorCard(board.Add(36326160, 0, CardZone.Banished));
        board.Add(36326160, 1, CardZone.Monster);
        var zones = ReadZones(board, 0);
        if (zones.monsters.Single() != 36326160 || zones.spells.Single() != 98567237 ||
            !zones.grave.SequenceEqual(new int?[] { 73810864, 73810864 }) ||
            !zones.banished.SequenceEqual(new int?[] { 60764609, null }))
            throw new InvalidDataException("End board lost a copy or revealed a hidden card.");

        var damage = new Value(new Outlook { damage = 1000, threats = 1, disruptionUnits = 300 }, 0, 0);
        var control = new Value(new Outlook { disruptionUnits = 600 }, 0, 0);
        var win = new Value(default, 1, 0);
        var loss = new Value(new Outlook { disruptionUnits = 900 }, -1, 0);
        var threat = new Value(new Outlook { threats = 1 }, 0, 0);
        var resources = new Value(new Outlook { disruptionUnits = 600, gained = 1 }, 0, 0);
        if (damage.CompareTo(control) <= 0 || Proposed(damage).CompareTo(Proposed(control)) >= 0 ||
            threat.CompareTo(control) <= 0 || Proposed(threat).CompareTo(Proposed(control)) >= 0 ||
            Proposed(resources).CompareTo(Proposed(control)) <= 0 ||
            Proposed(win).CompareTo(Proposed(control)) <= 0 || Proposed(loss).CompareTo(Proposed(control)) >= 0)
            throw new InvalidDataException("Unexpected current or proposed board ranking.");
    }

    internal static void CheckOpening(List<Hint> hints)
    {
        Assign(hints);
        foreach (var h in hints)
        {
            var r = h.lab;
            if (r.zones.monsters.Length != h.monsters || r.zones.grave.Length != h.grave ||
                r.zones.monsters.Length + r.zones.spells.Length != h.field.Count ||
                r.currentRank < 1 || r.currentRank > hints.Count || r.newRank < 1 || r.newRank > hints.Count ||
                (r.opponentTurn == null
                    ? r.proposed.value.LabOutlook.disruptionUnits < r.current.value.LabOutlook.disruptionUnits
                    : !r.opponentTurn.replayed || r.opponentTurn.disruption != r.proposed.value.EffectiveDisruption))
                throw new InvalidDataException("Opening ranking or End Phase zone mismatch.");
            foreach (var other in hints)
            {
                if (h == other) continue;
                int cmp = EraDuelHost.ComboProjection.CompareForLab(r.current, other.lab.current);
                if (Math.Sign(cmp) != Math.Sign(r.currentRank - other.lab.currentRank) || cmp == 0)
                    throw new InvalidDataException("NPC order does not match the route ranks.");
                int preview = r.CompareDisplay(other.lab).order;
                if (preview == 0) preview = EraDuelHost.ComboProjection.CompareForLab(r.proposed, other.lab.proposed);
                if (Math.Sign(preview) != Math.Sign(r.newRank - other.lab.newRank) || preview == 0)
                    throw new InvalidDataException("New AI order does not match the route ranks.");
            }
        }
    }
#endif
}
}
