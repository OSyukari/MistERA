using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using BoardCard = MistEra.Duels.EraDuelHost.BoardCard;
using Callback = System.Action;
using Card = CardsDB.CardInfo;
using DuelPage = DuelSession.Page;

public abstract partial class scr_Menu_DuelCanvas
{
    // Input is transient. Replaying a committed command must never restore a
    // private choice window, or expose the last viewer's hand to the next one.
    private enum BoardWindow { None, Command, Pile, Choices, Roles, Chain, Responses, Phases, Exit, Position, DebugMenu, DebugBrowse }
    private int pendingColumn = -1;
    private EraDuelHost boardSession;
    private BoardCard[] boardSnapshot;
    private IReadOnlyList<Move> boardMoves;
    private List<(string label, string tooltip, Callback run)> boardOptions;
    private bool boardBusy;
    private string boardComboStatus;
    private int boardStep, boardFocus = -1, placement = -1, pendingPick = -1;
    private Move placingMove;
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
    private int continuationTicket;
    private Vector2? menuPoint;
    private bool holdLinkedPreview;
    private CardPointer hoveredBoardPointer;
    private DuelBoardSelection selection;
    private readonly List<int> gridSlots = new List<int>();
    private static readonly string[] phaseCodes = { "DP", "SP", "MP1", "BP", "MP2", "EP" };
    private static readonly string[] phaseNames = { "Draw", "Standby", "Main", "Battle", "Main 2", "End" };

    private void ClearBoardFocus()
    {
        decisionWindow = BoardWindow.None;
        decisionFolded = false;
        folderFolded = false;
        decisionCancel = null;
        boardFocus = placement = pendingPick = pendingColumn = -1;
        holdLinkedPreview = false;
        boardWindow = BoardWindow.None;
        selection = null;
        placingMove = default;
        gridSlots.Clear();
        ocgPicks.Clear();
        ocgPlaced.Clear();
        ocgCommandOverPile = false;
        ClearOcgDebugFocus();
    }

    private void RefreshBoardIfLive(bool popupOnly = false)
    {
        if (duelHost != null || OcgMatch) DrawBoard(popupOnly);
    }

