using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    public enum ElfnoteKind { None, Swap, BanishHand, Patron, Destination, Revive, Call,
        Chorozo, Declare, AttackLock, Terminus, Boost }

    [Serializable]
    public sealed class ElfnoteAction : CardAction
    {
        public ElfnoteKind kind;
        public int level;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            base.Validate(ability, data, index);
            if (kind == ElfnoteKind.None || (kind == ElfnoteKind.Patron) != (use == Use.Choose) ||
                kind == ElfnoteKind.Declare && (level < 1 || level > 8 || use != Use.EventCard) ||
                kind == ElfnoteKind.Patron && choice.zone != CardZone.Deck ||
                kind == ElfnoteKind.Destination && (!optional || !ifSuccess || ability.steps.Count != 2 ||
                    !(ability.steps[0] is ElfnoteAction { kind: ElfnoteKind.Patron })))
                throw new JsonSerializationException("Invalid Elfnote effect in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ApplyElfnote(kind, player, source, slot, level);
    }

    public sealed partial class DuelState
    {
        private const int WelcomeHome = 64491754, Rhapsodia = 24092792, Strelitzia = 42302563,
            ElfnotePatron = 12375297, Vidolium = 70488851, Pentestag = 72336818, Puzzlomino = 84271823;
        private int patronBoost, patronAttackOnly;

        public int Level(int slot)
        {
            var card = cards[slot].card;
            if (card.linkRating > 0 || card.recipe?.kind == MaterialKind.Xyz || card.level <= 0) return 0;
            int level = Zone(slot) == CardZone.Monster ? Math.Max(1, Value(slot, Change.Level, card.level)) : card.level;
            BlueArchiveLevelAdjust(slot, ref level);
            return level;
        }

        private bool HasSynchro(int player)
        {
            foreach (var c in cards)
                if (c.zone == CardZone.Monster && c.player == player && c.up &&
                    c.card.recipe?.kind == MaterialKind.Synchro) return true;
            return false;
        }

        private bool CenterEffect(int player, int id, CardZone zone = CardZone.BackRow)
        {
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player == player && c.zone == zone && c.card.id == id && ActiveEquipment(i)) return true;
            }
            return false;
        }

        private int CenterMonster(int player)
        {
            for (int i = 0; i < Count; i++)
                if (MonsterPosition(i) == 2 && Controller(i) == player) return i;
            return -1;
        }

        private bool CanSwap(int player, int source)
        {
            int position = MonsterPosition(source);
            return (uint)position < 5 && position != 2 && Controller(source) == player &&
                CenterMonster(player) >= 0;
        }

        private bool DifferentAttribute(int cost, int slot) => Has(cost) && Has(slot) &&
            cards[cost].card.attribute != cards[slot].card.attribute;

        // Medius chooses the card first. When both destinations are legal, accepting
        // summons it and declining adds that same card to hand.
        private bool ResolvePatron(Link link, bool summon, int position, bool? forcedDefense)
        {
            int slot = link.firstPick;
            bool moved = summon ? CallElfnote(link.player, slot, position, false, forcedDefense) :
                Move(slot, CardZone.Hand, MoveReason.Move) && Reveal(slot);
            if (moved) Shuffle(link.player);
            return moved;
        }

        private bool CallElfnote(int player, int slot, int position, bool banish, bool? forcedDefense = null)
        {
            int destination = Placement(player, false, false, requested: position);
            if (destination < 0 || !Move(slot, CardZone.Monster, MoveReason.Summon, position: destination,
                forcedDefense: forcedDefense)) return false;
            if (banish)
            {
                var c = cards[slot];
                c.banishOnLeave = true;
                cards[slot] = c;
            }
            return true;
        }

        private bool PairLevels(int source, int target, int other) =>
            cards[source].card.id == Sanctifire ? !cards[target].card.onceSpecial || cards[target].card.id != cards[other].card.id :
            cards[source].card.id != Puzzlomino || Level(target) > 0 && Level(target) == Level(other);

        // Link markers use the keypad layout in the controller's perspective.
        private bool PointsAt(int source, int target)
        {
            if (source == target || !Has(source) || !Has(target) || !cards[source].up ||
                cards[source].card.linkRating == 0) return false;
            int a = MonsterPosition(source), b = MonsterPosition(target);
            if (a < 0 || b < 0) return false;
            int x = (b >= 5 ? 2 * b - 9 : b) - (a >= 5 ? 2 * a - 9 : a);
            if (Controller(source) == 1) x = -x;
            int y = (b >= 5 ? 1 : Controller(source) == Controller(target) ? 0 : 2) - (a >= 5 ? 1 : 0);
            return Math.Abs(x) <= 1 && Math.Abs(y) <= 1 &&
                (cards[source].card.linkMarkers & (1 << (4 + x + 3 * y))) != 0;
        }

        private bool Linked(int slot)
        {
            for (int i = 0; i < Count; i++)
                if (PointsAt(slot, i) || PointsAt(i, slot)) return true;
            return false;
        }

        private bool PowerPatron(int slot) => cards[slot].card.tags?.Contains("Power Patron") == true;
        private int PatronBonus(int slot) => (patronBoost & (1 << Controller(slot))) != 0 &&
            cards[slot].card.level == 12 && PowerPatron(slot) && Zone(slot) == CardZone.Monster ? 5000 : 0;

        private bool VidoliumImmune(int slot, int source) => cards[slot].card.id == Vidolium &&
            Zone(slot) == CardZone.Monster && cards[slot].up && !HasChange(slot, Change.Silence) &&
            cards[source].card.type.Contains("Monster") && Zone(source) != CardZone.BackRow && !PowerPatron(source);

        private bool PatronBattle(int player) => attackLive && defending >= 0 &&
            StillHere(attacking, attackRevision) && StillHere(defending, defendRevision) &&
            PowerPatron(player == ActivePlayer ? attacking : defending) &&
            cards[player == ActivePlayer ? attacking : defending].up &&
            CanMove(player == ActivePlayer ? defending : attacking, CardZone.Banished, MoveReason.Banish);

        private bool RemoveFaceDown(int slot)
        {
            if (!Move(slot, CardZone.Banished, MoveReason.Banish)) return false;
            var c = cards[slot];
            c.up = false;
            cards[slot] = c;
            return true;
        }

        private bool CanStartVidolium(int player, int slot) => Has(slot) && cards[slot].card.id == Vidolium &&
            !Finished && chain.Count == 0 && ActivePlayer == player && CurrentPhase == Phase.Main &&
            Controller(slot) == player && (Zone(slot) == CardZone.Graveyard ||
            Zone(slot) == CardZone.ExtraDeck && cards[slot].up) && CanSpecial(player, cards[slot].card, Zone(slot));

        private int VidoliumType(int player, int slot)
        {
            if (!Has(slot) || Controller(slot) != player || !cards[slot].up || Crowned(slot) ||
                Zone(slot) != CardZone.Graveyard && Zone(slot) != CardZone.Monster) return 0;
            return cards[slot].card.recipe?.kind switch
            {
                MaterialKind.Fusion => 1, MaterialKind.Synchro => 2, MaterialKind.Xyz => 4, _ => 0
            };
        }

        private int VidoliumPlacement(int player, int source, IReadOnlyList<int> group, int position = -1)
        {
            bool extra = Zone(source) == CardZone.ExtraDeck;
            return Placement(player, extra, extra, group, position);
        }

        private void CollectVidolium(int player, int source, List<SummonOffer> offers)
        {
            for (int i = 0; i < Count; i++) if (VidoliumType(player, i) == 1)
            for (int j = 0; j < Count; j++) if (VidoliumType(player, j) == 2)
            for (int k = 0; k < Count; k++) if (VidoliumType(player, k) == 4)
            {
                var group = new[] { i, j, k };
                if (VidoliumPlacement(player, source, group) >= 0) offers.Add(new SummonOffer(source, false, group));
            }
        }

        private bool SummonVidolium(int player, int source, IReadOnlyList<int> group, int position)
        {
            if (group == null || group.Count != 3 ||
                (VidoliumType(player, group[0]) | VidoliumType(player, group[1]) | VidoliumType(player, group[2])) != 7)
                return false;
            int destination = VidoliumPlacement(player, source, group, position);
            if (destination < 0) return false;
            events.Clear();
            for (int i = 0; i < group.Count; i++) Move(group[i], CardZone.ExtraDeck, MoveReason.Move);
            return Move(source, CardZone.Monster, MoveReason.Summon, procedure: true, position: destination);
        }

        internal bool ApplyElfnote(ElfnoteKind kind, int player, int source, int slot, int level)
        {
            switch (kind)
            {
                case ElfnoteKind.Chorozo:
                    var link = chain[chain.Count - 1];
                    if (!NegateAttack() || !StillHere(source, link.sourceVersion) || Attack(slot) == 0) return false;
                    return Modify(source, source, new ModifyAction { change = Change.Attack, amount = Attack(slot) });
                case ElfnoteKind.Declare:
                    return Level(slot) > 0 && Modify(slot, source,
                        new ModifyAction { change = Change.Level, amount = level - Level(slot) });
                case ElfnoteKind.AttackLock:
                    patronAttackOnly |= 1 << player;
                    return true;
                case ElfnoteKind.Terminus:
                    return PatronBattle(player) && RemoveFaceDown(player == ActivePlayer ? defending : attacking);
                case ElfnoteKind.Boost:
                    patronBoost |= 1 << player;
                    return true;
                case ElfnoteKind.Patron:
                    return true;
                case ElfnoteKind.Swap:
                    if (!CanSwap(player, source)) return false;
                    int center = CenterMonster(player);
                    var a = cards[source];
                    var b = cards[center];
                    b.position = a.position;
                    a.position = 2;
                    cards[source] = a;
                    cards[center] = b;
                    return true;
                case ElfnoteKind.BanishHand:
                    int count = 0;
                    foreach (var card in cards)
                        if (card.zone == CardZone.Hand && card.player != player) count++;
                    if (count == 0) return false;
                    int pick = RandomIndex(count);
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) == player || Zone(i) != CardZone.Hand || pick-- != 0) continue;
                        if (!Move(i, CardZone.Banished, MoveReason.Banish)) return false;
                        var removed = cards[i];
                        removed.returnHandTurn = Turn;
                        cards[i] = removed;
                        return true;
                    }
                    return false;
                default:
                    throw new InvalidOperationException("Expected chain handling for " + kind);
            }
        }

    }
}
