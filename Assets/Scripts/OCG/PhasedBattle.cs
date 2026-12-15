using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;
using Route = MistEra.Duels.EraDuelHost.ComboProjection.Route;

namespace MistEra.Duels
{

public sealed partial class DuelState
{
    internal void AppendPhaseLimits(StringBuilder key)
    {
        key.Append(normalUsed ? "|N" : "|-");
        foreach (var entry in used.OrderBy(x => x.Item1).ThenBy(x => x.Item2)
            .ThenBy(x => x.Item3, StringComparer.Ordinal).ThenBy(x => x.Item4))
            key.Append('|').Append(entry);
        for (int i = 0; i < Count; i++)
        {
            if (Controller(i) != ActivePlayer || Zone(i) != CardZone.Monster) continue;
            ref readonly var c = ref cards.Read(i);
            key.Append('|').Append(i).Append(c.defending ? 'D' : 'A');
            if (c.tbLock == Turn || c.attackBlockedRevision == c.revision + 1) key.Append('X');
        }
    }
}

internal static class PhasedBattle
{
    internal const int Budget = 160;

    // Admission estimates only. Actual damage and legality come from the normal
    // command generator, attack, resolution, and damage-step implementations.
    internal static List<Route> Select(List<Route> sources, DuelState root, bool second, CancellationToken token)
    {
        int player = root.ActivePlayer, limit = second ? 4 : 12;
        var choices = new List<(Route route, int power, int timing, int cards, string key)>();
        var offers = new List<Activation>();
        foreach (var route in sources)
        {
            token.ThrowIfCancellationRequested();
            var s = route.state;
            if (s.Finished || !route.Settled) continue;
            if (!second)
            {
                s = s.Fork();
                s.BeginPhase(Phase.Battle);
            }
            int power = root.Life(1-player) - s.Life(1-player), cards = 0, timing = 0;
            var key = new StringBuilder(DeckAnalysis.BoardExamples.Key(s));
            key.Append('|').Append(route.layout).Append('/').Append(s.Life(player)).Append('/').Append(s.Life(1-player));
            s.AppendPhaseLimits(key);
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Controller(i) != player) continue;
                var zone = s.Zone(i);
                if (zone is CardZone.Monster or CardZone.Hand or CardZone.BackRow) cards++;
                if (!second && zone == CardZone.Monster && !s.EraDefending(i)) power += s.VisibleAttack(player, i) ?? 0;
                if (zone is CardZone.Graveyard or CardZone.Banished or CardZone.Hand)
                    key.Append('|').Append(i).Append(':').Append((int)zone).Append(':').Append(s.VisibleId(player, i))
                        .Append(s.RevivalHistory(i) ? '+' : '-');
            }
            // Keep timing windows distinct even on identical visible fields.
            s.CollectActivations(player, offers);
            foreach (var a in offers)
            {
                key.Append('/').Append(a.source).Append(':').Append(a.abilityIndex);
                var effect = s.EraCard(a.source).abilities[a.abilityIndex];
                timing = Math.Max(timing, effect.pairedSummon ? 3 :
                    effect.steps.Exists(step => step is ZoneAction { reason: MoveReason.Summon } or FusionAction) ? 2 : 1);
            }
            choices.Add((route, power, timing, cards, key.ToString()));
        }

        var selected = new List<Route>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var fields = new HashSet<string>();
        var byPower = choices.OrderByDescending(x => x.power).ThenBy(x => x.route.actions).Where(x => fields.Add(x.key)).ToList();
        var byTiming = byPower.OrderByDescending(x => x.timing);
        var byCards = byPower.OrderByDescending(x => x.cards);
        void Take(IEnumerable<(Route route, int power, int timing, int cards, string key)> ranked, int count)
        {
            foreach (var c in ranked)
            {
                if (!seen.Add(c.key)) continue;
                selected.Add(c.route);
                if (--count == 0) break;
            }
        }
        Take(byPower, limit / 2);
        Take(byTiming, limit / 4);
        Take(byCards, limit / 4);
        return selected;
    }

    internal static List<Move> Ordered(DuelState s, IEnumerable<Move> offers, CancellationToken token)
    {
        int player = s.ActivePlayer;
        int Attack(int slot) => slot < 0 ? 0 : s.VisibleAttack(player, slot) ?? 0;
        var moves = new List<Move>();
        int activations = 0;
        foreach (var move in offers)
        {
            token.ThrowIfCancellationRequested();
            if (move.kind == Kind.Activate && ++activations > Budget) continue;
            moves.Add(move);
            if (s.PendingChoice && moves.Count >= Budget) break;
        }
        if (moves.Count <= 1) return moves;
        // Opening a new attack clears the old event window. Keep the other
        // offers on that exact parent so the search can return to them.
        return moves.OrderBy(m => m.kind switch {
            Kind.Damage or Kind.Resolve => 0, Kind.Attack => 1,
            Kind.Accept => 2, Kind.Activate => 3, Kind.Decline => 4, _ => 5
        }).ThenByDescending(m => m.kind switch {
            Kind.Attack => Attack(m.slot),
            Kind.Accept => m.materials?.Sum(Attack) ?? Attack(m.slot),
            Kind.Activate => s.EraCard(m.slot).abilities[m.abilityIndex].pairedSummon ? 1 : 0,
            _ => 0
        }).ToList();
    }

