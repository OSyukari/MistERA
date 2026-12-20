using System.Collections.Generic;
using MistEra.Duels.Ocg;
using UnityEngine;

public abstract partial class scr_Menu_DuelCanvas
{
    private readonly List<DuelHistoryRow> eventRows = new();
    private readonly List<DuelHistoryMovement> movementRows = new();
    private int movementCount;
    private readonly List<scr_HoverableText> transitions = new();
    private readonly Stack<int> newerEnds = new();
    private int eventCount, transitionCount, historyEnd, latestCount;
    private OcgDuelHost historyHost;

    private void ReleaseOcgHistory()
    {
        for (int i = eventCount - 1; i >= 0; --i) eventRows[i].gameObject.SetActive(false);
        for (int i = 0; i < transitionCount; ++i) transitions[i].gameObject.SetActive(false);
        for (int i = 0; i < movementCount; ++i) movementRows[i].gameObject.SetActive(false);
        eventCount = transitionCount = movementCount = 0;
        historyHost = null;
        newerEnds.Clear();
    }

    private static bool PlacementPair(OcgLogEntry move, OcgLogEntry action)
    {
        // A Spell/Trap activation is announced after placement or flipping the set card.
        // Only pair an adjacent, publicly identified card at the exact triggering slot.
        if (action.Kind == OcgMsg.Chaining)
            return action.From.Location == OcgLocation.SZone && move.To.Location == OcgLocation.SZone &&
                move.To.Sequence == action.From.Sequence && move.To.Controller == action.From.Controller &&
                move.Code != 0 && move.Code == action.Code && (move.To.Position & OcgPosition.FaceUp) != 0 &&
                ((move.Kind == OcgMsg.Move && move.From.Location == OcgLocation.Hand) ||
                 (move.Kind == OcgMsg.PosChange && (move.From.Position & OcgPosition.FaceDown) != 0));
        return move.Kind == OcgMsg.Move && move.Group == action.Group &&
            (action.Kind == OcgMsg.Summoning || action.Kind == OcgMsg.SpSummoning ||
             action.Kind == OcgMsg.FlipSummoning || action.Kind == OcgMsg.Set) &&
            move.To.Location != 0 && move.To.Location == action.To.Location &&
            move.To.Controller == action.To.Controller && move.To.Sequence == action.To.Sequence &&
            (move.Code == action.Code || move.Code == 0 || action.Code == 0);
    }

    // A full chain is indivisible, including a single chain longer than the usual page.
    private static int HistoryStart(List<OcgLogEntry> log, int end)
    {
        int start = end;
        int remaining = HistoryPageSize;
        while (start > 0 && remaining > 0)
        {
            var e = log[--start];
            if (e.Kind != OcgMsg.StageNotify || e.Text == null || !e.Text.StartsWith("duel:", System.StringComparison.Ordinal))
                --remaining;
        }
        while (start > 0 && start < end &&
            ((log[start].Group > 0 && log[start - 1].Group == log[start].Group) ||
             PlacementPair(log[start - 1], log[start]))) --start;
        return start;
    }

    private void DrawOcgHistory(OcgDuelHost host)
    {
        var col = BoardCanvas.historyColumn;
        col.historyPaneLayout.gameObject.SetActive(true);
        col.historyContent.gameObject.SetActive(true);
        int visibleCount = playbackHost == host ? playbackHistoryEnd : host.Log.Count;
        if (historyHost != host || latestCount != visibleCount)
        {
            newerEnds.Clear();
            historyHost = host;
            latestCount = historyEnd = visibleCount;
        }
        historyCount = -1;
        ClearRows(col.historyContent);
        col.olderButton.gameObject.SetActive(false);
        col.newerButton.gameObject.SetActive(false);
        foreach (var block in historyBlocks) block.root.gameObject.SetActive(false);
        int start = HistoryStart(host.Log, historyEnd);
        if (start > 0)
        {
            BindButton(col.historyContent, col.olderButton, DuelText("older"), () =>
            {
                newerEnds.Push(historyEnd);
                historyEnd = start;
                DrawOcgHistory(host);
            });
            col.olderButton.transform.SetAsFirstSibling();
        }

        RenderHistoryEvents(col, host.Log, start, historyEnd);
        if (newerEnds.Count != 0)
        {
            BindButton(col.historyContent, col.newerButton, DuelText("newer"), () =>
            {
                historyEnd = newerEnds.Pop();
                DrawOcgHistory(host);
            });
            col.newerButton.transform.SetAsLastSibling();
        }
        ResetDuelScroll(col.historyContent);
    }

