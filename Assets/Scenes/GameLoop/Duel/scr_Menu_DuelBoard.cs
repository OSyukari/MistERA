using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;

// Control script of Canvas_Duel: the live duel board.
public sealed class scr_Menu_DuelBoard : scr_Menu_DuelCanvas
{
    [Header("Board surface and zones")]
    public RawImage matImage;
    public RectTransform centerColumn;
    public RectTransform boardRows;
    public RectTransform opponentRow;
    public RectTransform playerRow;
    public RectTransform oppHand;
    public RectTransform hand;
    public RectTransform oppBack;
    public RectTransform oppFront;
    public RectTransform sharedZones;
    public RectTransform frontZones;
    public RectTransform backZones;

    [Header("Header and actions")]
    public RectTransform headerRow;
    public scr_SelectableText headerBack;
    public scr_SelectableText resolve;
    public scr_SelectableText chain;

    public RectTransform phaseRow;
    public scr_HoverableText turnStatus;
    public scr_SelectableText openPhase;

    public RectTransform timingColumn;
    public scr_SelectableText responseTiming;
    public scr_SelectableText playbackSpeed;
    public scr_SelectableText pauseBot;

    public RectTransform matchActionsRow;
    public scr_SelectableText debugToggle;
    public scr_SelectableText matchBack;
    public scr_SelectableText leave;

    [Header("Overlays")]
    public RectTransform victoryOverlay;
    public RectTransform victoryPanel;
    public scr_HoverableText victoryTitle;
    public scr_SelectableText victoryLeave;
    public scr_SelectableText victoryContinue;
    public DuelAnimationSettings animationSettings;
    public RectTransform animationLayer;

    [Header("Sections")]
    public initScript_DuelPlate topPlate;
    public initScript_DuelPlate bottomPlate;
    public initScript_DuelCardInfo cardInfo;
    public initScript_DuelPickerPopup picker;
    public initScript_DuelDecisionPanel decision;
    public initScript_DuelCommandMenu commandMenu;
    public initScript_DuelHistoryColumn historyColumn;
    public initScript_DuelGoals goalEditorSection;

    [Header("Item prefabs and board art")]
    [Tooltip("One labelled card group, spawned into the decision panel's and the picker's card lists.")]
    public DuelChoiceSection choiceSectionPrefab;
    public Texture2D matTexture;
    public GameObject cardButtonPrefab;
    public GameObject duelLogBlockPrefab;

    protected override initScript_DuelCalculator CalculatorView => historyColumn != null ? historyColumn.calculator : null;
    protected override initScript_DuelGoals GoalsView => goalEditorSection;
    protected override DuelCardDetails ActiveCardDetails => cardInfo != null ? cardInfo.cardDetails : null;
    protected override DuelRelatedPanel ActiveRelatedPanel => cardInfo != null ? cardInfo.relatedPanel : null;

    protected override void Awake()
    {
        base.Awake();
        liveBoard = true;
    }

    public initScript_DuelPlate Plate(bool opponent) => opponent ? topPlate : bottomPlate;

    private void BindStatusToggle(bool visible)
    {
        string key = visible ? "Board status_hide" : "Board status_show";
        BindButton(null, cardInfo.statusToggle, EraDuelHost.BoardText(key),
            cardInfo.ToggleStatus, EraDuelHost.BoardText(key + "_hint"));
    }

    internal void ResetHeader()
    {
        ClearRows(headerRow);
        headerRow.gameObject.SetActive(true);
        headerBack.gameObject.SetActive(false);
        resolve.gameObject.SetActive(false);
        chain.gameObject.SetActive(false);
    }

    // Explicitly sets initial panel visibility on first open regardless of prefab preview state.
    public void PrepareInitialVisibility()
    {
        victoryOverlay.gameObject.SetActive(false);
        if (animationLayer != null) animationLayer.gameObject.SetActive(true);
        responseTiming.gameObject.SetActive(false);
        if (playbackSpeed != null) playbackSpeed.gameObject.SetActive(false);
        if (timingColumn != null) timingColumn.gameObject.SetActive(false);
        if (phaseRow != null) phaseRow.gameObject.SetActive(false);
        centerColumn.gameObject.SetActive(true);
        boardRows.gameObject.SetActive(true);
        opponentRow.gameObject.SetActive(true);
        playerRow.gameObject.SetActive(true);
        topPlate.gameObject.SetActive(true);
        bottomPlate.gameObject.SetActive(true);
        oppHand.gameObject.SetActive(true);
        oppBack.gameObject.SetActive(true);
        oppFront.gameObject.SetActive(true);
        sharedZones.gameObject.SetActive(true);
        frontZones.gameObject.SetActive(true);
        backZones.gameObject.SetActive(true);
        hand.gameObject.SetActive(true);
        ResetHeader();
        matchActionsRow.gameObject.SetActive(false);
        if (picker != null) picker.ShowFolder(false);
        if (decision != null)
        {
            decision.SetState(false, false, false, false);
            decision.HideControls();
        }
        if (commandMenu != null)
        {
            if (commandMenu.menuBounds != null) commandMenu.menuBounds.gameObject.SetActive(true);
            if (commandMenu.dismissOverlay != null) commandMenu.dismissOverlay.gameObject.SetActive(false);
            if (commandMenu.commandPanel != null) commandMenu.commandPanel.gameObject.SetActive(false);
        }
        if (cardInfo != null)
        {
            cardInfo.SetOriginalAvailable(false, null);
            cardInfo.ResetFold(immediate: true);
            cardInfo.SetTouchVisible(false);
            cardInfo.ResetStatus(EraDuelHost.BoardText("Board status_more"), BindStatusToggle);
            if (cardInfo.cardInfoRoot != null) cardInfo.cardInfoRoot.gameObject.SetActive(false);
            if (cardInfo.switchRow != null) cardInfo.switchRow.gameObject.SetActive(false);
            if (cardInfo.detailsPane != null) cardInfo.detailsPane.gameObject.SetActive(false);
            if (cardInfo.duelEffectLabel != null) cardInfo.duelEffectLabel.gameObject.SetActive(false);
            if (cardInfo.relatedPanel != null)
            {
                cardInfo.relatedPanel.openButton.gameObject.SetActive(false);
                cardInfo.relatedPanel.closeButton.gameObject.SetActive(false);
                cardInfo.relatedPanel.gameObject.SetActive(false);
            }
        }
        if (goalEditorSection != null)
            goalEditorSection.gameObject.SetActive(false);
        if (historyColumn != null)
        {
            historyColumn.SetExpanded(false, immediate: true);
            if (historyColumn.calculator != null)
                historyColumn.calculator.gameObject.SetActive(false);
        }
    }
}
