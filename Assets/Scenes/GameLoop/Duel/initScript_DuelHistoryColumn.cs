using UnityEngine;

// Subsection of Canvas_Duel: right-hand History log and Combo Calculator tabs.
[DisallowMultipleComponent]
public sealed class initScript_DuelHistoryColumn : MonoBehaviour
{
    [Header("Column and tabs")]
    public RectTransform rightColumnRoot;
    public RectTransform rightTabsRow;
    public scr_SelectableText historyTab;
    public scr_SelectableText calculatorTab;

    [Header("History log")]
    public RectTransform historyColumnRoot;
    public RectTransform historyHeaderRow;
    public scr_SelectableText debugHistoryButton;
    public RectTransform historyContent;
    public scr_SelectableText newerButton;
    public scr_SelectableText olderButton;

    [Header("Combo calculator")]
    public initScript_DuelCalculator calculator;
}
