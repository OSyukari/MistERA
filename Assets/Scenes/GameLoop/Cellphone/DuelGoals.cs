using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Card = CardsDB.CardInfo;
using Goal = MistEra.Duels.DuelDecks.Goal;
using Condition = MistEra.Duels.DuelDecks.Requirement;
using Facing = MistEra.Duels.DuelDecks.Position;
using Callback = System.Action;

public partial class scr_panel_Cellphone
{
    private GameObject goalEditor;
    private TMP_InputField goalName;
    private Goal draftGoal, activeGoal, originalGoal;
    // Keep the primary and alternatives flat while editing so removing board one promotes board two.
    private readonly List<Goal> goalBoards = new List<Goal>();
    private int goalBoardIndex;
    private Goal CurrentBoard => goalBoards[goalBoardIndex];
    private bool placementMode, movingGoalCard;
    private List<Condition> GoalConditions => placementMode ? CurrentBoard.Placements : CurrentBoard.Requirements;
    private readonly HashSet<int> goalChoices = new HashSet<int>();
    private List<Goal> goalLibrary;
    private Condition goalCondition;
    private Card placeCard;
    private bool goalLive, confirmGoalDelete, pickMaterialHost;
    private readonly Dictionary<int, Card> goalCards = new Dictionary<int, Card>();
    // Keep the editor independent of the live board, which trims its own pool on each refresh.
    private readonly Dictionary<string, TileStrip> goalStrips = new Dictionary<string, TileStrip>();

    private static string GoalText(string key, params object[] args)
    {
        var text = LocalizeDictionary.QueryThenParse("duel_goal_" + key);
        return args.Length == 0 ? text : string.Format(text, args);
    }

    private Goal SelectedGoal(bool live)
    {
        var selected = live ? activeGoal : draftGoal;
        if (selected == null) return null;
        return (live ? duelHost.ViewerGoals : draft.Goals).Contains(selected) ? selected : null;
    }

    private void DrawGoalSelector(RectTransform zone, bool live)
    {
        ClearBoardRows(zone.name);
        var goal = SelectedGoal(live);
        string label = goal == null ? GoalText("title") : GoalText("selected", goal.Name);
        FixedAction(zone.name, "SelectGoal", label, () => OpenGoalEditor(live), GoalText("hint"));
    }

    private bool GoalWritable => !goalLive && !ReadOnlyDeck;

    private void OpenGoalEditor(bool live)
    {
        if (goalEditor == null || goalEditor.transform.parent != cardPage.transform)
        {
            goalEditor = FixedRoot("GoalEditor");
            goalStrips.Clear();
            var mat = Resources.Load<Texture2D>("Duel/Astrolabe");
            foreach (var panel in new[] { "GoalFinal", "GoalRoute" })
                Zone(panel).GetComponent<UnityEngine.UI.RawImage>().texture = mat;
            goalName = FixedPart<TMP_InputField>("GoalNameInput");
        }
        goalLive = live;
        goalLibrary = live ? duelHost.ViewerGoals : draft.Goals;
        goalEditor.SetActive(true);
        goalEditor.transform.SetAsLastSibling();
        goalCards.Clear();
        goalChoices.Clear();
        var catalog = DuelCatalog.Current;
        var known = new HashSet<int>();
        foreach (var preset in goalLibrary)
        {
            Include(preset);
            foreach (var board in preset.Alternatives) Include(board);
        }
        if (GoalWritable)
            foreach (var card in catalog.AllCards)
                if (draft.Count(card.id) > 0) AddChoice(card.id);
        // A preset can outlive a mod or a removed card. Retain missing IDs for the fallback label.
        foreach (var card in catalog.AllCards)
            if (goalChoices.Contains(card.id) || known.Contains(card.id)) goalCards[card.id] = card;
        EditGoal(SelectedGoal(live) ?? goalLibrary.FirstOrDefault());

        void AddChoice(int id)
        {
            if (!goalChoices.Add(id)) return;
            foreach (int child in catalog.Fields.ChildCards(id)) AddChoice(child);
        }

        void Include(Goal board)
        {
            foreach (var condition in board.Requirements.Concat(board.Placements))
            {
                known.Add(condition.CardId);
                known.Add(condition.HostId);
            }
        }
    }

