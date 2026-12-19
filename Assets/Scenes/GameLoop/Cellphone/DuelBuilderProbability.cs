using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels;
using UnityEngine;
using Callback = System.Action;
using Category = MistEra.Duels.DeckProbability.Category;

public abstract partial class scr_Menu_DuelCanvas
{
    private Category selectedCategory;
    private scr_menu_inputField categoryNameInput;
    private CancellationTokenSource probabilityCancellation;
    private Task<DeckProbability.Result> probabilityTask;
    private DeckProbability.Result? probabilityResult;
    private bool probabilityFailed;
    private bool showingCombo;

    private string CategoryTitle(Category category) => string.IsNullOrWhiteSpace(category.Name)
        ? BuilderText("category_default", draft.Categories.IndexOf(category) + 1) : category.Name;

    private void DrawProbability()
    {
        var hand = BuilderCanvas.testHandSection;
        int size = Math.Min(draft.Main, draft.HandSize);
        string hint = BuilderText("hand_size_hint");
        SetBuilderLabel(hand.handCountLabel, size == 5 ? BuilderText("hand_five") : BuilderText("hand_size", size), hint);
        BindButton(hand.testHandPageRoot, hand.handLess, null, size > 0 ? () => Resize(size - 1) : (Callback)null, hint);
        BindButton(hand.testHandPageRoot, hand.handMore, null, size < draft.Main ? () => Resize(size + 1) : (Callback)null, hint);

        BindButton(hand.testHandPageRoot, hand.probabilityTab, null, () => SwitchCalculator(false),
            BuilderText("probability_hint"), toggled: !showingCombo);
        comboTab = BindButton(hand.testHandPageRoot, hand.comboTab, null, () => SwitchCalculator(true),
            CalcText("opening"), toggled: showingCombo);
        void SwitchCalculator(bool combo)
        {
            if (combo == showingCombo) return;
            CloseGoalEditor();
            ClearCalculator();
            showingCombo = combo;
            DrawProbability();
        }
        hand.handCalculatorPane.gameObject.SetActive(!showingCombo);
        hand.calculator.gameObject.SetActive(showingCombo);
        if (showingCombo) RefreshCalculator();
        else
        {
            if (!draft.Categories.Contains(selectedCategory)) selectedCategory = draft.Categories.FirstOrDefault();
            DrawCategoryList();
            hand.categoryControlsRoot.gameObject.SetActive(selectedCategory != null);
            if (selectedCategory != null) DrawCategoryEditor(selectedCategory);
        }
        if (draft.Categories.Count > 0 && probabilityTask == null && !probabilityResult.HasValue && !probabilityFailed)
        {
            var snapshot = new DeckProbability.Snapshot(draft);
            probabilityCancellation = new CancellationTokenSource();
            var token = probabilityCancellation.Token;
            probabilityTask = Task.Run(() => snapshot.Calculate(token), token);
        }
        DrawHandResults();
        RefreshDeckCoverage();

        void Resize(int next)
        {
            draft.HandSize = next;
            CancelProbability();
            SampleOpeningHand();
        }
    }

    private void DrawCategoryList()
    {
        var hand = BuilderCanvas.testHandSection;
        var list = hand.categoriesListContent;
        ClearRows(list);
        BindLabel(list, hand.categoriesTitleLabel, null, BuilderText("rates_hint"));
        hand.categoriesTitleLabel.transform.SetAsLastSibling();
        BindButton(list, hand.addCategory, null, () => {
            selectedCategory = new Category();
            draft.Categories.Add(selectedCategory);
            RecalculateProbability();
        }, BuilderText("add_category_hint")).transform.SetAsLastSibling();
        if (selectedCategory != null)
            BindButton(list, hand.removeCategory, null, () => {
                draft.Categories.Remove(selectedCategory);
                selectedCategory = null;
                RecalculateProbability();
            }, BuilderText("remove_category_hint", CategoryTitle(selectedCategory))).transform.SetAsLastSibling();
        else hand.removeCategory.gameObject.SetActive(false);
        foreach (var category in draft.Categories)
        {
            string name = CategoryTitle(category);
            string summary = BuilderText("category_summary", name, category.CardIds.Sum(draft.MainCopies));
            var row = ProbabilityToggle(list, summary, category == selectedCategory, () => {
                selectedCategory = category;
                DrawProbability();
            }, BuilderText("category_select_hint", name));
            // Rows are pooled, so each draw rebinds the drop target to its current category.
            var target = row.GetComponent<CardPointer>();
            if (target == null) target = row.gameObject.AddComponent<CardPointer>();
            target.drop = payload => DropIntoCategory(category, payload);
        }
    }

    private scr_SelectableText ProbabilityToggle(Transform parent, string label, bool selected, Callback click, string hint)
    {
        var button = AddRow(parent, label, click, hint, toggled: selected);
        button.Validate();
        button.SetText(label);
        return button;
    }

