using System;
using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using BoardCard = MistEra.Duels.EraDuelHost.BoardCard;

public abstract partial class scr_Menu_DuelCanvas
{
    // Parallel to the displayed snapshot only. Event controllers already use table seats.
    // Preserve slot indices (including those of duplicate copies) while pile sequences shift.
    private readonly List<OcgCardRef> playbackRefs = new List<OcgCardRef>();
    // The journal keeps a stable slot during playback. The next live snapshot uses a new
    // slot order, so cross that boundary by final table address, never by card name or ID.
    private long pendingPreviewKey = -1;

    private void RefreshBoardPreview(int slot)
    {
        if (previewCard == null) return;
        if (previewDuelistSeat >= 0)
        {
            PreviewDuelist(previewDuelistSeat, true);
            return;
        }
        if ((uint)slot < (uint)boardSnapshot.Length && boardSnapshot[slot].card?.id == previewCard.id)
        {
            var item = boardSnapshot[slot];
            Preview(item.card, OcgBoardActor(item), item.name, slot, refresh: true);
        }
        else Preview(previewCard, CardActor(previewCard), refresh: true);
    }

    private long PlaybackPreviewKey()
    {
        if ((uint)previewSlot >= (uint)playbackRefs.Count) return -1;
        var c = playbackRefs[previewSlot];
        if (c.Location == 0 || c.Code == 0 || c.Code != previewCard?.id) return -1;
        return (c.Location & OcgLocation.Overlay) != 0
            ? OcgKey(c.Controller, c.Location & ~OcgLocation.Overlay, c.Sequence, c.Position)
            : OcgKey(c.Controller, c.Location, c.Sequence);
    }

    private void DetachPlaybackPreview(int slot)
    {
        if (previewSlot < 0 || previewSlot != slot) return;
        // Never allow a recycled token slot or a later reveal to retarget a hidden copy.
        if (playbackHost != null) RefreshBoardPreview(-1);
        else previewSlot = -1;
    }

    private static (int seat, CardZone zone, int column) PlaybackAnchor(OcgCardRef card)
    {
        int seat = card.Controller, seq = card.Sequence;
        switch (card.Location & ~OcgLocation.Overlay)
        {
            case OcgLocation.MZone: return (seq >= 5 ? -1 : seat, CardZone.Monster, OcgMonsterColumn(seat, seq));
            case OcgLocation.SZone: return (seat, CardZone.BackRow, seq == 5 ? -1 : OcgSpellColumn(seat, seq));
            case OcgLocation.Hand: return (seat, CardZone.Hand, seq);
            case OcgLocation.Deck: return (seat, CardZone.Deck, 0);
            case OcgLocation.Extra: return (seat, CardZone.ExtraDeck, 0);
            case OcgLocation.Grave: return (seat, CardZone.Graveyard, 0);
            case OcgLocation.Removed: return (seat, CardZone.Banished, 0);
            default: return (seat, CardZone.None, 0);
        }
    }

    private void BeginOpeningPlaybackState(OcgDuelHost host)
    {
        playbackRefs.Clear();
        boardSnapshot = new BoardCard[host.InitialDeckCount(0, false) + host.InitialDeckCount(1, false)
            + host.InitialDeckCount(0, true) + host.InitialDeckCount(1, true)];
        for (byte seat = 0; seat < 2; seat++)
        {
            AddPile(seat, OcgLocation.Deck, CardZone.Deck, host.InitialDeckCount(seat, false));
            AddPile(seat, OcgLocation.Extra, CardZone.ExtraDeck, host.InitialDeckCount(seat, true));
        }

        void AddPile(byte seat, byte location, CardZone zone, int count)
        {
            for (int i = 0; i < count; i++)
            {
                boardSnapshot[playbackRefs.Count] = new BoardCard { seat = seat, zone = zone, order = i,
                    column = i, attachedTo = -1, equippedTo = -1 };
                playbackRefs.Add(new OcgCardRef { Controller = seat, Location = location, Sequence = (byte)i });
            }
        }
    }

