using System;
using System.Collections;
using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using UnityEngine;
using UnityEngine.UI;
using MotionKind = DuelCardAnimator.Kind;

// The host has already completed the command. Only this board consumes the new
// journal interval. Reopening a match always starts at the authoritative board.
public abstract partial class scr_Menu_DuelCanvas
{
    private OcgDuelHost playbackHost;
    private int playbackHistoryEnd;
    private Coroutine playbackRoutine;
    private bool inspectingDeck;

    private static bool DeckInspection(OcgLogEntry entry) =>
        entry.Kind == OcgMsg.ConfirmCards && entry.Value > 1;

    // Deck sequences in a prompt are deliberately anonymous. Match copies by
    // seat, zone and code, and keep a separate view if any inspected card is missing.
    private static bool InspectionIsChoice(OcgDuelHost host, int first, int end)
    {
        int count = host.Log[first].Value;
        if (first + count != end || !host.AwaitingHuman || host.PromptSeat != OcgViewer ||
            host.Prompt.Kind != OcgPromptKind.SelectCard || host.Prompt.Cards.Count < count) return false;
        var copies = new Dictionary<(int, byte, uint), int>();
        foreach (var option in host.Prompt.Cards)
        {
            var c = option.Card;
            var key = (host.CoreToSeat(c.Controller), c.Location, c.Code);
            copies.TryGetValue(key, out int n);
            copies[key] = n + 1;
        }
        for (int i = first; i < end; i++)
        {
            var e = host.Log[i];
            var key = (e.Seat, e.From.Location, e.Code);
            if (!copies.TryGetValue(key, out int n) || n == 0) return false;
            copies[key] = n - 1;
        }
        return true;
    }

    private void ShowDeckInspection(List<OcgLogEntry> log, int first, int end)
    {
        var picker = BoardCanvas.picker;
        picker.ShowFolder(true);
        ClearRows(picker.pickTitleRow);
        picker.foldButton.gameObject.SetActive(false);
        string title = HistoryLabel("show");
        BindButton(picker.pickTitleRow, picker.title, title + " ×" + (end - first), null);
        BindButton(picker.pickTitleRow, picker.pickCloseButton, string.Format(CoreLabel("close_view"), title),
            () => inspectingDeck = false, CoreLabel("close_hint"));
        var sections = new Dictionary<(int, CardZone), Transform>();
        for (int i = first; i < end; i++)
        {
            var e = log[i];
            var zone = PlaybackAnchor(e.From).zone;
            var key = (e.Seat, zone);
            if (!sections.TryGetValue(key, out var section))
            {
                section = BeginSection(picker.choicesContent,
                    DuelText(e.Seat == 0 ? "p1" : "p2") + " · " + BoardLabel(zone.ToString()));
                sections.Add(key, section);
            }
            var card = OcgCard(e.Code);
            string name = OcgCardName(e.Code);
            var tile = Tile(section, card, name, liveName: name, concealed: card == null);
            Decorate(tile, null, card == null ? "Concealed" : null, false, false, 0, false,
                card == null ? name : null, e.Seat, thumbnail: true);
        }
        EndSections();
        ResetDuelScroll(picker.choicesContent);
        inspectingDeck = true;
    }
    private readonly Dictionary<(int, CardZone, int), RectTransform> playbackAnchors = new();
    // Physical slots stay stable when several cards enter the same pile and shift its indices.
    private readonly HashSet<int> pendingPileArrivals = new();
    private readonly List<Flight> flights = new();
    private int flightCount;

    private sealed class Flight : DuelCardAnimator.FlightState
    {
        internal int slot;
        internal RectTransform rect;
        internal DuelCardView view;
        internal CardPointer pointer;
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

    private bool MaskedPlaybackTile(Transform tile)
    {
        for (int i = 0; i < flightCount; i++)
        {
            var mask = flights[i].masked;
            if (mask != null && mask.transform.IsChildOf(tile)) return true;
        }
        return false;
    }