    // Any dragged test hand page card except a placeholder joins the category with all its Main Deck copies.
    private void DropIntoCategory(Category category, string payload)
    {
        if (category == null || !draft.Categories.Contains(category) ||
            !ParseHandDrag(payload, out string source, out int value)) return;
        var card = DraggedCard(source, value);
        if (card == null || card.id == 0 || draft.MainCopies(card.id) == 0) return;
        selectedCategory = category;
        if (!category.CardIds.Contains(card.id)) category.CardIds.Add(card.id);
        RecalculateProbability();
    }

    private void RemoveFromCategory(Category category, int id)
    {
        if (category == null || !category.CardIds.Remove(id)) return;
        RecalculateProbability();
    }

    private void DrawCategoryEditor(Category category)
    {
        var hand = BuilderCanvas.testHandSection;
        DrawDeckInput(ref categoryNameInput, hand.categoryNameInput, "category_name", category.Name, value => {
            if (selectedCategory == null) return;
            selectedCategory.Name = value.Trim().Replace("<", "").Replace(">", "");
            DrawCategoryList();
            DrawProbabilityResults();
        }, BuilderText("category_default", draft.Categories.IndexOf(category) + 1));

        int min = category.Min, max = category.Max;
        string hint = BuilderText("requirements_hint");
        string upper = max == int.MaxValue ? BuilderText("unlimited") : max.ToString();
        SetBuilderLabel(hand.requirementsTextLabel, BuilderText("requirements", min, upper), hint);
        Limit(hand.minLess, "min_less", min > 0, () => category.Min--);
        Limit(hand.minMore, "min_more", min < Math.Min(draft.Main, max), () => category.Min++);
        Limit(hand.maxLess, "max_less", max > min, () =>
            category.Max = max == int.MaxValue ? Math.Max(min, Math.Min(draft.Main, draft.HandSize)) : max - 1);
        Limit(hand.maxMore, "max_more", max != int.MaxValue, () =>
            category.Max = max >= draft.Main ? int.MaxValue : max + 1);

        // The category's cards: drop cards here to add, right-click or drag one back to the pool to remove.
        var cardsRoot = hand.categoryCardsContent;
        ClearRows(cardsRoot);
        BindLabel(cardsRoot, hand.chooseCardsLabel, null, BuilderText("choose_hint"));
        hand.chooseCardsLabel.transform.SetAsFirstSibling();
        DropZone(cardsRoot, payload => DropIntoCategory(selectedCategory, payload));
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c =>
            category.CardIds.Contains(c.id) && draft.MainCopies(c.id) > 0)))
        {
            Tile(cardsRoot, card, BuilderText("card_choice", DuelNames.Card(card), draft.MainCopies(card.id)),
                () => InspectHandCard(card), () => RemoveFromCategory(category, card.id),
                drag: CategoryDrag + ":" + card.id);
        }
        TrimStrip(cardsRoot);

        void Limit(scr_SelectableText control, string key, bool enabled, Callback change)
        {
            BindButton(hand.testHandPageRoot, control, null, enabled ? () => {
                change();
                RecalculateProbability();
            } : (Callback)null, hint);
        }
    }

    private void RecalculateProbability()
    {
        CancelProbability();
        DrawProbability();
    }

    private void CancelProbability()
    {
        probabilityCancellation?.Cancel();
        probabilityCancellation?.Dispose();
        probabilityCancellation = null;
        probabilityTask = null;
        probabilityResult = null;
        probabilityFailed = false;
    }

    private void PollProbability()
    {
        if (probabilityTask == null || !probabilityTask.IsCompleted) return;
        var task = probabilityTask;
        CancelProbability();
        if (task.IsFaulted)
        {
            probabilityFailed = true;
            UnityEngine.Debug.LogException(task.Exception);
        }
        else if (!task.IsCanceled) probabilityResult = task.Result;
        DrawProbabilityResults();
    }

    private void DrawProbabilityResults()
    {
        if (!showingCombo && builderPage == BuilderPage.Hand) DrawHandResults();
    }

    // Appends the rates to the results column. DrawHandResults clears it first.
    private void DrawProbabilityRates()
    {
        var hand = BuilderCanvas.testHandSection;
        var results = hand.handResultsContent;
        string hint = BuilderText("rates_hint");
        BindLabel(results, hand.resultsTitleLabel, null, hint);
        hand.resultsTitleLabel.transform.SetAsLastSibling();
        if (!probabilityResult.HasValue)
        {
            BindLabel(results, hand.resultsStatusLabel, BuilderText(probabilityFailed ? "calculation_failed" :
                draft.Categories.Count == 0 ? "no_categories" : "calculating"), hint);
            hand.resultsStatusLabel.transform.SetAsLastSibling();
            return;
        }
        var result = probabilityResult.Value;
        BindLabel(results, hand.resultsStatusLabel, BuilderText("joint_rate", result.Joint.ToString("P2")), hint);
        hand.resultsStatusLabel.transform.SetAsLastSibling();
        for (int i = 0; i < result.Rates.Length; i++)
            AddRow(results, BuilderText("category_rate", CategoryTitle(draft.Categories[i]), result.Rates[i].ToString("P2")), null, hint);
    }
}
