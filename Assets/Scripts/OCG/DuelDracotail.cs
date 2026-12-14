using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum DracotailKind { None, Bounce, Sting }

    [Serializable]
    public sealed class DracotailAction : DuelAction
    {
        public DracotailKind kind;

        internal override void Validate(DuelAbility a, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            if (kind == DracotailKind.None || a.target == null || a.cost != null || a.steps[0] != this)
                throw new JsonSerializationException("Invalid Dracotail action " + a.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveDracotail(kind, source);
    }

    public sealed partial class DuelState
    {
        private bool PanPresent(int source, Occurrence e, List<Occurrence> window)
        {
            if (e.kind != DuelEvent.Destroyed || e.battle || e.from != CardZone.Monster || e.wasSet ||
                cards[source].movedAt >= e.stamp) return false;
            // A group is recorded one move at a time. Pan must already have
            // been in the GY before the destruction group, even if moved first.
            for (int i = 0; i < window.Count; i++)
                if (window[i].batch == e.batch && window[i].slot == source) return false;
            return true;
        }

        private bool DracotailSent(List<Occurrence> window, int source, out Occurrence found)
        {
            found = default;
            if (!SpecialCandidate(Controller(source), source)) return false;
            // A chain can contain several unrelated groups sent to the GY. Only
            // count a group if this copy was already there when the group began.
            int count = 0, batch = -1;
            bool present = false;
            for (int i = 0; i < window.Count; i++)
            {
                var e = window[i];
                if (e.to != CardZone.Graveyard) continue;
                if (e.batch != batch)
                {
                    batch = e.batch;
                    count = 0;
                    present = cards[source].movedAt < e.stamp;
                }
                if (!present || !cards[e.slot].card.type.Contains("Monster") || ++count < 2) continue;
                found = e;
                return true;
            }
            return false;
        }

        private bool ShaurusShuffle(int source, DuelAbility a)
            => cards[source].card.id == 42125140 && a.id == "shuffle";

        private bool ShaurusCandidate(CardQuery query, int player, int source, int slot)
            => Matches(query, player, source, slot, true) && CanMove(slot, CardZone.Deck, MoveReason.Move);

        private bool ShaurusType(int first, int second, int field)
        {
            // On the field a monster may be treated as an Equip Spell,
            // Continuous Spell or Continuous Trap instead of its printed type.
            int type = Zone(field) == CardZone.Monster ? 1 :
                cards[field].continuousTrap ? 4 :
                cards[field].continuousSpell || IsEquip(field) ? 2 : OriginalType(field);
            return (type & (OriginalType(first) | OriginalType(second))) != 0;
        }

        private void CollectShaurus(int player, int source, int index, DuelAbility a, List<Activation> result)
        {
            var grave = new List<int>();
            var field = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                if (ShaurusCandidate(a.target, player, source, i)) grave.Add(i);
                else if (ShaurusCandidate(a.secondTarget, player, source, i)) field.Add(i);
            }
            for (int i = 0; i < grave.Count; i++)
                for (int j = i + 1; j < grave.Count; j++)
                    foreach (int slot in field)
                        if (ShaurusType(grave[i], grave[j], slot))
                            result.Add(new Activation(source, index, -1, -1, 0,
                                targets: new[] { grave[i], grave[j], slot }));
        }

        private bool ShaurusTargets(int player, int source, DuelAbility a, IReadOnlyList<int> group,
            out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (group == null || group.Count != 3 || group[0] == group[1] ||
                !ShaurusCandidate(a.target, player, source, group[0]) ||
                !ShaurusCandidate(a.target, player, source, group[1]) ||
                !ShaurusCandidate(a.secondTarget, player, source, group[2]) ||
                !ShaurusType(group[0], group[1], group[2])) return false;
            selected = new[] { group[0], group[1], group[2] };
            versions = new[] { cards[group[0]].revision, cards[group[1]].revision, cards[group[2]].revision };
            return true;
        }

        private bool ResolveShaurus(Link link)
        {
            // A response that removed even one target prevents the entire return.
            for (int i = 0; i < link.targets.Length; i++)
            {
                int slot = link.targets[i];
                if (!StillHere(slot, link.versions[i]) || ImmuneToActivation(slot, link.source) ||
                    !CanMove(slot, CardZone.Deck, MoveReason.Move)) return false;
            }
            int shuffle = 0;
            foreach (int slot in link.targets)
                if (Move(slot, CardZone.Deck, MoveReason.Move) && Zone(slot) == CardZone.Deck)
                    shuffle |= 1 << Owner(slot);
            for (int player = 0; player < 2; player++)
                if ((shuffle & (1 << player)) != 0) Shuffle(player);
            return true;
        }

        private bool DracotailTarget(int player, int source, DuelAbility a, bool sting, int slot)
            => Matches(a.target, player, source, slot, true) && (sting
                ? CanMove(slot, CardZone.Banished, MoveReason.Banish)
                : CanMove(slot, CardZone.Hand, MoveReason.Move));

        private void CollectDracotail(int player, int source, int index, DuelAbility a, List<Activation> result)
        {
            bool sting = ((DracotailAction)a.steps[0]).kind == DracotailKind.Sting;
            int limit = sting ? 2 : cards[source].handMaterials;
            if (limit < 1) return;
            var group = new int[Math.Min(limit, Count)];
            Collect(0, 0);

            void Collect(int start, int count)
            {
                for (int i = start; i < Count; i++)
                {
                    if (!DracotailTarget(player, source, a, sting, i)) continue;
                    if (sting && count > 0 && SameStingType(i, group[0])) continue;
                    group[count] = i;
                    if (count == 0) result.Add(new Activation(source, index, -1, i, 0));
                    else
                    {
                        var targets = new int[count + 1];
                        Array.Copy(group, targets, targets.Length);
                        result.Add(new Activation(source, index, -1, -1, 0, targets: targets));
                    }
                    if (count + 1 < group.Length) Collect(i + 1, count + 1);
                }
            }
        }

        private bool SameStingType(int left, int right) =>
            cards[left].card.type.Contains("Monster") == cards[right].card.type.Contains("Monster");

        private bool DracotailTargets(int player, int source, DuelAbility a, ref int target,
            ref int secondTarget, IReadOnlyList<int> targets, out int[] selected, out int[] versions)
        {
            selected = versions = null;
            bool sting = ((DracotailAction)a.steps[0]).kind == DracotailKind.Sting;
            int limit = sting ? 2 : cards[source].handMaterials;
            if (targets != null && (target != -1 || secondTarget != -1)) return false;
            int count = targets?.Count ?? (secondTarget == -1 ? 1 : 2);
            if (count < 1 || count > limit || count > Count) return false;
            if (count > 1)
            {
                selected = new int[count];
                versions = new int[count];
            }
            for (int i = 0; i < count; i++)
            {
                int slot = targets != null ? targets[i] : i == 0 ? target : secondTarget;
                if (!DracotailTarget(player, source, a, sting, slot)) return false;
                for (int j = 0; j < i; j++)
                    if (slot == selected[j] || sting && SameStingType(slot, selected[j])) return false;
                if (count == 1) target = slot;
                else
                {
                    selected[i] = slot;
                    versions[i] = cards[slot].revision;
                }
            }
            if (count > 1) target = selected[0];
            secondTarget = -1;
            return true;
        }

        internal bool ResolveDracotail(DracotailKind kind, int source)
        {
            var link = chain[chain.Count - 1];
            bool moved = false;
            for (int i = 0; i < (link.targets?.Length ?? 1); i++)
            {
                int slot = link.targets == null ? link.target : link.targets[i];
                int version = link.versions == null ? link.targetVersion : link.versions[i];
                if (!StillHere(slot, version)) continue;
                moved |= kind == DracotailKind.Sting
                    ? Move(slot, CardZone.Banished, MoveReason.Banish)
                    : Move(slot, CardZone.Hand, MoveReason.Move);
            }
            return moved;
        }
    }
}
