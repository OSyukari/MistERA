using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using BoardCard = MistEra.Duels.EraDuelHost.BoardCard;
using Callback = System.Action;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    // Input is transient. Replaying a committed command must never restore a
    // private choice window, or expose the last viewer's hand to the next one.
    private enum BoardWindow { None, Command, Pile, Choices, Roles, Chain, Responses, Phases, Exit, Position, DebugMenu, DebugBrowse }
    private BoardCard[] boardSnapshot;
    private int boardFocus = -1;
    private int pileSeat;
    private CardZone pileZone;
    private BoardWindow boardWindow;
    private BoardWindow decisionWindow;
    private BoardWindow beforeExit;
    private bool decisionFolded;
    // The open pile or chain view shows only its title row. Every view opens expanded.
    private bool folderFolded;
    // How the open decision is cancelled (pass a response, back out of a choice). Null when it cannot be.
    private Callback decisionCancel;
    private Vector2? menuPoint;
    private bool holdLinkedPreview;
    private CardPointer hoveredBoardPointer;
    private readonly List<int> gridSlots = new List<int>();
    private static readonly string[] phaseCodes = { "DP", "SP", "MP1", "BP", "MP2", "EP" };
    private static readonly string[] phaseNames = { "Draw", "Standby", "Main", "Battle", "Main 2", "End" };

    private void ClearBoardFocus()
    {
        decisionWindow = BoardWindow.None;
        decisionFolded = false;
        folderFolded = false;
        decisionCancel = null;
        boardFocus = -1;
        holdLinkedPreview = false;
        boardWindow = BoardWindow.None;
        gridSlots.Clear();
        ocgPicks.Clear();
        ocgPlaced.Clear();
        ocgCommandOverPile = false;
        ClearOcgDebugFocus();
    }

    private void DrawBoard(bool popupOnly = false)
    {
        if (OcgMatch) DrawOcgBoard(popupOnly);
    }

    private bool CancelBoardInput()
    {
        if (boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.Exit or BoardWindow.DebugMenu or BoardWindow.DebugBrowse)
        {
            ClearOcgDebugFocus();
            boardWindow = boardWindow == BoardWindow.Exit ? beforeExit :
                decisionFolded ? BoardWindow.None : decisionWindow;
            DrawBoard();
            return true;
        }
        if (ocgDebugPlacing)
        {
            ClearOcgDebugFocus();
            DrawBoard();
            return true;
        }
        if (boardWindow == decisionWindow && decisionWindow != BoardWindow.None)
        {
            decisionFolded = true;
            boardWindow = BoardWindow.None;
            DrawBoard();
            return true;
        }
        if (boardWindow == BoardWindow.None)
            return false;
        ClearBoardFocus();
        DrawBoard();
        return true;
    }

    // Right click on an open modal prompt: cancel it when the prompt allows, otherwise do nothing.
    // Callers: the decision blocker, cards in its list, and RightClickBoard while a modal prompt is open.
    private void DismissDecision()
    {
        var cancel = decisionCancel;
        if (cancel != null)
        {
            decisionCancel = null;
            cancel();
        }
    }

    private readonly List<DuelSourceHighlight> decisionFrames = new List<DuelSourceHighlight>();

    private void BindDecisionTitle(initScript_DuelDecisionPanel panel, string context, string question,
        string tip, int slot, Card fallback)
    {
        panel.questionContent.gameObject.SetActive(true);
        panel.title.gameObject.SetActive(true);
        panel.context.gameObject.SetActive(!string.IsNullOrEmpty(context));
        panel.context.SetText(string.IsNullOrEmpty(context) ? "" : ColorDuelSeats(context));
        panel.title.SetText(ColorDuelSeats(question));

        var live = (uint)slot < (uint)boardSnapshot.Length ? boardSnapshot[slot].card : null;
        if (fallback != null && live?.id != fallback.id) live = null;
        var source = live ?? fallback;
        if (live == null) slot = -1;
        var effect = BoardDescription(source, slot);
        if (!string.IsNullOrEmpty(tip)) tip = ColorDuelSeats(tip);
        if (!string.IsNullOrEmpty(effect) && effect != tip)
            tip = string.IsNullOrEmpty(tip) ? effect : tip + "\n\n" + effect;
        panel.context.SetExternalTooltip(tip);
        panel.title.SetExternalTooltip(tip);
        if (source == null) return;

        panel.titleHover.Bind(inside =>
        {
            panel.SetSourcePreview(inside);
            if (!inside)
            {
                // A pooled tile may have been reassigned before the old prompt is dismissed.
                foreach (var old in decisionFrames)
                    if (old != null) old.SetHighlighted(false);
                decisionFrames.Clear();
                if (hoveredBoardPointer == null) BoardCanvas?.cardInfo?.SetCardHovered(false);
                return;
            }
            if (slot >= 0)
            {
                foreach (var tile in boardTiles.Values)
                    if (tile.root != null && tile.root.activeInHierarchy && tile.input != null && tile.input.board == this &&
                        tile.input.boardSlot == slot && tile.card == live && !tile.hidden &&
                        tile.root.TryGetComponent<DuelSourceHighlight>(out var frame))
                    {
                        frame.SetHighlighted(true);
                        decisionFrames.Add(frame);
                    }
                PreviewBoardSlot(slot);
            }
            else Preview(source);
            BoardCanvas.cardInfo.SetCardHovered(true);
        });
    }

    // A popup title button: its text describes the window, a click shows the source card in the sidebar.
    // The board slot is preferred (live art and actor); the catalog card covers cards that left it.
    private void BindSourceTitle(Transform group, scr_SelectableText button, string text, string tip, int slot, Card card)
    {
        Callback show = null;
        if (slot >= 0 && slot < boardSnapshot.Length && boardSnapshot[slot].card != null) show = () => PreviewBoardSlot(slot);
        else if (card != null) show = () => Preview(card);
        BindButton(group, button, ColorDuelSeats(text), show, tip == null ? null : ColorDuelSeats(tip));
    }

    // Pile view title: seat, zone and counts. The tooltip lists the visible cards newest first;
    // a click shows the newest one.
    private void BindPileTitle(initScript_DuelPickerPopup picker, List<int> visible, int hidden)
    {
        var cards = boardSnapshot;
        string title = DuelText(pileSeat == 0 ? "p1" : "p2") + " · " + BoardLabel(pileZone.ToString()) +
            " ×" + (visible.Count + hidden);
        if (hidden > 0) title += " · " + BoardLabel("Hidden") + " ×" + hidden;
        var newestFirst = new List<int>(visible);
        newestFirst.Sort((a, b) => cards[b].order.CompareTo(cards[a].order));
        string tip = null;
        foreach (int slot in newestFirst) tip = (tip == null ? "" : tip + "\n") + cards[slot].name;
        if (tip != null) tip += "\n\n" + CoreLabel("source_hint");
        BindSourceTitle(picker.pickTitleRow, picker.title, title, tip, newestFirst.Count > 0 ? newestFirst[0] : -1, null);
    }

    // Right click that reached the canvas root or a board tile.
    private void RightClickBoard()
    {
        bool modal = boardWindow is BoardWindow.Roles or BoardWindow.Position ||
            decisionWindow != BoardWindow.None && boardWindow == decisionWindow;
        if (modal)
        {
            DismissDecision();
            return;
        }
        if (CancelBoardInput()) return;
        if (boardWindow == BoardWindow.None && decisionFolded && decisionWindow != BoardWindow.None)
        {
            decisionFolded = false;
            boardWindow = decisionWindow;
            DrawBoard(true);
            return;
        }
        if (boardWindow == BoardWindow.None && decisionCancel != null)
            DismissDecision();
    }

    private static bool CanOpenCardMenu(HashSet<int> sources, int slot, bool busy, bool finished)
    {
        return !busy && !finished && slot >= 0 && sources.Contains(slot);
    }

    private void PreviewBoardSlot(int slot)
    {
        var item = boardSnapshot[slot];
        if (item.card != null) Preview(item.card, OcgBoardActor(item), item.name, slot);
    }

    private void InspectBoardLink(int slot)
    {
        // A linked card is an inspection target, never a replacement for a pending choice.
        if (boardWindow == BoardWindow.Command) CancelBoardInput();
        PreviewBoardSlot(slot);
    }

    // Catalog cards are inspection targets outside the board, like linked cards.
    private void PreviewRelatedCard(Card card)
    {
        if (boardWindow == BoardWindow.Command) CancelBoardInput();
        Preview(card);
        // Keep it while crossing board cards on the way to the sidebar.
        holdLinkedPreview = true;
    }

    private void DrawDuelRelatedButton()
    {
        var card = previewCard;
        var panel = ActiveRelatedPanel;
        var switchRow = BoardCanvas.cardInfo.switchRow;
        switchRow.gameObject.SetActive(card != null && panel != null);
        if (card == null || panel == null) return;
        BindButton(switchRow, panel.openButton, BuilderText("related"),
            () => ShowRelatedPanel(card), BuilderText("related_hint"));
    }

    // Mirrors the builder's related search: every deckable card related to this one, itself included.
    private void ShowRelatedPanel(Card card)
    {
        var panel = ActiveRelatedPanel;
        if (panel == null) return;
        ClearRows(panel.rows);
        panel.gameObject.SetActive(true);
        BindLabel(panel.transform, panel.title, BuilderText("related_title", DuelNames.Card(card)));
        BindButton(panel.transform, panel.closeButton, DuelText("close"), CloseRelatedPanel, BuilderText("related_close_hint"));
        var related = new List<Card>();
        foreach (var other in DuelCatalog.Current.AllCards)
            if (DuelDecks.Deckable(other) && RelatedCards(card, other)) related.Add(other);
        foreach (var other in SortBuilderCards(related))
        {
            var target = other;
            AddRow(panel.rows, DuelNames.Card(target), () => PreviewRelatedCard(target), Description(target));
        }
        ResetDuelScroll(panel.rows);
    }

    private void CloseRelatedPanel()
    {
        var panel = ActiveRelatedPanel;
        if (panel != null) panel.gameObject.SetActive(false);
    }

    private static string BoardLabel(string key) => EraDuelHost.BoardText(key);
    private static string Caption(string key) => BoardLabel("Board " + key);
    private static bool InField(BoardCard card) =>
        card.zone == CardZone.Monster || card.zone == CardZone.BackRow;

    private static string LinkArrows(int mask, int seat = 0)
    {
        // Engine marker bits start at the controller's lower left.
        const string directions = "↙↓↘← →↖↑↗";
        string arrows = "";
        for (int i = 0; i < directions.Length; i++)
            if ((mask & (1 << i)) != 0) arrows += directions[seat == 0 ? i : 8-i];
        return arrows;
    }


    private static Quaternion BoardArtRotation(CardZone zone, int seat, bool defending)
    {
        // Picker thumbnails have no board zone and always face the viewer.
        if (zone == CardZone.None) return Quaternion.identity;
        int angle = seat == 1 ? 180 : 0;
        if (zone == CardZone.Banished || (zone == CardZone.Monster && defending)) angle += 90;
        return angle == 0 ? Quaternion.identity : Quaternion.Euler(0, 0, angle);
    }

    private static IEnumerable<(string section, int slot)> LinkedCards(BoardCard[] cards, int source)
    {
        var focus = cards[source];
        if (focus.attachedTo >= 0) yield return ("attached_to", focus.attachedTo);
        if (focus.equippedTo >= 0) yield return ("equipped_to", focus.equippedTo);
        for (int i = 0; i < cards.Length; i++)
            if (cards[i].zone != CardZone.None && cards[i].attachedTo == source)
                yield return ("materials", i);
        for (int i = 0; i < cards.Length; i++)
            if (cards[i].zone != CardZone.None && cards[i].equippedTo == source)
                yield return ("equipment", i);
    }

    private static readonly string[] tileDecorations =
        { "Spell", "Monster", "Extra", "Seal", "Grave", "Exile", "Stack", "Concealed" };
    private static readonly string[] tileOutlines = { "Playable", "Target", "Chosen" };
}
