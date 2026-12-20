using System;
using System.Collections;
using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using UnityEngine;
using MotionKind = DuelCardAnimator.Kind;

// The host has already completed the command. Only this board consumes the new
// journal interval. Reopening a match always starts at the authoritative board.
public abstract partial class scr_Menu_DuelCanvas
{
    private OcgDuelHost playbackHost;
    private int playbackHistoryEnd;
    private Coroutine playbackRoutine;
    private readonly Dictionary<(int, CardZone, int), RectTransform> playbackAnchors = new();
    // Physical slots stay stable when several cards enter the same pile and shift its indices.
    private readonly HashSet<int> pendingPileArrivals = new();
    private readonly List<Flight> flights = new();
    private int flightCount;

    private sealed class Flight
    {
        internal RectTransform rect;
        internal DuelCardView view;
        internal OcgCardRef destination;
        internal MotionKind kind;
        internal uint startCode, endCode;
        internal IEnumerator motion;
        internal CanvasGroup masked;
        internal float previousAlpha;
        internal float direction;
        internal bool centered;
        internal float aspect;
    }

    private void BindPlaybackSpeed()
    {
        var board = BoardCanvas;
        var settings = board.animationSettings;
        var label = settings.Speed == 0 ? DuelText("playback_instant") :
            string.Format(DuelText("playback_speed"), settings.Speed);
        BindButton(board.matchActionsRow, board.playbackSpeed, label, () =>
        {
            settings.CycleSpeed();
            BindPlaybackSpeed();
        }, DuelText("playback_speed_hint"));
    }

    private void PresentOcgStep(OcgDuelHost host, int first)
    {
        if (StartPlayback(host, first, false)) return;
        boardSnapshot = null;
        RebuildDuel();
    }

    private bool StartPlayback(OcgDuelHost host, int first, bool opening)
    {
        if (runner == null || !liveBoard || BoardCanvas.animationSettings.Speed <= 0 ||
            (!opening && boardSnapshot == null)) return false;
        int end = host.Log.Count;
        int i = first;
        while (i < end && AnimationFor(host.Log[i]) == null) ++i;
        if (i == end) return false;
        playbackHost = host;
        playbackHistoryEnd = first;
        playbackRoutine = runner.StartCoroutine(Playback(host, first, end, opening));
        return true;
    }

