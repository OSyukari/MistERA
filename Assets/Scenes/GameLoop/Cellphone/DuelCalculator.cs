using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;
using Hint = MistEra.Duels.EraDuelHost.ComboHint;

public abstract partial class scr_Menu_DuelCanvas
{
    private EraDuelHost calculatorHost;
    private int calculatorRevision, calculatorViewer, calculatorStep;
    private bool calculatorReady, calculatorBound;
    private string calculatorStatus;
    private string calculatorPreset = "disruption";
    private int calculatorOpeningTurn = 1;
    private Hint calculatorRoute;
    private CancellationTokenSource calculating;
    private scr_SelectableText calculationButton;

    private sealed class ComboOperation
    {
        internal RectTransform root;
        internal scr_HoverableText label;
        internal scr_SelectableText button, second;
        internal GameObject highlight;
    }

    private sealed class ComboResult
    {
        internal RectTransform root;
        internal Transform header, field, steps;
        internal scr_HoverableText title, summary;
        internal scr_SelectableText toggle, execute, endboard, edit;
        internal readonly List<ComboOperation> rows = new List<ComboOperation>();
        internal int used;
    }

    // Pool a route together with its rows so toggling one cannot reorder another.
    private readonly List<ComboResult> comboOperations = new List<ComboResult>();
    private int usedOperations;

    private static string CalcText(string key) => EraDuelHost.BoardText("Calc " + key);

    private void ClearCalculator()
    {
        ClearDeckLearning();
        calculating?.Cancel();
        calculating = null;
        calculationButton = null;
        calculatorHost = null;
        calculatorRoute = null;
        calculatorBound = false;
        var calc = CalculatorView;
        if (calc != null)
        {
            ClearRows(calc.headerRow);
            ClearRows(calc.goalsRow);
            ClearRows(calc.linesContent);
        }
        ClearOperations();
    }

    private void ClearOperations()
    {
        for (int i = 0; i < usedOperations; i++)
        {
            var result = comboOperations[i];
            ((DuelButton)result.toggle.Validator).Bind(null, null);
            ((DuelButton)result.execute.Validator).Bind(null, null);
            ((DuelButton)result.endboard.Validator).Bind(null, null);
            ((DuelButton)result.edit.Validator).Bind(null, null);
            for (int n = 0; n < result.used; n++)
            {
                var row = result.rows[n];
                ((DuelButton)row.button.Validator).Bind(null, null);
                ((DuelButton)row.second.Validator).Bind(null, null);
                row.root.gameObject.SetActive(false);
            }
            result.used = 0;
            result.root.gameObject.SetActive(false);
        }
        usedOperations = 0;
    }

    private void InvalidateComboRoutes()
    {
        ClearCalculator();
        RefreshCalculator();
        if (!liveBoard) RefreshDeckCoverage();
    }

    private void RefreshCalculator()
    {
        var host = liveBoard ? duelHost : null;
        var running = host?.RunningCombo;
        bool ready = !liveBoard || (running == null && host.CanCalculateCombo);
        int revision = host?.Save.moves.Count ?? 0;
        int viewer = host?.Viewer ?? 0;
        int step = host?.ComboStepIndex ?? 0;
        if (calculatorBound && calculatorHost == host && calculatorRevision == revision &&
            calculatorViewer == viewer && calculatorReady == ready && calculatorRoute == running &&
            calculatorStep == step && calculatorStatus == host?.ComboStatus) return;
        ClearCalculator();
        // Keep matching results and running searches across tab changes. Defer rebuilding
        // a stale route until its viewport is active so the current step can scroll into view.
        if (liveBoard && !showingCombo) return;
        calculatorBound = true;
        calculatorHost = host;
        calculatorRevision = revision;
        calculatorViewer = viewer;
        calculatorStep = step;
        calculatorReady = ready;
        calculatorRoute = running;
        calculatorStatus = host?.ComboStatus;
        if (!ready) CloseGoalEditor();
        DrawCalculation(null, calculatorStatus ?? (liveBoard ? ready ? "ready" : "locked" : "opening"));
    }