    private void InspectFlight(Flight flight)
    {
        // During a flip the destination may already be populated behind the moving back.
        var face = flight.view.BoundCard;
        if (face == null) return;
        int slot = flight.centered ? -1 : flight.slot >= 0 ? flight.slot : PlaybackSlot(flight.destination);
        if (flight.kind == MotionKind.Shuffle && slot >= 0 && !UniquePlaybackHandCopy(slot)) slot = -1;
        if ((uint)slot < (uint)boardSnapshot.Length && boardSnapshot[slot].card?.id == face.id)
        {
            flight.pointer.boardSlot = slot;
            PreviewBoardSlot(slot);
        }
        else
        {
            flight.pointer.boardSlot = -1;
            Preview(face);
            highlightedPointer = flight.pointer;
            BoardCanvas.cardInfo.SetCardHovered(true);
        }
    }

    private OcgDuelHost pausedBot;

    private bool ApplyResponseTiming(OcgDuelHost host)
    {
        if (host != ocgHost || Session.TouchSuspended || host.RestoreFailed || !host.AwaitingHuman ||
            !host.TryTimingReply(out var reply)) return false;
        // Finishing playback clears the snapshot. A deferred pass needs the
        // pre-reply board to animate any new events it causes.
        if (boardSnapshot == null || ocgBoardHost != host) BuildOcgSnapshot(host);
        SendOcgReply(reply);
        return true;
    }

    private void BindResponseTiming(OcgDuelHost host)
    {
        var board = BoardCanvas;
        bool available = !host.Finished && !host.RestoreFailed && !host.Bot[OcgViewer];
        board.responseTiming.gameObject.SetActive(available);
        if (!available) return;
        string key = host.ResponseMode switch
        {
            OcgResponseMode.Auto => "timing_Smart",
            OcgResponseMode.Off => "timing_Off",
            _ => "timing_All"
        };
        BindButton(board.timingColumn, board.responseTiming, CoreLabel(key), () =>
        {
            if (Session.TouchSuspended || host.Finished || host.RestoreFailed) return;
            host.ResponseMode = host.ResponseMode switch
            {
                OcgResponseMode.Auto => OcgResponseMode.On,
                OcgResponseMode.On => OcgResponseMode.Off,
                _ => OcgResponseMode.Auto
            };
            BindResponseTiming(host);
            // The journal is still rendering the previous command. Do not
            // advance the host or replace the current animation mid-flight.
            if (playbackHost == null) ApplyResponseTiming(host);
        }, CoreLabel(key + "_hint"));
    }

    private void BindPlaybackControls(OcgDuelHost host)
    {
        var board = BoardCanvas;
        if (pausedBot != host || host.Finished) pausedBot = null;
        board.timingColumn.gameObject.SetActive(true);
        BindResponseTiming(host);
        board.pauseBot.gameObject.SetActive(!host.Finished);
        if (!host.Finished)
        {
            string key = pausedBot == host ? "resume_bot" : "pause_bot";
            BindButton(board.timingColumn, board.pauseBot, DuelText(key), () =>
            {
                pausedBot = pausedBot == host ? null : host;
                BindPlaybackControls(host);
            }, DuelText(key + "_hint"));
        }
        var settings = board.animationSettings;
        var label = settings.Speed == 0 ? DuelText("playback_instant") :
            string.Format(DuelText("playback_speed"), settings.Speed);
        BindButton(board.timingColumn, board.playbackSpeed, label, () =>
        {
            settings.CycleSpeed();
            BindPlaybackControls(host);
        }, DuelText("playback_speed_hint"));
    }

    private void PresentOcgStep(OcgDuelHost host, int first)
    {
        if (StartPlayback(host, first, false)) return;
        if (previewSlot >= 0 && boardSnapshot != null && ocgBoardHost == host)
        {
            BeginPlaybackState();
            FollowSkippedMoves(host.Log, first, host.Log.Count, 0);
            EndPlaybackState();
        }
        else boardSnapshot = null;
        RebuildDuel();
    }

    // Instant speed and switching animations off mid-draw must reach the same copy
    // as normal playback. Reuse its movement rules without rendering intermediate frames.
    private void FollowSkippedMoves(List<OcgLogEntry> log, int index, int end, int drawIndex)
    {
        while (index < end && (previewSlot >= 0 || playbackHost != null))
        {
            var entry = log[index];
            index = entry.Kind == OcgMsg.Draw && entry.Value > 0
                ? ReadMovement(log, index, end, ref entry, ref drawIndex) : index + 1;
            ApplyPlaybackEvent(entry);
        }
    }

