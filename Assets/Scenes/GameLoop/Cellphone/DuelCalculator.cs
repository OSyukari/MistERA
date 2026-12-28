using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using UnityEngine;
using Card = CardsDB.CardInfo;
using Hint = MistEra.Duels.EraDuelHost.ComboHint;

public abstract partial class scr_Menu_DuelCanvas
{
    private bool calculatorReady;
    private string calculatorPreset = "disruption";
    private int calculatorOpeningTurn = 1;
    private CancellationTokenSource calculating;
    private scr_SelectableText calculationButton;

    private sealed class ComboOperation
    {
        internal RectTransform root;
        internal scr_HoverableText label;
        internal scr_SelectableText button, second;
    }

    private sealed class ComboResult
    {
        internal RectTransform root;
        internal Transform header, field, steps;
        internal scr_HoverableText title, summary;
        internal scr_SelectableText toggle, endboard, edit;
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
        calculatorReady = false;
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
        calculatorReady = false;
        RefreshCalculator();
        RefreshDeckCoverage();
    }

    private void RefreshCalculator()
    {
        if (calculatorReady) return;
        ClearCalculator();
        calculatorReady = true;
        DrawCalculation(null, "opening");
    }

    private async void RequestCalculation()
    {
        if (!calculatorReady || calculating != null || learningDeck != null) return;
        var goals = SelectedGoals();
        CancelCoverageRead();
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
            hints = await TryCalculateOcgOpeningAsync(draft, sampleHand, goals, calculatorOpeningTurn, request.Token, ReportProgress);
            if (hints == null)
            {
                hints = await EraDuelHost.CalculatePhasedEndboardsOpeningAsync(DuelCatalog.Current, draft,
                    sampleHand.Select(card => card.id).ToArray(), goals, request.Token, ReportProgress,
                    LearningIdentity, value => coverage = value, UnsavedLearningDeck,
                    calculatorPreset, calculatorOpeningTurn);
            }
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
        if (coverage != null) deckCoverage = coverage;
        DrawCalculation(hints, hints == null ? "failed" : hints.Count == 0 ? "none" : "assumptions");
        RefreshDeckCoverage();
    }

    private async Task<List<Hint>> TryCalculateOcgOpeningAsync(DuelDecks.Draft deck, List<Card> hand,
        List<DuelDecks.Goal> goals, int turn, CancellationToken token, Action<int> progress)
    {
        if (deck == null || !EnsureOcgLibrary()) return null;
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var card in deck.DeckCards)
        {
            int copies = deck.Count(card.id);
            if (copies <= 0) continue;
            if (card.id <= 0 || !OcgDuelHost.Supports((uint)card.id)) return null;
            var target = card.recipe == null ? main : extra;
            for (int i = 0; i < copies; i++) target.Add((uint)card.id);
        }
        if (main.Count == 0) return null;

        var openingHand = hand != null
            ? hand.Where(c => c != null && c.id > 0).Select(c => (uint)c.id).ToArray()
            : Array.Empty<uint>();
        var ocgGoals = goals != null && goals.Count > 0
            ? OcgGoal.ParseGoals(DuelDecks.WriteGoals(goals))
            : null;
        var opts = new OcgComboOptions
        {
            MaxRoutes = 10,
            Width = 10,
            MaxDepth = 40,
            NodeBudget = 1600,
            TimeLimitMs = 3500,
            Turn = turn,
            Seed = 137,
            Goals = ocgGoals,
            UseDisruptionProbe = true,
            ProbeShortlist = 6
        };

        progress?.Invoke(15);
        var result = await Task.Run(() => new OcgComboCalculator().CalculateOpening(main.ToArray(), extra.ToArray(), openingHand, opts), token);
        token.ThrowIfCancellationRequested();
        progress?.Invoke(100);
        if (result == null || !string.IsNullOrEmpty(result.Error)) return new List<Hint>();

        var cardMap = new Dictionary<int, Card>();
        foreach (var c in deck.DeckCards) cardMap[c.id] = c;
        foreach (var c in DuelCatalog.Current.AllCards)
            if (!cardMap.ContainsKey(c.id)) cardMap[c.id] = c;

