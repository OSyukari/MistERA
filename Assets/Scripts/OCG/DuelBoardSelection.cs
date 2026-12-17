using System;
using System.Collections.Generic;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    // One card command within one BoardOptions snapshot. Keep the original move
    // indices: the engine has already decided which combinations and roles are legal.
    public sealed class DuelBoardSelection
    {
        readonly IReadOnlyList<Move> moves;
        readonly List<int> group = new List<int>();
        readonly List<int> selected = new List<int>();
        readonly List<int> eligible = new List<int>();
        readonly List<int> candidates = new List<int>();
        readonly List<int> matches = new List<int>();
        readonly List<int> picks = new List<int>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly bool implicitSelfCost;
        enum Stage { Combined, Cost, Targets, FirstTarget, SecondTarget }
        Stage stage;
        readonly Stage targetStage;
        readonly bool interchangeable;
        readonly FusionPool fusionPool;

        public bool HasNextStage => stage == Stage.FirstTarget ||
            stage == Stage.Cost && targetStage != Stage.Combined;
        public string StageLabel => stage == Stage.Cost ? "cost" :
            stage == Stage.SecondTarget ? "second target" :
            stage == Stage.Combined ? null : "target";

        // Eligible contains additional slots. Selected is in click order and
        // remains clickable for deselection. Neither exposes identities or art.
        public IReadOnlyList<int> Eligible => eligible;
        public IReadOnlyList<int> Selected => selected;
        public IReadOnlyList<int> Candidates => candidates;
        public IReadOnlyList<int> Matches => matches;
        public int Minimum { get; private set; }
        public int Maximum { get; private set; }

        static bool SameAction(Move a, Move b)
        {
            if (a.kind != b.kind || a.slot != b.slot) return false;
            switch (a.kind)
            {
                case Kind.Activate:
                    return a.abilityIndex == b.abilityIndex && a.ability == b.ability;
                case Kind.Attack:
                case Kind.Protect:
                    // A direct attack and cancelling protection are separate buttons.
                    return (a.target < 0) == (b.target < 0);
                default:
                    return true;
            }
        }

        // Prompt-only rows and phase controls do not belong in card menus.
        public static List<int> Groups(IReadOnlyList<Move> moves, int source)
        {
            var groups = new List<int>();
            if (source < 0) return groups;
            for (int i = 0; i < moves.Count; i++)
            {
                var move = moves[i];
                // SummonDefense remains a replay and planner command. The board
                // chooses position only after the destination is selected.
                if (move.slot != source || move.kind == Kind.Invalid || move.kind == Kind.SummonDefense) continue;
                bool known = false;
                foreach (int index in groups)
                    if (SameAction(move, moves[index])) { known = true; break; }
                if (!known) groups.Add(i);
            }
            return groups;
        }

        public DuelBoardSelection(IReadOnlyList<Move> moves, int index, bool staged = false)
        {
            this.moves = moves ?? throw new ArgumentNullException(nameof(moves));
            var action = moves[index];
            fusionPool = action.fusionPool;
            bool pendingGroup = action.kind == Kind.Accept && action.materials?.Length > 0;
            if (action.slot < 0 && !pendingGroup || action.kind == Kind.Invalid)
                throw new ArgumentException("Expected a card command.", nameof(index));

            implicitSelfCost = action.kind == Kind.Activate;
            bool hasCost = false, hasTargets = false;
            for (int i = 0; i < moves.Count; i++)
            {
                var move = moves[i];
                if (!SameAction(action, move) || action.slot < 0 && !(move.materials?.Length > 0)) continue;
                group.Add(i);
                hasCost |= move.materials != null ? move.materials.Length > 0 : move.cost >= 0;
                hasTargets |= move.targets != null ? move.targets.Length > 0 : move.target >= 0;
                // A mandatory discard of the source is implicit. If the source
                // can be paid instead of another card it must remain selectable.
                if (move.materials != null || move.cost != move.slot) implicitSelfCost = false;
            }
            if (staged && (action.kind == Kind.Activate || action.kind == Kind.Attack && action.materials != null))
            {
                if (hasTargets)
                {
                    targetStage = action.kind == Kind.Activate && OrderedTargets(action) ? Stage.FirstTarget : Stage.Targets;
                    // Both permutations of these pairs describe the same group.
                    // The player assigns Albion's sides separately at resolution.
                    interchangeable = action.boardCardId == 38811586 || action.boardCardId == 5800323;
                }
                stage = hasCost && !implicitSelfCost ? Stage.Cost : targetStage;
            }
            Refresh();
        }

        // Separate target instructions constrain the next prompt. A second
        // scalar slot alone is not evidence of two prompts (e.g. Poplar).
        static bool OrderedTargets(Move move)
        {
            if (move.boardCardId == 42125140 && move.targets?.Length == 3) return true;
            if (move.targets != null || move.secondTarget < 0) return false;
            switch (move.boardCardId)
            {
                case 84271823: // Puzzlomino
                case 60764609: // Fiendsmith Engraver
                case 29301450: // S:P Little Knight
                case 60465049: // Psychic End Punisher
                case 78397661: // Ecclesia and the Dark Dragon
                case 25072579: // Amatsu
                    return true;
                default: return false;
            }
        }

        // Keep original move indices. No cost is paid until the final choice
        // commits, so cancelling the command also cancels all earlier steps.
        public bool Advance()
        {
            if (!HasNextStage || matches.Count == 0) return false;
            group.Clear();
            group.AddRange(matches);
            stage = stage == Stage.Cost ? targetStage : Stage.SecondTarget;
            Clear();
            return true;
        }

        public bool Toggle(int slot)
        {
            if (!selected.Remove(slot))
            {
                if (!seen.Contains(slot)) return false;
                selected.Add(slot);
            }
            Refresh();
            return true;
        }

        public void Clear()
        {
            selected.Clear();
            Refresh();
        }

        // Commit the chosen slots, never the example pair used by automated callers.
        public Move SelectedMove(int index)
        {
            if (!matches.Contains(index)) throw new InvalidOperationException("Incomplete board selection.");
            var move = moves[index];
            if (fusionPool != null || move.kind == Kind.Accept && move.slot < 0 &&
                move.materials?.Length > 1 && selected.Count == move.materials.Length)
                move.materials = selected.ToArray();
            return move;
        }

        void Add(int slot)
        {
            if (slot >= 0 && !picks.Contains(slot)) picks.Add(slot);
        }

        void Collect(Move move)
        {
            picks.Clear();
            bool includeCost = stage == Stage.Combined || stage == Stage.Cost;
            if (includeCost && move.materials != null)
                foreach (int slot in move.materials) Add(slot);
            switch (move.kind)
            {
                case Kind.Activate:
                    // Mirror EraDuelHost.Apply: grouped payments and targets
                    // replace the scalar fields, which can alias the first slot.
                    if (includeCost && move.materials == null && !implicitSelfCost) Add(move.cost);
                    if (stage == Stage.Cost) break;
                    if (move.targets != null)
                    {
                        // Shaurus first selects its graveyard pair together,
                        // then a face-up field card matching either type.
                        if (stage == Stage.FirstTarget) { Add(move.targets[0]); Add(move.targets[1]); }
                        else if (stage == Stage.SecondTarget) Add(move.targets[2]);
                        else foreach (int slot in move.targets) Add(slot);
                    }
                    else
                    {
                        if (stage != Stage.SecondTarget) Add(move.target);
                        if (stage != Stage.FirstTarget) Add(move.secondTarget);
                    }
                    break;
                case Kind.Attack:
                case Kind.Protect:
                    if (stage != Stage.Cost) Add(move.target);
                    break;
            }
        }

        void Refresh()
        {
            candidates.Clear();
            matches.Clear();
            eligible.Clear();
            seen.Clear();
            if (fusionPool != null)
            {
                Minimum = 2;
                Maximum = fusionPool.Maximum;
                candidates.Add(group[0]);
                if (fusionPool.Fits(selected)) matches.Add(group[0]);
                foreach (int slot in fusionPool.options)
                    if (!selected.Contains(slot) && fusionPool.Fits(selected, slot) && seen.Add(slot))
                        eligible.Add(slot);
                return;
            }
            Minimum = int.MaxValue;
            Maximum = 0;
            foreach (int index in group)
            {
                Collect(moves[index]);
                bool compatible = true;
                foreach (int slot in selected)
                    if (!picks.Contains(slot)) { compatible = false; break; }
                if (!compatible) continue;

                candidates.Add(index);
                Minimum = Math.Min(Minimum, picks.Count);
                Maximum = Math.Max(Maximum, picks.Count);
                // Keep every exact match for role disambiguation. In particular,
                // (cost A, target B) and (cost B, target A) are different moves.
                if (picks.Count == selected.Count) matches.Add(index);
                else foreach (int slot in picks)
                    if (!selected.Contains(slot) && seen.Add(slot)) eligible.Add(slot);
            }
            if (interchangeable && stage == Stage.Targets && selected.Count == 2 && matches.Count > 1)
            {
                for (int i = 0; i < matches.Count; i++)
                {
                    int index = matches[i];
                    if (moves[index].target != selected[0] || moves[index].secondTarget != selected[1]) continue;
                    matches.Clear();
                    matches.Add(index);
                    break;
                }
            }
        }
    }
}