    private bool CancelBoardInput()
    {
        if (boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.Exit or BoardWindow.DebugMenu or BoardWindow.DebugBrowse)
        {
            ClearOcgDebugFocus();
            boardWindow = boardWindow == BoardWindow.Exit ? beforeExit :
                decisionFolded ? BoardWindow.None : decisionWindow;
            RefreshBoardIfLive();
            return true;
        }
        if (ocgDebugPlacing)
        {
            ClearOcgDebugFocus();
            RefreshBoardIfLive();
            return true;
        }
        if (boardWindow == decisionWindow && decisionWindow != BoardWindow.None)
        {
            decisionFolded = true;
            boardWindow = BoardWindow.None;
            RefreshBoardIfLive();
            return true;
        }
        if (boardWindow == BoardWindow.None && selection == null && placement < 0 && pendingPick < 0)
            return false;
        ClearBoardFocus();
        RefreshBoardIfLive();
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
            RefreshBoardIfLive(true);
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
        if (item.card != null) Preview(item.card, duelHost != null ? duelHost.BoardActor(item) : OcgBoardActor(item), item.name, slot);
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

    private static string CommandName(EraDuelHost host, Move move)
    {
        switch (move.kind)
        {
            case Kind.Normal: return BoardLabel("Normal summon");
            case Kind.Summon: return Caption("summon");
            case Kind.Set: return BoardLabel("Set");
            case Kind.Attack: return move.target < 0 ? BoardLabel("Direct attack") : Caption("attack");
            case Kind.Position: return BoardLabel("Change position");
            case Kind.Protect: return BoardLabel(move.target < 0 ? "Cancel protection" : "Protect");
            case Kind.Activate: return host.BoardAbility(move.slot, move.abilityIndex);
            default: return BoardLabel("Accept");
        }
    }

    private static readonly string[] tileDecorations =
        { "Spell", "Monster", "Extra", "Seal", "Grave", "Exile", "Stack", "Concealed" };
    private static readonly string[] tileOutlines = { "Playable", "Target", "Chosen" };

    private System.Collections.IEnumerator ContinueBoard(int ticket, Callback advance)
    {
        // Yield between links. Never execute from the middle of a UI refresh.
        do
        {
            yield return null;
            if (ticket != continuationTicket || !liveBoard || !DuelScreen || duelPage != DuelPage.Match ||
                cardPage == null || !cardPage.activeInHierarchy || duelHost != boardSession ||
                duelHost.Busy || duelHost.Finished || duelHost.RunningCombo != null && duelHost.ComboStatus != "waiting" ||
                duelPlayer != scr_System_CampaignManager.current.Player) yield break;
        } while (scr_UpdateHandler.current.Lock);
        advance();
    }

    private void DrawBoard(bool popupOnly = false)
    {
        if (OcgMatch) { DrawOcgBoard(popupOnly); return; }
        int ticket = ++continuationTicket;
        var host = duelHost;
        bool newSession = boardSession != host;
        bool changed = newSession || boardStep != host.Save.moves.Count;
        if (changed)
        {
            boardSession = host;
            boardStep = host.Save.moves.Count;
            ClearBoardFocus();
            logPage = 0;
        }
        bool refreshOptions = changed || boardSnapshot == null || boardBusy != host.Busy ||
            boardComboStatus != host.ComboStatus;
        if (refreshOptions)
        {
            if (boardSnapshot != null) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            // A new snapshot can change the viewer and the identities they may inspect.
            Preview(null, null);
            if (changed) menuPoint = null;
            boardBusy = host.Busy;
            boardComboStatus = host.ComboStatus;
            boardOptions = host.LiveBoardOptions(out boardMoves);
            boardSnapshot = host.ReadBoard(boardMoves);
            popupOnly = false;
            artwork.BeginPage();
        }
        var options = boardOptions;
        var moves = boardMoves;
        var cards = boardSnapshot;
        var sources = new HashSet<int>();
        var activations = new HashSet<int>();
        var pending = new Dictionary<int, int>();
        var phases = new int[phaseCodes.Length];
        var priority = new List<int>();
        int groupIndex = -1;
        string prompt = null;
        for (int i = 0; i < moves.Count; i++)
        {
            var m = moves[i];
            if (!host.VisibleBoardMove(m)) continue;
            if (m.kind == Kind.Invalid) prompt = options[i].label;
            else if (m.kind == Kind.Phase || m.kind == Kind.NextTurn)
            {
                int index = m.kind == Kind.NextTurn ? 0 : host.StageIndex((Phase)m.target);
                phases[index] = i + 1;
            }
            else if (m.kind == Kind.Accept && m.slot < 0 && m.materials?.Length > 0)
                groupIndex = i;
            else if (m.slot < 0) priority.Add(i);
            else if (m.kind == Kind.Accept) pending[m.slot] = i;
            else
            {
                sources.Add(m.slot);
                // Extra deck summons are highlighted like activations.
                if (m.kind == Kind.Activate || m.kind == Kind.Summon && cards[m.slot].zone == CardZone.ExtraDeck)
                    activations.Add(m.slot);
            }
        }

        int observedStep = boardStep;
        bool Current() => liveBoard && boardSession == host && duelHost == host && observedStep == host.Save.moves.Count;
        void Reset()
        {
            if (boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.Exit)
            {
                CancelBoardInput();
                return;
            }
            bool modalOnly = selection == null && pendingPick < 0 && placement < 0;
            ClearBoardFocus();
            DrawBoard(modalOnly);
        }
        void Show(BoardWindow window)
        {
            if (window is BoardWindow.Choices or BoardWindow.Responses)
            {
                decisionWindow = window;
                decisionFolded = false;
            }
            if (window is BoardWindow.Pile or BoardWindow.Chain) folderFolded = false;
            boardWindow = window;
            DrawBoard(window != BoardWindow.None);
        }
        void Execute(int index)
        {
            if (!Current()) return;
            var move = selection != null && selection.Matches.Contains(index)
                ? selection.SelectedMove(index) : moves[index];
            if (host.ReviewPhase(move) || host.ReviewExtension(move)) return;
            var columns = host.BoardPlacements(move);
            if (columns.Length == 0)
            {
                ClearBoardFocus();
                host.CommitBoardChoice(move);
                return;
            }
            placement = index;
            decisionWindow = BoardWindow.None;
            placingMove = move;
            if (columns.Length == 1 && host.BoardPlan(move).Next.choosePosition)
            {
                pendingColumn = columns[0];
                boardWindow = BoardWindow.Position;
                DrawBoard();
                return;
            }
            Show(BoardWindow.None);
        }

        // Field-only choices stay on the board. Mixed choices can also be
        // inspected as a single list grouped by their actual locations.
        void OfferPicks(IEnumerable<int> slots)
        {
            gridSlots.Clear();
            bool direct = false;
            foreach (int slot in slots)
            {
                if (InField(cards[slot])) direct = true;
                gridSlots.Add(slot);
            }
            if (direct && gridSlots.All(slot => InField(cards[slot]))) gridSlots.Clear();
            boardWindow = gridSlots.Count > 0 ? BoardWindow.Choices : BoardWindow.None;
            decisionWindow = boardWindow;
            decisionFolded = false;
        }
        if (refreshOptions && pending.Count != 0) OfferPicks(pending.Keys);
        if (refreshOptions && groupIndex >= 0 && prompt != null)
        {
            selection = new DuelBoardSelection(moves, groupIndex, true);
            OfferPicks(selection.Eligible);
        }
        void StartAction(int index)
        {
            boardFocus = moves[index].slot;
            pendingPick = -1;
            selection = new DuelBoardSelection(moves, index, true);
            if (selection.Maximum == 0) { Confirm(); return; }
            OfferPicks(selection.Eligible);
            DrawBoard();
        }
        void Confirm()
        {
            if (selection == null)
            {
                if (pendingPick >= 0) StartAction(pending[pendingPick]);
            }
            else if (selection.Advance())
            {
                OfferPicks(selection.Eligible);
                DrawBoard();
            }
            else if (selection.Matches.Count > 1) Show(BoardWindow.Roles);
            else if (selection.Matches.Count == 1) Execute(selection.Matches[0]);
        }
        bool CanConfirm() => selection == null ? pendingPick >= 0 : selection.Matches.Count != 0;
        bool CanPick(int slot) => selection == null ? pending.ContainsKey(slot) :
            selection.Eligible.Contains(slot) || selection.Selected.Contains(slot);
        int Number(int slot)
        {
            if (selection == null) return pendingPick == slot ? 1 : 0;
            for (int n = 0; n < selection.Selected.Count; n++)
                if (selection.Selected[n] == slot) return n + 1;
            return 0;
        }
        void Pick(int slot)
        {
            if (!CanPick(slot)) return;
            if (selection == null) pendingPick = pendingPick == slot ? -1 : slot;
            else if (!selection.Toggle(slot)) return;
            DrawBoard();
        }
        if (selection?.StageLabel != null) prompt = Caption(selection.StageLabel);
        bool picking = placement < 0 && (selection != null || pending.Count > 0);
        IEnumerable<int> available = selection == null ? (IEnumerable<int>)pending.Keys : selection.Eligible;
        bool fieldPick = picking && (available.Any(s => InField(cards[s])) ||
            (selection != null && selection.Selected.Any(s => InField(cards[s]))) ||
            (pendingPick >= 0 && InField(cards[pendingPick])));
        if (picking && gridSlots.Count == 0 && selection == null)
            if (pending.Keys.Any(s => !InField(cards[s]))) gridSlots.AddRange(pending.Keys);
        bool listPick = picking && gridSlots.Any(CanPick);
        string PickCount()
        {
            int min = selection?.Minimum ?? 1, max = selection?.Maximum ?? 1;
            int count = selection?.Selected.Count ?? (pendingPick < 0 ? 0 : 1);
            return string.Format(Caption("choose"), count, min == max ? min.ToString() : min + "–" + max);
        }

        void MenuAt(int slot)
        {
            if (!Current()) return;
            if (!CanOpenCardMenu(sources, slot, host.Busy, host.Finished))
            {
                PreviewBoardSlot(slot);
                // Keep the links reachable while crossing other cards on the way to the sidebar.
                holdLinkedPreview = previewSlot == slot && hasPreviewLinks;
                return;
            }
            // An open response list stays behind the card's menu.
            bool fromResponses = decisionWindow == BoardWindow.Responses && boardWindow == BoardWindow.Responses;
            ClearBoardFocus();
            if (fromResponses) decisionWindow = BoardWindow.Responses;
            boardFocus = slot;
            Show(BoardWindow.Command);
        }

        bool placing = placement >= 0;
        var plan = placing ? host.BoardPlan(placingMove) : null;
        var next = plan?.Next;
        bool grouped = plan != null && plan.steps.Count > 1 && plan.steps[0].group != 0 &&
            plan.steps.All(entry => !entry.choosePosition && entry.group == plan.steps[0].group);
        int owner = next?.seat ?? -1;
        bool backRow = next?.backRow == true;
        int Assigned(int seat, bool rear, int column)
        {
            if (!placing || column < 0) return 0;
            for (int i = 0; i < plan.Index; i++)
            {
                var entry = plan.steps[i];
                if ((seat < 0 || entry.seat == seat) && entry.backRow == rear && placingMove.columns[i] == column)
                    return i + 1;
            }
            return 0;
        }

        void Decorate(GameObject tile, string frame, string icon, bool playable, bool eligible,
            int number, bool dim, string iconLabel = null, int side = 0, bool defending = false,
            int? stat = null, CardZone zone = CardZone.None, bool thumbnail = false, bool activates = false)
        {
            var entry = boardTiles[tile];
            bool opponent = side == 1;
            entry.ShowStat(stat, defending, opponent);
            if (zone != CardZone.None && (frame == "Monster" || frame == "Spell"))
                entry.SetZoneOwner(frame, opponent);
            foreach (string child in tileDecorations)
                entry.Visible(child, child == frame || child == icon);
            // A playable card's outline follows its actual face, including rotated cards.
            if (entry.view != null)
                entry.view.SetPlayOutline(playable && !eligible && number == 0, activates);
            foreach (string marker in tileOutlines)
            {
                bool show = !thumbnail && (marker == "Target" ? eligible && number == 0 :
                    marker == "Chosen" && number > 0);
                entry.Visible(marker, show && !opponent);
                entry.Visible("Opponent" + marker, show && opponent);
            }
            entry.Visible("Badge", number > 0);
            entry.Visible("Dim", dim);
            if (entry.number != number && number > 0)
                entry.parts["Badge"].transform.Find("Number").GetComponent<scr_HoverableText>().SetText(number.ToString());
            entry.number = number;
            if (iconLabel != null)
            {
                bool newlyVisible = !entry.parts["Caption"].activeSelf;
                entry.Visible("Caption", true);
                if (newlyVisible || entry.iconLabel != iconLabel)
                    entry.parts["Caption"].GetComponent<scr_HoverableText>().SetText(iconLabel);
                entry.Visible("Full", false);
            }
            entry.iconLabel = iconLabel;
            entry.Visible("CaptionBar", entry.parts["Caption"].activeSelf);
            entry.OrientCard(zone, side, defending);
        }
        var board = BoardCanvas;
        void CardTile(Transform row, int slot, string frame = null, int destination = -1, int assigned = 0)
        {
            var item = cards[slot];
            bool known = item.card != null;
            string title = known ? item.name : BoardLabel("Hidden");
            if (row == board.sharedZones) title = DuelText(item.seat == 0 ? "p1" : "p2") + " · " + title;
            if (item.set && known) title += " · " + BoardLabel("Set");
            bool legal = placing ? destination >= 0 : picking && InField(item) && CanPick(slot);
            void Click()
            {
                if (placing) { if (legal) Place(destination, assigned); return; }
                if (picking) { if (legal) Pick(slot); return; }
                if (known || sources.Contains(slot)) MenuAt(slot);
            }
            var tile = Tile(row, item.card, title, Click, RightClickBoard, liveActor: host.BoardActor(item), liveName: item.name,
                concealed: !known || item.set, boardSlot: slot);
            if (known && !item.set)
            {
                var view = boardTiles[tile].view;
                // Markers rotate with the art. Mirroring them again would reverse P2's links.
                if (item.card.linkRating > 0) view.SetMarkers(item.card.linkMarkers, false);
                string counts = null;
                if (item.materials > 0) counts = "X×" + item.materials;
                if (item.counters > 0) counts += " ×" + item.counters;
                if (item.equippedTo >= 0) counts += " → #" + (item.equippedTo + 1);
                view.SetCounters(counts);
            }
            Decorate(tile, frame, known ? null : "Concealed", !picking && !placing && sources.Contains(slot),
                legal, placing ? assigned : Number(slot), (placing || picking) && !legal && assigned == 0,
                side: item.seat, defending: item.defending, zone: item.zone,
                stat: known && !item.set && item.zone == CardZone.Monster
                    ? (item.defending ? item.defense : item.attack) : null,
                activates: activations.Contains(slot));
        }
        void FinishPlacement()
        {
            if (!Current()) return;
            var move = placingMove;
            ClearBoardFocus();
            if (!host.CommitPlacements(move)) DrawBoard();
        }
        void Place(int column, int assigned)
        {
            if (!Current()) return;
            if (grouped && assigned > 0)
            {
                placingMove.columns = placingMove.columns.Where((_, i) => i != assigned - 1).ToArray();
                DrawBoard();
                return;
            }
            if (next == null || !next.options.Contains(column)) return;
            if (next.choosePosition)
            {
                pendingColumn = column;
                Show(BoardWindow.Position);
                return;
            }
            RecordPlacement(column, false);
        }
        void RecordPlacement(int column, bool defense)
        {
            if (!Current() || next == null || !next.options.Contains(column)) return;
            boardWindow = BoardWindow.None;
            pendingColumn = -1;
            var choices = new int[plan.Index + 1];
            placingMove.columns?.CopyTo(choices, 0);
            choices[plan.Index] = column;
            placingMove.columns = choices;
            if (next.choosePosition || placingMove.defenses != null)
            {
                var positions = new bool[choices.Length];
                placingMove.defenses?.CopyTo(positions, 0);
                positions[plan.Index] = defense;
                placingMove.defenses = positions;
            }
            // Re-run only the isolated rules fork with this exact prefix. Later
            // legal zones can change when a material leaves or an arrow moves.
            var updated = host.BoardPlan(placingMove);
            if (updated.Next != null || grouped)
                DrawBoard();
            else FinishPlacement();
        }
        void Pile(Transform row, int seat, CardZone zone)
        {
            int count = 0, preview = -1;
            bool legal = false, target = false, activates = false;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].zone != zone || cards[i].seat != seat) continue;
                count++;
                legal |= sources.Contains(i);
                activates |= activations.Contains(i);
                target |= picking && CanPick(i);
                if ((zone == CardZone.Graveyard || zone == CardZone.Banished) &&
                    (preview < 0 || cards[preview].order < cards[i].order)) preview = i;
            }
            void OpenPile()
            {
                pileSeat = seat;
                pileZone = zone;
                Show(BoardWindow.Pile);
            }
            string label = BoardLabel(zone.ToString()) + "  " + count;
            var tile = Tile(row, preview < 0 ? null : cards[preview].card, label, OpenPile, RightClickBoard,
                liveActor: preview < 0 ? null : host.BoardActor(cards[preview]),
                liveName: preview < 0 ? null : cards[preview].name,
                concealed: preview >= 0 && (cards[preview].set || cards[preview].card == null), boardSlot: preview);
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            bool hasArt = preview >= 0;
            Decorate(tile, "Spell", hasArt ? null : icon, legal && !picking && !placing, target, 0,
                placing || picking && !target, label, seat, zone: zone, activates: activates);
        }

        // Columns 0–4 already use a single physical perspective in DuelState.
        // EMZs are shared, so neither row is reflected or re-numbered for P2.
        int FindSlot(int seat, CardZone zone, int column)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var item = cards[i];
                if (item.zone != zone || seat >= 0 && item.seat != seat) continue;
                bool field = zone == CardZone.BackRow && item.column == DuelState.FieldColumn;
                if ((field ? -1 : item.column) == column) return i;
            }
            return -1;
        }

        void ZoneTile(Transform row, int seat, CardZone zone, int column, string label)
        {
            bool shared = column >= 5;
            int slot = FindSlot(seat, zone, column);
            bool legal = next != null && (shared || seat == owner) && backRow == (zone == CardZone.BackRow)
                && next.options.Contains(column);
            int assigned = Assigned(seat, zone == CardZone.BackRow, column);
            legal |= grouped && assigned > 0;
            string frame = shared ? "Extra" : zone == CardZone.BackRow ? "Spell" : "Monster";
            if (slot >= 0) CardTile(row, slot, frame, legal ? column : -1, assigned);
            else
            {
                var tile = Tile(row, null, label, () => { if (legal) Place(column, assigned); }, RightClickBoard);
                Decorate(tile, frame, "Seal", false, legal, assigned, (placing || picking) && !legal && assigned == 0,
                    label, shared ? owner : seat, zone: zone);
            }
        }
        void Seat(int seat)
        {
            bool top = seat == 1;
            Transform hand = top ? board.oppHand : board.hand;
            Transform front = top ? board.oppFront : board.frontZones;
            Transform rear = top ? board.oppBack : board.backZones;
            int held = 0;
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].zone == CardZone.Hand && cards[i].seat == seat)
                {
                    held++;
                    CardTile(hand, i);
                }
            var actor = duelRoster.ResolveDuelist(seat);
            string name = DuelText(top ? "p2" : "p1") + (actor == null ? "" : " · " + actor.FullName);
            var plate = board.Plate(top);
            if (changed)
            {
                plate.nameRow.SetText(name);
                plate.lpRow.SetText("LP " + host.Life(seat));
                plate.countRow.SetText(BoardLabel("Hand") + " " + held);

                if (newSession)
                {
                    var icon = plate.iconRoot.GetComponentInChildren<scr_CharIconBox>(true);
                    icon.gameObject.SetActive(actor != null);
                    if (actor != null) icon.BindCardIcon(actor);
                }
                var life = plate.lifeFill;
                life.anchorMax = new Vector2(Mathf.Clamp01(host.Life(seat) / 8000f), life.anchorMax.y);
                plate.turnIndicator.SetActive(host.ActiveSeat == seat);
            }
            if (top) Pile(front, seat, CardZone.Graveyard);
            else ZoneTile(front, seat, CardZone.BackRow, -1, BoardLabel("Field spell"));
            Pile(rear, seat, top ? CardZone.Deck : CardZone.ExtraDeck);
            for (int col = 0; col < 5; col++)
            {
                ZoneTile(front, seat, CardZone.Monster, col, "M" + (col + 1));
                ZoneTile(rear, seat, CardZone.BackRow, col, "S/T " + (col + 1));
            }
            if (top) ZoneTile(front, seat, CardZone.BackRow, -1, BoardLabel("Field spell"));
            else Pile(front, seat, CardZone.Graveyard);
            Pile(rear, seat, top ? CardZone.ExtraDeck : CardZone.Deck);
        }
        if (!popupOnly)
        {
            Seat(0);
            Seat(1);
            Pile(board.sharedZones, 1, CardZone.Banished);
            for (int i = 0; i < 5; i++)
            {
                if (i == 1 || i == 3) ZoneTile(board.sharedZones, -1, CardZone.Monster, i == 1 ? 5 : 6, "EMZ");
                else
                {
                    var blank = Tile(board.sharedZones, null, "", null, RightClickBoard);
                    blank.GetComponent<Image>().enabled = false;
                    Decorate(blank, null, null, false, false, 0, false);
                }
            }
            Pile(board.sharedZones, 0, CardZone.Banished);
            TrimStrip(board.oppHand);
            TrimStrip(board.hand);
            TrimStrip(board.oppBack);
            TrimStrip(board.oppFront);
            TrimStrip(board.sharedZones);
            TrimStrip(board.frontZones);
            TrimStrip(board.backZones);
            ClearRows(board.phaseRow);
            string phase = BoardLabel("Turn") + " " + host.BoardTurn + "\n" + phaseCodes[host.CurrentStage];
            void OpenPhase() => Show(BoardWindow.Phases);
            BindButton(board.phaseRow, board.openPhase, phase,
                !picking && !placing && phases.Any(v => v != 0) ? OpenPhase : (Callback)null,
                BoardLabel(phaseNames[host.CurrentStage]));
        }
        var links = host.ChainLinks().ToList();
        bool responding = !placing && !picking && host.BoardResponding && sources.Count != 0;
        if (responding && decisionWindow == BoardWindow.None)
        {
            decisionWindow = BoardWindow.Responses;
            decisionFolded = boardWindow != BoardWindow.None;
            if (!decisionFolded) boardWindow = decisionWindow;
        }
        if (!placing && !picking && boardWindow == BoardWindow.None && !responding &&
            runner != null && (host.RunningCombo == null || host.ComboStatus == "waiting"))
        {
            int automatic = host.BoardAuto;
            if (automatic >= 0)
                runner.StartCoroutine(ContinueBoard(ticket, () => Execute(automatic)));
        }
        if (!popupOnly)
        {
            if (board.debugRow != null) board.debugRow.gameObject.SetActive(false);
            ClearRows(board.timingColumn);
            board.timingColumn.gameObject.SetActive(!host.Finished);
            string timingKey = "timing " + host.BoardTiming;
            BindButton(board.timingColumn, board.timing, Caption(timingKey), () =>
            {
                if (!Current()) return;
                host.CycleBoardTiming();
                if (selection == null && placement < 0 && !picking && boardWindow != BoardWindow.Exit)
                {
                    var overlay = boardWindow;
                    ClearBoardFocus();
                    if (overlay is BoardWindow.Pile or BoardWindow.Chain)
                        boardWindow = overlay;
                    boardSnapshot = null;
                }
                DrawBoard();
            }, Caption(timingKey + " hint"));
            ClearRows(board.headerRow);
            DrawHeader();
        }
        // Status only. Every prompt, its controls and its answers live in the decision panel.
        void DrawHeader()
        {
            var hdr = board.headerRow;
            foreach (var unused in new[] { board.headerConfirm, board.headerOptions, board.headerBack,
                         board.undoPlacement, board.resolve, board.response })
                if (unused != null) unused.gameObject.SetActive(false);
            board.chain.gameObject.SetActive(false);
            AddRow(hdr, ColorDuelSeats(host.Status), null, host.TopEffectTooltip);
            if (links.Count != 0)
                BindButton(hdr, board.chain, Caption("chain") + " ×" + links.Count, () => Show(BoardWindow.Chain));
        }
        var dismiss = board.commandMenu.dismissOverlay.gameObject;
        var pointer = dismiss.GetComponent<CardPointer>();
        if (boardWindow == BoardWindow.Command && !CanOpenCardMenu(sources, boardFocus, host.Busy, host.Finished))
            ClearBoardFocus();
        bool commands = boardWindow == BoardWindow.Command || boardWindow == BoardWindow.Phases || boardWindow == BoardWindow.Exit;
        var cmdMenu = board.commandMenu;
        var pickerPopup = board.picker;
        var decision = board.decision;
        ClearRows(cmdMenu.commandsContent);
        ClearRows(decision.titleRow);
        ClearRows(pickerPopup.pickTitleRow);
        ClearRows(decision.buttonsRow);
        ClearRows(decision.optionsRow);
        decision.HideControls();
        bool folder = boardWindow is BoardWindow.Pile or BoardWindow.Chain;
        bool body = boardWindow is BoardWindow.Responses or BoardWindow.Choices;
        // Answer windows list their answers as buttons over a blocked board.
        bool answers = boardWindow is BoardWindow.Roles or BoardWindow.Position;
        // Card-less prompts outside a pick (resolve a group, review, decline, damage outcomes).
        bool idlePrompt = !picking && !placing && !host.Finished && (groupIndex >= 0 || priority.Count > 0);
        // Field picks, zones and card-less prompts keep the board clickable: title and buttons only.
        bool boardPrompt = boardWindow == BoardWindow.None && (picking || placing || idlePrompt);
        bool hasDecision = decisionWindow != BoardWindow.None || answers || picking || placing || idlePrompt;
        // A card's command menu opened from the list keeps the list showing behind it, unblocked:
        // the dismiss overlay above the panel closes the menu and returns to the list.
        bool underCommand = boardWindow == BoardWindow.Command && !decisionFolded &&
            decisionWindow is BoardWindow.Responses or BoardWindow.Choices;
        if (commands && !underCommand || answers || boardWindow == BoardWindow.None) EndSections();
        decision.SetState(hasDecision, body || answers || boardPrompt || underCommand, body || underCommand, body || answers);
        pickerPopup.ShowFolder(folder, !folderFolded);
        // Each window owns its card list.
        var sectionHost = body ? decision.choicesContent : pickerPopup.choicesContent;
        void PassResponse()
        {
            if (!Current()) return;
            if (host.BoardPass >= 0) Execute(host.BoardPass);
            else
            {
                ClearBoardFocus();
                boardSnapshot = null;
                host.PassBoardEvent();
            }
        }
        // Newest link first, numbered as on the chain.
        string ChainTip(bool clickable = true)
        {
            string tip = Caption("chain");
            for (int i = 0; i < links.Count; i++) tip += "\n" + (links.Count - i) + " · " + links[i].label;
            return clickable ? tip + "\n\n" + CoreLabel("source_hint") : tip;
        }
        void Answer(string label, Callback run, string tip = null) =>
            AddButtonRow(decision.optionsRow, decision.optionButtonPrefab, label, run, tip);
        void PriorityOptions()
        {
            foreach (int i in priority)
                Answer(ColorDuelSeats(options[i].label), () => Execute(i), options[i].tooltip);
        }
        void UndoPlacement()
        {
            if (!Current()) return;
            placingMove.columns = placingMove.columns.Take(plan.Index - 1).ToArray();
            placingMove.defenses = placingMove.defenses?.Take(plan.Index - 1).ToArray();
            DrawBoard();
        }
        decisionCancel = null;
        if (hasDecision)
        {
            var row = decision.buttonsRow;
            string title, tip = host.TopEffectTooltip;
            int titleSlot = -1;
            bool chainContext = true;
            if (boardWindow == BoardWindow.Roles)
            {
                // Grouped responses can ask for a role without a source card.
                title = prompt ?? Caption("options");
                if ((uint)boardFocus < (uint)cards.Length) titleSlot = boardFocus;
                chainContext = false;
                foreach (int i in selection.Matches)
                    Answer(ColorDuelSeats(options[i].label), () => Execute(i), options[i].tooltip);
                BindButton(row, decision.passButton, Caption("back"), Reset);
                decisionCancel = Reset;
            }
            else if (boardWindow == BoardWindow.Position)
            {
                title = (next?.name == null ? "" : next.name + " · ") + CoreLabel("position");
                chainContext = false;
                Answer(Caption("faceup attack"), () => RecordPlacement(pendingColumn, false));
                Answer(Caption("faceup defense"), () => RecordPlacement(pendingColumn, true));
                BindButton(row, decision.passButton, Caption("back"), Reset);
                decisionCancel = Reset;
            }
            else if (placing)
            {
                title = DuelText(owner == 0 ? "p1" : "p2") + (next?.name == null ? "" : " · " + next.name) +
                    " · " + Caption(grouped ? "zones" : "zone");
                if (plan.steps.Count > 1) title += " · " + string.Format(Caption("choose"), plan.Index, plan.steps.Count);
                chainContext = false;
                if (next == null) BindButton(row, decision.confirmButton, Caption("ok"), FinishPlacement);
                if (plan.Index > 0) BindButton(row, decision.undoButton, Caption("undo"), UndoPlacement);
                BindButton(row, decision.passButton, Caption("back"), Reset);
                decisionCancel = Reset;
            }
            else if (picking)
            {
                title = (prompt ?? Caption("on field")) + " · " + PickCount();
                if (CanConfirm()) BindButton(row, decision.confirmButton, Caption("ok"), Confirm);
                if (body && fieldPick) BindButton(row, decision.fieldButton, Caption("field"), () => CancelBoardInput());
                BindButton(row, decision.passButton, Caption("back"), Reset);
                decisionCancel = Reset;
                if (selection == null || groupIndex >= 0 && prompt != null) PriorityOptions();
            }
            else if (decisionWindow == BoardWindow.Responses)
            {
                title = Caption("response");
                if (host.BoardCanPass)
                {
                    BindButton(row, decision.passButton, BoardLabel("Pass"), PassResponse, Caption("pass hint"));
                    decisionCancel = PassResponse;
                }
            }
            else
            {
                title = prompt ?? host.Status;
                if (groupIndex >= 0)
                    Answer(prompt == null ? BoardLabel("Resolve") : Caption("pending"), () => StartAction(groupIndex));
                PriorityOptions();
            }
            if (chainContext && links.Count > 0)
            {
                title += " · " + links[0].label;
                titleSlot = links[0].slot;
                tip = (tip == null ? "" : tip + "\n\n") + ChainTip(false);
            }
            BindDecisionTitle(decision, null, title, tip, titleSlot, null);
            // Only prompts with a card list fold; the others stay until answered.
            if (decisionWindow != BoardWindow.None)
            {
                bool open = boardWindow == decisionWindow;
                BindButton(decision.titleRow, decision.foldButton, open ? "▽" : "△", () =>
                {
                    if (!Current()) return;
                    decisionFolded = open;
                    boardWindow = open ? BoardWindow.None : decisionWindow;
                    DrawBoard();
                }, Caption(open ? "fold" : "unfold"));
            }
        }
        pointer.click = pointer.right = Reset;
        // Modal prompts and folder views bring their own click catchers.
        dismiss.SetActive(boardWindow != BoardWindow.None && !body && !folder && !answers);
        int source = boardFocus;
        bool focused = (uint)source < (uint)cards.Length;
        bool inspect = boardWindow == BoardWindow.Command && focused && cards[source].card != null;
        // A role choice still shows its card in the sidebar.
        if (boardWindow == BoardWindow.Roles && focused && cards[source].card != null) PreviewBoardSlot(source);
        cmdMenu.commandPanel.gameObject.SetActive(commands);
        ClearRows(cmdMenu.closeInfoRow);
        cmdMenu.title.gameObject.SetActive(false);    // bound only by menus with a title
        if (commands)
        {
            ResetDuelScroll(cmdMenu.commandsContent);
            BindButton(cmdMenu.closeInfoRow, cmdMenu.closeInfoButton, "X", Reset, Caption("back"));
        }
        // Answer windows are complete: their answers were bound with the decision panel above.
        if (boardWindow == BoardWindow.None || answers) return;
        if (boardWindow == BoardWindow.Phases)
        {
            BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, BoardLabel(phaseNames[host.CurrentStage]));
            foreach (int value in phases)
            {
                if (value == 0) continue;
                int index = value - 1;
                AddRow(cmdMenu.commandsContent, ColorDuelSeats(options[index].label), () => Execute(index), options[index].tooltip);
            }
            cmdMenu.FitMatchCommands(decision.titleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Exit)
        {
            AddRow(cmdMenu.commandsContent, DuelText("leave"));
            BindButton(cmdMenu.commandsContent, cmdMenu.confirmLeaveButton, DuelText("confirm"), EndDuel, DuelText("leave_hint"));
            cmdMenu.FitMatchCommands(decision.titleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (commands)
        {
            if (!inspect)
            {
                Preview(null, null);
                AddRow(cmdMenu.commandsContent, focused ? BoardLabel("Hidden") : ColorDuelSeats(prompt ?? Caption("options")));
            }
            else
            {
                PreviewBoardSlot(source);
                BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, cards[source].name);
            }
            if (focused)
            {
                foreach (int i in DuelBoardSelection.Groups(moves, boardFocus))
                {
                    if (!host.VisibleBoardMove(moves[i])) continue;
                    AddRow(cmdMenu.commandsContent, CommandName(host, moves[i]), () => StartAction(i),
                        moves[i].kind == Kind.Activate ? host.BoardEffectTooltip(moves[i].slot, moves[i].abilityIndex) : options[i].tooltip);
                }
            }
            cmdMenu.FitMatchCommands(decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        void GridCard(Transform section, int slot)
        {
            var item = cards[slot];
            bool choice = boardWindow == BoardWindow.Choices;
            bool enabled = !choice || CanPick(slot);
            string title = item.card != null ? item.name : pending.TryGetValue(slot, out int index)
                ? ColorDuelSeats(options[index].label) : BoardLabel("Hidden");
            void Click()
            {
                if (!enabled) return;
                if (choice) Pick(slot);
                else if (picking || placing || boardWindow == BoardWindow.Chain) PreviewBoardSlot(slot);
                else MenuAt(slot);
            }
            var tile = Tile(section, item.card, title, Click, body ? (Callback)DismissDecision : Reset,
                liveActor: host.BoardActor(item), liveName: item.name, concealed: item.card == null || item.set,
                boardSlot: slot);
            Decorate(tile, null, item.card == null ? "Concealed" : null,
                boardWindow == BoardWindow.Pile && !picking && sources.Contains(slot), false,
                choice ? Number(slot) : 0, !enabled, item.card == null ? title : null, item.seat, thumbnail: true,
                activates: activations.Contains(slot));
        }
        void Groups(IEnumerable<int> slots)
        {
            foreach (var group in slots.GroupBy(slot => (cards[slot].seat, cards[slot].zone)))
            {
                string heading = DuelText(group.Key.seat == 0 ? "p1" : "p2") + " · " + BoardLabel(group.Key.zone.ToString());
                var section = BeginSection(sectionHost, heading);
                foreach (int slot in group) GridCard(section, slot);
            }
        }
        if (boardWindow == BoardWindow.Choices)
        {
            Groups(gridSlots);
            EndSections();
            return;
        }
        if (boardWindow == BoardWindow.Chain)
        {
            BindSourceTitle(pickerPopup.pickTitleRow, pickerPopup.title,
                Caption("chain") + (links.Count > 0 ? " · " + links[0].label : ""), ChainTip(),
                links.Count > 0 ? links[0].slot : -1, null);
            for (int i = 0; i < links.Count; i++)
                GridCard(BeginSection(sectionHost, ColorDuelSeats(links[i].label), host.ChainEffectTooltip(links.Count-1-i)), links[i].slot);
        }
        else if (boardWindow == BoardWindow.Responses)
        {
            Groups(sources);
        }
        else
        {
            int hidden = 0;
            var visible = new List<int>();
            foreach (int i in Enumerable.Range(0, cards.Length)
                .Where(i => cards[i].seat == pileSeat && cards[i].zone == pileZone)
                .OrderBy(i => cards[i].order))
            {
                if (cards[i].card == null || pileZone == CardZone.Deck && !sources.Contains(i)) hidden++;
                else visible.Add(i);
            }
            Groups(visible);
            BindPileTitle(pickerPopup, visible, hidden);
        }
        EndSections();
        if (folder)
        {
            // Folded views show the title row only.
            if (!folderFolded)
                BindButton(pickerPopup.pickTitleRow, pickerPopup.pickCloseButton, string.Format(CoreLabel("close_view"),
                    boardWindow == BoardWindow.Chain ? Caption("chain") : BoardLabel(pileZone.ToString())), Reset, CoreLabel("close_hint"));
            BindButton(pickerPopup.pickTitleRow, pickerPopup.foldButton, folderFolded ? "▽" : "△", () =>
            {
                if (!Current()) return;
                folderFolded = !folderFolded;
                DrawBoard(true);
            }, Caption(folderFolded ? "unfold" : "fold"));
        }
    }

}