    private void BeginPlaybackState()
    {
        playbackRefs.Clear();
        for (int i = 0; i < boardSnapshot.Length; i++)
        {
            var meta = ocgSlotMeta[i];
            ref var item = ref boardSnapshot[i];
            bool attached = item.zone == CardZone.Attached;
            var address = new OcgCardRef { Controller = (byte)meta.seat, Location = meta.location,
                Sequence = (byte)(attached ? ocgSlotMeta[item.attachedTo].sequence : meta.sequence),
                Position = attached ? (byte)meta.sequence : meta.position };
            // A just-answered picker can have temporarily exposed private choices.
            if (!PlaybackFaceVisible(address))
            {
                ConcealPlaybackCard(ref item);
                if (previewSlot == i) previewSlot = -1;
            }
            else if (item.card != null) address.Code = (uint)item.card.id;
            playbackRefs.Add(address);
        }
    }

    private void EndPlaybackState()
    {
        pendingPreviewKey = PlaybackPreviewKey();
        playbackRefs.Clear();
        boardSnapshot = null;
    }

    private static bool PlaybackFaceVisible(OcgCardRef c)
    {
        if ((c.Location & OcgLocation.Overlay) != 0) return true;
        switch (c.Location)
        {
            case 0:
            case OcgLocation.Deck: return false;
            case OcgLocation.Hand: return c.Controller == OcgViewer;
            case OcgLocation.Grave: return true;
            case OcgLocation.Extra: return c.Controller == OcgViewer || (c.Position & OcgPosition.FaceUp) != 0;
            default: return (c.Position & OcgPosition.FaceUp) != 0;
        }
    }

    private static void ConcealPlaybackCard(ref BoardCard item)
    {
        item.card = null;
        item.name = item.art = null;
        item.actorId = 0;
        item.artHost = 0;
        item.attack = item.defense = null;
    }

    private int PlaybackSlot(OcgCardRef card)
    {
        if (card.Location == 0) return -1;
        for (int i = 0; i < playbackRefs.Count; i++)
        {
            var c = playbackRefs[i];
            if (c.Controller == card.Controller && c.Location == card.Location && c.Sequence == card.Sequence &&
                ((c.Location & OcgLocation.Overlay) == 0 || c.Position == card.Position)) return i;
        }
        return -1;
    }

    private uint PlaybackVisibleCode(OcgCardRef card)
    {
        int slot = PlaybackSlot(card);
        return slot >= 0 ? playbackRefs[slot].Code : 0;
    }

    private int PlaybackHandSlot(int seat, int sequence) => PlaybackSlot(new OcgCardRef {
        Controller = (byte)seat, Location = OcgLocation.Hand, Sequence = (byte)sequence });

    private int PlaybackHandCount(int seat) => PlaybackCount(seat, OcgLocation.Hand);

    private bool UniquePlaybackHandCopy(int slot)
    {
        var card = playbackRefs[slot];
        for (int i = 0; i < playbackRefs.Count; i++)
        {
            var other = playbackRefs[i];
            if (i != slot && other.Controller == card.Controller && other.Location == OcgLocation.Hand &&
                other.Code == card.Code) return false;
        }
        return true;
    }

    private int PlaybackCount(int seat, byte location)
    {
        int count = 0;
        foreach (var c in playbackRefs)
            if (c.Controller == seat && c.Location == location) count++;
        return count;
    }

