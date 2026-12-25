using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MistEra.Duels.Ocg
{
    // Beam search over one player's own decisions for the rest of the turn. Shared by the Medium bot (OcgTurnSearch)
    // and the combo calculator (OcgComboCalculator).
    // Runs on a private copy of the duel rebuilt from a save, so it can run on a worker thread. Each line ends at a
    // prompt with at least two options worth weighing; trivial prompts are answered on the way (and recorded), the
    // opponent passes optional chains, Stage.Ask answers its bot default. The best `Width` non-terminal lines of each
    // depth are expanded further; duplicate board + prompt states are merged.
    // Material and other multi-card choices are part of the action that asks for them: one action gives one line per
    // set tried, so the beam compares finished actions and never half-made selections.
    public sealed class OcgBeamSearch : IDisposable
    {
        public int Width = 16;
        public int MaxDepth = 60;
        public int NodeBudget = 6000;
        public int MaxPromptsPerStep = 300;
        public int MaxVariants = 4;            // card sets tried per action; 1 = only the cheapest materials
        public int MaxVariantsKept = 3;         // of those, how many may enter the next depth
        public IReadOnlyList<OcgGoal> Goals;

        public struct Step
        {
            public byte[] Prompt;
            public OcgReply Reply;
            public int Turn, Phase;
        }

        // One action after its parent line, and the position it leads to.
        public sealed class Line
        {
            public Line Parent;
            public int RootOption = -1;         // index into RootOptions
            public List<Step> Steps;            // replies from Parent's position to this one
            public byte[] Prompt;               // null when terminal
            public double HintAccum;            // penalties of hints to avoid; part of the score
            public ulong[] HintsMet;            // hints followed so far: search priority only (OcgGoalEvaluator.MeetHints)
            public double Score;
            public OcgScoreBreakdown Breakdown;
            public OcgGoalEvaluation Goal;
            public ulong BoardFp;
            public ulong BoardKey;              // same cards on the field and in hand
            public bool Terminal;              // the turn or the duel is over
            internal List<OcgReply> Options;    // answers to Prompt worth trying
            internal List<uint> Drawn;          // cards drawn on the way here, null if none
            internal bool BeforeBattle;        // free to act in Main Phase 1, the battle still to come
            internal int Damage;               // dealt so far plus what the board can still deal, up to a constant
            internal int Undrawn;             // cards left in both decks
            internal bool Guided;           // kept for the hints it follows
            internal ulong Pending;            // replies since the last settled position
            internal OcgDuel.State State;       // only while the line is in the frontier (the root keeps its own)
        }

        public sealed class RootOption
        {
            public OcgReply Reply;
            public double ImmediateScore = double.MinValue, BestScore = double.MinValue;
            public OcgScoreBreakdown BestBreakdown;
        }

        public Line Root { get; private set; }
        Line Peak;                                                      // most damage on the board before the battle

        // The board to play up to before attacking, when the combo can put clearly more damage on it than `plan` deals.
        // One search rarely sees a whole combo, its battle and Main Phase 2: from there the rest is planned afresh.
        // Null when the plan already attacks at the right time (or wins, or gains more by battling early).
        public Line StrongerBattle(Line plan)
        {
            const int MuchDamage = 1000;
            if (Peak == null || plan.Score >= 1e6) return null;
            if (Peak.Damage < Math.Max(plan.Damage, Root.Damage) + MuchDamage) return null;
            // What Main Phase 2 can still make of that board, with its battle damage already dealt. A board that got its
            // damage by spending what the plan is built on leads nowhere from there.
            double after = Peak.Score;
            foreach (var board in Boards)
                if (ComesFrom(board, Peak.BoardKey))
                    after = Math.Max(after, board.Score - board.Breakdown.DisruptionBonus + Math.Max(0, Peak.Damage - board.Damage) * OcgPlanner.DamageValue);
            return after >= plan.Score - plan.Breakdown.DisruptionBonus ? Peak : null;
        }

        static bool ComesFrom(Line line, ulong boardKey)
        {
            for (var n = line; n != null; n = n.Parent)
                if (n.BoardKey == boardKey) return true;
            return false;
        }

        public Line Best { get; private set; }                        // highest score, first found on ties
        public readonly List<Line> Boards = new List<Line>();           // best line per distinct board
        public readonly List<RootOption> RootOptions = new List<RootOption>();
        public int Nodes { get; private set; }
        public bool Truncated { get; private set; }
        public OcgDuel Duel => host.Duel;
        public int Me { get; private set; }

        enum Stop { Dead, Choice, Done }

        struct Variant
        {
            public OcgDuel.State State;
            public byte[] Prompt;               // null: the action itself
            public OcgReply Reply;
            public List<Step> Steps;
            public int Rank;                    // distance from the cheapest choice at every prompt so far
            public ulong Picked;                // cards picked so far, in any order
            public List<uint> Drawn;
        }

        readonly OcgDuelHost host;
        readonly IList<uint> announceCodes;
        readonly int turn;
        readonly bool ownTurn;
        bool buildUp;                           // searching Main Phase 1 only
        bool nothingToHit;                    // our turn, and the opponent has no cards on the field
        // What the disruption probe pays for one removal: saving it is worth as much as using it.
        const double ReserveValue = OcgDisruptionProbe.RemoveWeight * OcgDisruptionProbe.DisruptionScoreScale;
        readonly OcgBoard board = new OcgBoard();
        readonly OcgPrompt prompt = new OcgPrompt();
        readonly OcgPrompt preview = new OcgPrompt();
        readonly OcgPrompt battle = new OcgPrompt();
        readonly HashSet<ulong> seen = new HashSet<ulong>();
        readonly Dictionary<ulong, int> boardIndex = new Dictionary<ulong, int>();
        List<uint> drawn;                       // by the line being played; replaced, never changed in place
        List<OcgReply> asking;                  // options of the prompt Play last stopped at
        readonly List<OcgReply> choices =new List<OcgReply>();
        readonly List<Variant> variants = new List<Variant>();
        readonly List<OcgDuel.State> variantStates = new List<OcgDuel.State>();
        readonly HashSet<ulong> variantKeys = new HashSet<ulong>();

        OcgBeamSearch(OcgDuelHost host, IList<uint> announceCodes)
        {
            this.host = host;
            this.announceCodes = announceCodes;
            Me = host.Prompt.Player;
            turn = host.Duel.Turn;
            ownTurn = host.Duel.TurnPlayer == Me;
        }

        // Null when the save cannot be rebuilt or has no prompt to search from.
        public static OcgBeamSearch Open(OcgDuelSave state, IList<uint> announceCodes, bool maskHidden = true)
        {
            var host = OcgDuelHost.Restore(state);
            if (host.RestoreFailed || !host.HasPrompt) { host.Dispose(); return null; }
            // Fog of war: the copy only holds what the player can know.
            if (maskHidden) host.Duel.MaskHidden(host.Prompt.Player, state.seed ^ (uint)(state.replies.Count * 2654435761u));
            return new OcgBeamSearch(host, announceCodes);
        }

        public void Dispose() => host.Dispose();

        public void Run(Stopwatch clock, long timeLimitMs)
        {
            Root = new Line { Prompt = (byte[])host.PromptBytes.Clone(), Steps = new List<Step>(), State = Duel.SaveState() };
            prompt.Parse(Root.Prompt, 0);
            Root.Options = Options(prompt);
            board.Read(Duel);
            nothingToHit = ownTurn;
            foreach (var c in board.Players[1 - Me].MZone) nothingToHit &= c == null;
            foreach (var c in board.Players[1 - Me].SZone) nothingToHit &= c == null;
            Evaluate(Root);
            // With a battle ahead, first see how strong the board can get before it (StrongerBattle).
            if (Root.BeforeBattle)
            {
                buildUp = true;
                Pass(Width, true, clock, timeLimitMs / 3);
                buildUp = Truncated = false;
            }
            // Small positions run out of lines long before the budget: look again, twice as wide. Results add up.
            for (int width = Width; ; width *= 2)
            {
                Pass(width, width == Width, clock, timeLimitMs);
                if (Truncated || Nodes * 3 > NodeBudget || clock.ElapsedMilliseconds * 3 > timeLimitMs || width >= Width * 8) break;
                if (Best != null && Best.Score >= 1e6) break;
            }
        }

        void Pass(int width, bool first, Stopwatch clock, long timeLimitMs)
        {
            seen.Clear();
            seen.Add(Root.BoardFp ^ Hash(Root.Prompt));
            var frontier = new List<Line> { Root };
            var children = new List<(Line line, int action, double rank)>();
            var kept = new Dictionary<int, int>();
            var lines = new List<Line>();
            Line unsettled = null;
            bool hinted = false;
            if (Goals != null)
                for (int g = 0; g < Goals.Count; g++) hinted |= Goals[g] != null && Goals[g].Active;
            Root.Guided = hinted;
            if (first) Root.HintsMet = OcgGoalEvaluator.HintsOnBoard(board, Me, Goals);     // Evaluate(Root) has read the board

            for (int depth = 0; depth < MaxDepth && frontier.Count > 0; depth++)
            {
                children.Clear();
                int action = 0;
                foreach (var node in frontier)
                {
                    prompt.Parse(node.Prompt, 0);
                    var options = node.Options;
                    if (options.Count == 0) OcgPlanner.CardSetOptions(prompt, Goals, announceCodes, options, Math.Max(1, MaxVariants));
                    if (options.Count == 0) options.Add(OcgSimpleBot.Choose(prompt, 0, 0, announceCodes));
                    // Hints are what the board cannot do without: a guided line that is asked for a choice and has a
                    // hinted answer tries nothing else. Main actions stay open, since their order can vary.
                    bool narrow = false;
                    if (node.Guided && prompt.Kind != OcgPromptKind.IdleCommand && prompt.Kind != OcgPromptKind.BattleCommand)
                        for (int i = 0; i < options.Count && !narrow; i++)
                            narrow = !ReferenceEquals(OcgGoalEvaluator.MeetHints(prompt, options[i], Goals, node.HintsMet, out _, out _), node.HintsMet);
                    for (int i = 0; i < options.Count; i++, action++)
                    {
                        if (Nodes >= (buildUp ? NodeBudget / 3 : NodeBudget) || clock.ElapsedMilliseconds > timeLimitMs) { Truncated = true; break; }
                        if (buildUp && prompt.Kind == OcgPromptKind.IdleCommand && (options[i].Value & 0xffff) >= 6)
                        {
                            if (depth == 0 && RootOptions.Count <= i) RootOptions.Add(new RootOption { Reply = options[i] });
                            continue;       // battle or end of the turn
                        }
                        var hints = OcgGoalEvaluator.MeetHints(prompt, options[i], Goals, node.HintsMet, out double penalty, out bool early);
                        if (depth == 0 && RootOptions.Count <= i) RootOptions.Add(new RootOption { Reply = options[i] });
                        if ((narrow && ReferenceEquals(hints, node.HintsMet)) || (early && node.Guided && depth > 0)) continue;
                        if (UsesDrawn(prompt, options[i], node.Drawn)) penalty += LuckyDrawPenalty;
                        double hintAccum = node.HintAccum + penalty;
                        double bias = (depth < 3 ? OcgPlanner.SearchExpansionBias(prompt, options[i]) : 0.0);
                        Expand(node, options[i], depth == 0 ? i : node.RootOption, hints, hintAccum, clock, timeLimitMs, lines);
                        foreach (var line in lines)
                        {
                            if (depth == 0) RootOptions[i].ImmediateScore = Math.Max(RootOptions[i].ImmediateScore, line.Score);
                            // Until an effect resolves, its targets and choices show nowhere on the board or in the next
                            // prompt: without them all targets would pass for the same position.
                            line.Pending = Settled(line) ? 0 : ReplyKey(node.Pending, line.Steps);
                            if (!seen.Add(line.BoardFp ^ line.Pending ^ (line.Prompt != null ? Hash(line.Prompt) : 0x9e3779b97f4a7c15UL))) continue;
                            if (!line.Terminal) children.Add((line, action, line.Score - line.Breakdown.HandTraps - line.Breakdown.Reserve + bias));  // a combo may have to spend them
                            // In the middle of a chain costs are paid and gains are pending: not a result to plan for.
                            if (!Settled(line))
                            {
                                if (unsettled == null || line.Score > unsettled.Score) unsettled = line;
                                continue;
                            }
                            Improve(line);
                            if (line.BeforeBattle && (Peak == null || line.Damage > Peak.Damage || (line.Damage == Peak.Damage && line.Score > Peak.Score))) Peak = line;
                            if (Best == null || line.Score > Best.Score) Best = line;
                            if (!boardIndex.TryGetValue(line.BoardKey, out int index))
                            {
                                boardIndex[line.BoardKey] = Boards.Count;
                                Boards.Add(line);
                            }
                            else if (line.Score > Boards[index].Score) Boards[index] = line;
                        }
                    }
                    if (Truncated) break;
                }
                if (Truncated || children.Count == 0) break;

                var next = new List<Line>();
                kept.Clear();
                // When there is a battle to plan for, a third of the beam goes to the lines with the most damage, dealt or
                // on the board. They decide when to attack: the combo runs up to its strongest point first, and the
                // attackers are turned into something else in Main Phase 2.
                int lane = width / 2, taken = 0;
                if (ownTurn && turn > 1)
                {
                    lane = width / 3;
                    children.Sort((a, b) => a.line.Damage != b.line.Damage ? b.line.Damage.CompareTo(a.line.Damage) : b.rank.CompareTo(a.rank));
                    Keep(children, next, kept, lane, false);
                    taken = next.Count;
                }
                // With hints, half of the beam goes to the lines that follow them furthest. The rest is picked by board
                // alone, for hands the hints do not fit and lines the opponent has broken.
                if (hinted)
                {
                    // Hints first, board second: a combo spends its monsters long before it pays off.
                    children.Sort((a, b) =>
                    {
                        int met = OcgGoalEvaluator.HintProgress(b.line.HintsMet).CompareTo(OcgGoalEvaluator.HintProgress(a.line.HintsMet));
                        return met != 0 ? met : b.rank.CompareTo(a.rank);
                    });
                    Keep(children, next, kept, taken + lane, true);
                }
                else if (ownTurn)
                {
                    // Without hints the same half goes to the lines that have brought the most cards out of the decks:
                    // whatever the combo is, it keeps doing that, while its board only pays off at the end.
                    children.Sort((a, b) => a.line.Undrawn != b.line.Undrawn ? a.line.Undrawn.CompareTo(b.line.Undrawn) : b.rank.CompareTo(a.rank));
                    Keep(children, next, kept, taken + lane, false);
                }
                children.Sort((a, b) => b.rank.CompareTo(a.rank));
                Keep(children, next, kept, width, false);
                // Old frontier states are no longer needed (Reach replays from the nearest state left).
                foreach (var node in frontier)
                {
                    if (node == Root) continue;
                    Duel.FreeState(node.State);
                    node.State = null;
                }
                frontier = next;
            }
            // Nothing settled within the budget: better an unfinished line than none.
            if (Best == null && unsettled != null)
            {
                Best = unsettled;
                Boards.Add(unsettled);
                Improve(unsettled);
            }
        }

        // The copy we search on draws from a deck in random order. A plan may draw, but one that goes on to play the very
        // card it drew only works by luck.
        const double LuckyDrawPenalty = -70;

        static bool UsesDrawn(OcgPrompt p, OcgReply reply, List<uint> drawn)
        {
            if (drawn == null || reply.IsBytes || reply.Value < 0) return false;
            OcgCardRef card;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int index = reply.Value >> 16;
                switch (reply.Value & 0xffff)
                {
                    case 0: card = p.Summonable[index]; break;
                    case 1: card = p.SpSummonable[index]; break;
                    case 3: card = p.MSettable[index]; break;
                    case 4: card = p.SSettable[index]; break;
                    case 5: card = p.Activatable[index].Card; break;
                    default: return false;
                }
            }
            else if (p.Kind == OcgPromptKind.SelectChain) card = p.Activatable[reply.Value].Card;
            else return false;
            return card.Location == OcgLocation.Hand && drawn.Contains(card.Code);
        }

        // The first turn has no battle: the better side of a monster is enough, trying both doubles every line.
        List<OcgReply> Options(OcgPrompt p)
        {
            var options = OcgPlanner.Options(p, 0);
            if (p.Kind == OcgPromptKind.SelectChain) DropIdleHandTraps(p, options);
            if (turn != 1 || p.Kind != OcgPromptKind.SelectPosition || options.Count < 2) return options;
            int up = OcgPosition.FaceUpAttack | OcgPosition.FaceUpDefense;
            if ((p.Mask & up) != up || !OcgLibrary.TryGetCard(p.Card.Code, out var card)) return options;
            options.Clear();
            options.Add(p.Position(card.def > card.atk ? OcgPosition.FaceUpDefense : OcgPosition.FaceUpAttack));
            return options;
        }

        // Hand traps are for the opponent: in our own turn, with nothing of theirs in the chain, using one only throws it
        // away (or negates our own card). Effects that Special Summon something stay, they are part of combos.
        void DropIdleHandTraps(OcgPrompt p, List<OcgReply> options)
        {
            if (Duel.TurnPlayer != Me) return;
            bool read = false;
            for (int i = options.Count - 1; i >= 0; i--)
            {
                int index = options[i].Value;
                if (index < 0 || p.Activatable[index].Forced || p.Activatable[index].Card.Location != OcgLocation.Hand) continue;
                if (!OcgInspection.Option(Duel, index, Me, out var effect)) continue;
                if ((effect.Type & (0x100 | 0x400)) == 0 || (effect.Category & 0x200) != 0) continue;    // quick; Special Summon
                if (!read)
                {
                    board.Read(Duel);
                    read = true;
                    foreach (var link in board.Chain) if (link.Controller != Me) return;
                }
                options.RemoveAt(i);
            }
        }

        void Keep(List<(Line line, int action, double rank)> children, List<Line> next, Dictionary<int, int> kept, int width, bool guided)
        {
            for (int i = 0; i < children.Count && next.Count < width; i++)
            {
                var (line, from, _) = children[i];
                if (line.State != null || (guided && line.HintsMet == null)) continue;
                kept.TryGetValue(from, out int siblings);
                if (siblings >= MaxVariantsKept || !Reach(line)) continue;
                kept[from] = siblings + 1;
                line.State = Duel.SaveState();
                line.Guided = guided;
                next.Add(line);
            }
        }

        bool Settled(Line line)
        {
            if (line.Terminal) return true;
            byte id = line.Prompt[0];
            return id == OcgMsg.SelectIdleCmd || id == OcgMsg.SelectBattleCmd;
        }

        // Records the line's score for the root option it started with.
        public void Improve(Line line)
        {
            if (line.RootOption < 0) return;
            var root = RootOptions[line.RootOption];
            if (line.Score <= root.BestScore) return;
            root.BestScore = line.Score;
            root.BestBreakdown = line.Breakdown;
        }

        // Plays the opponent's next turn against the line's board and adds what its disruptions are worth to the score.
        // Null when there is nothing to probe (the duel is decided).
        public OcgDisruptionReport Probe(Line line, int maxSteps)
        {
            if (Math.Abs(line.Score) >= 1e6 || !Reach(line)) return null;
            var report = OcgDisruptionProbe.Evaluate(Duel, Me, line.Prompt, announceCodes, maxSteps);
            line.Score += report.ScoreBonus;
            line.Breakdown.DisruptionBonus = report.ScoreBonus;
            line.Breakdown.EffectiveDisruption = report.EffectiveDisruption;
            line.Breakdown.DisruptionSources = report.DistinctSources;
            line.Breakdown.Total = line.Score;
            return report;
        }

        // Brings the duel to the line's position, replaying from the nearest saved state (the core is deterministic).
        public bool Reach(Line line)
        {
            if (line.State != null) { Duel.LoadState(line.State); return true; }
            if (!Reach(line.Parent)) return false;
            return Play(line.Steps[0].Prompt, line.Steps[0].Reply, null, line.Steps, false, out _, out _, out _) == Stop.Done;
        }

        // Every reply from the root to the line's position.
        public static List<Step> Path(Line line)
        {
            var legs = new List<Line>();
            for (var n = line; n.Parent != null; n = n.Parent) legs.Add(n);
            var steps = new List<Step>();
            for (int i = legs.Count - 1; i >= 0; i--) steps.AddRange(legs[i].Steps);
            return steps;
        }

        // Plays one option of `node` to the next real decision: one line per card set tried, cheapest sets first.
        void Expand(Line node, OcgReply option, int rootOption, ulong[] hints, double hintAccum, Stopwatch clock, long timeLimitMs, List<Line> lines)
        {
            lines.Clear();
            variants.Clear();
            variantKeys.Clear();
            variants.Add(new Variant { State = node.State, Reply = option, Steps = new List<Step>() });
            int tried = 0;
            while (variants.Count > 0 && tried < MaxVariants)
            {
                if (tried > 0 && (Nodes >= NodeBudget || clock.ElapsedMilliseconds > timeLimitMs)) break;
                int pick = 0;
                for (int i = 1; i < variants.Count; i++) if (variants[i].Rank < variants[pick].Rank) pick = i;
                var v = variants[pick];
                variants.RemoveAt(pick);
                Duel.LoadState(v.State);
                var asked = v.Prompt ?? node.Prompt;
                bool isChoice = v.Prompt != null;
                drawn = isChoice ? v.Drawn : node.Drawn;
                while (true)
                {
                    var stop = Play(asked, v.Reply, v.Steps, null, isChoice, out var last, out bool terminal, out double decided);
                    if (stop == Stop.Choice)
                    {
                        // `choices` holds the alternatives, cheapest first. The same cards picked in another order
                        // lead to the same place.
                        if (!variantKeys.Add((ChoiceKey(preview) + v.Picked * 31) ^ (ulong)v.Steps.Count)) break;
                        var state = Duel.SaveState();
                        variantStates.Add(state);
                        for (int i = 1; i < choices.Count; i++)
                            variants.Add(new Variant { State = state, Prompt = last, Reply = choices[i], Steps = new List<Step>(v.Steps), Rank = v.Rank + i,
                                Picked = v.Picked + PickKey(preview, choices[i]), Drawn = drawn });
                        v.Picked += PickKey(preview, choices[0]);
                        v.Reply = choices[0];
                        asked = last;
                        isChoice = true;
                        continue;
                    }
                    Nodes++;
                    tried++;
                    if (stop == Stop.Dead) break;
                    var met = hints;
                    double wasted = OcgGoalEvaluator.MeetMaterials(v.Steps, Goals, preview, ref met, out bool wrong);
                    if (wrong && node.Guided) break;
                    var line = new Line { Parent = node, RootOption = rootOption, Steps = v.Steps, Prompt = last, Options = terminal ? null : asking,
                        Drawn = drawn, HintsMet = met, HintAccum = hintAccum + wasted, Terminal = terminal };
                    if (decided != 0.0)
                    {
                        line.Score = decided;
                        line.Breakdown = new OcgScoreBreakdown { Total = decided, WinLoss = decided };
                        line.BoardFp = line.BoardKey = decided > 0 ? 1UL : 2UL;
                    }
                    else Evaluate(line);
                    lines.Add(line);
                    break;
                }
            }
            for (int i = 0; i < variantStates.Count; i++) Duel.FreeState(variantStates[i]);
            variantStates.Clear();
        }

        void Evaluate(Line line)
        {
            int attackers = -1;
            bool inBattle = !line.Terminal && ownTurn && Duel.Phase >= 0x8 && Duel.Phase <= 0x80;
            if (inBattle && line.Prompt[0] == OcgMsg.SelectBattleCmd)
            {
                attackers = 0;
                battle.Parse(line.Prompt, 0);
                foreach (var a in battle.Attackers) attackers |= 1 << a.Card.Sequence;
            }
            line.Breakdown = OcgPlanner.EvaluateBoard(Duel, Me, board, Goals, line.HintAccum, out line.Goal, ownTurn, attackers);
            if (inBattle && attackers < 0 && line.Parent != null && line.Breakdown.WinLoss == 0.0)
            {
                // In the middle of an attack: what could be dealt before it.
                line.Breakdown.Battle = line.Parent.Breakdown.Battle;
                line.Breakdown.Damage = line.Parent.Breakdown.Damage;
                line.Breakdown.Total += line.Breakdown.Battle;
            }
            line.Damage = line.Breakdown.Damage - board.Players[1 - Me].LP;
            line.BeforeBattle = ownTurn && turn > 1 && !line.Terminal && Duel.Phase == 0x4 && line.Prompt[0] == OcgMsg.SelectIdleCmd;
            if (nothingToHit && line.Breakdown.WinLoss == 0.0)
            {
                // Judged by what is left in the Extra Deck, so using such a card up as material costs the same.
                var extra = board.Players[Me].Extra;
                for (int i = 0; i < extra.Count; i++)
                    if (OcgThreat.StrikesOnArrival(Duel, Me, extra[i], i)) line.Breakdown.Reserve += ReserveValue;
                line.Breakdown.Total += line.Breakdown.Reserve;
            }
            line.Score = line.Breakdown.Total;
            line.BoardFp = board.Fingerprint();
            line.BoardKey = UnorderedKey();
            line.Undrawn = board.Players[Me].DeckCount + board.Players[Me].ExtraCount;
        }

        // Boards with the same cards on the field and in hand are one result, whatever their columns or Graveyards:
        // otherwise the shortlist for the disruption probe fills up with copies of the same board.
        ulong UnorderedKey()
        {
            ulong key = 0;
            for (int p = 0; p < 2; p++)
            {
                var side = board.Players[p];
                ulong sum = 0;
                foreach (var c in side.MZone) if (c != null) sum += CardKey(c);
                foreach (var c in side.SZone) if (c != null) sum += CardKey(c);
                foreach (var c in side.Hand) sum += CardKey(c);
                key = (key ^ sum) * 1099511628211UL;
            }
            return key;
        }

        static ulong CardKey(OcgCardInfo c)
        {
            return Mix(new OcgCardRef { Code = c.Code, Controller = (byte)(c.FaceUp ? 1 : 0), Location = c.Location, Sequence = (byte)c.Overlay.Count });
        }

        // Answers `asked` with the reply and plays on until the player faces a real decision, the turn changes, or the
        // duel ends. Own replies are appended to `steps`, except those the core rejected.
        // With `script`, the player's replies are taken from it instead and play stops when it runs out.
        Stop Play(byte[] asked, OcgReply reply, List<Step> steps, List<Step> script, bool retryable,
            out byte[] last, out bool terminal, out double decided)
        {
            var duel = Duel;
            terminal = false;
            decided = 0.0;
            int scripted = 1;
            steps?.Add(new Step { Prompt = asked, Reply = reply, Turn = duel.Turn, Phase = duel.Phase });
            duel.Respond(reply);
            last = retryable ? asked : null;
            bool mine = true;
            int retries = 0;
            for (int count = 0; count < MaxPromptsPerStep; count++)
            {
                duel.Process();
                byte[] b = duel.Buffer;
                bool hasPrompt = false;
                int o = 0;
                while (o < duel.Length)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) return Stop.Dead;
                    byte id = b[o];
                    if (id == OcgMsg.Win)
                    {
                        int winner = b[o + 1];
                        last = null;
                        terminal = true;
                        if (winner <= 1) decided = winner == Me ? 1e7 : -1e7;
                        return Stop.Done;
                    }
                    if (id == OcgMsg.Draw && b[o + 1] == Me && ownTurn)
                    {
                        drawn = drawn == null ? new List<uint>() : new List<uint>(drawn);
                        for (int i = 0; i < b[o + 2]; i++) drawn.Add(BitConverter.ToUInt32(b, o + 3 + i * 4) & 0x7fffffff);
                    }
                    if (id == OcgMsg.Retry)
                    {
                        hasPrompt = true;
                        retries++;
                        if (mine && steps != null && steps.Count > 0) steps.RemoveAt(steps.Count - 1);
                    }
                    else if (OcgMsg.IsPrompt(id))
                    {
                        last = new byte[len];
                        Array.Copy(b, o, last, 0, len);
                        hasPrompt = true;
                        retries = 0;
                    }
                    o += len;
                }
                if (duel.Ended || (hasPrompt && last != null && duel.Turn != turn))
                {
                    last = null;
                    terminal = true;
                    return Stop.Done;
                }
                if (!hasPrompt) continue;
                if (last == null || retries > 50) return Stop.Dead;      // the option itself was rejected
                preview.Parse(last, 0);
                mine = preview.Player == Me;
                OcgReply r;
                if (mine && script != null)
                {
                    if (scripted >= script.Count) return Stop.Done;
                    r = script[scripted++].Reply;
                }
                else if (mine)
                {
                    var options = Options(preview);
                    if (retries == 0)
                    {
                        if (options.Count >= 2) { asking = options; return Stop.Done; }
                        if (options.Count == 0 && MaxVariants > 1)
                        {
                            OcgPlanner.CardSetOptions(preview, Goals, announceCodes, choices, MaxVariants);
                            if (choices.Count >= 2) return Stop.Choice;
                        }
                    }
                    r = options.Count == 1 && retries == 0 ? options[0] : OcgPlanner.ChooseSmartFallback(preview, retries, 0, announceCodes, Goals);
                    steps?.Add(new Step { Prompt = last, Reply = r, Turn = duel.Turn, Phase = duel.Phase });
                }
                else if (preview.Kind == OcgPromptKind.StageAsk) r = preview.Choose(preview.BotDefault);
                else if (preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) r = preview.Pass();
                // The opponent ends their turn with what they have. Playing it out at random would throw their cards
                // away and make every response look unnecessary.
                else if (preview.Kind == OcgPromptKind.IdleCommand || preview.Kind == OcgPromptKind.BattleCommand)
                    r = OcgSimpleBot.Passive(preview, retries, announceCodes);
                else r = OcgSimpleBot.Choose(preview, retries, 0, announceCodes);
                duel.Respond(r);
            }
            return Stop.Dead;
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }

        // Identifies a selection prompt regardless of the order cards are listed or were picked in.
        static ulong ChoiceKey(OcgPrompt p)
        {
            ulong open = 0, picked = 0;
            foreach (var c in p.Cards) open += Mix(c.Card);
            foreach (var c in p.Selected) picked += Mix(c.Card);
            return (open * 31 + picked) * 31 + (ulong)((int)p.Kind * 65536 + p.Min * 256 + p.Max);
        }

        static ulong PickKey(OcgPrompt p, OcgReply reply)
        {
            if (!reply.IsBytes) return 0;
            int must = p.Kind == OcgPromptKind.SelectSum ? p.Selected.Count : 0;
            ulong key = 0;
            for (int i = 1 + must; i < reply.Bytes.Length; i++)
                if (reply.Bytes[i] < p.Cards.Count) key += Mix(p.Cards[reply.Bytes[i]].Card);
            return key;
        }

        static ulong ReplyKey(ulong key, List<Step> steps)
        {
            foreach (var step in steps)
            {
                key = (key ^ (step.Reply.IsBytes ? Hash(step.Reply.Bytes) : (ulong)(uint)step.Reply.Value + 1)) * 1099511628211UL;
                key ^= key >> 29;
            }
            return key;
        }

        static ulong Mix(OcgCardRef c)
        {
            ulong h = ((ulong)c.Code << 32) | (uint)(c.Controller | (c.Location << 8) | (c.Sequence << 16));
            h = (h ^ (h >> 31)) * 0x9e3779b97f4a7c15UL;
            return h ^ (h >> 29);
        }

        static ulong Hash(byte[] bytes)
        {
            ulong h = 14695981039346656037UL;
            foreach (byte x in bytes) { h ^= x; h *= 1099511628211UL; }
            return h;
        }
    }
}