    private IEnumerator Playback(OcgDuelHost host, int first, int end, bool opening)
    {
        try
        {
            var board = BoardCanvas;
            var settings = board.animationSettings;
            if (opening) BeginOpeningPlaybackState(host);
            else BeginPlaybackState();
            ClearBoardFocus();
            Preview(null, null);
            // Opening happens before the tooltip handler builds its popup in Start.
            if (!opening) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            board.decision.SetState(false, false, false, false);
            board.decision.HideControls();
            board.picker.ShowFolder(false);
            board.commandMenu.dismissOverlay.gameObject.SetActive(false);
            board.commandMenu.commandPanel.gameObject.SetActive(false);
            board.debugRow.gameObject.SetActive(false);
            board.openPhase.gameObject.SetActive(false);
            ClearRows(board.headerRow);
            foreach (var button in new[] { board.headerConfirm, board.headerOptions, board.headerBack,
                         board.undoPlacement, board.resolve, board.chain, board.response })
                if (button != null) button.gameObject.SetActive(false);
            board.timingColumn.gameObject.SetActive(false);
            board.matchActionsRow.gameObject.SetActive(true);
            board.leave.gameObject.SetActive(false);
            board.matchBack.gameObject.SetActive(false);
            BindPlaybackSpeed();
            DrawOcgSidebar(host);
            RenderPlaybackBoard();
            yield return null; // leave the initiating input callback and finish first layout
            int drawIndex = 0;
            for (int i = first; i < end && settings.Speed > 0;)
            {
                if (!PlaybackLive(host)) yield break;
                var entry = host.Log[i];
                var kind = AnimationFor(entry);
                if (kind == null)
                {
                    ApplyPlaybackEvent(entry);
                    ++i;
                    continue;
                }
                int next = i + 1;
                if (kind == MotionKind.Draw)
                {
                    entry.To.Sequence = (byte)PlaybackHandCount(entry.Seat);
                    entry.Code = entry.To.Code = entry.Cards != null ? entry.Cards[drawIndex] : 0;
                    entry.Value = 1;
                    PrepareFlight(entry, kind.Value);
                    ApplyPlaybackEvent(entry);
                    if (++drawIndex < host.Log[i].Value) next = i;
                    else drawIndex = 0;
                }
                else
                {
                    while (next < end && Together(entry, host.Log[next])) ++next;
                    for (int j = i; j < next; j++) PrepareFlight(host.Log[j], kind.Value);
                    for (int j = i; j < next; j++) ApplyFlightEvent(host.Log[j]);
                }
                // A multi-draw tooltip contains the entire list. Publish it on the last draw.
                playbackHistoryEnd = next;
                DrawOcgHistory(host);
                RenderPlaybackBoard();
                for (int j = 0; j < flightCount; j++) LaunchFlight(flights[j]);
                while (AdvanceFlights())
                {
                    yield return null;
                    if (!PlaybackLive(host)) yield break;
                }
                bool landed = pendingPileArrivals.Count != 0;
                ReleaseFlights();
                if (landed) RenderPlaybackBoard();
                i = next;
                for (float t = 0; i < end && t < settings.delayBetweenActions && settings.Speed > 0;)
                {
                    yield return null;
                    if (!PlaybackLive(host)) yield break;
                    t += Time.unscaledDeltaTime * settings.Speed;
                }
            }
        }
        finally
        {
            playbackRoutine = null;
            FinishPlayback();
            if (PlaybackLive(host)) RebuildDuel();
        }
    }

    private bool PlaybackLive(OcgDuelHost host) => this != null && host == ocgHost && liveBoard &&
        cardPage != null && cardPage.activeInHierarchy && !closing;

    private void CancelPlayback()
    {
        if (playbackHost == null) return;
        var routine = playbackRoutine;
        playbackRoutine = null;
        FinishPlayback();
        if (runner != null && routine != null) runner.StopCoroutine(routine);
    }

    private void FinishPlayback()
    {
        if (playbackHost == null) return;
        ReleaseFlights();
        playbackAnchors.Clear();
        EndPlaybackState();
        playbackHost = null;
    }

    private void ApplyFlightEvent(OcgLogEntry entry)
    {
        ApplyPlaybackEvent(entry);
        if (entry.Kind != OcgMsg.Move || !IsPublicPile(entry.To.Location)) return;
        int slot = PlaybackSlot(entry.To);
        if (slot >= 0) pendingPileArrivals.Add(slot);
    }

    private static bool IsPublicPile(byte location) =>
        location == OcgLocation.Grave || location == OcgLocation.Removed;

    // The pile anchor represents only the top card. An Extra Deck icon and
    // an Xyz host also have no face for the individual card being inspected.
    private bool HasIndividualTile(OcgCardRef card)
    {
        if (IsPublicPile(card.Location))
            return card.Sequence == PlaybackCount(card.Controller, card.Location) - 1;
        return card.Location == OcgLocation.Hand || card.Location == OcgLocation.MZone ||
            card.Location == OcgLocation.SZone;
    }

    private static bool MaskDestination(MotionKind kind, byte location, bool sameFace) =>
        kind != MotionKind.Shuffle && kind != MotionKind.Attach && kind != MotionKind.Target &&
        !(kind == MotionKind.Reveal && sameFace) && !IsPublicPile(location) &&
        location != OcgLocation.Deck && location != OcgLocation.Extra && (location & OcgLocation.Overlay) == 0;

    private void RenderPlaybackBoard()
    {
        playbackAnchors.Clear();
        DrawOcgBoard(false);
        Canvas.ForceUpdateCanvases();
    }