    private void ApplyPlaybackEvent(OcgLogEntry entry)
    {
        var from = entry.From;
        var to = entry.To;
        switch (entry.Kind)
        {
            case OcgMsg.Draw: // The queue splits a draw into individual visible or concealed flights.
                from.Sequence = (byte)Math.Max(0, PlaybackCount(from.Controller, OcgLocation.Deck) - 1);
                to.Sequence = (byte)PlaybackHandCount(to.Controller);
                to.Code = entry.Code;
                break;
            case OcgMsg.Move:
            case OcgMsg.PosChange:
                break;
            case OcgMsg.ShuffleHand:
                if ((uint)previewSlot < (uint)playbackRefs.Count &&
                    playbackRefs[previewSlot].Controller == entry.Seat && playbackRefs[previewSlot].Location == OcgLocation.Hand)
                {
                    if (entry.Cards == null || !UniquePlaybackHandCopy(previewSlot)) DetachPlaybackPreview(previewSlot);
                }
                if (entry.Seat != OcgViewer || entry.Cards == null) return;
                // Keep each physical copy in its slot. Swap sequence numbers into the
                // shuffled order, matching only against the not-yet-placed suffix.
                for (int i = 0; i < entry.Cards.Length; i++)
                {
                    int current = PlaybackHandSlot(entry.Seat, i);
                    if (current < 0 || playbackRefs[current].Code == entry.Cards[i]) continue;
                    for (int j = 0; j < playbackRefs.Count; j++)
                    {
                        var next = playbackRefs[j];
                        if (next.Controller != entry.Seat || next.Location != OcgLocation.Hand ||
                            next.Sequence <= i || next.Code != entry.Cards[i]) continue;
                        var old = playbackRefs[current];
                        boardSnapshot[current].order = boardSnapshot[current].column = old.Sequence = next.Sequence;
                        boardSnapshot[j].order = boardSnapshot[j].column = next.Sequence = (byte)i;
                        playbackRefs[current] = old;
                        playbackRefs[j] = next;
                        break;
                    }
                }
                return;
            case OcgMsg.Swap:
            {
                int a = PlaybackSlot(from), b = PlaybackSlot(to);
                if (a < 0 || b < 0) return;
                var first = playbackRefs[a];
                var second = playbackRefs[b];
                to.Position = first.Position;
                to.Code = first.Code;
                from.Position = second.Position;
                from.Code = second.Code;
                PutPlaybackCard(a, to);
                PutPlaybackCard(b, from);
                return;
            }
            case OcgMsg.AddCounter:
            case OcgMsg.RemoveCounter:
            {
                int index = PlaybackSlot(from);
                if (index >= 0) boardSnapshot[index].counters = Math.Max(0, boardSnapshot[index].counters +
                    (entry.Kind == OcgMsg.AddCounter ? entry.Value : -entry.Value));
                return;
            }
            case OcgMsg.SwapGraveDeck:
                for (int i = 0; i < playbackRefs.Count; i++)
                {
                    var c = playbackRefs[i];
                    if (c.Controller != entry.Seat) continue;
                    if (c.Location == OcgLocation.Deck) c.Location = OcgLocation.Grave;
                    else if (c.Location == OcgLocation.Grave) c.Location = OcgLocation.Deck;
                    else continue;
                    PutPlaybackCard(i, c);
                }
                return;
            case OcgMsg.ShuffleExtra:
                if ((uint)previewSlot < (uint)playbackRefs.Count &&
                    playbackRefs[previewSlot].Controller == entry.Seat && playbackRefs[previewSlot].Location == OcgLocation.Extra)
                    DetachPlaybackPreview(previewSlot);
                return;
            default: return;
        }

        int slot = PlaybackSlot(from);
        if (slot < 0)
        {
            if (to.Location == 0) return;
            // A new token has no source. Reuse a previously vacated slot first.
            slot = playbackRefs.FindIndex(c => c.Location == 0);
            if (slot < 0)
            {
                slot = playbackRefs.Count;
                playbackRefs.Add(default);
                Array.Resize(ref boardSnapshot, slot + 1);
            }
            boardSnapshot[slot] = new BoardCard { attachedTo = -1, equippedTo = -1 };
        }
        else
        {
            playbackRefs[slot] = default;
            ShiftPlaybackPile(from, -1);
        }
        if (to.Location == OcgLocation.Hand)
            to.Sequence = (byte)Math.Min(to.Sequence, PlaybackHandCount(to.Controller));
        ShiftPlaybackPile(to, 1);
        PutPlaybackCard(slot, to);
    }

