using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Card = CardsDB.CardInfo;
using Goal = MistEra.Duels.DuelDecks.Goal;
using ActionHint = MistEra.Duels.DuelDecks.ActionHint;
using Condition = MistEra.Duels.DuelDecks.Requirement;
using Facing = MistEra.Duels.DuelDecks.Position;
using Callback = System.Action;

public abstract partial class scr_Menu_DuelCanvas
{
    private GameObject goalEditor;
    private TMP_InputField goalName;
    private Goal originalGoal;
    // A viewer can experiment with a match snapshot or bundled deck without mutating it.
    private readonly HashSet<Goal> goalOverrides = new HashSet<Goal>();
    private readonly List<Goal> goalBoards = new List<Goal>();
    private int goalBoardIndex;
    private Goal CurrentBoard => goalBoards[goalBoardIndex];
    private bool movingGoalCard;
    private readonly HashSet<int> goalChoices = new HashSet<int>();
    private List<Goal> goalLibrary;
    private Condition goalCondition;
    private Card placeCard;
    private bool goalLive, pickMaterialHost;
    private readonly Dictionary<int, Card> goalCards = new Dictionary<int, Card>();
    // Keep the editor independent of the live board, which trims its own pool on each refresh.
    private readonly Dictionary<Transform, TileStrip> goalStrips = new Dictionary<Transform, TileStrip>();

    private static string GoalText(string key, params object[] args)
    {
        var text = LocalizeDictionary.QueryThenParse("duel_goal_" + key);
        return args.Length == 0 ? text : string.Format(text, args);
    }

    private bool GoalActive(Goal goal) => goal.Active != goalOverrides.Contains(goal);

    private List<Goal> SelectedGoals(bool live)
    {
        var selected = new List<Goal>();
        foreach (var goal in live ? duelHost.ViewerGoals : draft.Goals)
        {
            if (!GoalActive(goal)) continue;
            var copy = goal.Copy();
            copy.Active = true;
            selected.Add(copy);
        }
        return selected;
    }

    private void DrawGoalSelector(RectTransform zone, bool live)
    {
        ClearRows(zone);
        zone.gameObject.SetActive(!live && !ReadOnlyDeck);
        if (zone.gameObject.activeSelf)
        {
            var btn = BindButton(zone, CalculatorView.selectGoalButton, GoalText("new"),
                () => OpenGoalEditor(false, null), GoalText("hint"));
            btn.transform.SetAsLastSibling();
        }
    }

    private void ToggleEndboard(Goal goal)
    {
        if (!liveBoard && !ReadOnlyDeck) goal.Active = !goal.Active;
        else if (!goalOverrides.Remove(goal)) goalOverrides.Add(goal);
        InvalidateComboRoutes();
    }

    private bool GoalWritable => !goalLive && !ReadOnlyDeck;