#if UNITY_EDITOR || DUEL_BRIDGE
    internal static void Check(CardsDB deck)
    {
        const int sunnyId = 93672138;
        var s = new DuelState(deck);
        s.BeginPhase(Phase.Main, true);
        int player = s.ActivePlayer;
        // Put the low-ATK pair first in physical choice order.
        int spare = s.Add(36326160, player, CardZone.Graveyard);
        s.Add(73810864, player, CardZone.Graveyard);
        int ki = s.Add(9205574, player, CardZone.Monster);
        int lil = s.Add(36609519, player, CardZone.Monster);
        int sunny = s.Add(sunnyId, player, CardZone.ExtraDeck);
        int expected = s.Attack(ki) + s.Attack(lil);
        if (!s.TrySummon(player, sunny, new[] { ki, lil })) throw new InvalidDataException("Could not prepare Sunny for battle.");
        var changed = s.Fork();
        if (!changed.Move(spare, CardZone.Banished, MoveReason.Banish) ||
            Select(new List<Route> { new Route { state = s }, new Route { state = s.Fork() }, new Route { state = changed } },
                s, false, CancellationToken.None).Count != 2)
            throw new InvalidDataException("Battle admission collapsed distinct graveyards or duplicated an identical state.");
        s.BeginPhase(Phase.Battle);
        expected += s.Attack(sunny);
        var study = new OpeningStudy(OpeningMemory.Load(null, deck, CancellationToken.None), "")
            { objective = new DisruptionSearch(deck, s, "damage", phased: true) };
        var hints = EraDuelHost.ComboProjection.Search(s, CancellationToken.None, null, null, 0, deck,
            knowledgeDirectory: "", study: study);
        var best = hints.FirstOrDefault();
        if (best == null || best.damage != expected)
            throw new InvalidDataException($"Expected all three attacks for {expected} damage, got {best?.damage}.");
        var moves = best.moves;
        int first = moves.FindIndex(m => m.kind == Kind.Attack && m.slot == sunny);
        int split = moves.FindIndex(m => m.kind == Kind.Activate && m.slot == sunny && m.ability == "pair");
        int group = moves.FindIndex(m => m.kind == Kind.Accept && m.materials?.Length == 2 &&
            m.materials.Contains(ki) && m.materials.Contains(lil));
        if (first < 0 || split <= first || group <= split ||
            best.beforeMoves[split].EraBattle || best.beforeMoves[split].Life(1-player) != s.Life(1-player) - s.Attack(sunny) ||
            moves.FindIndex(m => m.kind == Kind.Attack && m.slot == ki) <= group ||
            moves.FindIndex(m => m.kind == Kind.Attack && m.slot == lil) <= group ||
            s.Zone(sunny) != CardZone.Monster || s.Life(1-player) != 8000)
            throw new InvalidDataException("Expected Sunny attack, completed damage, pair activation, group choice and both Twin attacks.");
    }
#endif
}

public sealed partial class EraDuelHost
{
    internal static partial class ComboProjection
    {
        // Follow the leading continuation to completion, then revisit earlier
        // timing windows in FIFO order. Siblings always fork the original state.
        static void ExplorePhased(List<Route> sources, List<Route> follow, Action<Route> consider,
            ComboAcceleration progress, CancellationToken token)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var start = sources[i];
                if (start.state.Finished) continue;
                var battle = start.state.CurrentPhase == Phase.Battle ? start :
                    Replay(start, new Move(Kind.Phase, target: (int)Phase.Battle), token);
                if (battle == null) continue;
                int budget = PhasedBattle.Budget;
                var siblings = new Queue<(Route parent, Move move)>();
                var path = battle;
                while (path != null || budget > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (path == null)
                    {
                        if (siblings.Count == 0) break;
                        var pending = siblings.Dequeue();
                        path = Try(pending.parent, pending.move);
                        continue;
                    }
                    var s = path.state;
                    if (path.actions > start.actions && CanStop(path) && !s.MachineMustAttack() &&
                        path.goal?.Matches(s, s.ActivePlayer) != false)
                        consider(path);
                    if (budget == 0) break;
                    if (s.Finished) { path = null; continue; }
                    Route next = null;
                    foreach (var move in PhasedBattle.Ordered(s, Moves(s, true), token))
                    {
                        if (budget <= 0) break;
                        if (move.kind == Kind.Phase)
                        {
                            // Reserve the legal Main 2 exit even when a long
                            // chain consumes the remaining battle budget.
                            var exit = Try(path, move);
                            if (exit != null) follow.Add(exit);
                        }
                        else if (next == null) next = Try(path, move);
                        else if (siblings.Count < budget) siblings.Enqueue((path, move));
                    }
                    path = next;
                }

                Route Try(Route parent, Move move)
                {
                    budget--;
                    progress?.Report((i + 1) * PhasedBattle.Budget - budget, sources.Count * PhasedBattle.Budget);
                    var child = Apply(parent, move, token);
                    if (child != null && move.kind == Kind.Damage && child.state.EraBattle && !child.state.PendingChoice &&
                        child.state.CurrentDamageStep == parent.state.CurrentDamageStep) return null;
                    return child;
                }
            }
        }
    }
}
}
