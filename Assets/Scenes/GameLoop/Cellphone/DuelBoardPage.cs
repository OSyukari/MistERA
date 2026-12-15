using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using BoardCard = MistEra.Duels.EraDuelHost.BoardCard;
using Callback = System.Action;

public partial class scr_panel_Cellphone
{
    // Input is transient. Replaying a committed command must never restore a
    // private choice window, or expose the last viewer's hand to the next one.
    private enum BoardWindow { None, Command, Pile, Linked, Choices, Roles, Chain, Responses, Phases, Exit }
    private EraDuelHost boardSession;
    private BoardCard[] boardSnapshot;
    private IReadOnlyList<Move> boardMoves;
    private List<(string label, string tooltip, Callback run)> boardOptions;
    private bool boardBusy;
    private int boardStep, boardFocus = -1, placement = -1, pendingPick = -1;
    private Move placingMove;
    private int pileSeat;
    private CardZone pileZone;
    private BoardWindow boardWindow;
    private DuelBoardSelection selection;
    private Vector2 commandAnchor;
    private bool menuOnLeft;
    private readonly List<int> gridSlots = new List<int>();
    private static readonly string[] phaseCodes = { "DP", "SP", "MP1", "BP", "MP2", "EP" };
    private static readonly string[] phaseNames = { "Draw", "Standby", "Main", "Battle", "Main 2", "End" };

    private void ClearBoardFocus()
    {
        boardFocus = placement = pendingPick = -1;
        boardWindow = BoardWindow.None;
        selection = null;
        placingMove = default;
        gridSlots.Clear();
    }

