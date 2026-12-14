using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum StrikerKind
    {
        None, Deploy, Linkage, Anchor, Shark, Recycle, Bounce, Link, Pair, Exile, Donate,
        EquipEnemy, DestroyOpponent, Rewrite, Recover
    }

    [Serializable]
    public sealed class StrikerAction : CardAction
    {
        public StrikerKind kind;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (kind == StrikerKind.None || kind == StrikerKind.Recycle && !ability.recyclePairs)
                throw new JsonSerializationException("Invalid Striker action " + ability.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveStriker(kind, player, slot, source);
    }

    public sealed partial class DuelState
    {
        private struct StrikerReturn
        {
            internal int slot, revision, player, end;
            internal bool banished, special;
        }
        private List<StrikerReturn> strikerReturns;

        private bool GraveContains(int player, int id)
        {
            foreach (var c in cards)
                if (c.player == player && c.zone == CardZone.Graveyard && c.card.id == id) return true;
            return false;
        }

        private int SpellCount(int player)
        {
            int count = 0;
            foreach (var c in cards)
                if (c.player == player && c.zone == CardZone.Graveyard && c.card.type == "Spell Card") count++;
            return count;
        }

        private int StrikerModifier(int slot, Change change)
        {
            if ((change != Change.Attack && change != Change.Defense) || Zone(slot) != CardZone.Monster) return 0;
            int delta = 0;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.zone != CardZone.Monster || !c.up) continue;
                if (c.card.id == 63288573 && i == slot && change == Change.Attack && !HasChange(i, Change.Silence))
                    delta += 100 * SpellCount(c.player);
                if (c.card.id == 90673288 && c.player != Controller(slot) && !HasChange(i, Change.Silence))
                    delta -= 100 * SpellCount(c.player);
            }
            return delta;
        }

        private int ExtraDestination(int player, IReadOnlyList<int> leaving = null)
            => Placement(player, true, true, leaving, 5) == 5 ? 5 : Placement(player, true, true, leaving, 6);

        private bool Deployable(int player, int slot)
            => Zone(slot) == CardZone.ExtraDeck && Controller(slot) == player &&
               cards[slot].card.tags?.Contains("DeployableAce") == true && CanSpecial(player, cards[slot].card, CardZone.ExtraDeck);

        private bool HasAceDestination(int player, int source)
        {
            for (int i = 0; i < Count; i++)
                if (Deployable(player, i))
                {
                    if (ExtraDestination(player) >= 0) return true;
                    for (int k = 0; k < Count; k++)
                        if (Controller(k) == player && MonsterPosition(k) >= 5 &&
                            (Zone(source) != CardZone.Monster || k == source) &&
                            ExtraDestination(player, new[] { k }) >= 0) return true;
                    return false;
                }
            return false;
        }

        private bool StrikerChoice(Link link, StrikerKind kind, int slot)
        {
            switch (kind)
            {
                case StrikerKind.Deploy:
                case StrikerKind.Linkage: return Deployable(link.player, slot) && ExtraDestination(link.player) >= 0;
                case StrikerKind.Link: return HasFusionGroup(link.player, slot, false, link: true);
                case StrikerKind.Bounce: return link.bounces > 0;
                case StrikerKind.Recover: return cards[slot].up;
                default: return true;
            }
        }

        private bool HasRecyclePair(int player, int source)
        {
            var a = cards[source].card.abilities;
            foreach (var ability in a)
                if (ability.recyclePairs)
                    return Exists(ability.target, player, source) && Exists(ability.secondTarget, player, source);
            return false;
        }

        // Single pairs and single costs already use the ordinary activation path.
        private void CollectGroups(int player, int source, int ability, DuelAbility a, List<Activation> result)
        {
            var first = new List<int>();
            var second = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                if (a.recyclePairs ? Matches(a.target, player, source, i, true) : CostAllowed(a, player, source, i))
                    first.Add(i);
                if (a.recyclePairs ? Matches(a.secondTarget, player, source, i, true) :
                    Matches(((TacticsAction)a.steps[0]).choice, player, source, i, false)) second.Add(i);
            }
            int max = Math.Min(first.Count, second.Count);
            if (max < 2) return;
            var group = new List<int>();
            for (int count = 2; count <= max; count++) Select(first, 0, count, true);

            void Select(List<int> pool, int start, int remaining, bool costsOrMonsters)
            {
                if (remaining == 0)
                {
                    if (costsOrMonsters && a.recyclePairs) Select(second, 0, group.Count, false);
                    else result.Add(a.recyclePairs ?
                        new Activation(source, ability, -1, -1, 0, targets: group.ToArray()) :
                        new Activation(source, ability, -1, -1, cards[group[0]].card.id, costs: group.ToArray()));
                    return;
                }
                for (int i = start; i <= pool.Count - remaining; i++)
                {
                    group.Add(pool[i]);
                    Select(pool, i + 1, remaining - 1, costsOrMonsters);
                    group.RemoveAt(group.Count - 1);
                }
            }
        }

        private bool RecycleTargets(int player, int source, IReadOnlyList<int> group, out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (group.Count < 2 || group.Count > Count || group.Count % 2 != 0) return false;
            int balance = 0;
            selected = new int[group.Count];
            versions = new int[group.Count];
            for (int i = 0; i < group.Count; i++)
            {
                int slot = group[i];
                if (!Has(slot) || Controller(slot) != player || Zone(slot) != CardZone.Graveyard) return false;
                for (int j = 0; j < i; j++) if (selected[j] == slot) return false;
                var c = cards[slot];
                if (c.card.tags?.Contains("Ace") == true) balance++;
                else if (c.card.tags?.Contains("Striker") == true && c.card.type == "Spell Card") balance--;
                else return false;
                selected[i] = slot;
                versions[i] = c.revision;
            }
            return balance == 0;
        }

        private int Recycle(ref Link link)
        {
            int count = 0;
            for (int i = 0; i < link.targets.Length; i++)
                if (StillHere(link.targets[i], link.versions[i]) &&
                    Move(link.targets[i], CardZone.Deck, MoveReason.Move)) count++;
            if (count > 0) Shuffle(link.player);
            return count;
        }

        private void ScheduleReturn(int slot, int player, int end, bool banished, bool special)
        {
            strikerReturns ??= new List<StrikerReturn>();
            strikerReturns.Add(new StrikerReturn { slot = slot, revision = cards[slot].revision,
                player = player, end = end, banished = banished, special = special });
        }

        private bool TransferMonster(int slot, int player)
        {
            int pos = Placement(player, false, false);
            if (pos < 0 || Zone(slot) != CardZone.Monster || Controller(slot) == player) return false;
            var c = cards[slot];
            c.player = player;
            c.position = pos;
            cards[slot] = c;
            ChooseArrival(slot, CardZone.Monster, MoveReason.Move, false);
            return true;
        }

        internal bool TakeUntilEnd(int slot, int player)
        {
            int previous = Controller(slot);
            if (!TransferMonster(slot, player)) return false;
            ScheduleReturn(slot, previous, Turn, false, false);
            return true;
        }

        private void ReturnStrikers(bool nextTurn)
        {
            if (strikerReturns == null || !nextTurn && CurrentPhase != Phase.End) return;
            int end = nextTurn ? Turn - 1 : Turn;
            for (int i = strikerReturns.Count - 1; i >= 0; i--)
            {
                var r = strikerReturns[i];
                if (r.end > end) continue;
                strikerReturns.RemoveAt(i);
                if (!StillHere(r.slot, r.revision) || Controller(r.slot) == r.player && !r.banished) continue;
                if (r.banished ? Move(r.slot, CardZone.Monster, MoveReason.Move, r.player) : TransferMonster(r.slot, r.player))
                {
                    if (!r.banished) continue;
                    var c = cards[r.slot];
                    c.special = r.special;
                    cards[r.slot] = c;
                }
                else Move(r.slot, CardZone.Graveyard, MoveReason.Move);
            }
        }

        private int Partner(int player, int id)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && cards[i].card.id == id &&
                    (Zone(i) == CardZone.Graveyard || Zone(i) == CardZone.Deck) && SpecialCandidate(player, i)) return i;
            return -1;
        }

        private bool CanPair(int player, int tribute = -1)
        {
            int free = Has(tribute) && (uint)MonsterPosition(tribute) < 5 ? 6 : 5;
            foreach (var c in cards)
                if (c.zone == CardZone.Monster && c.player == player && c.position < 5) free--;
            return free >= 2 && Partner(player, 26077387) >= 0 && Partner(player, 37351133) >= 0;
        }

        // Other hosts and older replays keep the original deterministic copies.
        partial void ChooseBoardPartners(ref int first, ref int second);

        internal bool ResolveStriker(StrikerKind kind, int player, int slot, int source)
        {
            var link = chain[chain.Count - 1];
            switch (kind)
            {
                case StrikerKind.Deploy:
                case StrikerKind.Linkage:
                    int pos = ExtraDestination(player);
                    if (pos < 0 || !Deployable(player, slot) ||
                        !Move(slot, CardZone.Monster, MoveReason.Summon, player, position: pos, byEffectFromExtra: true)) return false;
                    if (kind == StrikerKind.Deploy) return true;
                    bool light = false, dark = false;
                    foreach (var c in cards)
                        if (c.player == player && (c.zone == CardZone.Monster && c.up || c.zone == CardZone.Graveyard) &&
                            c.card.tags?.Contains("Ace") == true)
                        {
                            light |= c.card.attribute == CardAttribute.LIGHT;
                            dark |= c.card.attribute == CardAttribute.DARK;
                        }
                    if (light && dark) Modify(slot, source, new ModifyAction { change = Change.Attack,
                        amount = 1000, duration = Duration.UntilLeaves });
                    return true;
                case StrikerKind.Anchor:
                    return TakeUntilEnd(slot, player);
                case StrikerKind.Shark:
                    if (!SpecialCandidate(player, slot) || !Move(slot, CardZone.Monster, MoveReason.Summon, player)) return false;
                    var victim = cards[slot];
                    victim.attackBlockedRevision = victim.revision + 1;
                    cards[slot] = victim;
                    return true;
                case StrikerKind.Recover: return Move(slot, CardZone.Hand, MoveReason.Move);
                case StrikerKind.Bounce: return Move(slot, CardZone.Hand, MoveReason.Move);
                case StrikerKind.Pair:
                    if (!CanPair(player)) return false;
                    int raye = Partner(player, 26077387), roze = Partner(player, 37351133);
                    ChooseBoardPartners(ref raye, ref roze);
                    bool shuffle = Zone(raye) == CardZone.Deck || Zone(roze) == CardZone.Deck;
                    BeginSummonGroup();
                    bool both = Move(raye, CardZone.Monster, MoveReason.Summon) && Move(roze, CardZone.Monster, MoveReason.Summon);
                    EndSummonGroup();
                    if (shuffle) Shuffle(player);
                    return both;
                case StrikerKind.Exile:
                    var before = cards[slot];
                    if (!Move(slot, CardZone.Banished, MoveReason.Banish)) return false;
                    if (Zone(slot) == CardZone.Banished)
                        ScheduleReturn(slot, before.player, Turn + (ActivePlayer == player ? 1 :
                            CurrentPhase == Phase.End ? 2 : 0), true, before.special);
                    return true;
                case StrikerKind.Donate:
                    if (!StillHere(source, link.sourceVersion) || !SpecialCandidate(1 - player, source) ||
                        !Move(source, CardZone.Monster, MoveReason.Summon, 1 - player)) return false;
                    ScheduleReturn(source, player, Turn, false, false);
                    return true;
                case StrikerKind.EquipEnemy:
                    if (!StillHere(source, link.sourceVersion) || Zone(source) != CardZone.Monster ||
                        !cards[slot].up || !HasBackRowSpace(player) || !Move(slot, CardZone.BackRow, MoveReason.Move, player)) return false;
                    equipment.Add((slot, source));
                    return true;
                case StrikerKind.DestroyOpponent:
                    int enemy = source == attacking ? defending : attacking;
                    return StillHere(enemy, enemy == attacking ? attackRevision : defendRevision) &&
                        Move(enemy, CardZone.Graveyard, MoveReason.Destroy);
                case StrikerKind.Rewrite:
                    if (chain.Count < 2) return false;
                    var prior = chain[chain.Count - 2];
                    prior.ability = new DuelAbility { id = prior.ability.id, dispose = prior.ability.dispose,
                        steps = new List<DuelAction> { new ZoneAction { use = Use.Choose, reason = MoveReason.Destroy,
                            to = CardZone.Graveyard, choice = new CardQuery { zone = CardZone.Monster, side = Side.Opponent,
                                faceUp = true, filter = new CardFilter { tag = "Ace", type = "Link Monster" } } } } };
                    chain[chain.Count - 2] = prior;
                    return true;
                default: return false;
            }
        }
    }
}