    private void RememberAnchor(GameObject tile, int seat, CardZone zone, int column)
    {
        var entry = boardTiles[tile];
        var area = entry.parts[zone == CardZone.Deck || zone == CardZone.ExtraDeck ? "Stack" : "Art"];
        playbackAnchors[(seat, zone, column)] = (RectTransform)area.transform;
    }

    private static MotionKind? AnimationFor(OcgLogEntry e)
    {
        switch (e.Kind)
        {
            case OcgMsg.Draw: return e.Value > 0 ? MotionKind.Draw : null;
            case OcgMsg.ConfirmCards:
            case OcgMsg.ConfirmDecktop:
            case OcgMsg.ConfirmExtratop: return e.Code != 0 ? MotionKind.Reveal : null;
            case OcgMsg.Chaining: return MotionKind.Activate;
            case OcgMsg.BecomeTarget:
            case OcgMsg.RandomSelected:
            case OcgMsg.Equip:
            case OcgMsg.CardTarget: return MotionKind.Target;
            case OcgMsg.ChainSolving: return MotionKind.Resolve;
            case OcgMsg.ChainNegated:
            case OcgMsg.ChainDisabled: return MotionKind.Negate;
            case OcgMsg.ShuffleDeck:
            case OcgMsg.ShuffleHand:
            case OcgMsg.ShuffleExtra: return MotionKind.Shuffle;
            case OcgMsg.Swap: return MotionKind.Swap;
            case OcgMsg.PosChange: return MotionKind.Position;
            case OcgMsg.Move: break;
            default: return null; // placement and summon announcements describe an existing move
        }
        if ((e.Reason & ReasonDestroy) != 0) return MotionKind.Destroy;
        if ((e.Reason & ReasonDiscard) != 0) return MotionKind.Discard;
        if ((e.To.Location & OcgLocation.Overlay) != 0) return MotionKind.Attach;
        if ((e.From.Location & OcgLocation.Overlay) != 0) return MotionKind.Detach;
        switch (e.To.Location)
        {
            case OcgLocation.Grave: return MotionKind.Send;
            case OcgLocation.Removed: return MotionKind.Banish;
            case OcgLocation.Hand: return e.From.Location == OcgLocation.Deck ? MotionKind.Search : MotionKind.ReturnHand;
            case OcgLocation.Deck:
            case OcgLocation.Extra: return MotionKind.ReturnDeck;
        }
        if ((e.From.Location & OcgLocation.OnField) != 0 && e.From.Controller != e.To.Controller)
            return MotionKind.Control;
        return (e.To.Position & OcgPosition.FaceDown) != 0 ? MotionKind.Set : MotionKind.Play;
    }

    // Native Move has no simultaneous-action ID. Only coalesce adjacent destruction
    // of different field slots with the same cause and chain link, never an onward move.
    private static bool Together(OcgLogEntry a, OcgLogEntry b)
    {
        if (a.Kind != b.Kind || a.Group != b.Group || a.Link != b.Link) return false;
        if (a.Kind == OcgMsg.BecomeTarget || a.Kind == OcgMsg.RandomSelected) return true;
        if (a.Kind == OcgMsg.CardTarget)
            return a.From.Controller == b.From.Controller && a.From.Location == b.From.Location &&
                a.From.Sequence == b.From.Sequence;
        return a.Kind == OcgMsg.Move && (a.Reason & ReasonDestroy) != 0 && a.Reason == b.Reason &&
            (a.From.Location & OcgLocation.OnField) != 0 && (b.From.Location & OcgLocation.OnField) != 0 &&
            (a.To.Location & OcgLocation.OnField) == 0 && (b.To.Location & OcgLocation.OnField) == 0 &&
            PlaybackAnchor(a.From) != PlaybackAnchor(b.From);
    }

