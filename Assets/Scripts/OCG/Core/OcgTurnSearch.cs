using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MistEra.Duels.Ocg
{
    // A planned sequence of bot replies. Each reply is tied to the exact prompt it answers; execution stops (and the
    // bot plans again) as soon as the real duel shows a different prompt, e.g. after an opponent response.
    public sealed class OcgTurnPlan
    {
        public readonly List<byte[]> Prompts = new List<byte[]>();
        public readonly List<OcgReply> Replies = new List<OcgReply>();
        public double Score;
        public int Nodes;
        public long Milliseconds;
    }

    // Medium bot (P4): plans the rest of the turn with OcgBeamSearch and plays the best line.
    public sealed class OcgTurnSearch
    {
        public int Width = 16;
        public int MaxDepth = 60;
        public int NodeBudget = 6000;
        public int MaxPromptsPerStep = 300;
        public int MaxVariants = 4;            // card sets (materials, costs) tried per action
        public bool UseDisruptionProbe = true;
        public int ProbeShortlist = 16;
        public IReadOnlyList<OcgGoal> Goals;

        public OcgTurnPlan Search(OcgDuelSave state, IList<uint> announceCodes, long timeLimitMs)
        {
            var clock = Stopwatch.StartNew();
            using (var search = OcgBeamSearch.Open(state, announceCodes))
            {
                if (search == null) return null;
                search.Width = Width;
                search.MaxDepth = MaxDepth;
                search.NodeBudget = NodeBudget;
                search.MaxPromptsPerStep = MaxPromptsPerStep;
                search.MaxVariants = MaxVariants;
                search.Goals = Goals;
                search.Run(clock, timeLimitMs);
                var best = search.Best;
                if (best == null) return null;

                // Re-rank the top distinct endboards using the opponent-turn disruption probe.
                // Only when planning from the Main Phase (never on mid-chain / Battle / SelectCard replans).
                var prompt = new OcgPrompt();
                prompt.Parse(search.Root.Prompt, 0);
                if (UseDisruptionProbe && prompt.Kind == OcgPromptKind.IdleCommand && search.Boards.Count > 1 && Math.Abs(best.Score) < 1e6)
                {
                    var ranked = search.Boards;
                    ranked.Sort((a, b) => b.Score.CompareTo(a.Score));
                    OcgBeamSearch.Line probed = null;
                    for (int i = 0; i < ranked.Count && i < ProbeShortlist && clock.ElapsedMilliseconds <= timeLimitMs; i++)
                        if (search.Probe(ranked[i], 120) != null && (probed == null || ranked[i].Score > probed.Score)) probed = ranked[i];
                    if (probed != null) best = probed;
                }
                best = search.StrongerBattle(best) ?? best;

                var plan = new OcgTurnPlan { Score = best.Score, Nodes = search.Nodes };
                foreach (var step in OcgBeamSearch.Path(best)) { plan.Prompts.Add(step.Prompt); plan.Replies.Add(step.Reply); }
                plan.Milliseconds = clock.ElapsedMilliseconds;
                return plan.Replies.Count > 0 ? plan : null;
            }
        }
    }
}
