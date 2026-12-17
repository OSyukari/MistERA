using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private struct Scheduled
        {
            internal int turn, player, source, summoned, summonedVersion;
            internal Phase phase;
            internal List<DuelAction> steps;
        }

        // Steps waiting for a later phase of the turn after the one that scheduled them.
        private readonly List<Scheduled> scheduled = new List<Scheduled>();
        // Per-turn uses of abilities whose uses depend on the summoned material.
        private readonly List<(int player, int card, string ability)> materialUses =
            new List<(int, int, string)>();
        private int spellActivatedTurn;
        private bool runningScheduled;
        // Maintenance costs already handled this turn, by slot and revision (SetCountLimit(1) per copy).
        private readonly List<(int slot, int revision)> maintained = new List<(int, int)>();
        private int maintainedTurn;
        private bool runningMaintenance;

        private void CopySchedule(DuelState other)
        {
            scheduled.AddRange(other.scheduled);
            maintained.AddRange(other.maintained);
            maintainedTurn = other.maintainedTurn;
            materialUses.AddRange(other.materialUses);
            spellActivatedTurn = other.spellActivatedTurn;
            attributeChangePresent = other.attributeChangePresent;
            nameChangePresent = other.nameChangePresent;
        }

        private bool SpellActivatedThisTurn => spellActivatedTurn == Turn;

        private void NoteSpellActivated() => spellActivatedTurn = Turn;

        private int MaterialUseCount(int player, int card, string ability)
        {
            int count = 0;
            for (int i = 0; i < materialUses.Count; i++)
                if (materialUses[i].player == player && materialUses[i].card == card && materialUses[i].ability == ability) count++;
            return count;
        }

        private void NoteMaterialUse(int player, int card, string ability) =>
            materialUses.Add((player, card, ability));

        internal bool Schedule(ScheduleAction action, int player, int source)
        {
            int summoned = -1, version = -1;
            foreach (var step in action.steps)
                if (step is CardAction { use: Use.Summoned })
                {
                    var link = chain[chain.Count - 1];
                    summoned = link.summoned; version = link.summonedVersion;
                    if (summoned < 0) return false;
                }
            scheduled.Add(new Scheduled { turn = Turn, player = player, source = source, phase = action.phase,
                steps = action.steps, summoned = summoned, summonedVersion = version });
            return true;
        }

        // The original ATK of the resolving link's chosen or targeted card, read after a destruction step.
        internal int TargetOriginalAttack()
        {
            var link = chain[chain.Count - 1];
            int slot = link.firstPick >= 0 ? link.firstPick : link.target;
            return Has(slot) ? Math.Max(0, cards[slot].originalAttack) : 0;
        }

        // Each due entry resolves as its own chain link so that triggers see an effect.
        // A choice stops the loop until the pending link has resolved.
        private void RunScheduled()
        {
            if (runningScheduled) return;
            runningScheduled = true;
            try
            {
                for (int i = 0; i < scheduled.Count && chain.Count == 0 && !Finished; )
                {
                    var entry = scheduled[i];
                    if (entry.phase != CurrentPhase || Turn <= entry.turn) { i++; continue; }
                    bool follows = false;
                    foreach (var step in entry.steps) follows |= step is CardAction { use: Use.Summoned };
                    if (follows && (!StillHere(entry.summoned, entry.summonedVersion) || Zone(entry.summoned) != CardZone.Monster) ||
                        !Has(entry.source))
                    { scheduled.RemoveAt(i); continue; }
                    scheduled.RemoveAt(i);
                    chain.Add(new Link {
                        ability = new DuelAbility { id = "scheduled", from = CardZone.Graveyard, timing = Timing.Fast,
                            steps = entry.steps },
                        player = entry.player, source = entry.source, sourceVersion = cards[entry.source].revision,
                        summoned = entry.summoned, summonedVersion = entry.summonedVersion,
                        target = -1, targetVersion = -1, secondTarget = -1, secondVersion = -1, eventCard = -1, eventVersion = -1,
                        firstPick = -1 });
                    if (chain.Count == 1) triggerWindow.Clear();
                    resolving = true;
                    ResolveTop();
                    i = 0;
                }
            }
            finally { runningScheduled = false; }
        }

        // EVENT_PHASE continuous maintenance ("during each of your Standby Phases, ... or destroy this card"):
        // each face-up monster of the turn player resolves its maintenance steps once, without a chain.
        // A step that needs a choice pauses like any resolution; the next resolution end resumes the rest.
        private void RunMaintenance()
        {
            if (runningMaintenance || CurrentPhase != Phase.Standby && CurrentPhase != Phase.End) return;
            runningMaintenance = true;
            try
            {
                if (maintainedTurn != Turn) { maintained.Clear(); maintainedTurn = Turn; }
                for (int i = 0; i < Count && chain.Count == 0 && !Finished; i++)
                {
                    var upkeep = cards[i].card.maintenance;
                    int revision = cards[i].revision;
                    if (upkeep == null || upkeep.phase != CurrentPhase || Zone(i) != CardZone.Monster || !cards[i].up ||
                        Controller(i) != ActivePlayer || maintained.Contains((i, revision))) continue;
                    maintained.Add((i, revision));
                    chain.Add(new Link {
                        ability = upkeep, player = ActivePlayer, source = i, sourceVersion = revision,
                        target = -1, targetVersion = -1, secondTarget = -1, secondVersion = -1, eventCard = -1, eventVersion = -1,
                        firstPick = -1 });
                    if (chain.Count == 1) triggerWindow.Clear();
                    resolving = true;
                    ResolveTop();
                }
            }
            finally { runningMaintenance = false; }
        }
    }
}