    private bool CancelBoardInput()
    {
        if (boardWindow == BoardWindow.None && selection == null && placement < 0 && pendingPick < 0)
            return false;
        ClearBoardFocus();
        DrawBoard();
        return true;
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


    private static string CommandName(EraDuelHost host, Move move)
    {
        switch (move.kind)
        {
            case Kind.Normal: return BoardLabel("Normal summon");
            case Kind.Summon: return Caption("summon");
            case Kind.SummonDefense: return BoardLabel("Summon DEF");
            case Kind.Set: return BoardLabel("Set");
            case Kind.Attack: return move.target < 0 ? BoardLabel("Direct attack") : Caption("attack");
            case Kind.Position: return BoardLabel("Change position");
            case Kind.Protect: return BoardLabel(move.target < 0 ? "Cancel protection" : "Protect");
            case Kind.Activate: return Caption("effect") + " · " + host.BoardAbility(move.slot, move.abilityIndex);
            default: return BoardLabel("Accept");
        }
    }

    private static readonly string[] tileDecorations =
        { "Spell", "Monster", "Extra", "Seal", "Grave", "Exile", "Stack", "Concealed" };
    private static readonly string[] tileOutlines = { "Playable", "Target", "Chosen" };

    private void DrawBoard(bool popupOnly = false)
    {
        var host = duelHost;
        bool changed = boardSession != host || boardStep != host.Save.moves.Count;
        if (changed)
        {
            boardSession = host;
            boardStep = host.Save.moves.Count;
            ClearBoardFocus();
            logPage = 0;
        }
        bool refreshOptions = changed || boardSnapshot == null || boardBusy != host.Busy;
        if (refreshOptions)
        {
            if (boardSnapshot != null) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            CloseInfo();
            boardBusy = host.Busy;
            boardOptions = host.BoardOptions(out boardMoves);
            boardSnapshot = host.ReadBoard(boardMoves);
            popupOnly = false;
            artwork.BeginPage();
        }
        var options = boardOptions;
        var moves = boardMoves;
        var cards = boardSnapshot;
        var sources = new HashSet<int>();
        var pending = new Dictionary<int, int>();
        var phases = new int[phaseCodes.Length];
        var priority = new List<int>();
        int groupIndex = -1;
        string prompt = null;
        for (int i = 0; i < moves.Count; i++)
        {
            var m = moves[i];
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
            else sources.Add(m.slot);
        }

        int observedStep = boardStep;
        bool Current() => liveBoard && boardSession == host && duelHost == host && observedStep == host.Save.moves.Count;
        void Reset()
        {
            bool modalOnly = selection == null && pendingPick < 0 && placement < 0;
            ClearBoardFocus();
            DrawBoard(modalOnly);
        }
        void Show(BoardWindow window)
        {
            boardWindow = window;
            DrawBoard(window != BoardWindow.None);
        }
        void Execute(int index)
        {
            if (!Current()) return;
            var move = selection != null && selection.Matches.Contains(index)
                ? selection.SelectedMove(index) : moves[index];
            var columns = host.BoardPlacements(move);
            if (columns.Length == 0)
            {
                ClearBoardFocus();
                host.CommitBoardChoice(move);
                return;
            }
            placement = index;
            placingMove = move;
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

        var canvas = (RectTransform)cardPage.transform;
        void AnchorAt(Transform origin)
        {
            var rect = (RectTransform)origin;
            Vector3 center = canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
            menuOnLeft = center.x > canvas.rect.center.x;
            commandAnchor = canvas.InverseTransformPoint(rect.TransformPoint(
                new Vector2(menuOnLeft ? rect.rect.xMin : rect.rect.xMax, rect.rect.center.y)));
        }
        void MenuAt(int slot, Transform origin)
        {
            ClearBoardFocus();
            boardFocus = slot;
            AnchorAt(origin);
            Show(BoardWindow.Command);
        }

        bool placing = placement >= 0;
        var plan = placing ? host.BoardPlan(placingMove) : null;
        var next = plan?.Next;
        bool grouped = plan != null && plan.steps.Count > 1 && plan.steps[0].group != 0 &&
            plan.steps.All(entry => entry.group == plan.steps[0].group);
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
            int number, bool dim, string iconLabel = null, int side = 0, bool defending = false, int? stat = null)
        {
            var entry = boardTiles[tile];
            entry.ShowStat(stat, defending);
            bool opponent = side == 1;
            foreach (string child in tileDecorations)
                entry.Visible(child, child == frame || child == icon);
            foreach (string marker in tileOutlines)
            {
                bool show = marker == "Playable" ? playable && !eligible && number == 0 :
                    marker == "Target" ? eligible && number == 0 : number > 0;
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
            var area = entry.parts["Art"].transform;
            var rotation = defending ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
            if (area.localRotation != rotation) area.localRotation = rotation;
        }
        void CardTile(string row, int slot, string frame = null, int destination = -1, int assigned = 0)
        {
            var item = cards[slot];
            bool known = item.card != null;
            string title = known ? item.name : BoardLabel("Hidden");
            if (row == "Shared") title = "P" + (item.seat + 1) + " · " + title;
            if (item.set && known) title += " · " + BoardLabel("Set");
            bool legal = placing ? destination >= 0 : picking && InField(item) && CanPick(slot);
            GameObject tile = null;
            void Click()
            {
                if (placing) { if (legal) Place(destination, assigned); return; }
                if (picking) { if (legal) Pick(slot); return; }
                if (known || sources.Contains(slot)) MenuAt(slot, tile.transform);
            }
            tile = Tile(row, item.card, title, Click, Reset, liveActor: host.BoardActor(item), liveName: item.name, concealed: !known || item.set);
            if (known && !item.set)
            {
                var view = boardTiles[tile].view;
                if (item.card.linkRating > 0) view.SetMarkers(item.card.linkMarkers, item.seat == 1);
                string counts = null;
                if (item.materials > 0) counts = "X×" + item.materials;
                if (item.counters > 0) counts += " ×" + item.counters;
                if (item.equippedTo >= 0) counts += " → #" + (item.equippedTo + 1);
                view.SetCounters(counts);
            }
            Decorate(tile, frame, known ? null : "Concealed", !picking && !placing && sources.Contains(slot),
                legal, placing ? assigned : Number(slot), (placing || picking) && !legal && assigned == 0,
                side: item.seat, defending: item.defending,
                stat: known && !item.set && item.zone == CardZone.Monster
                    ? (item.defending ? item.defense : item.attack) : null);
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
            var choices = new int[plan.Index + 1];
            placingMove.columns?.CopyTo(choices, 0);
            choices[plan.Index] = column;
            placingMove.columns = choices;
            // Re-run only the isolated rules fork with this exact prefix. Later
            // legal zones can change when a material leaves or an arrow moves.
            var updated = host.BoardPlan(placingMove);
            if (updated.Next != null || grouped)
                DrawBoard();
            else FinishPlacement();
        }
        void Pile(string row, int seat, CardZone zone)
        {
            int count = 0, preview = -1;
            bool legal = false, target = false;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].zone != zone || cards[i].seat != seat) continue;
                count++;
                legal |= sources.Contains(i);
                target |= picking && CanPick(i);
                if ((zone == CardZone.Graveyard || zone == CardZone.Banished) &&
                    (preview < 0 || cards[preview].order < cards[i].order)) preview = i;
            }
            void OpenPile()
            {
                if (placing) return;
                if (picking) { if (target) Show(BoardWindow.Choices); return; }
                pileSeat = seat;
                pileZone = zone;
                Show(BoardWindow.Pile);
            }
            string label = BoardLabel(zone.ToString()) + "  " + count;
            var tile = Tile(row, preview < 0 ? null : cards[preview].card, label, OpenPile, Reset,
                liveActor: preview < 0 ? null : host.BoardActor(cards[preview]),
                liveName: preview < 0 ? null : cards[preview].name,
                concealed: preview >= 0 && (cards[preview].set || cards[preview].card == null));
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            bool hasArt = preview >= 0;
            Decorate(tile, "Spell", hasArt ? null : icon, legal && !picking && !placing, target, 0,
                placing || picking && !target, label, seat);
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

        void ZoneTile(string row, int seat, CardZone zone, int column, string label)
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
                var tile = Tile(row, null, label, () => { if (legal) Place(column, assigned); }, Reset);
                Decorate(tile, frame, "Seal", false, legal, assigned, (placing || picking) && !legal && assigned == 0, label, shared ? owner : seat);
            }
        }
        void Seat(int seat)
        {
            bool top = seat == 1;
            string hand = top ? "OppHand" : "Hand";
            string front = top ? "OppFront" : "Front";
            string rear = top ? "OppBack" : "Back";
            int held = 0;
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].zone == CardZone.Hand && cards[i].seat == seat)
                {
                    held++;
                    CardTile(hand, i);
                }
            var actor = duelRoster.ResolveDuelist(seat);
            string name = "P" + (seat + 1) + (actor == null ? "" : " · " + actor.FullName);
            string bar = top ? "Top" : "Bottom";
            if (changed)
            {
                ClearBoardRows(bar + "Name");
                ClearBoardRows(bar + "LP");
                ClearBoardRows(bar + "Count");
                Row(bar + "Name", name);
                Row(bar + "LP", "LP " + host.Life(seat));
                Row(bar + "Count", BoardLabel("Hand") + " " + held);
                var face = Zone(bar + "Portrait");
                if (face.childCount == 0) Portrait(face, actor);
                var life = (RectTransform)Zone(bar + "Life");
                life.anchorMax = new Vector2(Mathf.Clamp01(host.Life(seat) / 8000f), life.anchorMax.y);
                Zone(bar + "Turn").gameObject.SetActive(host.ActiveSeat == seat);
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
            Pile("Shared", 1, CardZone.Banished);
            for (int i = 0; i < 5; i++)
            {
                if (i == 1 || i == 3) ZoneTile("Shared", -1, CardZone.Monster, i == 1 ? 5 : 6, "EMZ");
                else
                {
                    var blank = Tile("Shared", null, "", null, Reset);
                    blank.GetComponent<Image>().enabled = false;
                    Decorate(blank, null, null, false, false, 0, false);
                }
            }
            Pile("Shared", 0, CardZone.Banished);
            foreach (var pair in boardStrips)
                if (!pair.Key.StartsWith("Choices", System.StringComparison.Ordinal)) pair.Value.Trim();
            ClearBoardRows("Phase");
            string phase = BoardLabel("Turn") + " " + host.BoardTurn + "\n" + phaseCodes[host.CurrentStage];
            scr_SelectableText phaseButton = null;
            void OpenPhase()
            {
                AnchorAt(phaseButton.transform);
                Show(BoardWindow.Phases);
            }
            phaseButton = FixedButton("Phase", "OpenPhase", phase,
                !picking && !placing && phases.Any(v => v != 0) ? OpenPhase : (Callback)null,
                BoardLabel(phaseNames[host.CurrentStage]));
        }
        void ConfirmControls(string zone)
        {
            Row(zone, PickCount());
            bool picker = zone == "PickButtons";
            if (CanConfirm()) FixedButton(zone, picker ? "PickConfirm" : "HeaderConfirm", Caption("ok"), Confirm);
            if (picker && fieldPick)
                FixedButton(zone, "PickField", Caption("field"), () => Show(BoardWindow.None));
            if (!picker && listPick)
                FixedButton(zone, "HeaderOptions", Caption("options"), () => Show(BoardWindow.Choices));
            FixedButton(zone, picker ? "PickBack" : "HeaderBack", Caption("back"), Reset);
        }
        var links = host.ChainLinks().ToList();
        if (!popupOnly)
        {
            ClearBoardRows("Header");
            DrawHeader();
        }
        void DrawHeader()
        {
            if (placing)
            {
                if (next != null)
                {
                    string card = next.name == null ? "" : next.name + " · ";
                    Row("Header", "P" + (owner + 1) + " · " + card + Caption(grouped ? "zones" : "zone"));
                }
                if (plan.steps.Count > 1)
                    Row("Header", string.Format(Caption("choose"), plan.Index, plan.steps.Count));
                if (next == null) FixedButton("Header", "HeaderConfirm", Caption("ok"), FinishPlacement);
                if (plan.Index > 0)
                    FixedButton("Header", "UndoPlacement", Caption("undo"), () => {
                        placingMove.columns = placingMove.columns.Take(plan.Index - 1).ToArray();
                        DrawBoard();
                    });
                FixedButton("Header", "HeaderBack", Caption("back"), Reset);
            }
            else if (picking)
            {
                Row("Header", prompt ?? Caption("on field"));
                ConfirmControls("Header");
                if (selection == null || groupIndex >= 0 && prompt != null)
                    foreach (int i in priority) Row("Header", options[i].label, () => Execute(i), options[i].tooltip);
            }
            else
            {
                Row("Header", prompt ?? host.Status);
                if (groupIndex >= 0)
                    FixedButton("Header", "Resolve", prompt == null ? BoardLabel("Resolve") : Caption("pending"),
                        () => StartAction(groupIndex));
                if (links.Count != 0)
                    FixedButton("Header", "Chain", Caption("chain") + " ×" + links.Count, () => Show(BoardWindow.Chain));
                foreach (int index in priority)
                {
                    var option = options[index];
                    Row("Header", option.label, () => Execute(index), option.tooltip);
                }
                if (sources.Count > 0 && !phases.Any(v => v != 0))
                    FixedButton("Header", "Response", Caption("response"), () => Show(BoardWindow.Responses));
            }

        }
        var dismiss = Zone("Dismiss").gameObject;
        var pointer = dismiss.GetComponent<CardPointer>();
        bool commands = boardWindow == BoardWindow.Command || boardWindow == BoardWindow.Roles ||
            boardWindow == BoardWindow.Phases || boardWindow == BoardWindow.Exit;
        ClearBoardRows("Commands");
        ClearBoardRows("CommandTitle");
        ClearBoardRows("PickTitle");
        ClearBoardRows("PickButtons");
        if (commands || boardWindow == BoardWindow.None) EndSections();
        if (!Zone("Picker").gameObject.activeSelf)
            ((RectTransform)Zone("Choices")).anchoredPosition = Vector2.zero;
        pointer.click = pointer.right = Reset;
        dismiss.SetActive(boardWindow != BoardWindow.None);
        Zone("Command").gameObject.SetActive(commands);
        Zone("Picker").gameObject.SetActive(dismiss.activeSelf && !Zone("Command").gameObject.activeSelf);
        if (!dismiss.activeSelf) return;
        IEnumerable<int> Linked(int slot)
        {
            var focus = cards[slot];
            if (focus.attachedTo >= 0) yield return focus.attachedTo;
            if (focus.equippedTo >= 0) yield return focus.equippedTo;
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].zone != CardZone.None && (cards[i].attachedTo == slot || cards[i].equippedTo == slot))
                    yield return i;
        }
        if (boardWindow == BoardWindow.Phases)
        {
            Row("CommandTitle", BoardLabel(phaseNames[host.CurrentStage]));
            foreach (int value in phases)
            {
                if (value == 0) continue;
                int index = value - 1;
                Row("Commands", options[index].label, () => Execute(index), options[index].tooltip);
            }
            FixedButton("Commands", "CommandBack", Caption("back"), Reset);
            PositionCommands(canvas);
            return;
        }
        if (boardWindow == BoardWindow.Exit)
        {
            Row("CommandTitle", DuelText("leave"));
            FixedButton("Commands", "Resume", DuelText("resume"), Reset);
            FixedButton("Commands", "ConfirmLeave", DuelText("confirm"), EndDuel, DuelText("leave_hint"));
            PositionCommands(canvas, true);
            return;
        }
        if (commands)
        {
            var focus = cards[boardFocus];
            Row("CommandTitle", focus.card == null ? BoardLabel("Hidden") : focus.name);
            if (boardWindow == BoardWindow.Roles)
            {
                foreach (int i in selection.Matches)
                    Row("Commands", options[i].label, () => Execute(i), options[i].tooltip);
            }
            else
            {
                foreach (int i in DuelBoardSelection.Groups(moves, boardFocus))
                    Row("Commands", CommandName(host, moves[i]), () => StartAction(i), options[i].tooltip);
                if (focus.card != null)
                    FixedButton("Commands", "Inspect", Caption("inspect"), () =>
                    {
                        Zone("CardInfo").gameObject.SetActive(true);
                        Preview(focus.card, host.BoardActor(focus), focus.name);
                    });
                if (Linked(boardFocus).Any())
                    FixedButton("Commands", "Stack", Caption("stack"), () => Show(BoardWindow.Linked));
                if (focus.counters > 0) Row("Commands", BoardLabel("Counters") + " ×" + focus.counters);
            }
            FixedButton("Commands", "CommandBack", Caption("back"), Reset);
            PositionCommands(canvas);
            return;
        }

        void GridCard(string zone, int slot)
        {
            var item = cards[slot];
            bool choice = boardWindow == BoardWindow.Choices;
            bool enabled = !choice || CanPick(slot);
            string title = item.card != null ? item.name : pending.TryGetValue(slot, out int index)
                ? options[index].label : BoardLabel("Hidden");
            GameObject tile = null;
            void Click()
            {
                if (!enabled) return;
                if (choice) Pick(slot);
                else MenuAt(slot, tile.transform);
            }
            tile = Tile(zone, item.card, title, Click, Reset,
                liveActor: host.BoardActor(item), liveName: item.name, concealed: item.card == null || item.set);
            Decorate(tile, item.zone == CardZone.ExtraDeck ? "Extra" : "Monster",
                item.card == null ? "Concealed" : null, !choice && sources.Contains(slot), choice && enabled,
                choice ? Number(slot) : 0, !enabled, item.card == null ? title : null, item.seat);
        }
        void Groups(IEnumerable<int> slots)
        {
            foreach (var group in slots.GroupBy(slot => (cards[slot].seat, cards[slot].zone)))
            {
                string heading = "P" + (group.Key.seat + 1) + " · " + BoardLabel(group.Key.zone.ToString());
                string section = BeginSection(heading);
                foreach (int slot in group) GridCard(section, slot);
            }
        }
        if (boardWindow == BoardWindow.Choices)
        {
            Row("PickTitle", prompt ?? Caption("pick"));
            Groups(gridSlots);
            EndSections();
            ConfirmControls("PickButtons");
            if (selection == null || groupIndex >= 0 && prompt != null)
                foreach (int i in priority) Row("PickButtons", options[i].label, () => Execute(i), options[i].tooltip);
            return;
        }
        if (boardWindow == BoardWindow.Chain)
        {
            Row("PickTitle", Caption("chain"));
            foreach (var link in links) GridCard(BeginSection(link.label), link.slot);
        }
        else if (boardWindow == BoardWindow.Responses)
        {
            Row("PickTitle", Caption("response"));
            Groups(sources);
        }
        else if (boardWindow == BoardWindow.Linked)
        {
            Row("PickTitle", Caption("stack"));
            Groups(Linked(boardFocus).Distinct());
        }
        else
        {
            int hidden = 0;
            var visible = new List<int>();
            Row("PickTitle", "P" + (pileSeat + 1) + " · " + BoardLabel(pileZone.ToString()));
            foreach (int i in Enumerable.Range(0, cards.Length)
                .Where(i => cards[i].seat == pileSeat && cards[i].zone == pileZone)
                .OrderBy(i => cards[i].order))
            {
                if (cards[i].card == null || pileZone == CardZone.Deck && !sources.Contains(i)) hidden++;
                else visible.Add(i);
            }
            Groups(visible);
            if (hidden > 0) Row("PickTitle", BoardLabel("Hidden") + " ×" + hidden);
        }
        EndSections();
        FixedButton("PickButtons", "PickClose", Caption("close"), Reset);
    }

    private void PositionCommands(RectTransform canvas, bool centered = false)
    {
        var panel = (RectTransform)Zone("Command");
        var content = (RectTransform)Zone("Commands");
        var viewport = (RectTransform)content.parent;
        panel.sizeDelta = menuSize;
        ((RectTransform)Zone("CommandTitle")).anchorMin = menuTitleMin;
        viewport.anchorMax = menuContentMax;
        content.anchoredPosition = Vector2.zero;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float height = Mathf.Min(panel.rect.height,
            LayoutUtility.GetPreferredHeight(content) + panel.rect.height - viewport.rect.height);
        // Keep the header at its prefab height while collapsing unused menu space.
        float ratio = panel.rect.height / height;
        foreach (var child in new[] { viewport, (RectTransform)Zone("CommandTitle") })
        {
            var min = child.anchorMin;
            var max = child.anchorMax;
            if (child != viewport) min.y = 1 - (1 - min.y) * ratio;
            max.y = 1 - (1 - max.y) * ratio;
            child.anchorMin = min;
            child.anchorMax = max;
        }
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        if (centered) { panel.anchoredPosition = Vector2.zero; return; }
        var half = panel.rect.size / 2;
        var room = canvas.rect;
        var pos = commandAnchor;
        pos.x += menuOnLeft ? -half.x : half.x;
        panel.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, room.xMin + half.x, room.xMax - half.x),
            Mathf.Clamp(pos.y, room.yMin + half.y, room.yMax - half.y));
    }
}