    private void ShiftPlaybackPile(OcgCardRef at, int change)
    {
        bool material = (at.Location & OcgLocation.Overlay) != 0;
        if (at.Location == 0 || !material && (at.Location & OcgLocation.OnField) != 0) return;
        for (int i = 0; i < playbackRefs.Count; i++)
        {
            var c = playbackRefs[i];
            if (c.Controller != at.Controller || c.Location != at.Location) continue;
            if (material)
            {
                if (c.Sequence != at.Sequence || c.Position < at.Position) continue;
                c.Position = (byte)(c.Position + change);
                boardSnapshot[i].order = c.Position;
            }
            else
            {
                if (c.Sequence < at.Sequence) continue;
                c.Sequence = (byte)(c.Sequence + change);
                boardSnapshot[i].column = boardSnapshot[i].order = c.Sequence;
                if (boardSnapshot[i].materials > 0) MovePlaybackMaterials(i, c);
            }
            playbackRefs[i] = c;
        }
    }

    private void PutPlaybackCard(int slot, OcgCardRef to)
    {
        ref var item = ref boardSnapshot[slot];
        if (item.zone == CardZone.Attached && item.attachedTo >= 0)
            boardSnapshot[item.attachedTo].materials--;
        bool material = (to.Location & OcgLocation.Overlay) != 0;
        bool field = !material && (to.Location & OcgLocation.OnField) != 0;
        // The core can attach materials while their host is still in the Extra Deck.
        // Likewise a host may move to the graveyard before its materials detach.
        if (!field || item.zone != CardZone.Monster && item.zone != CardZone.BackRow)
            item = new BoardCard { attachedTo = -1, equippedTo = -1, materials = item.materials,
                card = item.card, name = item.name, art = item.art, actorId = item.actorId, artHost = item.artHost,
                ownerSeat = item.ownerSeat, secondaryOwnerSeat = item.secondaryOwnerSeat };
        item.seat = to.Controller;
        item.zone = material ? CardZone.Attached : PlaybackAnchor(to).zone;
        item.column = field ? (item.zone == CardZone.Monster ? OcgMonsterColumn(item.seat, to.Sequence)
            : OcgSpellColumn(item.seat, to.Sequence)) : to.Sequence;
        item.order = material ? to.Position : to.Sequence;
        item.defending = item.zone == CardZone.Monster && (to.Position & (OcgPosition.FaceDownDefense | OcgPosition.FaceUpDefense)) != 0;
        item.set = (field || item.zone == CardZone.Banished) && (to.Position & OcgPosition.FaceUp) == 0;
        if (material)
        {
            var parent = to;
            parent.Location = (byte)(parent.Location & ~OcgLocation.Overlay);
            item.attachedTo = PlaybackSlot(parent);
            if (item.attachedTo >= 0) boardSnapshot[item.attachedTo].materials++;
        }
        if (!PlaybackFaceVisible(to)) to.Code = 0;
        if (to.Code == 0) ConcealPlaybackCard(ref item);
        else if (item.card == null || item.card.id != to.Code)
        {
            ConcealPlaybackCard(ref item);
            item.card = OcgCard(to.Code);
            if (item.card != null)
            {
                item.name = DuelNames.Card(item.card);
                item.actorId = item.card.id;
                ocgHost?.Art?.TryGetValue(item.card.id, out item.art);
            }
        }
        playbackRefs[slot] = to;
        if (to.Code == 0 || to.Location == 0 || to.Code != previewCard?.id) DetachPlaybackPreview(slot);
        if (item.materials > 0) MovePlaybackMaterials(slot, to);
    }

    private void MovePlaybackMaterials(int slot, OcgCardRef to)
    {
        for (int i = 0; i < playbackRefs.Count; i++)
        {
            if (boardSnapshot[i].zone != CardZone.Attached || boardSnapshot[i].attachedTo != slot) continue;
            var c = playbackRefs[i];
            boardSnapshot[i].seat = c.Controller = to.Controller;
            c.Location = (byte)(to.Location | OcgLocation.Overlay);
            c.Sequence = to.Sequence;
            playbackRefs[i] = c;
        }
    }
}