    private bool StartPlayback(OcgDuelHost host, int first, bool opening)
    {
        if (runner == null || !liveBoard ||
            (!opening && boardSnapshot == null)) return false;
        bool instant = BoardCanvas.animationSettings.Speed <= 0;
        int end = host.Log.Count;
        int i = first;
        while (i < end && !DeckInspection(host.Log[i]) && (instant || AnimationFor(host.Log[i]) == null)) ++i;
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
            if (opening)
            {
                ocgBoardHost = host;
                Preview(null, null);
                BeginOpeningPlaybackState(host);
            }
            else
            {
                BeginPlaybackState();
                // The authoritative host is ahead. Strip live actions and effects until it catches up.
                RefreshBoardPreview(previewSlot);
            }
            ClearBoardFocus();
            // Opening happens before the tooltip handler builds its popup in Start.
            if (!opening) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            board.decision.SetState(false, false, false, false);
            board.decision.HideControls();
            board.picker.ShowFolder(false);
            board.commandMenu.dismissOverlay.gameObject.SetActive(false);
            board.commandMenu.commandPanel.gameObject.SetActive(false);
            // The host is already ahead of playback. Only read events visible at this point.
            int turn = 0, seat = -1, stage = -1;
            for (int j = first - 1; j >= 0; --j)
            {
                var prior = host.Log[j];
                if (stage < 0 && prior.Kind == OcgMsg.NewPhase) stage = OcgPhaseStage(prior.Value);
                if (prior.Kind != OcgMsg.NewTurn) continue;
                turn = prior.Turn;
                seat = prior.Seat;
                break;
            }
            if (stage < 0) stage = 0;
            board.phaseRow.gameObject.SetActive(seat >= 0);
            if (seat >= 0) BindTurnStatus(turn, seat, stage, null, null);
            board.ResetHeader();
            ClearRows(board.matchActionsRow);
            board.matchActionsRow.gameObject.SetActive(false);
            BindPlaybackControls(host);
            DrawOcgSidebar(host);
            RenderPlaybackBoard();
            yield return null; // leave the initiating input callback and finish first layout
            int drawIndex = 0;
            int i = first;
            for (; i < end;)
            {
                if (!PlaybackLive(host)) yield break;
                var entry = host.Log[i];
                if (DeckInspection(entry))
                {
                    int after = i + entry.Value;
                    if (!InspectionIsChoice(host, i, end))
                    {
                        playbackHistoryEnd = after;
                        DrawOcgHistory(host);
                        ShowDeckInspection(host.Log, i, after);
                        while (inspectingDeck && PlaybackLive(host)) yield return null;
                        if (!PlaybackLive(host)) yield break;
                        board.picker.ShowFolder(false);
                    }
                    i = after;
                    continue;
                }
                if (settings.Speed <= 0)
                {
                    int skip = i + 1;
                    while (skip < end && !DeckInspection(host.Log[skip])) ++skip;
                    FollowSkippedMoves(host.Log, i, skip, drawIndex);
                    if (skip < end) RenderPlaybackBoard();
                    drawIndex = 0;
                    i = skip;
                    continue;
                }
                if (entry.Kind == OcgMsg.NewTurn)
                {
                    seat = entry.Seat;
                    turn = entry.Turn;
                    stage = 0;
                }
                if (entry.Kind == OcgMsg.NewPhase) stage = OcgPhaseStage(entry.Value);
                if (seat >= 0)
                {
                    bool boundary = entry.Kind is OcgMsg.NewTurn or OcgMsg.NewPhase;
                    string line = entry.Kind is OcgMsg.Move or OcgMsg.Swap ? MovementHeading(entry) :
                        boundary ? null : OcgHistoryText(entry);
                    if (boundary || line != null) BindTurnStatus(turn, seat, stage, line, null);
                }
                var kind = AnimationFor(entry);
                if (kind == null)
                {
                    ApplyPlaybackEvent(entry);
                    ++i;
                    continue;
                }
                int next = i + 1;
                bool movement = entry.Kind is OcgMsg.Draw or OcgMsg.Move;
                int previousCount = flightCount;
                if (movement)
                {
                    next = ReadMovement(host.Log, i, end, ref entry, ref drawIndex);
                    PrepareFlight(entry, kind.Value);
                    ApplyFlightEvent(entry);
                    int slot = PlaybackSlot(entry.To);
                    if (flightCount > previousCount) flights[previousCount].slot = slot;
                    else pendingPileArrivals.Remove(slot);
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
                // Restore masks before pooled tiles are rebound to new hand positions.
                RefreshFlightTargets(previousCount);
                for (int j = previousCount; j < flightCount; j++) LaunchFlight(flights[j]);
                var latest = flightCount > previousCount ? flights[flightCount - 1] : null;
                AdvanceFlights(previousCount);
                bool continues = movement && next < end && Together(entry, host.Log[next]);
                while (flightCount > 0)
                {
                    if (continues && (latest == null || latest.CanStartNext(settings)) &&
                        !MovingAgain(host.Log[next])) break;
                    yield return null;
                    if (!PlaybackLive(host)) yield break;
                    AdvanceFlights(0);
                }
                i = next;
                if (continues) continue;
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

    // Return the next journal index, keeping a multi-draw private until its last launch.
    private int ReadMovement(List<OcgLogEntry> log, int index, int end, ref OcgLogEntry entry, ref int drawIndex)
    {
        if (entry.Kind == OcgMsg.Draw)
        {
            entry.To.Sequence = (byte)PlaybackHandCount(entry.Seat);
            entry.Code = entry.To.Code = entry.Cards != null ? entry.Cards[drawIndex] : 0;
            int count = entry.Value;
            entry.Value = 1;
            if (++drawIndex < count) return index;
            drawIndex = 0;
        }
        // A matching set/summon announcement describes this move. An activation
        // has its own animation and must still interrupt a run of placements.
        int next = index + 1;
        if (next < end && entry.Link == log[next].Link && PlacementPair(entry, log[next]) &&
            AnimationFor(log[next]) == null) ++next;
        return next;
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
        inspectingDeck = false;
        if (cardPage != null) BoardCanvas.picker.ShowFolder(false);
        ReleaseFlights();
        playbackAnchors.Clear();
        EndPlaybackState();
        playbackHost = null;
    }

    private void ApplyFlightEvent(OcgLogEntry entry)
    {
        ApplyPlaybackEvent(entry);
        if (entry.Kind != OcgMsg.Move || !(IsPublicPile(entry.To.Location) || FaceUpExtra(entry.To))) return;
        int slot = PlaybackSlot(entry.To);
        if (slot >= 0) pendingPileArrivals.Add(slot);
    }

    private static bool IsPublicPile(byte location) =>
        location == OcgLocation.Grave || location == OcgLocation.Removed;

    private static bool FaceUpExtra(OcgCardRef card) =>
        card.Location == OcgLocation.Extra && (card.Position & OcgPosition.FaceUp) != 0;

    // Only the top face is fully visible on a pile.
    private bool HasIndividualTile(OcgCardRef card)
    {
        if (FaceUpExtra(card))
        {
            int top = ExtraPreviewSlot(card.Controller, int.MaxValue, true);
            return top >= 0 && playbackRefs[top].Sequence == card.Sequence;
        }
        if (IsPublicPile(card.Location))
            return card.Sequence == PlaybackCount(card.Controller, card.Location) - 1;
        return card.Location == OcgLocation.Hand || card.Location == OcgLocation.MZone ||
            card.Location == OcgLocation.SZone;
    }

    private static bool MaskDestination(MotionKind kind, byte location, bool sameFace) =>
        kind != MotionKind.Attach && kind != MotionKind.Target &&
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

    private static byte MovementZone(byte location) =>
        location is OcgLocation.MZone or OcgLocation.SZone ? OcgLocation.OnField : location;

    private static bool Together(OcgLogEntry a, OcgLogEntry b)
    {
        if (a.Group != b.Group || a.Link != b.Link) return false;
        if (a.Kind is OcgMsg.Draw or OcgMsg.Move && b.Kind is OcgMsg.Draw or OcgMsg.Move)
        {
            if (a.Kind == OcgMsg.Draw && a.Value <= 0 || b.Kind == OcgMsg.Draw && b.Value <= 0) return false;
            return a.From.Location != 0 && a.To.Location != 0 &&
                a.From.Controller == b.From.Controller && a.To.Controller == b.To.Controller &&
                MovementZone(a.From.Location) == MovementZone(b.From.Location) &&
                MovementZone(a.To.Location) == MovementZone(b.To.Location);
        }
        if (a.Kind != b.Kind) return false;
        if (a.Kind == OcgMsg.BecomeTarget || a.Kind == OcgMsg.RandomSelected) return true;
        if (a.Kind == OcgMsg.CardTarget)
            return a.From.Controller == b.From.Controller && a.From.Location == b.From.Location &&
                a.From.Sequence == b.From.Sequence;
        return false;
    }

    private void PrepareFlight(OcgLogEntry e, MotionKind kind)
    {
        var from = e.From;
        var to = e.To;
        if (kind == MotionKind.Shuffle)
        {
            from.Controller = (byte)e.Seat;
            if (e.Kind == OcgMsg.ShuffleHand)
            {
                int count = PlaybackHandCount(e.Seat);
                if (count < 2) return;
                int first = flightCount;
                for (int i = 0; i < count; i++)
                {
                    int slot = PlaybackHandSlot(e.Seat, i);
                    if (slot < 0) continue;
                    var card = playbackRefs[slot];
                    int before = flightCount;
                    TakeFlight(kind, card, card, card.Code, card.Code);
                    // ApplyPlaybackEvent will change sequence numbers, not physical slots.
                    if (flightCount > before) flights[before].slot = slot;
                }
                if (flightCount == first) return;
                var center = (flights[first].rect.position + flights[flightCount - 1].rect.position) * .5f;
                for (int i = first; i < flightCount; i++) flights[i].shuffleCenter = center;
                return;
            }
            from.Location = e.Kind == OcgMsg.ShuffleExtra ? OcgLocation.Extra : OcgLocation.Deck;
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
            TakeFlight(kind, from, to, visible, FlightDestinationCode(to));
        }
    }

    private static uint FlightDestinationCode(OcgCardRef to)
    {
        if (to.Location == OcgLocation.Extra) return FaceUpExtra(to) ? to.Code : 0;
        bool hidden = to.Location == OcgLocation.Deck || to.Location == OcgLocation.Hand && to.Controller != 0 ||
            (to.Location & OcgLocation.Overlay) == 0 && to.Location != OcgLocation.Grave &&
            (to.Position & OcgPosition.FaceDown) != 0;
        return hidden ? 0 : to.Code;
    }

    private void TakeFlight(MotionKind kind, OcgCardRef from, OcgCardRef to, uint start, uint end,
        float direction = 1, bool centered = false)
    {
        var key = centered ? (0, CardZone.Monster, 0) : PlaybackAnchor(from);
        if (!playbackAnchors.TryGetValue(key, out var source)) return;
        if (!centered && FaceUpExtra(from)) source = (RectTransform)source.GetChild(source.childCount - 1);
        var layer = BoardCanvas.animationLayer;
        if (flightCount == flights.Count)
        {
            var view = DuelCardView.CreateFrom(duelCardViewPrefab, layer);
            view.Fit();
            var root = (RectTransform)view.GetComponentInParent<prefab_DuelCardView>().transform;
            root.anchorMin = root.anchorMax = layer.pivot;
            root.pivot = layer.pivot;
            if (!root.TryGetComponent<CanvasGroup>(out var group)) group = root.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            view.EnableFlightRaycasts();
            var pointer = root.gameObject.AddComponent<CardPointer>();
            pointer.board = this;
            var created = new Flight { rect = root, view = view, pointer = pointer,
                aspect = view.Rect.GetComponent<AspectRatioFitter>().aspectRatio };
            pointer.inspect = () => InspectFlight(created);
            flights.Add(created);
        }
        var f = flights[flightCount++];
        f.slot = -1;
        f.pointer.boardSlot = -1;
        f.shuffleCenter = null;
        f.progress = 0;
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
        f.rect.GetComponent<CanvasGroup>().blocksRaycasts = !outlineOnly;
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
        BindMotionCard(f.view, card, art);
    }

    private void BindMotionCard(DuelCardView view, CardsDB.CardInfo card, string art)
    {
        Sprite face = null;
        if (card != null)
        {
            if (!artwork.TryGetCached(card, art, out var sprite, thumb: true)) sprite = artwork.Get(card, art);
            face = artwork.Face(card, sprite);
        }
        view.Artwork = artwork;
        view.Bind(card, face, card == null ? artwork.Back() : null, fallbackBack, card == null, false);
        if (card != null)
        {
            view.SetAttributeIcon(artwork.Attribute(card));
            view.SetName(DuelNames.Card(card));
        }
    }

    // A field-to-field sequence may move the same physical card twice.
    private bool MovingAgain(OcgLogEntry entry)
    {
        if (entry.Kind != OcgMsg.Move) return false;
        int slot = PlaybackSlot(entry.From);
        for (int i = 0; slot >= 0 && i < flightCount; i++)
            if (flights[i].slot == slot) return true;
        return false;
    }

    private static void Unmask(Flight f)
    {
        if (f.masked) f.masked.alpha = f.previousAlpha;
        f.masked = null;
    }

    private void RefreshFlightTargets(int previousCount)
    {
        for (int i = previousCount - 1; i >= 0; i--) Unmask(flights[i]);
        RenderPlaybackBoard();
        for (int i = 0; i < previousCount; i++) SetFlightTarget(flights[i]);
    }

    private void LaunchFlight(Flight f)
    {
        if (f.centered)
        {
            f.motion = DuelCardAnimator.Play(BoardCanvas.animationSettings, f.kind, f.rect, f.rect.position,
                f.rect.localScale, f.rect.localEulerAngles.z);
            return;
        }
        if (!SetFlightTarget(f)) return;
        System.Action flip = f.startCode == f.endCode ? null : () => BindFlight(f, f.endCode);
        System.Action conceal = f.kind == MotionKind.Reveal && flip != null ? () => BindFlight(f, f.startCode) : null;
        f.motion = DuelCardAnimator.Play(BoardCanvas.animationSettings, f.kind, f.rect, f.endPosition, f.endScale,
            f.endAngle, flip, f.kind == MotionKind.Search && f.endCode != 0, f.direction, conceal: conceal,
            flight: f.slot >= 0 ? f : null);
    }

    private bool SetFlightTarget(Flight f)
    {
        if (f.slot >= 0) f.destination = playbackRefs[f.slot];
        if (!playbackAnchors.TryGetValue(PlaybackAnchor(f.destination), out var target)) return false;
        if (FaceUpExtra(f.destination)) target = (RectTransform)target.GetChild(target.childCount - 1);
        f.endPosition = target.TransformPoint(target.rect.center);
        f.endScale = FlightScale(f, target);
        f.endAngle = (Quaternion.Inverse(BoardCanvas.animationLayer.rotation) * target.rotation).eulerAngles.z;
        if (MaskDestination(f.kind, f.destination.Location, f.startCode == f.endCode))
        {
            // Hand concealment artwork is a sibling of Art. Hide the whole tile during the shuffle.
            Transform masked = f.kind == MotionKind.Shuffle ? target.parent : target;
            if (!masked.TryGetComponent<CanvasGroup>(out var mask)) mask = masked.gameObject.AddComponent<CanvasGroup>();
            f.masked = mask;
            f.previousAlpha = mask.alpha;
            mask.alpha = 0;
        }
        return true;
    }

    private void AdvanceFlights(int first)
    {
        bool landed = false;
        for (int i = flightCount - 1; i >= first; i--)
        {
            var f = flights[i];
            if (f.motion != null && f.motion.MoveNext()) continue;
            landed |= pendingPileArrivals.Remove(f.slot);
            ReleaseFlight(f);
            flights[i] = flights[--flightCount];
            flights[flightCount] = f;
        }
        if (landed) RefreshFlightTargets(flightCount);
    }

    private static void ReleaseFlight(Flight f)
    {
        Unmask(f);
        f.motion = null;
        f.progress = 1;
        if (!f.rect) return;
        DuelCardAnimator.Reset(f.rect);
        f.rect.gameObject.SetActive(false);
    }

    private void ReleaseFlights()
    {
        pendingPileArrivals.Clear();
        while (flightCount > 0) ReleaseFlight(flights[--flightCount]);
    }
}
