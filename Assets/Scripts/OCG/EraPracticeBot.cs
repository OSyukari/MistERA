using System;
using System.Collections.Generic;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;
using Row = System.ValueTuple<string, string, System.Action>;

namespace MistEra.Duels
{
    public sealed partial class EraDuelHost
    {
        // One authoritative list per decision. Never give the UI the bot's hand,
        // search choices or callbacks. Revision changes invalidate stale buttons.
        int practiceRevision = -1;
        List<Row> humanRows;
        List<Move> humanMoves;
        Move automaticMove;

        List<Row> PracticeOptions(bool unused)
        {
            if (Busy || Finished) return new List<Row>();
            if (practiceRevision == revision) return humanRows;
            automaticMove = default;
            var moves = new List<Move>();
            var rows = Collect(moves);
            int player = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            int review = moves.FindIndex(m => m.kind == Kind.Review);
            if (review >= 0 && player == state.ActivePlayer &&
                (moves.Count == 1 || OtherSeatCanRespond(player)))
            {
                automaticMove = moves[review];
            }
            else if (player == 1)
            {
                automaticMove = SelectBotMove(moves);
                // The turn player closes the response window. A summon by
                // the human's resolving link still belongs to the human.
                if ((automaticMove.kind == Kind.Resolve || automaticMove.kind == Kind.Phase ||
                    automaticMove.kind == Kind.NextTurn) &&
                    BoardPlacements(automaticMove).Length > 0)
                {
                    int index = moves.IndexOf(automaticMove);
                    humanRows = new List<Row> { rows[index] };
                    humanMoves = new List<Move> { automaticMove };
                    automaticMove = default;
                    practiceRevision = revision;
                    return humanRows;
                }
            }
            else if (review >= 0)
            {
                if (player == state.ActivePlayer)
                {
                    rows.RemoveAt(review);
                    moves.RemoveAt(review);
                }
                else if (moves.Count == 1)
                    automaticMove = moves[review];
                else
                    rows[review] = (Word("Pass"), Word("Pass"), rows[review].Item3);
            }
            humanRows = player == 0 && automaticMove.kind == Kind.Invalid ? rows : new List<Row>();
            humanMoves = humanRows == rows ? moves : null;
            practiceRevision = revision;
            return humanRows;
        }

        // One move per phone tick, including priority changes. Both a pass and
        // a switch of seats are journaled, so resuming cannot reopen the window.
        public bool StepBot()
        {
            if (!Save.practice || Busy || Finished) return false;
            PracticeOptions(false);
            if (automaticMove.kind == Kind.Invalid) return false;
            Commit(automaticMove);
            return true;
        }

        bool OtherSeatCanRespond(int active)
        {
            int n = Save.moves.Count;
            if (n > 0 && Save.moves[n-1].kind == Kind.Review) return false;
            // A reaction played by the non-turn player returns priority to the
            // turn player. Do not immediately ask the respondent a second time.
            if (n > 1 && Save.moves[n-1].kind == Kind.Activate && Save.moves[n-2].kind == Kind.Review &&
                state.EraChainSource >= 0 && state.Controller(state.EraChainSource) != active)
                return false;
            var candidates = new List<Activation>();
            state.CollectActivations(1-active, candidates);
            return candidates.Count != 0;
        }

        Move SelectBotMove(List<Move> moves)
        {
            // Apply Duel Lab's response priorities to the Unity host's legal
            // offers. Score public information only. Stable ties follow deck order.
            int best = int.MinValue;
            Move selection = default;
            foreach (var move in moves)
            {
                int score = BotPriority(move);
                if (score <= best) continue;
                best = score;
                selection = move;
            }
            return selection;
        }

        int BotPriority(Move move)
        {
            int s = move.slot;
            switch (move.kind)
            {
                case Kind.Activate:
                    var effect = state.EraCard(s).abilities[move.abilityIndex];
                    if (effect.mandatory) return 2000;
                    if (effect.timing == Timing.Trigger) return 900;
                    // Do not negate our own effect or indefinitely chain a
                    // repeatable quick effect to itself.
                    if (state.EraChainSource >= 0 && state.Controller(state.EraChainSource) == 1) return -1;
                    if (UsedThisTurn(move)) return -1;
                    if (effect.timing == Timing.Response) return 800;
                    if (effect.on == DuelEvent.Attack) return 750;
                    int target = move.target;
                    int threat = target >= 0 && state.Controller(target) == 0 ?
                        Power(state.VisibleAttack(1,target) ?? 0) : 0;
                    return 320 + threat;
                case Kind.Accept:
                    if (s < 0 && move.materials != null)
                    {
                        int score = 100 + move.materials.Length * 1000;
                        foreach (int member in move.materials)
                            if (state.ChoiceId(1, member) != 0 || state.BoardGroupVisible(1, member))
                                score += Power(state.EraCard(member).atk);
                        return score;
                    }
                    if (s < 0 || state.ChoiceId(1,s) == 0) return 100;
                    return 100 + Power(state.EraCard(s).atk);
                case Kind.Decline: return 1;
                case Kind.Resolve:
                case Kind.Damage: return 250;
                case Kind.Normal:
                case Kind.Summon:
                    if (UsedThisTurn(move)) return -1;
                    var card = state.EraCard(s);
                    int cost = 0;
                    if (move.materials != null)
                        foreach (int material in move.materials)
                            if (state.Zone(material) == CardZone.Monster && state.Controller(material) == 1)
                                cost += Math.Max(0, state.VisibleAttack(1,material) ?? 0);
                    // Avoid exchanging a stronger field solely for a weaker body.
                    return cost > card.atk && state.Turn > 1 && !state.EraSecondMain
                        ? -1 : 450 + Power(card.atk);
                case Kind.Set:
                    return state.EraCard(s).type == "Trap Card" ? 210 : 160;
                case Kind.Attack:
                    int atk = state.VisibleAttack(1,s) ?? 0;
                    if (move.target < 0) return 700 + Power(atk);
                    int defender = move.target;
                    if (state.VisibleId(1,defender) == 0) return 350 + Power(atk);
                    int opposing = (state.EraDefending(defender) ? state.VisibleDefense(1,defender)
                        : state.VisibleAttack(1,defender)) ?? 0;
                    if (atk <= opposing && !state.MachineMustAttack()) return -1;
                    return 550 + Power(opposing);
                case Kind.Phase:
                    return (Phase)move.target == Phase.Battle ? 90 : 50;
                case Kind.NextTurn: return 50;
                case Kind.Review: return 0;
                default: return int.MinValue;
            }
        }

        static int Power(int value) => Math.Min(100, Math.Max(0, value / 50));

        bool UsedThisTurn(Move candidate)
        {
            for (int i = Save.moves.Count-1; i >= 0; i--)
            {
                var previous = Save.moves[i];
                if (previous.kind == Kind.NextTurn) break;
                if (previous.kind == candidate.kind && previous.slot == candidate.slot &&
                    previous.abilityIndex == candidate.abilityIndex) return true;
            }
            return false;
        }
    }
}
