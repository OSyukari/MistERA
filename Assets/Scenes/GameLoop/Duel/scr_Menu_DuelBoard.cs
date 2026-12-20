using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;

// Control script of Canvas_Duel: the live duel board.
public sealed class scr_Menu_DuelBoard : scr_Menu_DuelCanvas
{
    [Header("Board surface and zones")]
    public RawImage matImage;
    public RectTransform oppHand;
    public RectTransform hand;
    public RectTransform oppBack;
    public RectTransform oppFront;
    public RectTransform sharedZones;
    public RectTransform frontZones;
    public RectTransform backZones;

    [Header("Header and actions")]
    public RectTransform headerRow;
    public scr_SelectableText headerConfirm;
    public scr_SelectableText headerOptions;
    public scr_SelectableText headerBack;
    public scr_SelectableText undoPlacement;
    public scr_SelectableText resolve;
    public scr_SelectableText chain;
    public scr_SelectableText response;

    public RectTransform phaseRow;
    public scr_SelectableText openPhase;

    public RectTransform timingColumn;
    public scr_SelectableText timing;

    public RectTransform matchActionsRow;
    public scr_SelectableText playbackSpeed;
    public scr_SelectableText matchBack;
    public scr_SelectableText leave;

    public RectTransform debugRow;
    public scr_SelectableText debugToggle;

    [Header("Overlays")]
    public DuelAnimationSettings animationSettings;
    public RectTransform animationLayer;
    public RectTransform menuPane;
    public RectTransform menuContent;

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

    // Explicitly sets initial panel visibility on first open regardless of prefab preview state.
    public void PrepareInitialVisibility()
    {
        if (animationLayer != null) animationLayer.gameObject.SetActive(true);
        if (playbackSpeed != null) playbackSpeed.gameObject.SetActive(false);
        if (menuPane != null) menuPane.gameObject.SetActive(false);
        if (debugRow != null) debugRow.gameObject.SetActive(false);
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
            cardInfo.ResetFold(immediate: true);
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
