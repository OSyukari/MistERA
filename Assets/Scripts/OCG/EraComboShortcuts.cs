using System;
using System.Collections.Generic;
using System.IO;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

namespace MistEra.Duels
{
    public sealed partial class EraDuelHost
    {
        // An Extra Deck monster used solely as material may be unnecessary.
        // Propose only groups offered after omitting it. The caller must still
        // replay the entire route and compare its settled board and hidden draws.
        static IEnumerable<List<Move>> ComboShortcuts(DuelState root, List<Move> moves)
        {
            if (moves.Count < 2 || root.CurrentPhase != Phase.Main) yield break;
            foreach (var move in moves)
                if (move.kind == Kind.Phase || move.kind == Kind.Attack || move.kind == Kind.Damage ||
                    move.kind == Kind.NextTurn) yield break;

            int player = root.ActivePlayer;
            var offers = new List<SummonOffer>();
            var effects = new List<Activation>();
            for (int skip = 0; skip + 1 < moves.Count; skip++)
            {
                var bridge = moves[skip];
                if (!Summon(bridge) || (uint)bridge.slot >= (uint)root.Count ||
                    root.Zone(bridge.slot) != CardZone.ExtraDeck) continue;
                int use = skip + 1;
                while (use < moves.Count && !References(moves[use], bridge.slot)) use++;
                if (use == moves.Count) continue;
                var target = moves[use];
                if (!Summon(target) || target.slot == bridge.slot || !Contains(target.materials, bridge.slot)) continue;
                var state = Prefix(skip, use);
                if (state == null) continue;
                state.CollectSummons(player, offers);
                foreach (var offer in offers)
                {
                    if (offer.normal || offer.slot != target.slot || offer.materials == null) continue;
                    bool valid = true;
                    foreach (int material in offer.materials)
                        if (material == bridge.slot ||
                            !Contains(bridge.materials, material) && !Contains(target.materials, material))
                        {
                            valid = false;
                            break;
                        }
                    if (!valid) continue;
                    var direct = target;
                    direct.materials = offer.materials;
                    var shorter = new List<Move>(moves) { [use] = direct };
                    shorter.RemoveAt(skip);
                    yield return shorter;
                }
            }

            static bool Summon(Move move) => (move.kind == Kind.Summon || move.kind == Kind.SummonDefense) &&
                move.materials != null && move.materials.Length != 0;
            static bool Contains(int[] group, int slot) => group != null && Array.IndexOf(group, slot) >= 0;
            static bool References(Move move, int slot) => move.slot == slot || Contains(move.materials, slot) ||
                move.kind == Kind.Activate && (move.cost == slot || move.target == slot ||
                    move.secondTarget == slot || Contains(move.targets, slot));

            DuelState Prefix(int skip, int use)
            {
                var state = root;
                for (int i = 0; i <= use; i++)
                {
                    if (i == skip) continue;
                    var move = moves[i];
                    if (state.Finished || move.slot >= state.Count) return null;
                    if (i > skip && !state.PendingChoice && state.ChainCount == 0)
                    {
                        state.CollectActivations(player, effects);
                        foreach (var effect in effects)
                            if (state.EraCard(effect.source).abilities[effect.abilityIndex].mandatory) return null;
                    }
                    if (i == use)
                        return state.ChainCount == 0 && !state.PendingChoice && !state.EraBattle ? state : null;
                    if (move.kind == Kind.Resolve && state.ChainCount == 0 ||
                        (move.kind == Kind.Accept || move.kind == Kind.Decline) && !state.PendingChoice ||
                        move.kind == Kind.Activate && (uint)move.abilityIndex >= (uint)state.EraCard(move.slot).abilities.Count)
                        return null;
                    var next = state.Fork();
                    var columns = move.columns ?? (move.column.HasValue ? new[] { move.column.Value } : null);
                    var pick = columns == null ? null : new DuelState.BoardPlacement
                        { calculator = true, requested = columns, viewer = player };
                    try { Play(next, move, player, pick); }
                    catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
                    {
                        return null;
                    }
                    if (pick != null && pick.steps.Count != pick.Index) return null;
                    for (int slot = 0; slot < state.Count; slot++)
                        if (state.Zone(slot) == CardZone.Deck && next.Zone(slot) != CardZone.Deck &&
                            !ComboProjection.Selected(state, player, move, slot)) return null;
                    state = next;
                }
                return null;
            }
        }
    }
}