    private async void RequestCalculation()
    {
        if (!calculatorReady || calculating != null || learningDeck != null) return;
        var host = calculatorHost;
        var goals = SelectedGoals(liveBoard);
        if (!liveBoard) CancelCoverageRead();
        OpeningProgress coverage = null;
        using var request = new CancellationTokenSource();
        calculating = request;
        DrawCalculation(null, "searching");
        void ReportProgress(int percent)
        {
            // A cancelled search can still have callbacks queued for the now-reused button.
            if (request != calculating || request.IsCancellationRequested || calculationButton == null) return;
            SetActionText(calculationButton, CalculationLabel(percent));
        }
        List<Hint> hints = null;
        try
        {
            // Both solvers take a snapshot before dispatching work. Keep localization on Unity's thread.
            hints = liveBoard
                ? await host.CalculatePhasedEndboardsAsync(request.Token, goals, ReportProgress, calculatorPreset)
                : await EraDuelHost.CalculatePhasedEndboardsOpeningAsync(DuelCatalog.Current, draft,
                    sampleHand.Select(card => card.id).ToArray(), goals, request.Token, ReportProgress,
                    LearningIdentity, value => coverage = value, UnsavedLearningDeck,
                    calculatorPreset, calculatorOpeningTurn);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) Debug.LogException(ex);
        }
        if (request != calculating || request.IsCancellationRequested) return;
        calculating = null;
        calculationButton = null;
        if (this == null || cardPage == null) return;
        if (liveBoard && (host != duelHost || calculatorRevision != host.Save.moves.Count ||
            calculatorViewer != host.Viewer || !host.CanCalculateCombo || host.RunningCombo != null))
        {
            RefreshCalculator();
            return;
        }
        if (coverage != null) deckCoverage = coverage;
        DrawCalculation(hints, hints == null ? "failed" : hints.Count == 0 ? "none" : "assumptions");
        if (!liveBoard) RefreshDeckCoverage();
    }

    private static string CalculationLabel(int percent) => $"{percent}% {CalcText("cancel")}";

    private void CycleCalculatorPreset()
    {
        calculatorPreset = calculatorPreset switch {
            "disruption" => "damage", "damage" => "standard", _ => "disruption"
        };
        if (!liveBoard) calculatorOpeningTurn = calculatorPreset == "damage" ? 2 : 1;
        InvalidateComboRoutes();
    }

    private void ToggleCalculatorTurn()
    {
        calculatorOpeningTurn = 3 - calculatorOpeningTurn;
        InvalidateComboRoutes();
    }

    private void DrawCalculation(List<Hint> hints, string status)
    {
        var calc = CalculatorView;
        runOpening = null;
        ClearRows(calc.headerRow);
        ClearRows(calc.linesContent);
        ClearOperations();
        calc.linesContent.anchoredPosition = Vector2.zero;
        string assumptions = calculatorPreset != "standard" ? "phasedAssumptions" :
            liveBoard ? "assumptions" : "openingAssumptions";
        if (!liveBoard)
        {
            BindLabel(calc.headerRow, calc.titleLabel, CalcText("title"));
            calc.titleLabel.transform.SetAsLastSibling();
        }
        else calc.titleLabel.gameObject.SetActive(false);
        calculationButton = calc.actionButton;
        RegisterPersistentButton(calculationButton);
        calculationButton.gameObject.SetActive(true);
        calculationButton.transform.SetAsLastSibling();
        ((FixedDuelButton)calculationButton.Validator).ShowCalculation(hints != null, assumptions);
        if (calculatorReady)
        {
            DrawGoalSelector(calc.goalsRow, liveBoard);
            if (liveBoard)
            {
                calc.openingPresetDropdown.gameObject.SetActive(false);
                calc.learnButton.gameObject.SetActive(false);
                BindButton(calc.linesContent, calc.presetButton, CalcText(calculatorPreset),
                    calculating == null ? CycleCalculatorPreset : null, CalcText("presetHint"));
                calc.presetButton.transform.SetAsLastSibling();
            }
            else
            {
                calc.presetButton.gameObject.SetActive(false);
                DrawLearningControls();
            }
            string turn = string.Format(CalcText("turn"), liveBoard ? calculatorHost.BoardTurn : calculatorOpeningTurn);
            BindButton(calc.linesContent, calc.turnButton, turn, !liveBoard && calculating == null ? ToggleCalculatorTurn : null,
                liveBoard ? null : CalcText("turnHint"));
            calc.turnButton.transform.SetAsLastSibling();
        }
        else
        {
            calc.openingPresetDropdown.gameObject.SetActive(false);
            calc.learnButton.gameObject.SetActive(false);
            calc.presetButton.gameObject.SetActive(false);
            calc.turnButton.gameObject.SetActive(false);
        }
        BindLabel(calc.linesContent, calc.statusLabel, CalcText(status == "assumptions" ? assumptions : status));
        calc.statusLabel.transform.SetAsLastSibling();
        if (status == "interrupted" && calculatorHost?.ComboReason != null)
        {
            BindLabel(calc.linesContent, calc.reasonLabel, CalcText(calculatorHost.ComboReason));
            calc.reasonLabel.transform.SetAsLastSibling();
        }
        else calc.reasonLabel.gameObject.SetActive(false);

        if (calculatorRoute != null)
        {
            // During a local opponent's response only the public status and Stop stay visible.
            if (calculatorViewer == calculatorRoute.player)
                DrawComboResult(calculatorRoute, 0, calculatorStep);
            return;
        }
        if (!calculatorReady) return;
        // The solver indexes the active snapshot, which excludes disabled rows.
        int selected = 0;
        foreach (var goal in liveBoard ? duelHost.ViewerGoals : draft.Goals)
        {
            bool enabled = GoalActive(goal);
            var match = enabled ? hints?.Find(h => h.endboardIndex == selected) : null;
            DrawComboResult(match, 0, -1, goal, enabled && hints != null);
            if (enabled) selected++;
        }
        if (hints == null) return;
        int number = 0;
        foreach (var hint in hints)
            if (hint.endboardIndex < 0) DrawComboResult(hint, ++number, -1);
    }

    private scr_SelectableText RegisterComboButton(Transform parent, string name)
    {
        var button = parent.Find(name).GetComponent<scr_SelectableText>();
        RegisterDynamicButton(button, new DuelButton(this, null, null), pageButtons);
        button.Hover.UseButtonBounds = true;
        return button;
    }

    private static void BindComboButton(scr_SelectableText button, string text, System.Action click, string tooltip = null)
    {
        ((DuelButton)button.Validator).Bind(click, tooltip ?? text);
        button.Validate();
        button.SetText(text);
    }

    private void DrawComboResult(Hint hint, int index, int active, DuelDecks.Goal goal = null,
        bool searched = false)
    {
        if (usedOperations == comboOperations.Count)
        {
            var root = (RectTransform)Instantiate(CalculatorView.comboResultPrefab, CalculatorView.linesContent, false).transform;
            var header = root.Find("ResultHeader");
            comboOperations.Add(new ComboResult {
                root = root, header = header,
                title = header.Find("ResultTitle").GetComponent<scr_HoverableText>(),
                summary = root.Find("ResultSummary").GetComponent<scr_HoverableText>(),
                endboard = RegisterComboButton(header, "EndboardToggle"),
                edit = RegisterComboButton(header, "EndboardEdit"),
                toggle = RegisterComboButton(header, "ResultToggle"),
                execute = RegisterComboButton(header, "ResultExecute"),
                field = root.Find("ResultField"),
                steps = root.Find("ResultSteps")
            });
        }
        var result = comboOperations[usedOperations++];
        result.root.gameObject.SetActive(true);
        result.root.SetAsLastSibling();
        result.header.gameObject.SetActive(active < 0);
        result.summary.gameObject.SetActive(active < 0 && (hint != null || searched));
        result.title.gameObject.SetActive(goal == null);
        result.endboard.gameObject.SetActive(goal != null);
        result.edit.gameObject.SetActive(goal != null);
        if (goal != null)
        {
            bool writable = !liveBoard && !ReadOnlyDeck;
            BindComboButton(result.endboard, GoalText("entry", goal.Name,
                GoalText(GoalActive(goal) ? "active" : "inactive")), () => ToggleEndboard(goal),
                GoalText(writable ? "activeHint" : "temporaryHint"));
            BindComboButton(result.edit, GoalText(writable ? "edit" : "view"), () => OpenGoalEditor(liveBoard, goal));
            if (hint == null)
            {
                result.field.gameObject.SetActive(false);
                result.steps.gameObject.SetActive(false);
                result.execute.gameObject.SetActive(false);
                result.toggle.gameObject.SetActive(true);
                BindComboButton(result.toggle, CalcText("expandRoute"), null);
                if (searched) result.summary.SetText(GoalText("unreachable"));
                return;
            }
        }
        if (active >= 0)
        {
            result.field.gameObject.SetActive(false);
            result.steps.gameObject.SetActive(true);
            DrawComboSteps(result, hint, active);
            return;
        }

        bool hasSteps = hint.steps.Count != 0;
        var plan = hint.lab?.opponentTurn;
        string goalName = hint.goal?.Name;
        result.title.SetText(!hasSteps && plan == null ? CalcText("satisfied") :
            string.IsNullOrEmpty(goalName) ? string.Format(CalcText("result"), index) :
            GoalText("result", index, goalName));
        result.title.SetExternalTooltip(goalName);
        if (plan == null)
            result.summary.SetText(string.Format(CalcText("summary"), hint.monsters, hint.hand, hint.grave,
                hint.disruptions, hint.damage, hint.summons, hint.actions, hint.power));
        else
            result.summary.SetText(string.Format(CalcText("phasedSummary"), hint.lab.newRank, hint.lab.damage,
                hint.hand, hint.summons, hint.actions, hint.power));

        result.execute.gameObject.SetActive(liveBoard && hasSteps && hint.moves.Count > 0);
        if (result.execute.gameObject.activeSelf)
            BindComboButton(result.execute, CalcText("execute"), () => BeginComboExecution(hint), CalcText("executeHint"));

        // Live play keeps the field in view. A builder route starts with just its
        // summary, and creates both the evaluation and action rows on first open.
        bool live = liveBoard && goal == null;
        bool hasField = plan != null || hint.field.Count > 0;
        bool satisfied = goal != null && !hasSteps && plan == null;
        bool hasActions = hasSteps || plan != null || satisfied;
        if (live && hasField) DrawComboField(result, hint);
        bool expanded = false, populated = false;
        void Toggle()
        {
            expanded = !expanded;
            RefreshFold();
            if (!populated)
            {
                if (!live && hasField) DrawComboField(result, hint);
                if (satisfied) OperationLine(result, result.steps, CalcText("satisfied"), null, null, false);
                else if (hasActions) DrawComboSteps(result, hint, -1);
                populated = true;
            }
        }
        void RefreshFold()
        {
            string key = SetRoutePanels(result.field, result.steps, live, hasField, hasActions, expanded);
            result.toggle.gameObject.SetActive(key != null);
            if (key != null) BindComboButton(result.toggle, CalcText(key), Toggle);
        }
        RefreshFold();
    }

    private static string SetRoutePanels(Transform field, Transform steps, bool live, bool hasField,
        bool hasActions, bool expanded)
    {
        field.gameObject.SetActive(hasField && (live || expanded));
        steps.gameObject.SetActive(hasActions && expanded);
        if (!hasActions && (live || !hasField)) return null;
        if (live) return expanded ? "collapse" : "expand";
        return expanded ? "collapseRoute" : "expandRoute";
    }

    private void DrawComboField(ComboResult result, Hint hint)
    {
        var plan = hint.lab?.opponentTurn;
        if (plan != null)
        {
            if (plan.replayed && plan.completed)
            {
                if (plan.emptyBoard)
                    OperationLine(result, result.field, string.Format(CalcText("capacity"), plan.disruption),
                        null, null, false);
                else
                {
                    OperationLine(result, result.field, string.Format(CalcText("projection"), plan.disruption, plan.damage,
                        plan.damageTaken, plan.prevented), null, null, false);
                    OperationLine(result, result.field, CalcText(!plan.survived ? "loss" : plan.lethal ? "win" : "survived"),
                        null, null, false);
                }
            }
            else OperationLine(result, result.field, CalcText("incomplete"), null, null, false);
            if (plan.partial) OperationLine(result, result.field, CalcText("limited"), null, null, false);
        }
        ComboCardGroup(result, result.field, "field", hint.field, false);
    }

    private void DrawComboSteps(ComboResult result, Hint hint, int active)
    {
        RectTransform current = null;
        bool preview = active < 0 && hint.lab?.opponentTurn != null;
        if (preview)
        {
            string phase = calculatorHost?.CurrentStage switch { 3 => "Battle", 4 => "Main 2", _ => "Main" };
            OperationLine(result, result.steps, string.Format(CalcText("you"), EraDuelHost.BoardText(phase)),
                null, null, false);
        }
        for (int i = 0; i < hint.steps.Count; i++)
        {
            var step = hint.steps[i];
            string label = string.Format(CalcText("step"), i + 1, EraDuelHost.BoardText(step.action));
            if (step.effect != 0) label += string.Format(CalcText("effect"), step.effect);
            var line = OperationLine(result, result.steps, label, step.card, null, i == active);
            if (i == active) current = line;
            ComboCardGroup(result, result.steps, step.action == "Activate" ? "payment" : "material",
                step.payment, i == active);
            ComboCardGroup(result, result.steps, "target", step.targets, i == active);
            foreach (var placement in step.arrivals)
            {
                string destination = placement.free ? CalcText("free") :
                    GoalLocation(placement.backRow ? CardZone.BackRow : CardZone.Monster, placement.column);
                OperationLine(result, result.steps,
                    string.Format(CalcText(placement.opponent ? "opposite" : "own"), destination),
                    placement.card == step.card ? null : placement.card, null, i == active);
            }
        }
        // Keep the hypothetical response out of the live auto-play step index.
        if (preview) DrawProjectedTurn(result, hint);
        if (current == null) return;
        var content = CalculatorView.linesContent;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float viewport = ((RectTransform)content.parent).rect.height;
        var edge = current.TransformPoint(Vector3.up * current.rect.yMax);
        float top = content.rect.yMax - content.InverseTransformPoint(edge).y;
        content.anchoredPosition = Vector2.up * Mathf.Clamp(top, 0, Mathf.Max(0, content.rect.height - viewport));
    }

    private void DrawProjectedTurn(ComboResult result, Hint hint)
    {
        var plan = hint.lab.opponentTurn;
        var cards = DuelCatalog.Current.AllCards;
        Card ProjectedCard(int? id) => id == DuelState.CalculatorTargetId ? AnyOpeningCard :
            id == null || id == 0 ? null : cards.FirstOrDefault(c => c.id == id);
        void Line(string title, Card source = null) =>
            OperationLine(result, result.steps, title, source, null, false);

        Line(CalcText("endBoard"));
        var zones = hint.lab.zones;
        ComboCardGroup(result, result.steps, "monsters", zones.monsters.Select(ProjectedCard).ToList(), false);
        ComboCardGroup(result, result.steps, "backRow", zones.spells.Select(ProjectedCard).ToList(), false);
        ComboCardGroup(result, result.steps, "grave", zones.grave.Select(ProjectedCard).ToList(), false);
        ComboCardGroup(result, result.steps, "banished", zones.banished.Select(ProjectedCard).ToList(), false);
        if (!plan.replayed || !plan.completed || plan.steps.Count == 0) return;

        Line(CalcText(plan.emptyBoard ? "available" : "script"));
        foreach (var option in plan.AvailableEffects)
            Line(string.Format(CalcText("conditional"), option.ability + 1), ProjectedCard(option.card));
        foreach (var step in plan.steps)
        {
            if (step.action == "Phase")
            {
                Line(CalcText(step.effect));
                continue;
            }
            var source = ProjectedCard(step.card);
            string label = step.action switch {
                "Normal" => EraDuelHost.BoardText("Normal summon"),
                "Summon" => EraDuelHost.BoardText("Special summon"),
                "Attack" => EraDuelHost.BoardText(step.targets.Length == 0 ? "Direct attack" : "Board attack"),
                "Damage" => EraDuelHost.BoardText("Damage " + (step.effect == "Battle finished" ? "None" : step.effect)),
                _ => EraDuelHost.BoardText(step.action)
            };
            if (source != null && !string.IsNullOrEmpty(step.effect))
                for (int i = 0; i < source.abilities.Count; i++)
                    if (source.abilities[i].id == step.effect)
                    {
                        label += string.Format(CalcText("effect"), i + 1);
                        break;
                    }
            Line(string.Format(CalcText(step.opponent ? "opponent" : "you"), label), source);
            if (step.payments.Length != 0)
                ComboCardGroup(result, result.steps, step.action == "Summon" ? "material" : "payment",
                    step.payments.Select(id => ProjectedCard(id)).ToList(), false);
            if (step.targets.Length != 0)
                ComboCardGroup(result, result.steps, "target", step.targets.Select(id => ProjectedCard(id)).ToList(), false);
            if (step.damage > 0) Line(string.Format(CalcText("dealt"), step.damage));
            foreach (string message in step.results)
            {
                // The shared planner also exports these messages to Duel Lab.
                int split = message.IndexOf(" · ", StringComparison.Ordinal);
                if (split >= 0)
                {
                    string name = message.Substring(split + 3);
                    var card = name == "Hidden card" ? null : cards.FirstOrDefault(c => c.name == name);
                    string role = CalcText(message.Substring(0, split));
                    if (name == "Placeholder") Line(role + " " + CalcText("placeholder"));
                    else Line(card == null ? role + " " + EraDuelHost.BoardText("Hidden") : role, card);
                }
                else if (message.StartsWith("Took ", StringComparison.Ordinal) && message.EndsWith(" damage", StringComparison.Ordinal))
                    Line(string.Format(CalcText("taken"), message.Split(' ')[1]));
                else Line(message == "Negated" ? EraDuelHost.BoardText(message) : CalcText(message));
            }
        }
    }

    private void ComboCardGroup(ComboResult result, Transform parent, string key, List<Card> cards, bool active)
    {
        for (int i = 0; i < cards.Count; i += 2)
        {
            string label = CalcText(key);
            // A concealed choice has a null definition. An absent second item
            // in the last row is simply empty.
            if (cards[i] == null) label += " " + EraDuelHost.BoardText("Hidden");
            if (i + 1 < cards.Count && cards[i + 1] == null) label += " " + EraDuelHost.BoardText("Hidden");
            OperationLine(result, parent, label, cards[i], i + 1 < cards.Count ? cards[i + 1] : null, active);
        }
    }

    private RectTransform OperationLine(ComboResult result, Transform parent, string label,
        Card first, Card second, bool active)
    {
        if (result.used == result.rows.Count)
        {
            var root = (RectTransform)Instantiate(CalculatorView.comboOperationPrefab, parent, false).transform;
            result.rows.Add(new ComboOperation {
                root = root,
                label = root.Find("OperationLabel").GetComponent<scr_HoverableText>(),
                button = RegisterComboButton(root, "OperationCard"),
                second = RegisterComboButton(root, "OperationCard2"),
                highlight = root.Find("CurrentStep").gameObject
            });
        }
        var row = result.rows[result.used++];
        if (row.root.parent != parent) row.root.SetParent(parent, false);
        row.root.gameObject.SetActive(true);
        row.root.SetAsLastSibling();
        row.highlight.SetActive(active);
        if (first?.id == 0) label += " " + (liveBoard ? EraDuelHost.BoardText("Hidden") : CalcText("anyCard"));
        if (second?.id == 0) label += " " + (liveBoard ? EraDuelHost.BoardText("Hidden") : CalcText("anyCard"));
        row.label.SetText(label);
        BindComboCard(row.button, first);
        BindComboCard(row.second, second);
        return row.root;
    }

    private void BindComboCard(scr_SelectableText button, Card card)
    {
        bool known = card != null && card.id != 0;
        button.gameObject.SetActive(known);
        if (!known) return;
        string tip = liveBoard ? Description(card) : string.Join("\n", CardData(card, CardActor(card), null));
        BindComboButton(button, DuelNames.Card(card), () => {
            if (liveBuilder)
            {
                showingDeckInfo = false;
                selectedCard = card;
            }
            Preview(card);
        }, tip);
    }
}
