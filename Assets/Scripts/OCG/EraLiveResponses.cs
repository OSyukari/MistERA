#if UNITY_5_3_OR_NEWER
using System.Collections.Generic;
using System.Linq;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class EraDuelHost
    {
        internal sealed partial class OpponentTurnPlanner
        {
            // The seat answering a live prompt need not be the turn player.
            // Keep the current chain and attack, without projecting an End Phase.
            OpponentTurnPlanner(DuelState sample, int viewer)
            {
                start = sample;
                player = viewer;
                phased = true;
            }

            internal static Move SelectLive(DuelState sample, int viewer, List<Move> legal,
                System.Text.StringBuilder trace = null, System.Threading.CancellationToken token = default)
            {
                var planner = new OpponentTurnPlanner(sample, viewer);
                return planner.LiveDecision(legal, trace, token);
            }

#if UNITY_EDITOR
            internal static void CheckLiveResponses(CardsDB deck)
            {
                var s = new DuelState(deck);
                s.BeginPhase(Phase.Main, true);
                int ki = s.Add(9205574, 1, CardZone.Monster);
                int lil = s.Add(36609519, 1, CardZone.Monster);
                int sunny = s.Add(93672138, 1, CardZone.ExtraDeck);
                s.Add(14558128, 1, CardZone.Deck);
                if (!s.TrySummon(1, sunny, new[] { ki, lil }))
                    throw new System.IO.InvalidDataException("Could not prepare live response test.");
                s.BeginPhase(Phase.Main, true);
                int hidden = s.Add(70368879, 0, CardZone.Hand);
                int target = s.Add(60764609, 0, CardZone.Monster);
                var sample = s.CalculatorSampleFor(1);
                var choices = new List<Activation>();
                sample.CollectActivations(1, choices);
                var pass = new Move(Kind.Review);
                var legal = new List<Move> { pass };
                foreach (var offer in choices)
                    if (offer.source == sunny) legal.Add(new Move(offer, sample.EraCard(sunny).abilities[offer.abilityIndex].id));
                var move = SelectLive(sample, 1, legal);
                var trace = new System.Text.StringBuilder();
                var traced = SelectLive(sample, 1, legal, trace);
                if (!move.MatchesOffer(traced) || !trace.ToString().Contains("Selected response " + DescribeDecisionMove(sample, move)) ||
                    !trace.ToString().Contains("Candidate " + DescribeDecisionMove(sample, pass)))
                    throw new System.IO.InvalidDataException("Live response trace must include the selected move and pass alternative.");
                if (move.kind != Kind.Activate || move.slot != sunny || move.ability != "pair" ||
                    sample.VisibleId(0, hidden) != 0 || sample.VisibleId(1, sunny) != 93672138 ||
                    sample.Zone(target) != CardZone.Monster || sample.Count != s.Count ||
                    SelectLive(sample, 1, new List<Move> { pass }).kind != Kind.Review)
                    throw new System.IO.InvalidDataException("Live response failed to find a legal Twin follow-up or changed the source.");
            }
#endif

            Move LiveDecision(List<Move> legal, System.Text.StringBuilder trace, System.Threading.CancellationToken token)
            {
                var root = new Node { state = start };
                var candidates = LiveOffers(root).Where(m => legal.Exists(m.MatchesOffer)).Take(32).ToList();
                Move answer = default;
                int remaining = 0;
                Node candidate = null, runnerUp = null;
                trace?.AppendLine("Live responses in search order. Higher scores win from left to right (survive, win, disruption units, LP, damage dealt, negative depth).");
                foreach (var first in candidates)
                {
                    token.ThrowIfCancellationRequested();
                    // Reserve a share for each competing activation or group.
                    remaining = System.Math.Min(96, 512 / candidates.Count);
                    var previous = best;
                    candidate = null;
                    Explore(root, first, first);
                    if (trace == null) continue;
                    trace.Append("Candidate ").Append(DescribeDecisionMove(start, first)).Append("  ")
                        .AppendLine(candidate == null ? "no scored continuation" : Score(candidate).ToString());
                    // Compare the winner with the strongest different first move.
                    if (best != previous) runnerUp = previous;
                    else if (candidate != null && (runnerUp == null || Score(candidate).CompareTo(Score(runnerUp)) > 0))
                        runnerUp = candidate;
                }
                if (trace != null)
                {
                    if (best == null) trace.AppendLine("No scored response. Use fallback.");
                    else trace.Append("Selected response ").Append(DescribeDecisionMove(start, answer))
                        .Append("  Decided by ").AppendLine(Reason());
                }
                return answer;

                string Reason()
                {
                    if (runnerUp == null) return "only scored response";
                    var a = Score(best);
                    var b = Score(runnerUp);
                    if (a.survive != b.survive) return "survival";
                    if (a.win != b.win) return "winning";
                    if (a.units != b.units) return "disruption units";
                    if (a.life != b.life) return "remaining LP";
                    if (a.damage != b.damage) return "damage dealt";
                    if (a.depth != b.depth) return "shorter continuation";
                    return "search order (tied scores)";
                }

                void Explore(Node n, Move move, Move first)
                {
                    token.ThrowIfCancellationRequested();
                    if (--remaining < 0 || n.depth >= 24) return;
                    var s = n.state;
                    if (move.kind == Kind.Review)
                    {
                        if (s.ChainCount > 0) move = new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady };
                        else if (s.EraBattle) move = new Move(Kind.Damage);
                        else
                        {
                            Compare(n, first);
                            return;
                        }
                    }
                    var child = Apply(n, new Command(move), null);
                    if (child == null) return;
                    var after = child.state;
                    // Human choices end the projection. Reconsider the actual
                    // result at the next prompt, including any newly public cards.
                    if (after.Finished || after.PendingChoice && after.ChoosingPlayer != player)
                    {
                        Compare(child, first);
                        return;
                    }
                    foreach (var next in LiveOffers(child))
                    {
                        Explore(child, next, first);
                        if (remaining <= 0) break;
                    }
                }

                void Compare(Node n, Move first)
                {
                    if (trace != null && (candidate == null || Score(n).CompareTo(Score(candidate)) > 0))
                        candidate = n;
                    if (best != null && Score(n).CompareTo(Score(best)) <= 0) return;
                    best = n;
                    answer = first;
                }

                (bool survive, bool win, double units, int life, int damage, int depth) Score(Node n)
                {
                    var s = n.state;
                    return (s.Life(player) > 0, s.Life(1-player) == 0, n.units,
                        s.Life(player), n.damage, -n.depth);
                }
            }

            IEnumerable<Move> LiveOffers(Node n)
            {
                var s = n.state;
                if (s.PendingChoice)
                {
                    foreach (var pick in Picks(s)) yield return pick;
                    yield break;
                }
                if (n.resolving)
                {
                    yield return new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady };
                    yield break;
                }
                var offers = new List<Activation>();
                s.CollectOffers(1-player, offers, 0, s.Count, true);
                if (offers.Count > 0) yield break;
                s.CollectActivations(player, offers);
                DuelAbility Effect(Activation a) => s.EraCard(a.source).abilities[a.abilityIndex];
                bool forced = offers.Exists(a => Effect(a).mandatory);
                if (!forced) yield return new Move(Kind.Review);
                bool ownLink = s.ChainCount > 0 && s.ResponseLink(s.ChainCount-1).player == player;
                foreach (var a in offers.OrderByDescending(a => Effect(a).timing == Timing.Trigger)
                    .ThenByDescending(a => Effect(a).timing == Timing.Response)
                    .ThenByDescending(a => Priority(s, a.target)))
                {
                    var effect = Effect(a);
                    if (forced && !effect.mandatory) continue;
                    if (ownLink && !effect.mandatory && effect.timing != Timing.Trigger) continue;
                    yield return new Move(a, effect.id);
                }
            }
        }
    }
}
#endif
