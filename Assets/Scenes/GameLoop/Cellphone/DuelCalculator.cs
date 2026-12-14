using System;
using System.Collections.Generic;
using System.Threading;
using MistEra.Duels;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    private EraDuelHost calculatorHost;
    private int calculatorRevision;
    private bool calculatorReady;
    private CancellationTokenSource calculating;

    private static string CalcText(string key) => EraDuelHost.BoardText("Calc " + key);

    private void ClearCalculator()
    {
        calculating?.Cancel();
        calculating = null;
        calculatorHost = null;
    }

    private void RefreshCalculator()
    {
        if (calculatorHost == duelHost && calculatorRevision == duelHost.Save.moves.Count &&
            calculatorReady == duelHost.CanCalculateCombo) return;
        ClearCalculator();
        calculatorHost = duelHost;
        calculatorRevision = duelHost.Save.moves.Count;
        calculatorReady = duelHost.CanCalculateCombo;
        DrawCalculation(null, calculatorReady ? "ready" : "locked");
    }

    private async void RequestCalculation()
    {
        if (calculating != null || calculatorHost != duelHost || !duelHost.CanCalculateCombo) return;
        var host = duelHost;
        int revision = calculatorRevision;
        using var request = new CancellationTokenSource();
        calculating = request;
        DrawCalculation(null, "searching");
        List<EraDuelHost.ComboHint> hints = null;
        try
        {
            // Capture Unity's synchronization context. Worker results contain
            // only plain rule data, never game objects or live actor references.
            hints = await host.CalculateComboAsync(request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) UnityEngine.Debug.LogException(ex);
        }
        if (request != calculating || request.IsCancellationRequested) return;
        calculating = null;
        if (this == null || cardPage == null || host != duelHost ||
            revision != host.Save.moves.Count || !host.CanCalculateCombo) return;
        DrawCalculation(hints, hints == null ? "failed" : hints.Count == 0 ? "none" : "assumptions");
    }

    private void DrawCalculation(List<EraDuelHost.ComboHint> hints, string status)
    {
        ClearBoardRows("CalcHeader");
        ClearBoardRows("CalcLines");
        Row("CalcHeader", CalcText("title"));
        if (calculating != null)
            Row("CalcHeader", CalcText("cancel"), () => {
                ClearCalculator();
                RefreshCalculator();
            }).Validate();
        else if (calculatorReady)
            Row("CalcHeader", CalcText(hints == null ? "run" : "again"), RequestCalculation,
                CalcText("assumptions")).Validate();
        Row("CalcLines", CalcText(status));
        if (hints == null) return;
        int index = 0;
        foreach (var hint in hints)
        {
            Row("CalcLines", string.Format(CalcText("result"), ++index, hint.power, hint.hand, hint.damage));
            int n = 0;
            foreach (var step in hint.steps)
            {
                string label = EraDuelHost.BoardText(step.action);
                if (step.card != null) label += " · " + ComboName(step.card);
                if (step.effect != 0) label += " (" + step.effect + ")";
                if (step.payment.Count > 0) label += " − " + string.Join(" + ", step.payment.ConvertAll(ComboName));
                if (step.targets.Count > 0) label += " → " + string.Join(" + ", step.targets.ConvertAll(ComboName));
                Row("CalcLines", ++n + ". " + label);
            }
        }
    }

    private static string ComboName(Card card) => card == null || card.id == 0 ?
        EraDuelHost.BoardText("Hidden") : DuelNames.Card(card);
}