        var mapped = new List<Hint>(result.Routes.Count);
        var matchedGoalSlots = new HashSet<int>();
        foreach (var route in result.Routes)
        {
            var hint = new Hint
            {
                actions = route.Steps.Count,
                disruptions = route.Disruption != null ? (int)Math.Round(route.Disruption.EffectiveDisruption) : 0
            };
            if (route.EndBoard != null)
            {
                hint.monsters = route.EndBoard.Monsters[0].Count;
                hint.hand = route.EndBoard.Hand[0].Count;
                hint.grave = route.EndBoard.Grave[0].Count;
                foreach (var m in route.EndBoard.Monsters[0])
                {
                    hint.power += Math.Max(0, m.Attack);
                    if (cardMap.TryGetValue((int)m.Code, out var mc)) hint.field.Add(mc);
                }
                foreach (var st in route.EndBoard.BackRow[0])
                    if (cardMap.TryGetValue((int)st.Code, out var sc)) hint.field.Add(sc);
            }
            if (route.Goal != null && route.Goal.Complete && goals != null)
            {
                int gi = goals.FindIndex(g => string.Equals(g.Name, route.Goal.GoalName, StringComparison.Ordinal));
                if (gi >= 0 && matchedGoalSlots.Add(gi))
                {
                    hint.goal = goals[gi];
                    hint.endboardIndex = gi;
                }
            }
            foreach (var st in route.Steps)
            {
                if (st.ActionKind == "Pass" || st.ActionKind == "Position" || st.ActionKind == "Place") continue;
                var cs = new EraDuelHost.ComboStep
                {
                    action = st.ActionKind switch
                    {
                        "Summon" => "Normal summon",
                        "SpSummon" => "Special summon",
                        "SetMonster" or "SetSpellTrap" => "Set",
                        "Chain" => "Activate",
                        _ => st.ActionKind
                    }
                };
                if (st.CardCode != 0 && cardMap.TryGetValue((int)st.CardCode, out var sc)) cs.card = sc;
                hint.steps.Add(cs);
                if (st.ActionKind == "Summon" || st.ActionKind == "SpSummon") hint.summons++;
            }
            mapped.Add(hint);
        }
        return mapped;
    }

    private static string CalculationLabel(int percent) => $"{percent}% {CalcText("cancel")}";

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
        string assumptions = calculatorPreset != "standard" ? "phasedAssumptions" : "openingAssumptions";
        BindLabel(calc.headerRow, calc.titleLabel, CalcText("title"));
        calc.titleLabel.transform.SetAsLastSibling();
        calculationButton = calc.actionButton;
        RegisterPersistentButton(calculationButton);
        calculationButton.gameObject.SetActive(true);
        calculationButton.transform.SetAsLastSibling();
        ((FixedDuelButton)calculationButton.Validator).ShowCalculation(hints != null, assumptions);
        if (calculatorReady)
        {
            DrawGoalSelector(calc.goalsRow);
            calc.presetButton.gameObject.SetActive(false);
            DrawLearningControls();
            string turn = string.Format(CalcText("turn"), calculatorOpeningTurn);
            BindButton(calc.linesContent, calc.turnButton, turn, calculating == null ? ToggleCalculatorTurn : null,
                CalcText("turnHint"));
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
        calc.reasonLabel.gameObject.SetActive(false);
        if (!calculatorReady) return;
        // The solver indexes the active snapshot, which excludes disabled rows.
        int selected = 0;
        foreach (var goal in draft.Goals)
        {
            bool enabled = GoalActive(goal);
            var match = enabled ? hints?.Find(h => h.endboardIndex == selected) : null;
            DrawComboResult(match, 0, goal, enabled && hints != null);
            if (enabled) selected++;
        }
        if (hints == null) return;
        int number = 0;
        foreach (var hint in hints)
            if (hint.endboardIndex < 0) DrawComboResult(hint, ++number);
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

    private void DrawComboResult(Hint hint, int index, DuelDecks.Goal goal = null,
        bool searched = false)
    {
        if (usedOperations == comboOperations.Count)
        {
            var root = (RectTransform)Instantiate(CalculatorView.comboResultPrefab, CalculatorView.linesContent, false).transform;
            var header = root.Find("ResultHeader");
            header.Find("ResultExecute").gameObject.SetActive(false);
            comboOperations.Add(new ComboResult {
                root = root, header = header,
                title = header.Find("ResultTitle").GetComponent<scr_HoverableText>(),
                summary = root.Find("ResultSummary").GetComponent<scr_HoverableText>(),
                endboard = RegisterComboButton(header, "EndboardToggle"),
                edit = RegisterComboButton(header, "EndboardEdit"),
                toggle = RegisterComboButton(header, "ResultToggle"),
                field = root.Find("ResultField"),
                steps = root.Find("ResultSteps")
            });
        }
        var result = comboOperations[usedOperations++];
        result.root.gameObject.SetActive(true);
        result.root.SetAsLastSibling();
        result.header.gameObject.SetActive(true);
        result.summary.gameObject.SetActive(hint != null || searched);
        result.title.gameObject.SetActive(goal == null);
        result.endboard.gameObject.SetActive(goal != null);
        result.edit.gameObject.SetActive(goal != null);
        if (goal != null)
        {
            bool writable = !ReadOnlyDeck;
            BindComboButton(result.endboard, GoalText("entry", goal.Name,
                GoalText(GoalActive(goal) ? "active" : "inactive")), () => ToggleEndboard(goal),
                GoalText(writable ? "activeHint" : "temporaryHint"));
            BindComboButton(result.edit, GoalText(writable ? "edit" : "view"), () => OpenGoalEditor(goal));
            if (hint == null)
            {
                result.field.gameObject.SetActive(false);
                result.steps.gameObject.SetActive(false);
                result.toggle.gameObject.SetActive(true);
                BindComboButton(result.toggle, CalcText("expandRoute"), null);
                if (searched) result.summary.SetText(GoalText("unreachable"));
                return;
            }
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

        // Populate both the evaluation and action rows on first expansion.
        bool hasField = plan != null || hint.field.Count > 0;
        bool satisfied = goal != null && !hasSteps && plan == null;
        bool hasActions = hasSteps || plan != null || satisfied;
        bool expanded = false, populated = false;
        void Toggle()
        {
            expanded = !expanded;
            RefreshFold();
            if (!populated)
            {
                if (hasField) DrawComboField(result, hint);
                if (satisfied) OperationLine(result, result.steps, CalcText("satisfied"), null, null);
                else if (hasActions) DrawComboSteps(result, hint);
                populated = true;
            }
        }
        void RefreshFold()
        {
            string key = SetRoutePanels(result.field, result.steps, false, hasField, hasActions, expanded);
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
                        null, null);
                else
                {
                    OperationLine(result, result.field, string.Format(CalcText("projection"), plan.disruption, plan.damage,
                        plan.damageTaken, plan.prevented), null, null);
                    OperationLine(result, result.field, CalcText(!plan.survived ? "loss" : plan.lethal ? "win" : "survived"),
                        null, null);
                }
            }
            else OperationLine(result, result.field, CalcText("incomplete"), null, null);
            if (plan.partial) OperationLine(result, result.field, CalcText("limited"), null, null);
        }
        ComboCardGroup(result, result.field, "field", hint.field);
    }

    private void DrawComboSteps(ComboResult result, Hint hint)
    {
        bool preview = hint.lab?.opponentTurn != null;
        if (preview)
        {
            OperationLine(result, result.steps, string.Format(CalcText("you"), EraDuelHost.BoardText("Main")),
                null, null);
        }
        for (int i = 0; i < hint.steps.Count; i++)
        {
            var step = hint.steps[i];
            string label = string.Format(CalcText("step"), i + 1, EraDuelHost.BoardText(step.action));
            if (step.effect != 0) label += string.Format(CalcText("effect"), step.effect);
            OperationLine(result, result.steps, label, step.card, null);
            ComboCardGroup(result, result.steps, step.action == "Activate" ? "payment" : "material",
                step.payment);
            ComboCardGroup(result, result.steps, "target", step.targets);
            foreach (var placement in step.arrivals)
            {
                string destination = placement.free ? CalcText("free") :
                    GoalLocation(placement.backRow ? CardZone.BackRow : CardZone.Monster, placement.column);
                OperationLine(result, result.steps,
                    string.Format(CalcText(placement.opponent ? "opposite" : "own"), destination),
                    placement.card == step.card ? null : placement.card, null);
            }
        }
        if (preview) DrawProjectedTurn(result, hint);
    }

    private void DrawProjectedTurn(ComboResult result, Hint hint)
    {
        var plan = hint.lab.opponentTurn;
        var cards = DuelCatalog.Current.AllCards;
        Card ProjectedCard(int? id) => id == DuelState.CalculatorTargetId ? AnyOpeningCard :
            id == null || id == 0 ? null : MergeParents.IsMerge(id.Value)
                ? DuelCatalog.Current.Definition(id.Value) : cards.FirstOrDefault(c => c.id == id);
        void Line(string title, Card source = null) =>
            OperationLine(result, result.steps, title, source, null);

        Line(CalcText("endBoard"));
        var zones = hint.lab.zones;
        ComboCardGroup(result, result.steps, "monsters", zones.monsters.Select(ProjectedCard).ToList());
        ComboCardGroup(result, result.steps, "backRow", zones.spells.Select(ProjectedCard).ToList());
        ComboCardGroup(result, result.steps, "grave", zones.grave.Select(ProjectedCard).ToList());
        ComboCardGroup(result, result.steps, "banished", zones.banished.Select(ProjectedCard).ToList());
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
                    step.payments.Select(id => ProjectedCard(id)).ToList());
            if (step.targets.Length != 0)
                ComboCardGroup(result, result.steps, "target", step.targets.Select(id => ProjectedCard(id)).ToList());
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

    private void ComboCardGroup(ComboResult result, Transform parent, string key, List<Card> cards)
    {
        for (int i = 0; i < cards.Count; i += 2)
        {
            string label = CalcText(key);
            // A concealed choice has a null definition. An absent second item
            // in the last row is simply empty.
            if (cards[i] == null) label += " " + EraDuelHost.BoardText("Hidden");
            if (i + 1 < cards.Count && cards[i + 1] == null) label += " " + EraDuelHost.BoardText("Hidden");
            OperationLine(result, parent, label, cards[i], i + 1 < cards.Count ? cards[i + 1] : null);
        }
    }

    private void OperationLine(ComboResult result, Transform parent, string label,
        Card first, Card second)
    {
        if (result.used == result.rows.Count)
        {
            var root = (RectTransform)Instantiate(CalculatorView.comboOperationPrefab, parent, false).transform;
            root.Find("CurrentStep").gameObject.SetActive(false);
            result.rows.Add(new ComboOperation {
                root = root,
                label = root.Find("OperationLabel").GetComponent<scr_HoverableText>(),
                button = RegisterComboButton(root, "OperationCard"),
                second = RegisterComboButton(root, "OperationCard2")
            });
        }
        var row = result.rows[result.used++];
        if (row.root.parent != parent) row.root.SetParent(parent, false);
        row.root.gameObject.SetActive(true);
        row.root.SetAsLastSibling();
        if (first?.id == 0) label += " " + CalcText("anyCard");
        if (second?.id == 0) label += " " + CalcText("anyCard");
        row.label.SetText(label);
        BindComboCard(row.button, first);
        BindComboCard(row.second, second);
    }

    private void BindComboCard(scr_SelectableText button, Card card)
    {
        bool known = card != null && card.id != 0;
        button.gameObject.SetActive(known);
        if (!known) return;
        string tip = string.Join("\n", CardData(card, CardActor(card), null));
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
