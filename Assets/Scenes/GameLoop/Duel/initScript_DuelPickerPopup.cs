using UnityEngine;

// Subsection of Canvas_Duel: the folder viewer (pile, chain, debug browse). Opens with or without a pending decision.
[DisallowMultipleComponent]
public sealed class initScript_DuelPickerPopup : MonoBehaviour
{
    [Header("Click catcher")]
    [Tooltip("Full-screen image behind the popup. Expanded: any click on it closes the popup. Folded or closed: invisible and click-through.")]
    public CanvasGroup blocker;

    [Header("Picker popup")]
    public RectTransform pickerRoot;
    public RectTransform pickTitleRow;
    [Tooltip("Describes the open view. Click: shows its newest card in the card info sidebar.")]
    public scr_SelectableText title;
    public scr_SelectableText foldButton;
    public scr_SelectableText pickCloseButton;

    [Header("Window")]
    [Tooltip("The expanded part: the card list. Hidden while folded; the title row stays.")]
    public RectTransform window;
    public RectTransform choicesPane;
    [Tooltip("ScrollRect content the card sections are spawned into.")]
    public RectTransform choicesContent;

    public void ShowFolder(bool show, bool expanded = true)
    {
        // The popup root may be saved inactive in Canvas_Duel; the children below cannot show under it.
        if (show && !gameObject.activeSelf) gameObject.SetActive(true);
        if (show && !pickerRoot.gameObject.activeSelf) choicesContent.anchoredPosition = Vector2.zero;
        bool open = show && expanded;
        pickTitleRow.gameObject.SetActive(show);
        pickerRoot.gameObject.SetActive(show);
        window.gameObject.SetActive(open);
        blocker.alpha = open ? 1f : 0f;
        blocker.interactable = open;
        blocker.blocksRaycasts = open;
    }
}
