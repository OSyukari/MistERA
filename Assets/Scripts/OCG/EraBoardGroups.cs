using System;
using System.Collections.Generic;
using System.IO;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // Zero selects the actual copies at resolution, before its optional
        // destruction prompt. Never expose its deck search on a negated link.
        private int[] boardPartners;

        partial void ChooseBoardPartners(ref int first, ref int second)
        {
            if (boardPartners == null) return;
            first = boardPartners[0];
            second = boardPartners[1];
        }

        private bool BoardPairReady(Link link)
        {
            if (link.step != 0 || !(link.ability.steps[0] is StrikerAction { kind: StrikerKind.Pair }) ||
                link.activationNegated || link.effectNegated) return false;
            if (StillHere(link.source, link.sourceVersion)
                ? HasChange(link.source, Change.Silence) || ColumnMuted(link.source)
                : link.ability.continuous) return false;
            return CanPair(link.player);
        }

        internal bool BoardZeroReady => !Finished && !PendingChoice && chain.Count != 0 &&
            BoardPairReady(chain[chain.Count - 1]);

        // A dedicated journal entry closes the response window and transfers
        // the private search to the link owner, who need not be the turn player.
        internal void ResolveBoardTop()
        {
            if (!BoardZeroReady) throw new InvalidDataException("No pending Zero search.");
            resolving = true;
            PendingChoice = true;
        }

        private bool BoardPartner(int player, int slot, int id) =>
            cards[slot].card.id == id && Controller(slot) == player &&
            (Zone(slot) == CardZone.Deck || Zone(slot) == CardZone.Graveyard) &&
            SpecialCandidate(player, slot);

        internal bool BoardGroupVisible(int player, int slot)
        {
            if (Finished || !PendingChoice || PendingOpening || chain.Count == 0 || !Has(slot) || Zone(slot) != CardZone.Deck)
                return false;
            var link = chain[chain.Count - 1];
            return link.player == player && BoardPairReady(link) &&
                (BoardPartner(player, slot, 26077387) || BoardPartner(player, slot, 37351133));
        }

        private bool RebuildPair(Link link) => link.step == 0 && cards[link.source].card.id == 59651 &&
            link.ability.id == "Rebuild";

        // Each array represents a complete legal selection. Keep physically
        // distinct copies separate even when their ids and names are equal.
        internal IEnumerable<int[]> BoardGroups()
        {
            if (Finished || !PendingChoice || PendingOpening || chain.Count == 0) yield break;
            var link = chain[chain.Count - 1];
            int player = link.player;
            if (BoardPairReady(link))
            {
                for (int i = 0; i < Count; i++)
                    if (BoardPartner(player, i, 26077387))
                        for (int j = 0; j < Count; j++)
                            if (BoardPartner(player, j, 37351133)) yield return new[] { i, j };
                yield break;
            }

            var action = link.ability.steps[link.step];
            bool twins = link.step == 0 && link.ability.pairedSummon;
            bool goblins = RebuildPair(link);
            int min = 1, max;
            if (twins || goblins)
            {
                int free = 5;
                foreach (var c in cards)
                    if (c.zone == CardZone.Monster && c.player == player && c.position < 5) free--;
                max = Math.Min(2, free);
                if (goblins) min = 2;
            }
            else if (action is StrikerAction { kind: StrikerKind.Bounce }) max = link.bounces;
            else if (action is SilenceGroupAction) max = EquippedRating(link.source);
            else if (PendingDropletCount > 1) min = max = PendingDropletCount;
            else if (action is RuleAction { kind: RuleKind.Verre }) max = Count;
            else yield break;

            var picks = new List<int>();
            CollectChoices(player, picks);
            if (action is RuleAction { kind: RuleKind.Verre })
            {
                foreach (var group in VerreGroups(player, picks)) yield return group;
                yield break;
            }

            // A response may have removed a required Goblin or occupied its
            // zone. The effect then finishes without reviving a single card.
            max = Math.Min(max, picks.Count);
            if (goblins && max < min)
            {
                yield return Array.Empty<int>();
                yield break;
            }
            var selection = new List<int>(max);
            foreach (var group in Search(0)) yield return group;

            IEnumerable<int[]> Search(int start)
            {
                if (selection.Count >= max) yield break;
                for (int i = start; i < picks.Count; i++)
                {
                    if (twins && selection.Count == 1)
                    {
                        var next = link;
                        next.firstPick = selection[0];
                        if (!ChoiceAllowed(next, (CardAction)link.ability.steps[1], picks[i])) continue;
                    }
                    selection.Add(picks[i]);
                    if (selection.Count >= min) yield return selection.ToArray();
                    foreach (var group in Search(i + 1)) yield return group;
                    selection.RemoveAt(selection.Count - 1);
                }
            }
        }

        internal void ResolveBoardGroup(int[] group)
        {
            // Revalidate the full set before applying any member, including
            // during replay. Use the player's order for the placement prompts.
            bool matched = false;
            if (group != null)
                foreach (var legal in BoardGroups())
                {
                    if (legal.Length != group.Length || !Array.TrueForAll(legal, s => Array.IndexOf(group, s) >= 0))
                        continue;
                    matched = true;
                    break;
                }
            if (!matched) throw new InvalidDataException("Illegal duel card group.");
            int index = chain.Count - 1;
            var link = chain[index];
            if (BoardPairReady(link))
            {
                boardPartners = group;
                try { ResolveTop(); }
                finally { boardPartners = null; }
                return;
            }

            if (RebuildPair(link))
            {
                if (group.Length == 0)
                {
                    link.step = link.ability.steps.Count;
                    chain[index] = link;
                    ResolveTop();
                    return;
                }
                // ResolveTop ends the batch when this link finishes, just as
                // it does for Trouble Sunny. Watchers see one summon event.
                BeginSummonGroup();
                link.grouped = true;
                chain[index] = link;
            }
            else if (!link.ability.pairedSummon &&
                !(link.ability.steps[link.step] is StrikerAction { kind: StrikerKind.Bounce }))
            {
                ResolveTop(materials: group);
                return;
            }

            foreach (int slot in group)
                if (ResolveTop(slot, true)) return;
            // Selecting less than the maximum declines the optional remainder
            // of this same link without advancing any earlier link.
            if (chain.Count == index + 1 && PendingChoice && MaySkip) ResolveTop(accept: false);
        }
    }
}