    private void OpenGoalEditor(bool live, Goal selected)
    {
        var g = GoalsView;
        if (goalEditor == null || goalEditor.transform.parent != cardPage.transform)
        {
            goalEditor = g.gameObject;
            goalStrips.Clear();
            var mat = Resources.Load<Texture2D>("Duel/Astrolabe");
            g.finalBoardImage.texture = mat;
            goalName = g.nameInput;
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
        EditGoal(selected);

        void AddChoice(int id)
        {
            if (!goalChoices.Add(id)) return;
            foreach (int child in catalog.Fields.ChildCards(id)) AddChoice(child);
        }

        void Include(Goal board)
        {
            foreach (var hint in board.Hints)
            {
                known.Add(hint.CardId);
                known.Add(hint.TargetId);
            }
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
        ResetGoalFolder();
        goalLibrary = null;
        originalGoal = null;
        goalBoards.Clear();
        goalChoices.Clear();
        goalCondition = null;
        movingGoalCard = false;
        placeCard = null;
        goalCards.Clear();
    }

    private void DeleteGoal()
    {
        if (!GoalWritable || originalGoal == null) return;
        goalLibrary.Remove(originalGoal);
        CloseGoalEditor();
        InvalidateComboRoutes();
    }

    private void EditGoal(Goal goal)
    {
        ResetGoalFolder();
        originalGoal = goal;
        goalBoards.Clear();
        goalBoards.Add(goal?.CopyBoard() ?? new Goal());
        if (goal != null)
        {
            // The editor splits legacy extras on save. Read-only viewers can inspect every layout.
            foreach (var board in goal.Alternatives)
            {
                goalBoards.Add(board.CopyBoard());
                if (GoalWritable) break;
            }
            if (goalBoards.Count > 1) goalBoards[0].Mirror = false;
        }
        foreach (var board in goalBoards) board.MaxSummons = goal?.MaxSummons;
        goalBoardIndex = 0;
        GoalsView.hintsContent.anchoredPosition = Vector2.zero;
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
        pickMaterialHost = false;
        DrawGoalEditor();
    }

    private void StoreGoal()
    {
        string name = CleanDeckText(goalName.text);
        var replace = originalGoal;
        if (string.IsNullOrWhiteSpace(name) || goalLibrary.Any(g => g != replace &&
            string.Equals(name, g.Name, StringComparison.OrdinalIgnoreCase)))
        {
            DrawGoalEditor(GoalText("invalidName"));
            goalName.ActivateInputField();
            return;
        }
        int empty = goalBoards.FindIndex(0, goalBoards[0].Mirror ? 1 : goalBoards.Count, board => board.Requirements.Count == 0);
        if (empty >= 0)
        {
            ShowGoalBoard(empty, GoalText("empty", empty + 1));
            return;
        }
        // Save a snapshot. Further edits stay local until the next explicit Save.
        var saved = goalBoards[0].CopyBoard();
        saved.Name = name;
        if (!saved.Mirror && goalBoards.Count == 2) saved.Alternatives.Add(goalBoards[1].CopyBoard());
        if (replace == null) goalLibrary.Add(saved);
        else
        {
            goalLibrary[goalLibrary.IndexOf(replace)] = saved;
            // Old files may have arbitrary extra layouts. Keep them as named endboards.
            int suffix = 2;
            foreach (var extra in replace.Alternatives.Skip(1))
            {
                var copy = extra.CopyBoard();
                do { copy.Name = GoalText("splitName", name, ++suffix); }
                while (goalLibrary.Any(g => string.Equals(g.Name, copy.Name, StringComparison.OrdinalIgnoreCase)));
                copy.Active = replace.Active;
                copy.Mirror = false;
                copy.MaxSummons = replace.MaxSummons;
                goalLibrary.Add(copy);
            }
        }
        originalGoal = saved;
        goalName.SetTextWithoutNotify(name);
        InvalidateComboRoutes();
        DrawGoalEditor(GoalText("saved"));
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

    private void GoalAction(Transform group, scr_SelectableText button, string label, Callback click,
        bool selected = false, string hint = null)
    {
        BindButton(group, button, label, click, hint ?? label, selected);
        button.transform.SetAsLastSibling();
    }

    private void GoalLabel(Transform group, scr_HoverableText label, string text, string tip = null)
    {
        BindLabel(group, label, text, tip);
        label.transform.SetAsLastSibling();
    }

    private void GoalListEntry(Transform parent, string label, Callback click, bool selected = false, string hint = null)
    {
        var button = AddRow(parent, label, click, hint ?? label, toggled: selected);
        if (button == null) return;
        button.Validate();
        button.SetText(label);
    }

    private void ShowGoalBoard(int index, string notice = null)
    {
        goalBoardIndex = index;
        placeCard = null;
        goalCondition = null;
        movingGoalCard = false;
        pickMaterialHost = false;
        ResetGoalFolder();
        GoalsView.hintsContent.anchoredPosition = Vector2.zero;
        DrawGoalEditor(notice);
    }

    private void GoalSummons()
    {
        var g = GoalsView;
        int? limit = CurrentBoard.MaxSummons;
        string hint = GoalText("summonHint");
        string caption = GoalText("summons", limit?.ToString() ?? GoalText("unlimited"));
        if (!GoalWritable)
        {
            GoalLabel(g.summonsRow, g.summonsLabel, caption, hint);
            return;
        }
        GoalAction(g.summonsRow, g.unlimitedButton, GoalText("unlimited"), () => SetLimit(null), !limit.HasValue, hint);
        GoalAction(g.summonsRow, g.fiveButton, GoalText("five"), () => SetLimit(5), limit == 5, hint);
        if (limit > 0) GoalAction(g.summonsRow, g.summonsLessButton, GoalText("less"), () => SetLimit(limit - 1), false, hint);
        GoalLabel(g.summonsRow, g.summonsLabel, caption, hint);
        if (!limit.HasValue || limit < int.MaxValue)
            GoalAction(g.summonsRow, g.summonsMoreButton, GoalText("more"), () => SetLimit(limit.HasValue ? limit + 1 : 0), false, hint);

        void SetLimit(int? value)
        {
            foreach (var board in goalBoards) board.MaxSummons = value;
            DrawGoalEditor();
        }
    }

    private void GoalNavigation()
    {
        var g = GoalsView;
        var primary = goalBoards[0];
        if (!primary.Mirror && (goalBoards.Count > 1 || GoalWritable))
            GoalAction(g.mirrorRow, g.switchBoardButton, GoalText("switchBoard", goalBoardIndex + 1), () => {
                if (goalBoards.Count == 1) goalBoards.Add(primary.CopyBoard(true));
                ShowGoalBoard((goalBoardIndex + 1) % goalBoards.Count);
            }, goalBoardIndex != 0, GoalText(GoalWritable ? "switchHint" : "nextHint"));
        if (GoalWritable)
            GoalAction(g.mirrorRow, g.mirrorBoardButton, GoalText("mirror"), () => {
                primary.Mirror = !primary.Mirror;
                ShowGoalBoard(0);
            }, primary.Mirror, GoalText("mirrorHint"));
    }

    private void ClearGoalRows()
    {
        var g = GoalsView;
        ClearRows(g.titleRow);
        ClearRows(g.toolsRow);
        ClearRows(g.presetsTitleRow);
        ClearRows(g.presetsContent);
        ClearRows(g.requirementsTitleRow);
        ClearRows(g.requirementsContent);
        ClearRows(g.statusRow);
        ClearRows(g.cardsTitleRow);
        ClearRows(g.childrenTitleRow);
        ClearRows(g.hintsTitleRow);
        ClearRows(g.hintsContent);
        ClearRows(g.positionRow);
        ClearRows(g.modifyRow);
        ClearRows(g.hintToolsRow);
        ClearRows(g.nameRow);
        ClearRows(g.mirrorRow);
        ClearRows(g.summonsRow);
        g.titleLabel.gameObject.SetActive(false);
        g.readOnlyNameLabel.gameObject.SetActive(false);
        g.presetsTitleLabel.gameObject.SetActive(false);
        g.requirementsTitleLabel.gameObject.SetActive(false);
        g.conditionsHeadingLabel.gameObject.SetActive(false);
        g.cardsTitleLabel.gameObject.SetActive(false);
        g.childrenTitleLabel.gameObject.SetActive(false);
        g.statusLabel.gameObject.SetActive(false);
        g.hintsHelpLabel.gameObject.SetActive(false);
        g.quantityLabel.gameObject.SetActive(false);
        g.summonsLabel.gameObject.SetActive(false);
        g.hintsTitleLabel.gameObject.SetActive(false);
        foreach (var btn in new[] {
            g.activeButton, g.newButton, g.editButton, g.applyButton, g.deleteButton, g.closeButton,
            g.unlimitedButton, g.fiveButton, g.summonsLessButton, g.summonsMoreButton, g.addHintButton,
            g.modifyLessButton, g.modifyMoreButton, g.removeButton, g.switchBoardButton, g.mirrorBoardButton,
            g.ownButton, g.opponentButton, g.attachedButton, g.asMonsterButton, g.anyHostButton,
            g.chooseHostButton, g.cancelButton, g.backToDeckButton
        })
            if (btn != null) btn.gameObject.SetActive(false);
    }

    private void GoalPanels(bool picker = false, bool prompt = false)
    {
        var g = GoalsView;
        bool editing = !picker;
        g.titleRow.gameObject.SetActive(true);
        g.toolsRow.gameObject.SetActive(true);
        g.nameRow.gameObject.SetActive(editing);
        goalName.gameObject.SetActive(editing && GoalWritable);
        g.presetsTitleRow.gameObject.SetActive(false);
        g.presetsPane.gameObject.SetActive(false);
        g.presetsContent.gameObject.SetActive(false);
        g.requirementsTitleRow.gameObject.SetActive(picker);
        g.requirementsPane.gameObject.SetActive(picker);
        g.requirementsContent.gameObject.SetActive(picker);
        g.modifyRow.gameObject.SetActive(picker);
        g.hintsTitleRow.gameObject.SetActive(editing);
        g.hintsPane.gameObject.SetActive(editing);
        g.hintsContent.gameObject.SetActive(editing);
        g.hintToolsRow.gameObject.SetActive(editing && GoalWritable);
        g.summonsRow.gameObject.SetActive(editing);
        g.mirrorRow.gameObject.SetActive(editing && !prompt);
        g.positionRow.gameObject.SetActive(prompt || picker);
        g.statusRow.gameObject.SetActive(true);
        g.finalBoardImage.gameObject.SetActive(true);
        g.targetsRow.gameObject.SetActive(true);
        g.cardsTitleRow.gameObject.SetActive(true);
        g.cardsPane.gameObject.SetActive(true);
        g.cardsContent.gameObject.SetActive(true);
        g.childrenTitleRow.gameObject.SetActive(true);
        g.childrenPane.gameObject.SetActive(true);
        g.childrenContent.gameObject.SetActive(true);
    }

    private void DrawGoalEditor(string notice = null, Callback prompt = null, bool confirmDelete = false)
    {
        var g = GoalsView;
        ClearGoalRows();
        bool choosing = prompt != null || (GoalWritable && goalCondition?.Zone == CardZone.Attached);
        GoalPanels(prompt: choosing);
        GoalLabel(g.titleRow, g.titleLabel, GoalText("title"), GoalText("instructions"));
        if (!choosing) GoalNavigation();
        GoalSummons();
        if (!GoalWritable) GoalLabel(g.nameRow, g.readOnlyNameLabel, originalGoal.Name);
        else
        {
            var primary = goalBoards[0];
            GoalAction(g.toolsRow, g.activeButton, GoalText(primary.Active ? "active" : "inactive"), () => {
                primary.Active = !primary.Active;
                DrawGoalEditor();
            }, primary.Active, GoalText("activeHint"));
            GoalAction(g.toolsRow, g.applyButton, GoalText("save"), StoreGoal, false, GoalText("saveHint"));
            if (originalGoal != null && !choosing)
                GoalAction(g.toolsRow, g.deleteButton, GoalText(confirmDelete ? "confirm" : "delete"),
                    confirmDelete ? (Callback)DeleteGoal : () => DrawGoalEditor(confirmDelete: true));
        }
        GoalAction(g.toolsRow, g.closeButton, ExitCaption(), CloseGoalEditor, false, GoalText(GoalWritable ? "closeHint" : "close"));
        DrawActionHints();
        DrawGoalField();
        DrawGoalSources();
        foreach (var strip in goalStrips.Values) strip.Trim();
        GoalLabel(g.statusRow, g.statusLabel, notice ?? (pickMaterialHost ? GoalText("pickHost") :
            placeCard != null ? GoalText("place", DuelNames.Card(placeCard)) :
            goalCondition != null ? GoalSummary(goalCondition) : GoalText(GoalWritable ? "controls" : "contents")),
            GoalText("instructions"));
        if (!GoalWritable) return;
        if (prompt != null)
        {
            prompt();
            GoalAction(g.positionRow, g.cancelButton, GoalText("cancel"), () => InspectGoal(null));
            return;
        }
        DrawGoalCondition();
        GoalAction(g.hintToolsRow, g.addHintButton, GoalText("addHint"), () => EditActionHint(null),
            false, GoalText("hintHelp"));
    }

    private void DrawActionHints()
    {
        var g = GoalsView;
        GoalLabel(g.hintsTitleRow, g.hintsTitleLabel, GoalText("actionHints"), GoalText("hintHelp"));
        if (CurrentBoard.Hints.Count == 0)
            GoalLabel(g.hintsContent, g.hintsHelpLabel, GoalText("noHints"), GoalText("hintHelp"));
        foreach (var hint in CurrentBoard.Hints)
        {
            string summary = HintSummary(hint);
            string tip = HintTooltip(hint);
            if (!GoalWritable) AddRow(g.hintsContent, summary, null, tip);
            else
            {
                var button = AddRow(g.hintsContent, summary, () => EditActionHint(hint), tip);
                button.GetComponent<RightClickRelay>().localAction = () => {
                    CurrentBoard.Hints.Remove(hint);
                    DrawGoalEditor();
                };
            }
        }
    }

    private string GoalTip(int id) => goalCards.TryGetValue(id, out var card)
        ? string.Join("\n", CardData(card, goalLive ? null : CardActor(card), null)) : GoalCardName(id);

    private string HintSummary(ActionHint hint)
    {
        int index = goalCards.TryGetValue(hint.CardId, out var card)
            ? card.abilities.FindIndex(a => a.id == hint.EffectId) : -1;
        return GoalText("compactHint", GoalCardName(hint.CardId),
            index < 0 ? hint.EffectId : (index + 1).ToString());
    }

    // The draft belongs only to this picker. Closing it leaves the layout untouched.
    private string HintTooltip(ActionHint hint)
    {
        if (!goalCards.TryGetValue(hint.CardId, out var card)) return HintSummary(hint);
        int index = card.abilities.FindIndex(a => a.id == hint.EffectId);
        if (index < 0) return HintSummary(hint);
        string tip = DuelNames.EffectTooltip(card, index);
        return hint.TargetId == 0 ? tip : GoalText("hintWithTarget", tip, GoalCardName(hint.TargetId));
    }

    private void EditActionHint(ActionHint original)
    {
        var hints = CurrentBoard.Hints;
        var edit = new ActionHint {
            CardId = original?.CardId ?? placeCard?.id ?? goalCondition?.CardId ?? 0,
            EffectId = original?.EffectId, TargetId = original?.TargetId ?? 0
        };
        if (original == null && goalCards.TryGetValue(edit.CardId, out var preselected) && !HasEffect(preselected))
            edit.CardId = 0;
        bool target = false;
        int page = 0;
        const int pageSize = 30;
        var catalog = SortBuilderCards(DuelCatalog.Current.AllCards).ToList();
        var choices = catalog.Where(c => goalChoices.Contains(c.id)).ToList();
        var others = catalog.Where(c => !goalChoices.Contains(c.id)).ToList();
        bool HasEffect(Card c) => draft.Count(c.id) > 0 && c.abilities.Exists(a => !string.IsNullOrWhiteSpace(a.id));
        var sources = choices.Where(HasEffect).ToList();
        var g = GoalsView;
        void ResetScroll()
        {
            g.requirementsContent.anchoredPosition = Vector2.zero;
            g.cardsContent.anchoredPosition = Vector2.zero;
            g.childrenContent.anchoredPosition = Vector2.zero;
        }
        void Close()
        {
            ResetScroll();
            InspectGoal(null);
        }
        ResetScroll();
        Draw();

        void Draw()
        {
            ClearGoalRows();
            GoalPanels(picker: true);
            GoalLabel(g.titleRow, g.titleLabel, GoalText("hintTitle"), GoalText("hintHelp"));
            GoalLabel(g.requirementsTitleRow, g.requirementsTitleLabel, GoalText("effects"));
            GoalLabel(g.cardsTitleRow, g.cardsTitleLabel, GoalText(target ? "hintTarget" : "hintSource"));
            if (target) GoalLabel(g.childrenTitleRow, g.childrenTitleLabel, GoalText("otherCards"));
            g.childrenTitleRow.gameObject.SetActive(target);
            g.childrenPane.gameObject.SetActive(target);
            DrawGoalField(true);
            goalCards.TryGetValue(edit.CardId, out var source);
            var ability = string.IsNullOrWhiteSpace(edit.EffectId) ? null :
                source?.abilities.Find(a => a.id == edit.EffectId);
            if (source != null)
            {
                GoalLabel(g.requirementsContent, g.conditionsHeadingLabel, DuelNames.Card(source));
                for (int i = 0; i < source.abilities.Count; i++)
                {
                    var effect = source.abilities[i];
                    if (string.IsNullOrWhiteSpace(effect.id)) continue;
                    GoalListEntry(g.requirementsContent, DuelNames.EffectLabel(source, i), () => {
                        if (edit.EffectId != effect.id) edit.TargetId = 0;
                        edit.EffectId = effect.id;
                        target = effect.target != null || effect.secondTarget != null;
                        page = 0;
                        ResetScroll();
                        Draw();
                    }, effect == ability, DuelNames.EffectTooltip(source, i));
                }
            }
            // Some effects collect a group of activation targets in card-specific logic.
            // Offer the optional picker even when there is no declarative target query.
            if (ability != null)
            {
                GoalAction(g.positionRow, g.anyHostButton, GoalText("anyTarget"), () => {
                    edit.TargetId = 0;
                    Draw();
                }, edit.TargetId == 0);
                GoalAction(g.positionRow, g.chooseHostButton, GoalText(target ? "hintSource" : "hintTarget"), () => {
                    target = !target;
                    page = 0;
                    ResetScroll();
                    Draw();
                });
            }
            foreach (var card in target ? choices : sources) ShowCard(card, g.cardsContent);
            if (target)
                foreach (var card in others.Skip(page * pageSize).Take(pageSize)) ShowCard(card, g.childrenContent);
            foreach (var strip in goalStrips.Values) strip.Trim();
            int pages = target ? (others.Count + pageSize - 1) / pageSize : 0;
            if (pages > 1)
            {
                if (page > 0) GoalAction(g.modifyRow, g.modifyLessButton, GoalText("previous"), () => ChangePage(-1));
                GoalLabel(g.modifyRow, g.quantityLabel, GoalText("catalogPage", page + 1, pages));
                if (page + 1 < pages) GoalAction(g.modifyRow, g.modifyMoreButton, GoalText("next"), () => ChangePage(1));
            }
            if (original != null) GoalAction(g.modifyRow, g.removeButton, GoalText("removeHint"), () => {
                hints.Remove(original);
                Close();
            });
            bool duplicate = hints.Exists(h => h != original && h.CardId == edit.CardId &&
                h.EffectId == edit.EffectId && h.TargetId == edit.TargetId);
            string message = source == null ? GoalText("pickSource") :
                ability == null ? GoalText("pickEffect", DuelNames.Card(source)) :
                duplicate ? GoalText("duplicateHintAction") : HintSummary(edit);
            GoalLabel(g.statusRow, g.statusLabel, message, ability == null ? GoalText("hintHelp") : HintTooltip(edit));
            if (ability != null && !duplicate)
                GoalAction(g.toolsRow, g.applyButton, GoalText("keepHint"), () => {
                    if (original == null) hints.Add(edit);
                    else hints[hints.IndexOf(original)] = edit;
                    Close();
                }, false, GoalText("hintHelp"));
            GoalAction(g.toolsRow, g.closeButton, ExitCaption(), Close, false, GoalText("cancel"));
        }
        void ChangePage(int delta)
        {
            page += delta;
            g.childrenContent.anchoredPosition = Vector2.zero;
            Draw();
        }
        void ShowCard(Card card, Transform row)
        {
            DrawGoalTile(row, card, null, null, null, card.id == (target ? edit.TargetId : edit.CardId),
                false, () => {
                    goalCards[card.id] = card;
                    if (target) edit.TargetId = card.id;
                    else
                    {
                        edit.CardId = card.id;
                        edit.EffectId = null;
                        edit.TargetId = 0;
                        g.requirementsContent.anchoredPosition = Vector2.zero;
                    }
                    Draw();
                }, null, null);
        }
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
        pickMaterialHost = false;
        placeCard = null;
        DrawGoalEditor();
    }

    // A folder is a view of the current layout, never a second copy of its requirements.
    private (CardZone zone, bool opponent)? goalFolder;

    private void ResetGoalFolder() => goalFolder = null;

    private void OpenGoalFolder(CardZone zone, bool opponent)
    {
        goalFolder = (zone, opponent);
        GoalsView.cardsContent.anchoredPosition = Vector2.zero;
        InspectGoal(null);
    }

    private static string GoalFolderName(CardZone zone, bool opponent)
    {
        string label = GoalLocation(zone, -1);
        return zone == CardZone.Monster || zone == CardZone.BackRow
            ? GoalText(opponent ? "opponentZone" : "ownZone", label) : label;
    }

    private void DrawGoalSources()
    {
        var g = GoalsView;
        bool inFolder = goalFolder.HasValue && !pickMaterialHost;
        if (inFolder)
        {
            var (zone, opponent) = goalFolder.Value;
            GoalLabel(g.cardsTitleRow, g.cardsTitleLabel, GoalFolderName(zone, opponent));
            GoalAction(g.cardsTitleRow, g.backToDeckButton, GoalText("backToDeck"), () => {
                ResetGoalFolder();
                g.cardsContent.anchoredPosition = Vector2.zero;
                InspectGoal(null);
            });
            var rows = CurrentBoard.Requirements;
            for (int i = 0; i < rows.Count; i++)
            {
                var item = rows[i];
                if (item.Zone != zone || item.Opponent != opponent || item.Column >= 0) continue;
                goalCards.TryGetValue(item.CardId, out var card);
                string caption = card == null ? GoalCardName(item.CardId) :
                    item.HostId != 0 ? GoalText("host", GoalCardName(item.HostId)) :
                    item.Position != Facing.Any ? GoalText(item.Position.ToString()) : null;
                DrawGoalTile(g.cardsContent, card, caption, null, null, item == goalCondition, opponent,
                    () => InspectGoal(item), GoalWritable ? "move:" + i : null, null, item.Count,
                    GoalWritable ? (Callback)(() => RemoveGoalCopy(item)) : null);
            }
        }
        else GoalLabel(g.cardsTitleRow, g.cardsTitleLabel, GoalText(GoalWritable ? "cards" : "contents"));
        GoalLabel(g.childrenTitleRow, g.childrenTitleLabel, GoalText("children"));
        var ids = GoalWritable ? goalChoices : new HashSet<int>(CurrentBoard.Requirements
            .Concat(CurrentBoard.Placements).Select(r => r.CardId));
        foreach (var card in SortBuilderCards(goalCards.Values.Where(c => ids.Contains(c.id))))
        {
            if (pickMaterialHost && !card.type.Contains("XYZ")) continue;
            int count = goalLive ? duelHost.ViewerDeckCopies(card.id) : draft.Count(card.id);
            if (inFolder && count > 0) continue;
            void Select()
            {
                if (pickMaterialHost)
                {
                    goalCondition.HostId = card.id;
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
            DrawGoalTile(count > 0 ? g.cardsContent : g.childrenContent, card, null, null, null,
                placeCard == card, false, GoalWritable ? (Callback)Select : null,
                GoalWritable && !pickMaterialHost ? "card:" + card.id : null, null, count);
        }
    }

    private void DrawGoalTile(Transform row, Card card, string label, string frame, string icon,
        bool selected, bool opponent, Callback click, string drag, System.Action<string> drop, int count = 0,
        Callback right = null)
    {
        if (!goalStrips.TryGetValue(row, out var strip)) goalStrips[row] = strip = new TileStrip();
        var entry = TakeTile(row, strip);
        if (card != null && entry.view == null)
        {
            entry.view = DuelCardView.Create(entry.parts["Art"].transform);
            entry.view.Fit();
        }
        Tile(row, card, card == null ? null : DuelNames.Card(card), click, right, drag: drag, drop: drop, preplaced: entry);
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

    private void DrawGoalField(bool preview = false)
    {
        var g = GoalsView;
        var conditions = CurrentBoard.Requirements;
        Half(true);
        Half(false);
        Transform shared = g.finalShared;
        Pile(shared, CardZone.Banished, true);
        for (int i = 0; i < 5; i++)
        {
            if (i == 1 || i == 3) Slot(shared, CardZone.Monster, i == 1 ? 5 : 6, false);
            else DrawGoalTile(shared, null, null, null, null, false, false, null, null, null);
        }
        Pile(shared, CardZone.Banished, false);
        Slot(g.targetsRow, CardZone.Hand, -1, false);
        Slot(g.targetsRow, CardZone.Monster, -1, false);
        Slot(g.targetsRow, CardZone.BackRow, -1, false);
        Slot(g.targetsRow, CardZone.Attached, -1, false);
        Slot(g.targetsRow, CardZone.Monster, -1, true);
        Slot(g.targetsRow, CardZone.BackRow, -1, true);

        void Half(bool top)
        {
            Transform front = top ? g.finalOppFront : g.finalFront;
            Transform back = top ? g.finalOppBack : g.finalBack;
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

        void Pile(Transform row, CardZone zone, bool top)
        {
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            if (top) DrawGoalTile(row, null, null, null, icon, false, top, null, null, null);
            else Slot(row, zone, -1, false, icon);
        }

        void Slot(Transform row, CardZone zone, int column, bool opponent, string icon = "Seal")
        {
            bool emz = zone == CardZone.Monster && column >= 5;
            string frame = emz ? "Extra" : zone == CardZone.Monster ? "Monster" :
                zone == CardZone.BackRow ? "Spell" : null;
            var matches = conditions.FindAll(r => r.Zone == zone && r.Column == column && (emz || r.Opponent == opponent));
            int selected = matches.IndexOf(goalCondition);
            var item = matches.Count == 0 ? null : matches[Math.Max(0, selected)];
            Card card = null;
            if (item != null) goalCards.TryGetValue(item.CardId, out card);
            bool folder = column < 0;
            string label = folder ? GoalFolderName(zone, opponent) :
                item != null ? card == null ? GoalCardName(item.CardId) : GoalText(item.Position.ToString()) :
                column == DuelState.FieldColumn && zone == CardZone.BackRow ? GoalText("field") : null;

            void Click()
            {
                if (folder) OpenGoalFolder(zone, opponent);
                else if (item != null)
                {
                    if (GoalWritable) item.Position = NextGoalPosition(item, card);
                    InspectGoal(item);
                }
                else if (GoalWritable && placeCard != null) ReceiveGoalDrop(zone, column, opponent, null, emz);
                else InspectGoal(null);
            }
            void Remove()
            {
                if (!folder) { RemoveGoalCopy(item); return; }
                conditions.RemoveAll(r => r.Zone == zone && r.Column < 0 && r.Opponent == opponent);
                InspectGoal(null);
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
                    movingGoalCard = true;
                    placeCard = null;
                }
                else return;
                pickMaterialHost = false;
                ReceiveGoalDrop(zone, column, opponent, item, emz);
            }
            bool writable = !preview && GoalWritable;
            bool chosen = folder ? goalFolder == (zone, opponent) : selected >= 0;
            int copies = matches.Sum(r => r.Count);
            DrawGoalTile(row, card, label, frame, icon, chosen, item?.Opponent ?? opponent, preview ? null : (Callback)Click,
                writable && !folder && item != null ? "move:" + conditions.IndexOf(item) : null,
                writable ? (System.Action<string>)Drop : null, copies, writable && item != null ? (Callback)Remove : null);
        }
    }

    private static Facing NextGoalPosition(Condition item, Card card)
    {
        bool monster = item.Zone == CardZone.Monster;
        bool link = monster && card != null && card.linkRating > 0;
        switch (item.Position)
        {
            case Facing.Any: return Facing.FaceUp;
            case Facing.FaceUp: return link || card?.type == "Token" ? Facing.Attack : Facing.FaceDown;
            case Facing.FaceDown: return monster ? Facing.Attack : Facing.Any;
            case Facing.Attack: return monster && !link ? Facing.Defense : Facing.Any;
            default: return Facing.Any;
        }
    }

    private void RemoveGoalCopy(Condition item)
    {
        if (item.Count > 1) item.Count--;
        else CurrentBoard.Requirements.Remove(item);
        InspectGoal(null);
    }

    private void ReceiveGoalDrop(CardZone zone, int column, bool opponent, Condition occupant, bool emz)
    {
        if (movingGoalCard && occupant == goalCondition) { InspectGoal(goalCondition); return; }

        void Commit(bool top) => PlaceGoal(zone, column, top, column >= 0 ? occupant : null);
        var g = GoalsView;
        void PickController()
        {
            if (!emz) { Commit(opponent); return; }
            DrawGoalEditor(GoalText("sideHint"), () => {
                GoalAction(g.positionRow, g.ownButton, GoalText("own"), () => Commit(false));
                GoalAction(g.positionRow, g.opponentButton, GoalText("opponent"), () => Commit(true));
            });
        }
        if (column >= 0 && zone == CardZone.Monster && occupant != null && !occupant.Opponent &&
            goalCards.TryGetValue(occupant.CardId, out var host) && host.type.Contains("XYZ"))
        {
            DrawGoalEditor(GoalText("attachPrompt", GoalCardName(host.id)), () => {
                GoalAction(g.positionRow, g.attachedButton, GoalText("Attached"),
                    () => PlaceGoal(CardZone.Attached, -1, false, null, host.id));
                GoalAction(g.positionRow, g.asMonsterButton, GoalText("asMonster"), PickController);
            });
        }
        else PickController();
    }

    private void PlaceGoal(CardZone zone, int column, bool opponent, Condition occupant, int hostId = 0)
    {
        var source = movingGoalCard ? goalCondition : null;
        if (source == null && placeCard == null) return;
        int id = source?.CardId ?? placeCard.id;
        if (!Fits(id, zone, column) || source != null && occupant != null &&
            !Fits(occupant.CardId, source.Zone, source.Column))
        {
            movingGoalCard = false;
            DrawGoalEditor(GoalText("invalid"));
            return;
        }

        var rows = CurrentBoard.Requirements;
        var item = new Condition { CardId = id, Zone = zone, Column = column, Opponent = opponent, HostId = hostId };
        if (source != null && source.Zone == zone)
        {
            item.Position = source.Position;
            if (zone == CardZone.Attached && hostId == 0) item.HostId = source.HostId;
        }
        else if (zone == CardZone.BackRow && column == DuelState.FieldColumn) item.Position = Facing.FaceUp;

        // Swap occupied slots on a move. A drop from the deck replaces the target.
        // Legacy folder entries can represent several copies; move just one.
        if (source != null)
        {
            if (source.Count > 1) source.Count--;
            else rows.Remove(source);
            if (occupant != null)
            {
                if (occupant.Zone != source.Zone) occupant.Position = Facing.Any;
                occupant.Zone = source.Zone;
                occupant.Column = source.Column;
                occupant.Opponent = source.Opponent;
                occupant.HostId = source.HostId;
            }
        }
        else if (occupant != null) rows.Remove(occupant);
        rows.Add(item);
        InspectGoal(item);

        bool Fits(int cardId, CardZone target, int slot)
        {
            if (target == CardZone.Monster && goalCards.TryGetValue(cardId, out var card) &&
                (card.type == "Spell Card" || card.type == "Trap Card")) return false;
            return FitsGoalColumn(cardId, target, Facing.Any, slot);
        }
    }

    private void DrawGoalCondition()
    {
        var r = goalCondition;
        if (r == null || r.Zone != CardZone.Attached) return;
        var g = GoalsView;
        GoalAction(g.positionRow, g.anyHostButton, GoalText("anyHost"), () => {
            r.HostId = 0;
            InspectGoal(r);
        }, r.HostId == 0);
        GoalAction(g.positionRow, g.chooseHostButton, GoalText("chooseHost"), () => {
            pickMaterialHost = !pickMaterialHost;
            g.cardsContent.anchoredPosition = Vector2.zero;
            DrawGoalEditor();
        }, pickMaterialHost);
    }
}