    private void PrepareFlight(OcgLogEntry e, MotionKind kind)
    {
        var from = e.From;
        var to = e.To;
        if (kind == MotionKind.Shuffle)
        {
            from.Controller = (byte)e.Seat;
            from.Location = e.Kind == OcgMsg.ShuffleExtra ? OcgLocation.Extra :
                e.Kind == OcgMsg.ShuffleHand ? OcgLocation.Hand : OcgLocation.Deck;
            if (from.Location == OcgLocation.Hand) from.Sequence = (byte)(PlaybackHandCount(e.Seat) / 2);
            TakeFlight(kind, from, from, 0, 0, -1);
            TakeFlight(kind, from, from, 0, 0, 1);
            return;
        }
        if (kind == MotionKind.Target && to.Location != 0) from = to;
        uint visible = PlaybackVisibleCode(from);
        if (kind == MotionKind.Swap)
        {
            uint other = PlaybackVisibleCode(to);
            TakeFlight(kind, from, to, visible, visible);
            TakeFlight(kind, to, from, other, other);
        }
        else if (kind == MotionKind.Reveal)
            TakeFlight(kind, from, from, HasIndividualTile(from) ? visible : 0, e.Code);
        else if (kind is MotionKind.Activate or MotionKind.Resolve or MotionKind.Target or MotionKind.Negate)
        {
            uint code = kind == MotionKind.Target || e.Code == 0 ? visible : e.Code;
            // A chain link retains the trigger address even when the card paid
            // itself as a cost. Never cover the card now occupying that address.
            bool centered = false;
            if (kind != MotionKind.Target && code != 0 && visible != code)
            {
                int match = -1;
                for (int i = 0; i < playbackRefs.Count; i++)
                {
                    if (playbackRefs[i].Code != code) continue;
                    if (match >= 0) { match = -1; break; }
                    match = i;
                }
                if (match >= 0) from = playbackRefs[match];
                else centered = true;
            }
            TakeFlight(kind, from, from, code, code, centered: centered);
        }
        else
        {
            bool hidden = to.Location == OcgLocation.Deck || to.Location == OcgLocation.Extra ||
                to.Location == OcgLocation.Hand && to.Controller != 0 ||
                (to.Location & OcgLocation.Overlay) == 0 && to.Location != OcgLocation.Grave &&
                (to.Position & OcgPosition.FaceDown) != 0;
            TakeFlight(kind, from, to, visible, hidden ? 0 : to.Code);
        }
    }

    private void TakeFlight(MotionKind kind, OcgCardRef from, OcgCardRef to, uint start, uint end,
        float direction = 1, bool centered = false)
    {
        var key = centered ? (0, CardZone.Monster, 0) : PlaybackAnchor(from);
        if (!playbackAnchors.TryGetValue(key, out var source)) return;
        var layer = BoardCanvas.animationLayer;
        if (flightCount == flights.Count)
        {
            var view = DuelCardView.CreateFrom(duelCardViewPrefab, layer);
            view.Fit();
            var root = (RectTransform)view.GetComponentInParent<prefab_DuelCardView>().transform;
            root.anchorMin = root.anchorMax = layer.pivot;
            root.pivot = layer.pivot;
            if (!root.TryGetComponent<CanvasGroup>(out _)) root.gameObject.AddComponent<CanvasGroup>();
            flights.Add(new Flight { rect = root, view = view,
                aspect = view.Rect.GetComponent<UnityEngine.UI.AspectRatioFitter>().aspectRatio });
        }
        var f = flights[flightCount++];
        f.kind = kind;
        f.centered = centered;
        f.direction = direction;
        f.destination = to;
        f.startCode = start;
        f.endCode = end;
        f.rect.gameObject.SetActive(true);
        f.rect.SetAsLastSibling();
        // Stack is a small pile icon. Size the card and its text from the actual
        // field layout, then scale down only at the deck end of the flight.
        var reference = playbackAnchors[(0, CardZone.Monster, 0)];
        var size = reference.rect.size;
        float height = Mathf.Min(size.y, size.x / f.aspect);
        f.rect.sizeDelta = new Vector2(height * f.aspect, height);
        f.rect.localScale = FlightScale(f, source);
        f.rect.position = centered ? layer.TransformPoint(layer.rect.center) : source.TransformPoint(source.rect.center);
        f.rect.rotation = centered ? layer.rotation : source.rotation;
        // Keep the underlying tile, including its animated artwork and status, for glow-only effects.
        bool outlineOnly = kind == MotionKind.Target && HasIndividualTile(from) ||
            kind == MotionKind.Reveal && start == end;
        f.view.gameObject.SetActive(!outlineOnly);
        if (!outlineOnly) BindFlight(f, start);
    }