    private void RenderHistoryEvents(initScript_DuelHistoryColumn col, List<OcgLogEntry> log, int start, int end)
    {
        int oldRows = eventCount, oldTransitions = transitionCount, oldMoves = movementCount;
        eventCount = transitionCount = movementCount = 0;
        DuelHistoryRow root = null, link = null;
        int group = 0;
        for (int i = start; i < end; ++i)
        {
            var e = log[i];
            bool pair = i + 1 < end && PlacementPair(e, log[i + 1]);
            var move = e;
            if (pair)
            {
                e = log[++i];
                if (e.Kind == OcgMsg.Chaining)
                {
                    e.From = move.From;
                    move.Link = e.Link;
                }
            }
            bool child = root != null && group > 0 && group == e.Group;
            bool newLink = e.Kind == OcgMsg.Chaining || e.Kind == OcgMsg.ChainSolving || e.Kind == OcgMsg.ChainEnd;
            if (!child || newLink) link = null;
            var parent = !child ? col.historyContent : link != null ? link.flatActions : root.indentedActions;
            if (e.Kind == OcgMsg.Move || e.Kind == OcgMsg.Swap)
            {
                bool selfCost = child && i > start && IsActivationCost(log[i - 1], e);
                BindMovement(col, parent, e, selfCost);
                continue;
            }
            bool hasDetail = pair || (i + 1 < end && IsActivationCost(e, log[i + 1]));
            string text = hasDetail ? CompactHistoryAction(e) : OcgHistoryText(e);
            if (string.IsNullOrEmpty(text)) continue;
            if (e.Kind == OcgMsg.NewTurn || e.Kind == OcgMsg.NewPhase)
            {
                if (transitionCount == transitions.Count)
                    transitions.Add(Instantiate(col.transitionPrefab, col.historyContent, false));
                var heading = transitions[transitionCount++];
                heading.gameObject.SetActive(true);
                heading.transform.SetAsLastSibling();
                heading.SetText(text);
                group = 0;
                root = link = null;
                continue;
            }
            var row = BindHistoryRow(col, parent, e, text);
            if (!child)
            {
                root = row;
                group = e.Group;
            }
            else if (newLink) link = row;
            if (pair)
                BindMovement(col, child ? row.flatActions : row.indentedActions, move, true);
        }
        for (int i = movementCount; i < oldMoves; i++) movementRows[i].gameObject.SetActive(false);
        for (int i = eventCount; i < oldRows; i++) eventRows[i].gameObject.SetActive(false);
        for (int i = transitionCount; i < oldTransitions; i++) transitions[i].gameObject.SetActive(false);
    }

    private DuelHistoryRow BindHistoryRow(initScript_DuelHistoryColumn col, RectTransform parent, OcgLogEntry e, string text)
    {
        if (eventCount == eventRows.Count) eventRows.Add(Instantiate(col.eventPrefab, parent, false));
        var row = eventRows[eventCount++];
        parent.gameObject.SetActive(true);
        row.Begin(parent, text, OcgHistoryTip(e));
        return row;
    }

    private static bool IsActivationCost(OcgLogEntry action, OcgLogEntry move) =>
        action.Kind == OcgMsg.Chaining && move.Kind == OcgMsg.Move && (move.Reason & 0x80) != 0 &&
        action.Group == move.Group && action.Link == move.Link && action.Seat == move.Seat &&
        action.Code != 0 && action.Code == move.Code && action.From.Location == move.From.Location &&
        action.From.Sequence == move.From.Sequence;

    private void BindMovement(initScript_DuelHistoryColumn col, RectTransform parent, OcgLogEntry e, bool associated)
    {
        if (movementCount == movementRows.Count) movementRows.Add(Instantiate(col.movementPrefab, parent, false));
        var row = movementRows[movementCount++];
        parent.gameObject.SetActive(true);
        string tip = OcgHistoryTip(e);
        string title = associated ? null : MovementHeading(e);
        string from = MovementZone(e.From);
        string to = MovementZone(e.To);
        string detail = HistoryPosition(e.To);
        if (e.Kind == OcgMsg.PosChange)
        {
            // A set Spell/Trap turns face up in the same slot.
            from = null;
        }
        if (associated && (e.Reason & 0x80) != 0)
            detail = HistoryJoin(detail, MovementCost(e));
        row.Bind(parent, title, from, e.Kind == OcgMsg.Swap ? "↔" : "→", to, detail, tip);
        BindZone(row.source, e.From);
        BindZone(row.destination, e.To);
    }

    private static void BindZone(DuelHistoryIcon icon, OcgCardRef card)
    {
        icon.gameObject.SetActive(card.Location != 0);
        if (card.Location != 0)
            icon.Bind(card.Location, card.Sequence, card.Controller == 1,
                OcgLocationTip(card.Location, card.Sequence, card.Controller), (card.Position & OcgPosition.FaceDown) != 0);
    }
}
