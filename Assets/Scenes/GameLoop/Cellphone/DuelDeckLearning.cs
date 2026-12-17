using System;
using System.Collections.Generic;
using System.Threading;
using MistEra.Duels;
using TMPro;
using UnityEngine;

public abstract partial class scr_Menu_DuelCanvas
{
    private static readonly string[] OpeningPresets = { "disruption", "damage", "standard" };
    private TMP_Dropdown openingPreset;
    private scr_SelectableText comboTab, runOpening, learnButton;
    private OpeningProgress deckCoverage;
    private CancellationTokenSource coverageRead, learningDeck;
    private string LearningIdentity => selectedDeck?.key ?? draft.Name;
    private bool UnsavedLearningDeck => selectedDeck == null || selectedDeck.json != draft.Json();

    private void CancelCoverageRead()
    {
        coverageRead?.Cancel();
        coverageRead = null;
    }

    private void ClearDeckLearning()
    {
        CancelCoverageRead();
        learningDeck?.Cancel();
        learningDeck = null;
        deckCoverage = null;
        runOpening = learnButton = null;
        if (openingPreset != null) openingPreset.gameObject.SetActive(false);
    }

    private void DrawLearningControls()
    {
        var calc = CalculatorView;
        var preset = calc.openingPresetDropdown;
        if (openingPreset != preset)
        {
            openingPreset = preset;
            openingPreset.onValueChanged.AddListener(index => {
                calculatorPreset = OpeningPresets[index];
                calculatorOpeningTurn = calculatorPreset == "damage" ? 2 : 1;
                InvalidateComboRoutes();
            });
        }
        openingPreset.gameObject.SetActive(true);
        openingPreset.transform.SetAsLastSibling();
        openingPreset.ClearOptions();
        openingPreset.AddOptions(new List<string>(Array.ConvertAll(OpeningPresets, CalcText)));
        openingPreset.SetValueWithoutNotify(Array.IndexOf(OpeningPresets, calculatorPreset));
        openingPreset.interactable = calculating == null;
        bool enabled = calculating == null && Math.Min(draft.Main, draft.HandSize) > 0;
        string label = CalcText(learningDeck == null ? "learn" : "stopLearning");
        var action = BindButton(calc.linesContent, calc.learnButton, label, enabled ? ToggleDeckLearning : null,
            CalcText("learnHint"));
        action.transform.SetAsLastSibling();
        learnButton = enabled ? action : null;
        ShowDeckCoverage();
    }

    private void ShowDeckCoverage(bool unavailable = false)
    {
        string rate = deckCoverage == null ? CalcText(unavailable ? "unavailable" : "reading") :
            string.Format(CalcText("percent"), deckCoverage.percent);
        string details = deckCoverage == null ? rate : string.Format(CalcText("coverage"), rate,
            deckCoverage.explored, deckCoverage.explored + deckCoverage.pending);
        if (deckCoverage?.limited == true) details += "\n" + CalcText("limited");
        if (deckCoverage?.saved == false && !UnsavedLearningDeck) details += "\n" + CalcText("saveFailed");
        if (comboTab != null)
        {
            SetActionText(comboTab, string.Format(CalcText("tabRate"), CalcText("title"), rate));
            ((DuelButton)comboTab.Validator).SetHint(CalcText("opening") + "\n" + details);
        }
        if (runOpening != null)
            ((DuelButton)runOpening.Validator).SetHint(CalcText(calculatorPreset == "standard"
                ? "openingAssumptions" : "phasedAssumptions") + "\n" + details);
        if (learnButton != null)
            ((DuelButton)learnButton.Validator).SetHint(CalcText("learnHint") + "\n" + details);
    }

    private async void RefreshDeckCoverage()
    {
        ShowDeckCoverage();
        if (deckCoverage != null || coverageRead != null || calculating != null || learningDeck != null) return;
        using var read = new CancellationTokenSource();
        coverageRead = read;
        try
        {
            var value = await EraDuelHost.ReadOpeningProgressAsync(DuelCatalog.Current, draft, read.Token,
                LearningIdentity, UnsavedLearningDeck, calculatorPreset, calculatorOpeningTurn);
            if (read != coverageRead || this == null) return;
            deckCoverage = value;
            ShowDeckCoverage();
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (read == coverageRead && this != null)
            {
                ShowDeckCoverage(true);
                Debug.LogException(ex);
            }
        }
        finally { if (read == coverageRead) coverageRead = null; }
    }

    private async void ToggleDeckLearning()
    {
        if (learningDeck != null)
        {
            learningDeck.Cancel();
            return;
        }
        if (calculating != null || !showingCombo) return;
        CancelCoverageRead();
        using var request = new CancellationTokenSource();
        learningDeck = request;
        DrawCalculation(null, "learning");
        IProgress<OpeningProgress> updates = new Progress<OpeningProgress>(value => {
            if (learningDeck != request || request.IsCancellationRequested || this == null) return;
            deckCoverage = value;
            ShowDeckCoverage();
        });
        string status = "failed";
        try
        {
            bool unsaved = UnsavedLearningDeck;
            var result = await EraDuelHost.LearnDeckAsync(DuelCatalog.Current, draft, request.Token,
                LearningIdentity, unsaved, calculatorPreset, calculatorOpeningTurn, updates.Report);
            if (learningDeck != request) return;
            deckCoverage = result;
            status = !unsaved && !result.saved ? "saveFailed" : result.limited ? "limited" : "learned";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            status = "stoppedLearning";
        }
        catch (Exception ex) { if (learningDeck == request) Debug.LogException(ex); }
        if (learningDeck != request || this == null) return;
        learningDeck = null;
        if (request.IsCancellationRequested) deckCoverage = null;
        DrawCalculation(null, status);
        RefreshDeckCoverage();
    }
}