    private Vector3 FlightScale(Flight flight, RectTransform anchor)
    {
        var layer = BoardCanvas.animationLayer;
        var rect = flight.rect.rect;
        float fit = rect.width > 0 && rect.height > 0 ?
            Mathf.Min(anchor.rect.width / rect.width, anchor.rect.height / rect.height) : 1;
        return new Vector3(fit * layer.InverseTransformVector(anchor.TransformVector(Vector3.right)).magnitude,
            fit * layer.InverseTransformVector(anchor.TransformVector(Vector3.up)).magnitude, 1);
    }

    private void BindFlight(Flight f, uint code)
    {
        var card = code == 0 ? null : OcgCard(code);
        string art = null;
        if (card != null) playbackHost.Art?.TryGetValue(card.id, out art);
        Sprite face = null;
        if (card != null)
        {
            if (!artwork.TryGetCached(card, art, out var sprite, thumb: true)) sprite = artwork.Get(card, art);
            face = artwork.Face(card, sprite);
        }
        f.view.Bind(card, face, card == null ? artwork.Back() : null, fallbackBack, card == null, false);
        if (card != null)
        {
            f.view.SetAttributeIcon(artwork.Attribute(card));
            f.view.SetName(DuelNames.Card(card));
        }
    }

    private void LaunchFlight(Flight f)
    {
        if (f.centered)
        {
            f.motion = DuelCardAnimator.Play(BoardCanvas.animationSettings, f.kind, f.rect, f.rect.position,
                f.rect.localScale, f.rect.localEulerAngles.z);
            return;
        }
        if (!playbackAnchors.TryGetValue(PlaybackAnchor(f.destination), out var target)) return;
        var end = target.TransformPoint(target.rect.center);
        var scale = FlightScale(f, target);
        var angle = (Quaternion.Inverse(BoardCanvas.animationLayer.rotation) * target.rotation).eulerAngles.z;
        if (MaskDestination(f.kind, f.destination.Location, f.startCode == f.endCode))
        {
            if (!target.TryGetComponent<CanvasGroup>(out var mask)) mask = target.gameObject.AddComponent<CanvasGroup>();
            f.masked = mask;
            f.previousAlpha = mask.alpha;
            mask.alpha = 0;
        }
        System.Action flip = f.startCode == f.endCode ? null : () => BindFlight(f, f.endCode);
        System.Action conceal = f.kind == MotionKind.Reveal && flip != null ? () => BindFlight(f, f.startCode) : null;
        f.motion = DuelCardAnimator.Play(BoardCanvas.animationSettings, f.kind, f.rect, end, scale, angle,
            flip, f.kind == MotionKind.Search && f.endCode != 0, f.direction, conceal: conceal);
    }

    private bool AdvanceFlights()
    {
        bool active = false;
        for (int i = 0; i < flightCount; i++)
        {
            var f = flights[i];
            if (f.motion == null) continue;
            if (f.motion.MoveNext()) active = true;
            else f.motion = null;
        }
        return active;
    }

    private void ReleaseFlights()
    {
        pendingPileArrivals.Clear();
        while (flightCount > 0)
        {
            var f = flights[--flightCount];
            if (f.masked) f.masked.alpha = f.previousAlpha;
            f.masked = null;
            f.motion = null;
            if (!f.rect) continue;
            DuelCardAnimator.Reset(f.rect);
            f.rect.gameObject.SetActive(false);
        }
    }
}