    private void CloseGoalEditor()
    {
        if (goalEditor == null) goalStrips.Clear();
        else if (goalEditor.activeSelf)
        {
            goalEditor.SetActive(false);
            foreach (var strip in goalStrips.Values) strip.Trim();
        }
        goalLibrary = null;
        originalGoal = null;
        goalBoards.Clear();
        goalChoices.Clear();
        goalCondition = null;
        movingGoalCard = false;
        placeCard = null;
        goalCards.Clear();
    }

    private void ApplyGoal(Goal goal)
    {
        if (goalLive) activeGoal = goal;
        else draftGoal = goal;
        CloseGoalEditor();
        InvalidateComboRoutes();
    }

    private void EditGoal(Goal goal)
    {
        originalGoal = goal;
        goalBoards.Clear();
        goalBoards.Add(goal?.CopyBoard() ?? new Goal());
        if (goal != null)
            foreach (var board in goal.Alternatives) goalBoards.Add(board.CopyBoard());
        foreach (var board in goalBoards) board.MaxSummons = goal?.MaxSummons;
        goalBoardIndex = 0;
        placementMode = false;
        string name = goal?.Name ?? "";
        if (goal == null && GoalWritable)
        {
            int index = 1;
            do { name = GoalText("defaultName", index++); }
            while (goalLibrary.Exists(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)));
        }
        goalName.gameObject.SetActive(GoalWritable);
        if (GoalWritable)
        {
            goalName.SetTextWithoutNotify(name);
            ((TMP_Text)goalName.placeholder).SetText(GoalText("name"));
        }
        goalCondition = null;
        movingGoalCard = false;
        placeCard = null;
        confirmGoalDelete = pickMaterialHost = false;
        DrawGoalEditor();
    }

    private void StoreGoal(bool copy)
    {
        string name = CleanDeckText(goalName.text);
        var replace = copy ? null : originalGoal;
        if (string.IsNullOrWhiteSpace(name) || goalLibrary.Any(g => g != replace &&
            string.Equals(name, g.Name, StringComparison.OrdinalIgnoreCase)))
        {
            DrawGoalEditor(GoalText("invalidName"));
            goalName.ActivateInputField();
            return;
        }
        int empty = goalBoards.FindIndex(board => board.Requirements.Count == 0);
        if (empty >= 0)
        {
            placementMode = false;
            ShowGoalBoard(empty, GoalText("empty", empty + 1));
            return;
        }
        var editingGoal = goalBoards[0];
        editingGoal.Name = name;
        for (int i = 1; i < goalBoards.Count; i++) editingGoal.Alternatives.Add(goalBoards[i]);
        if (replace == null) goalLibrary.Add(editingGoal);
        else goalLibrary[goalLibrary.IndexOf(replace)] = editingGoal;
        ApplyGoal(editingGoal);
    }

    private string GoalCardName(int id) => goalCards.TryGetValue(id, out var card)
        ? DuelNames.Card(card) : GoalText("missing", id);

    private string GoalSummary(Condition condition)
    {
        string zone = GoalLocation(condition.Zone, condition.Column);
        if (condition.Zone == CardZone.Monster || condition.Zone == CardZone.BackRow)
            zone = GoalText(condition.Opponent ? "opponentZone" : "ownZone", zone);
        if (condition.HostId > 0) zone = GoalText("host", GoalCardName(condition.HostId));
        string text = GoalText("requirement", zone, GoalCardName(condition.CardId), condition.Count);
        return condition.Position == Facing.Any ? text : GoalText("facing", text, GoalText(condition.Position.ToString()));
    }

    private static string GoalLocation(CardZone zone, int column)
    {
        if (column < 0) return GoalText(zone.ToString());
        if (zone == CardZone.BackRow) return column == 5 ? GoalText("field") : GoalText("spell", column + 1);
        return column >= 5 ? GoalText("extra", column - 4) : GoalText("front", column + 1);
    }

    private void GoalAction(string zone, string id, string label, Callback click, bool selected = false, string hint = null)
    {
        FixedAction(zone, id, label, click, hint ?? label, selected);
    }

    private void GoalListEntry(string zone, string label, Callback click, bool selected = false, string hint = null)
    {
        var button = Row("Goal" + zone, label, click, hint ?? label);
        if (button == null) return;
        button.isButtonToggle = true;
        button.Toggle(true, selected);
        button.Validate();
        button.SetText(label);
    }

    private void ShowGoalBoard(int index, string notice = null)
    {
        goalBoardIndex = index;
        placeCard = null;
        goalCondition = null;
        movingGoalCard = false;
        pickMaterialHost = confirmGoalDelete = false;
        ((RectTransform)Zone("GoalRequirements")).anchoredPosition = Vector2.zero;
        DrawGoalEditor(notice);
    }

    private void GoalSummons()
    {
        int? limit = CurrentBoard.MaxSummons;
        string hint = GoalText("summonHint");
        string caption = GoalText("summons", limit?.ToString() ?? GoalText("unlimited"));
        if (!GoalWritable)
        {
            FixedLabel("GoalSummons", "GoalSummonsLabel", caption, hint);
            return;
        }
        GoalAction("GoalSummons", "GoalUnlimited", GoalText("unlimited"), () => SetLimit(null), !limit.HasValue, hint);
        GoalAction("GoalSummons", "GoalFive", GoalText("five"), () => SetLimit(5), limit == 5, hint);
        if (limit > 0) GoalAction("GoalSummons", "GoalSummonsLess", GoalText("less"), () => SetLimit(limit - 1), false, hint);
        FixedLabel("GoalSummons", "GoalSummonsLabel", caption, hint);
        if (!limit.HasValue || limit < int.MaxValue)
            GoalAction("GoalSummons", "GoalSummonsMore", GoalText("more"), () => SetLimit(limit.HasValue ? limit + 1 : 0), false, hint);

        void SetLimit(int? value)
        {
            foreach (var board in goalBoards) board.MaxSummons = value;
            DrawGoalEditor();
        }
    }

    private void GoalNavigation()
    {
        if (goalBoardIndex > 0)
            GoalAction("GoalMirror", "GoalPrevious", GoalText("previous"), () => ShowGoalBoard(goalBoardIndex - 1), false, GoalText("previousHint"));
        FixedLabel("GoalMirror", "GoalBoardLabel", GoalText("board", goalBoardIndex + 1, goalBoards.Count), GoalText("boardHint"));
        if (goalBoardIndex + 1 < goalBoards.Count)
            GoalAction("GoalMirror", "GoalNext", GoalText("next"), () => ShowGoalBoard(goalBoardIndex + 1), false, GoalText("nextHint"));
        if (!GoalWritable) return;
        GoalAction("GoalMirror", "GoalDuplicateBoard", GoalText("more"), () => {
            goalBoards.Add(CurrentBoard.CopyBoard());
            ShowGoalBoard(goalBoards.Count - 1);
        }, false, GoalText("duplicateHint"));
        if (goalBoards.Count > 1)
            GoalAction("GoalMirror", "GoalRemoveBoard", GoalText("less"), () => {
                goalBoards.RemoveAt(goalBoardIndex);
                ShowGoalBoard(Math.Min(goalBoardIndex, goalBoards.Count - 1));
            }, false, GoalText("removeBoardHint"));
        GoalAction("GoalMirror", "GoalMirrorBoard", GoalText("mirror"), () => {
            goalBoards[goalBoardIndex] = CurrentBoard.CopyBoard(true);
            ShowGoalBoard(goalBoardIndex);
        }, false, GoalText("mirrorHint"));
    }

    private void DrawGoalEditor(string notice = null, Callback prompt = null)
    {
        foreach (string key in new[] { "Title", "Tools", "PresetsTitle", "Presets", "RequirementsTitle",
            "Requirements", "Status", "CardsTitle", "ChildrenTitle", "FinalTitle", "RouteTitle",
            "Position", "Modify", "Actions", "Name", "Mirror", "Summons" }) ClearBoardRows("Goal" + key);
        FixedLabel("GoalTitle", "GoalTitleLabel", GoalText("title"), GoalText("hint"));
        FixedLabel("GoalPresetsTitle", "GoalPresetsTitleLabel", GoalText("presets"));
        GoalNavigation();
        GoalSummons();
        FixedLabel("GoalRequirementsTitle", "GoalRequirementsTitleLabel", GoalText("allConditions"));
        FixedLabel("GoalFinalTitle", "GoalFinalTitleLabel", GoalText("conditions"), GoalText("conditionsHint"));
        FixedLabel("GoalRouteTitle", "GoalRouteTitleLabel", GoalText("placements"), GoalText("placementsHint"));
        if (!GoalWritable) FixedLabel("GoalName", "GoalReadOnlyNameLabel", originalGoal?.Name ?? GoalText("none"));
        GoalAction("GoalTools", "GoalNone", GoalText("none"), () => ApplyGoal(null));
        if (GoalWritable)
        {
            GoalAction("GoalTools", "GoalNew", GoalText("new"), () => EditGoal(null));
            if (originalGoal != null)
                GoalAction("GoalTools", "GoalDelete", GoalText(confirmGoalDelete ? "confirm" : "delete"), () => {
                    if (!confirmGoalDelete) { confirmGoalDelete = true; DrawGoalEditor(); return; }
                    goalLibrary.Remove(originalGoal);
                    ApplyGoal(SelectedGoal(false));
                });
        }
        FixedAction("GoalTools", "GoalClose", ExitCaption(), CloseGoalEditor, GoalText("closeHint"));
        foreach (var g in goalLibrary)
            GoalListEntry("Presets", g.Name, () => EditGoal(g), g == originalGoal,
                GoalText("layouts", g.Alternatives.Count + 1) + "\n" + string.Join("\n", g.Requirements.Select(GoalSummary)));
        DrawConditions(false);
        DrawConditions(true);
        void DrawConditions(bool route)
        {
            var list = route ? CurrentBoard.Placements : CurrentBoard.Requirements;
            if (list.Count == 0) return;
            FixedLabel("GoalRequirements", route ? "GoalPlacementsHeadingLabel" : "GoalConditionsHeadingLabel", GoalText(route ? "placements" : "conditions"));
            foreach (var r in list)
                GoalListEntry("Requirements", GoalSummary(r), () => {
                    placementMode = route;
                    SelectGoalCard(r);
                }, r == goalCondition, GoalTip(r.CardId));
        }

        DrawGoalField(false);
        DrawGoalField(true);
        DrawGoalSources();
        foreach (var strip in goalStrips.Values) strip.Trim();
        FixedLabel("GoalStatus", "GoalStatusLabel", notice ?? (pickMaterialHost ? GoalText("pickHost") :
            placeCard != null ? GoalText("place", DuelNames.Card(placeCard)) :
            movingGoalCard ? GoalText("move", GoalCardName(goalCondition.CardId)) :
            goalCondition != null ? GoalSummary(goalCondition) :
            GoalText(GoalWritable ? "instructions" : goalLibrary.Count == 0 ? "noPresets" : "choose")));
        if (!GoalWritable)
        {
            if (originalGoal != null) GoalAction("GoalActions", "GoalApply", GoalText("use"), () => ApplyGoal(originalGoal));
            return;
        }
        if (prompt != null)
        {
            prompt();
            GoalAction("GoalPosition", "GoalCancel", GoalText("cancel"), () => InspectGoal(null));
            return;
        }
        DrawGoalCondition();
        GoalAction("GoalActions", "GoalClear", GoalText("clear"), () => {
            foreach (var pair in LinkedGoalRows(null)) pair.board.Requirements.Clear();
            InspectGoal(null);
        });
        GoalAction("GoalActions", "GoalClearPlacements", GoalText("clearPlacements"), () => {
            CurrentBoard.Placements.Clear();
            InspectGoal(null);
        });
        if (originalGoal != null)
            GoalAction("GoalActions", "GoalCopy", GoalText("copy"), () => StoreGoal(true), false, GoalText("copyHint"));
        GoalAction("GoalActions", "GoalApply", GoalText("save"), () => StoreGoal(false), false, GoalText("saveHint"));
    }

    private string GoalTip(int id) => goalCards.TryGetValue(id, out var card)
        ? string.Join("\n", CardData(card, goalLive ? null : CardActor(card), null)) : GoalCardName(id);

    // Match independently saved layouts by card, side, zone and state. Older presets could
    // specify entirely different boards. Leave those unrelated alternatives untouched.
    private List<(Goal board, Condition row)> LinkedGoalRows(Condition selected)
    {
        var matches = new List<(Goal, Condition)>();
        foreach (var board in goalBoards)
        {
            if (board.Requirements.Count != CurrentBoard.Requirements.Count) continue;
            var remaining = new List<Condition>(board.Requirements);
            Condition linked = null;
            foreach (var item in CurrentBoard.Requirements)
            {
                var row = remaining.Find(other => item.CardId == other.CardId && item.Count == other.Count &&
                    item.Zone == other.Zone && item.Opponent == other.Opponent && item.Position == other.Position &&
                    item.HostId == other.HostId);
                if (row == null) break;
                remaining.Remove(row);
                if (item == selected) linked = row;
            }
            if (remaining.Count == 0) matches.Add((board, linked));
        }
        return matches;
    }

    private void SelectGoalCard(Condition item)
    {
        bool movable = GoalWritable && !placementMode && item != null && item.Count == 1 &&
            (item.Zone == CardZone.Monster || item.Zone == CardZone.BackRow);
        InspectGoal(item, movable && !(movingGoalCard && goalCondition == item));
    }

    private void MoveGoalCard(CardZone zone, int column, bool opponent, Condition occupant)
    {
        var item = goalCondition;
        if (item == occupant) { InspectGoal(item); return; }
        if (item.Zone != zone || item.Opponent != opponent ||
            occupant != null && occupant.Opponent != item.Opponent ||
            !FitsGoalColumn(item.CardId, item.Zone, item.Position, column) ||
            occupant != null && !FitsGoalColumn(occupant.CardId, occupant.Zone, occupant.Position, item.Column))
        {
            DrawGoalEditor(GoalText("moveInvalid"));
            return;
        }
        if (occupant != null) occupant.Column = item.Column;
        item.Column = column;
        InspectGoal(item);
    }

    private bool FitsGoalColumn(int cardId, CardZone zone, Facing position, int column)
    {
        if (zone != CardZone.BackRow || column < 0) return true;
        bool field = goalCards.TryGetValue(cardId, out var definition) && definition.race == "Field";
        return field == (column == DuelState.FieldColumn);
    }

    private void InspectGoal(Condition requirement, bool move = false)
    {
        goalCondition = requirement;
        movingGoalCard = move;
        pickMaterialHost = confirmGoalDelete = false;
        placeCard = null;
        DrawGoalEditor();
    }

    private void DrawGoalSources()
    {
        FixedLabel("GoalCardsTitle", "GoalCardsTitleLabel", GoalText(GoalWritable ? "cards" : "contents"));
        FixedLabel("GoalChildrenTitle", "GoalChildrenTitleLabel", GoalText("children"));
        var ids = GoalWritable ? goalChoices : new HashSet<int>(CurrentBoard.Requirements
            .Concat(CurrentBoard.Placements).Select(r => r.CardId));
        foreach (var card in SortBuilderCards(goalCards.Values.Where(c => ids.Contains(c.id))))
        {
            if (pickMaterialHost && !card.type.Contains("XYZ")) continue;
            int count = goalLive ? duelHost.ViewerDeckCopies(card.id) : draft.Count(card.id);
            void Select()
            {
                if (pickMaterialHost)
                {
                    foreach (var pair in LinkedGoalRows(goalCondition)) pair.row.HostId = card.id;
                    InspectGoal(goalCondition);
                }
                else
                {
                    placeCard = card;
                    goalCondition = null;
                    movingGoalCard = false;
                    DrawGoalEditor();
                }
            }
            DrawGoalTile(count > 0 ? "GoalCards" : "GoalChildren", card, null, null, null,
                placeCard == card, false, GoalWritable ? (Callback)Select : null,
                GoalWritable && !pickMaterialHost ? "card:" + card.id : null, null, count);
        }
    }

    private void DrawGoalTile(string row, Card card, string label, string frame, string icon,
        bool selected, bool opponent, Callback click, string drag, System.Action<string> drop, int count = 0)
    {
        if (!goalStrips.TryGetValue(row, out var strip)) goalStrips[row] = strip = new TileStrip();
        var entry = TakeTile(row, strip);
        if (card != null && entry.view == null)
        {
            entry.view = DuelCardView.Create(entry.parts["Art"].transform);
            entry.view.Fit();
        }
        Tile(row, card, card == null ? null : DuelNames.Card(card), click, drag: drag, drop: drop, preplaced: entry);
        foreach (var part in tileDecorations) entry.Visible(part, part == frame || card == null && part == icon);
        foreach (var marker in tileOutlines)
        {
            entry.Visible(marker, selected && marker == "Chosen" && !opponent);
            entry.Visible("Opponent" + marker, selected && marker == "Chosen" && opponent);
        }
        entry.Visible("Full", false);
        entry.Visible("Dim", false);
        entry.Visible("ActiveStat", false);
        entry.Visible("Badge", count > 1);
        if (count > 1)
            entry.parts["Badge"].transform.Find("Number").GetComponent<scr_HoverableText>().SetText(count.ToString());
        entry.Visible("CaptionBar", label != null);
        entry.Visible("Caption", label != null);
        if (label != null) entry.parts["Caption"].GetComponent<scr_HoverableText>().SetText(label);
        if (card != null && card.linkRating > 0) entry.view.SetMarkers(card.linkMarkers, opponent);
    }

    private void DrawGoalField(bool route)
    {
        // Same physical columns as DrawBoard. Only our piles can be final requirements,
        // and intermediate placements have no pile or unrestricted destinations.
        string prefix = route ? "GoalRoute" : "GoalFinal";
        var conditions = route ? CurrentBoard.Placements : CurrentBoard.Requirements;
        Half(true);
        Half(false);
        string shared = prefix + "Shared";
        Pile(shared, CardZone.Banished, true);
        for (int i = 0; i < 5; i++)
        {
            if (i == 1 || i == 3) Slot(shared, CardZone.Monster, i == 1 ? 5 : 6, false);
            else DrawGoalTile(shared, null, null, null, null, false, false, null, null, null);
        }
        Pile(shared, CardZone.Banished, false);
        if (!route)
        {
            Slot("GoalTargets", CardZone.Hand, -1, false);
            Slot("GoalTargets", CardZone.Monster, -1, false);
            Slot("GoalTargets", CardZone.BackRow, -1, false);
            Slot("GoalTargets", CardZone.Attached, -1, false);
            Slot("GoalTargets", CardZone.Monster, -1, true);
            Slot("GoalTargets", CardZone.BackRow, -1, true);
        }

        void Half(bool top)
        {
            string front = prefix + (top ? "OppFront" : "Front");
            string back = prefix + (top ? "OppBack" : "Back");
            if (top) Pile(front, CardZone.Graveyard, true);
            else Slot(front, CardZone.BackRow, 5, false);
            Pile(back, top ? CardZone.Deck : CardZone.ExtraDeck, top);
            for (int i = 0; i < 5; i++)
            {
                Slot(front, CardZone.Monster, i, top);
                Slot(back, CardZone.BackRow, i, top);
            }
            if (top) Slot(front, CardZone.BackRow, 5, true);
            else Pile(front, CardZone.Graveyard, false);
            Pile(back, top ? CardZone.ExtraDeck : CardZone.Deck, top);
        }

        void Pile(string row, CardZone zone, bool top)
        {
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            if (route || top) DrawGoalTile(row, null, null, null, icon, false, top, null, null, null);
            else Slot(row, zone, -1, false, icon);
        }

        void Slot(string row, CardZone zone, int column, bool opponent, string icon = "Seal")
        {
            bool emz = zone == CardZone.Monster && column >= 5;
            string frame = emz ? "Extra" : zone == CardZone.Monster ? "Monster" :
                zone == CardZone.BackRow ? "Spell" : null;
            var matches = conditions.FindAll(r => r.Zone == zone && r.Column == column && (emz || r.Opponent == opponent));
            int selected = matches.IndexOf(goalCondition);
            var item = matches.Count == 0 ? null : matches[Math.Max(0, selected)];
            Card card = null;
            if (item != null) goalCards.TryGetValue(item.CardId, out card);
            string label = null;
            if (column < 0)
            {
                label = GoalLocation(zone, -1);
                if (frame != null) label = GoalText(opponent ? "opponentZone" : "ownZone", label);
            }
            else if (column == 5 && zone == CardZone.BackRow && item == null) label = GoalText("field");
            if (item != null && card == null) label = GoalCardName(item.CardId);
            else if (item != null && item.Position != Facing.Any && column >= 0) label = GoalText(item.Position.ToString());

            void Click()
            {
                if (GoalWritable && (placeCard != null || movingGoalCard))
                {
                    ReceiveGoalDrop(route, zone, column, opponent, item, emz);
                    return;
                }
                placementMode = route;
                SelectGoalCard(item == null ? null : matches[(selected + 1) % matches.Count]);
            }
            void Drop(string key)
            {
                if (key.StartsWith("card:", StringComparison.Ordinal) && int.TryParse(key.Substring(5), out int id)
                    && goalChoices.Contains(id) && goalCards.TryGetValue(id, out var source))
                {
                    placeCard = source;
                    goalCondition = null;
                    movingGoalCard = false;
                }
                else if (key.StartsWith("move:", StringComparison.Ordinal) && int.TryParse(key.Substring(5), out int index)
                    && index >= 0 && index < CurrentBoard.Requirements.Count)
                {
                    goalCondition = CurrentBoard.Requirements[index];
                    placementMode = false;
                    movingGoalCard = true;
                    placeCard = null;
                }
                else return;
                pickMaterialHost = false;
                ReceiveGoalDrop(route, zone, column, opponent, item, emz);
            }
            bool movable = GoalWritable && !route && frame != null && item?.Count == 1;
            DrawGoalTile(row, card, label, frame, icon, selected >= 0, item?.Opponent ?? opponent, Click,
                movable ? "move:" + conditions.IndexOf(item) : null, GoalWritable ? (System.Action<string>)Drop : null,
                matches.Count > 1 ? matches.Count : item?.Count ?? 0);
        }
    }

    private void ReceiveGoalDrop(bool route, CardZone zone, int column, bool opponent, Condition occupant, bool emz)
    {
        if (movingGoalCard && route)
        {
            DrawGoalEditor(GoalText("moveInvalid"));
            return;
        }
        placementMode = route;
        if (movingGoalCard && occupant == goalCondition) { InspectGoal(goalCondition); return; }

        void Commit(bool top)
        {
            if (movingGoalCard) MoveGoalCard(zone, column, top, column >= 0 ? occupant : null);
            else PlaceGoal(zone, column, top);
        }
        void PickController()
        {
            if (!emz) { Commit(opponent); return; }
            DrawGoalEditor(GoalText("sideHint"), () => {
                GoalAction("GoalPosition", "GoalOwn", GoalText("own"), () => Commit(false));
                GoalAction("GoalPosition", "GoalOpponent", GoalText("opponent"), () => Commit(true));
            });
        }
        if (!route && column >= 0 && zone == CardZone.Monster && occupant != null && !occupant.Opponent &&
            goalCards.TryGetValue(occupant.CardId, out var host) && host.type.Contains("XYZ"))
        {
            DrawGoalEditor(GoalText("attachPrompt", GoalCardName(host.id)), () => {
                GoalAction("GoalPosition", "GoalAttached", GoalText("Attached"), () => {
                    if (!movingGoalCard) PlaceGoal(CardZone.Attached, -1, false, host.id);
                    else
                    {
                        foreach (var pair in LinkedGoalRows(goalCondition))
                        {
                            pair.row.Zone = CardZone.Attached;
                            pair.row.HostId = host.id;
                            pair.row.Column = -1;
                            pair.row.Opponent = false;
                            pair.row.Position = Facing.Any;
                        }
                        InspectGoal(goalCondition);
                    }
                });
                GoalAction("GoalPosition", "GoalAsMonster", GoalText("asMonster"), PickController);
            });
        }
        else PickController();
    }

    private void PlaceGoal(CardZone zone, int column, bool opponent, int hostId = 0)
    {
        if (placeCard == null) { DrawGoalEditor(GoalText("instructions")); return; }
        bool spell = placeCard.type == "Spell Card" || placeCard.type == "Trap Card";
        if (zone == CardZone.Monster && spell ||
            zone == CardZone.BackRow && column >= 0 &&
            (column == DuelState.FieldColumn) != (placeCard.race == "Field"))
        {
            DrawGoalEditor(GoalText("invalid"));
            return;
        }
        var all = GoalConditions;
        var previous = column < 0 ? null : all.Find(r => r.Zone == zone && r.Column == column &&
            (r.Opponent == opponent || !placementMode && zone == CardZone.Monster && column >= 5) &&
            (!placementMode || r.CardId == placeCard.id));
        if (previous != null && placementMode) { InspectGoal(previous); return; }
        var requirement = new Condition { CardId = placeCard.id, Zone = zone, Column = column, Opponent = opponent, HostId = hostId };
        if (!placementMode && zone == CardZone.BackRow && placeCard.race == "Field" && column >= 0)
            requirement.Position = Facing.FaceUp;
        if (placementMode) all.Add(requirement);
        else
        {
            var layouts = LinkedGoalRows(previous);
            foreach (var pair in layouts)
            {
                int to = pair.row?.Column ?? column;
                if (to < 0) continue;
                if (!FitsGoalColumn(requirement.CardId, zone, requirement.Position, to) ||
                    pair.board.Requirements.Exists(row => row != pair.row && row.Zone == zone && row.Column == to &&
                        (row.Opponent == opponent || zone == CardZone.Monster && to >= 5)))
                {
                    DrawGoalEditor(GoalText("occupied"));
                    return;
                }
            }
            foreach (var pair in layouts)
            {
                var rows = pair.board.Requirements;
                var added = pair.board == CurrentBoard ? requirement : requirement.Copy();
                if (pair.row == null) rows.Add(added);
                else
                {
                    added.Column = pair.row.Column;
                    rows[rows.IndexOf(pair.row)] = added;
                }
            }
        }
        InspectGoal(requirement);
    }

    private void DrawGoalCondition()
    {
        var r = goalCondition;
        if (r == null) return;
        if (placementMode) FixedLabel("GoalPosition", "GoalPlacementSummaryLabel", GoalSummary(r));
        else if (r.Zone == CardZone.Attached)
        {
            GoalAction("GoalPosition", "GoalAnyHost", GoalText("anyHost"), () => {
                foreach (var pair in LinkedGoalRows(r)) pair.row.HostId = 0;
                InspectGoal(r);
            }, r.HostId == 0);
            GoalAction("GoalPosition", "GoalChooseHost", GoalText("chooseHost"), () => {
                pickMaterialHost = !pickMaterialHost;
                DrawGoalEditor();
            }, pickMaterialHost);
        }
        else if (r.Zone == CardZone.Monster || r.Zone == CardZone.Banished || r.Zone == CardZone.BackRow)
        {
            Position(Facing.Any);
            Position(Facing.FaceUp);
            bool link = r.Zone == CardZone.Monster && goalCards.TryGetValue(r.CardId, out var monster) && monster.linkRating > 0;
            if (!link) Position(Facing.FaceDown);
            if (r.Zone == CardZone.Monster)
            {
                Position(Facing.Attack);
                if (!link) Position(Facing.Defense);
            }
        }
        if (r.Column < 0)
        {
            if (r.Count > 1) GoalAction("GoalModify", "GoalModifyLess", GoalText("less"), () => ChangeCount(-1));
            FixedLabel("GoalModify", "GoalQuantityLabel", GoalText("quantity", r.Count));
            int available = draft.Count(r.CardId);
            // Effect-generated pieces have no copies in the deck list.
            if (available == 0 && goalChoices.Contains(r.CardId))
                available = r.Zone == CardZone.Monster || r.Zone == CardZone.BackRow ? 5 : int.MaxValue;
            if (r.Count < available)
                GoalAction("GoalModify", "GoalModifyMore", GoalText("more"), () => ChangeCount(1));
        }
        GoalAction("GoalModify", "GoalRemove", GoalText("remove"), () => {
            if (placementMode) CurrentBoard.Placements.Remove(r);
            else foreach (var pair in LinkedGoalRows(r)) pair.board.Requirements.Remove(pair.row);
            InspectGoal(null);
        });
        void ChangeCount(int delta)
        {
            var linked = LinkedGoalRows(r);
            if (delta > 0 && linked.Any(pair => pair.row.Column >= 0))
            {
                DrawGoalEditor(GoalText("countFixed"));
                return;
            }
            foreach (var pair in linked) pair.row.Count += delta;
            InspectGoal(r);
        }
        void Position(Facing value) => GoalAction("GoalPosition", "Goal" + value, GoalText(value.ToString()), () => {
            var linked = LinkedGoalRows(r);
            if (linked.Any(pair => !FitsGoalColumn(r.CardId, r.Zone, value, pair.row.Column)))
            {
                DrawGoalEditor(GoalText("occupied"));
                return;
            }
            foreach (var pair in linked) pair.row.Position = value;
            InspectGoal(r);
        }, r.Position == value);
    }
}
