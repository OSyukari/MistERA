using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels;
using Callback = System.Action;
using Category = MistEra.Duels.DeckProbability.Category;

public partial class scr_panel_Cellphone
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
        int size = Math.Min(draft.Main, draft.HandSize);
        string hint = BuilderText("hand_size_hint");
        BuilderLabel("HandCount", size == 5 ? BuilderText("hand_five") : BuilderText("hand_size", size), hint);
        FixedButton("HandTools", "HandLess", BuilderText("hand_less"), size > 0 ? () => Resize(size - 1) : (Callback)null, hint);
        FixedButton("HandTools", "HandMore", BuilderText("hand_more"), size < draft.Main ? () => Resize(size + 1) : (Callback)null, hint);

        FixedButton("HandTools", "ProbabilityTab", BuilderText("probability_tab"), () => SwitchCalculator(false),
            BuilderText("probability_hint"), toggled: !showingCombo);
        comboTab = FixedButton("HandTools", "ComboTab", CalcText("title"), () => SwitchCalculator(true),
            CalcText("opening"), toggled: showingCombo);
        void SwitchCalculator(bool combo)
        {
            if (combo == showingCombo) return;
            CloseGoalEditor();
            ClearCalculator();
            showingCombo = combo;
            if (!combo) HideHandPicker();
            DrawProbability();
        }
        Zone("HandCalculatorPane").gameObject.SetActive(!showingCombo);
        Zone("ComboCalculator").gameObject.SetActive(showingCombo);
        if (showingCombo) RefreshCalculator();
        else
        {
            if (!draft.Categories.Contains(selectedCategory)) selectedCategory = draft.Categories.FirstOrDefault();
            DrawCategoryList();
            Zone("CategoryControls").gameObject.SetActive(selectedCategory != null);
            if (selectedCategory != null) DrawCategoryEditor(selectedCategory);
        }
        if (draft.Categories.Count > 0 && probabilityTask == null && !probabilityResult.HasValue && !probabilityFailed)
        {
            var snapshot = new DeckProbability.Snapshot(draft);
            probabilityCancellation = new CancellationTokenSource();
            var token = probabilityCancellation.Token;
            probabilityTask = Task.Run(() => snapshot.Calculate(token), token);
        }
        if (showingCombo) DrawHandPicker();
        else DrawProbabilityResults();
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
        const string zone = "CategoriesList";
        ClearBoardRows(zone);
        FixedLabel(zone, "CategoriesTitle", BuilderText("categories"), BuilderText("rates_hint"));
        FixedAction(zone, "AddCategory", BuilderText("add_category"), () => {
            selectedCategory = new Category();
            draft.Categories.Add(selectedCategory);
            RecalculateProbability();
        }, BuilderText("add_category_hint"));
        if (selectedCategory != null)
            FixedAction(zone, "RemoveCategory", BuilderText("remove_category"), () => {
                draft.Categories.Remove(selectedCategory);
                selectedCategory = null;
                RecalculateProbability();
            }, BuilderText("remove_category_hint", CategoryTitle(selectedCategory)));
        foreach (var category in draft.Categories)
        {
            string name = CategoryTitle(category);
            string summary = BuilderText("category_summary", name, category.CardIds.Sum(draft.MainCopies));
            ProbabilityToggle(zone, summary, category == selectedCategory, () => {
                selectedCategory = category;
                DrawProbability();
            }, BuilderText("category_select_hint", name));
        }
    }

    private void ProbabilityToggle(string zone, string label, bool selected, Callback click, string hint)
    {
        var button = Row(zone, label, click, hint);
        button.isButtonToggle = true;
        button.Toggle(true, selected);
        button.Validate();
        button.SetText(label);
    }

    private void DrawCategoryEditor(Category category)
    {
        ClearBoardRows("CategoryName");
        DrawDeckInput(ref categoryNameInput, "CategoryNameInput", "category_name", category.Name, value => {
            if (selectedCategory == null) return;
            selectedCategory.Name = value.Trim().Replace("<", "").Replace(">", "");
            DrawCategoryList();
            DrawProbabilityResults();
        }, BuilderText("category_default", draft.Categories.IndexOf(category) + 1));

        int min = category.Min, max = category.Max;
        string hint = BuilderText("requirements_hint");
        string upper = max == int.MaxValue ? BuilderText("unlimited") : max.ToString();
        BuilderLabel("RequirementsText", BuilderText("requirements", min, upper), hint);
        Limit("MinLess", "min_less", min > 0, () => category.Min--);
        Limit("MinMore", "min_more", min < Math.Min(draft.Main, max), () => category.Min++);
        Limit("MaxLess", "max_less", max > min, () =>
            category.Max = max == int.MaxValue ? Math.Max(min, Math.Min(draft.Main, draft.HandSize)) : max - 1);
        Limit("MaxMore", "max_more", max != int.MaxValue, () =>
            category.Max = max >= draft.Main ? int.MaxValue : max + 1);

        const string zone = "CategoryCards";
        ClearBoardRows(zone);
        FixedLabel(zone, "ChooseCards", BuilderText("choose_cards"), BuilderText("choose_hint"));
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.MainCopies(c.id) > 0)))
        {
            string label = BuilderText("card_choice", DuelNames.Card(card), draft.MainCopies(card.id));
            ProbabilityToggle(zone, label, category.CardIds.Contains(card.id), () => {
                if (!category.CardIds.Remove(card.id)) category.CardIds.Add(card.id);
                RecalculateProbability();
            }, BuilderText("choose_hint") + "\n" + string.Join("\n", CardData(card, CardActor(card), null)));
        }

        void Limit(string id, string key, bool enabled, Callback change)
        {
            FixedButton("HandTools", id, BuilderText(key), enabled ? () => {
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
        if (showingCombo) return;
        const string zone = "HandResults";
        ClearBoardRows(zone);
        string hint = BuilderText("rates_hint");
        FixedLabel(zone, "ResultsTitle", BuilderText("results"), hint);
        if (!probabilityResult.HasValue)
        {
            FixedLabel(zone, "ResultsStatus", BuilderText(probabilityFailed ? "calculation_failed" :
                draft.Categories.Count == 0 ? "no_categories" : "calculating"), hint);
            return;
        }
        var result = probabilityResult.Value;
        FixedLabel(zone, "ResultsStatus", BuilderText("joint_rate", result.Joint.ToString("P2")), hint);
        for (int i = 0; i < result.Rates.Length; i++)
            Row(zone, BuilderText("category_rate", CategoryTitle(draft.Categories[i]), result.Rates[i].ToString("P2")), null, hint);
    }
}
