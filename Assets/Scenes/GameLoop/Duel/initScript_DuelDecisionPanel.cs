using UnityEngine;

// Subsection of Canvas_Duel: every pending prompt the player answers (responses, card choices, yes/no and
// options, field picks, zone placement). Title row, an optional card list, runtime answer buttons, the fixed
// decision buttons, and a full-screen blocker behind the window that catches clicks for modal prompts.
[DisallowMultipleComponent]
public sealed class initScript_DuelDecisionPanel : MonoBehaviour
{
    [Header("Click catcher")]
    [Tooltip("Full-screen image behind the window. Modal prompts: catches every click. Otherwise invisible and click-through.")]
    public CanvasGroup blocker;

    [Header("Title")]
    public RectTransform titleRow;
    public RectTransform questionContent;
    public scr_HoverableText context;
    public scr_HoverableText title;
    public DuelDecisionHover titleHover;
    public scr_SelectableText foldButton;

    [Header("Window")]
    [Tooltip("The expanded part: card list, answers and buttons. Hidden while folded.")]
    public RectTransform window;
    [Tooltip("The card list's scroll view. Hidden for prompts without cards.")]
    public RectTransform choicesPane;
    [Tooltip("ScrollRect content the option sections are spawned into.")]
    public RectTransform choicesContent;
    [Tooltip("Runtime answer buttons (yes / no, options, positions) are spawned here.")]
    public RectTransform optionsRow;
    [Tooltip("Button prefab each runtime answer is spawned from, into optionsRow.")]
    public scr_SelectableText optionButtonPrefab;
    public RectTransform buttonsRow;

    [Header("Buttons")]
    public scr_SelectableText confirmButton;
    public scr_SelectableText fieldButton;
    public scr_SelectableText undoButton;
    public scr_SelectableText passButton;

    // visible: a prompt is pending. expanded: the window shows (else title only).
    // list: the card list shows. blocking: the blocker catches clicks (modal prompts).
    public void SetState(bool visible, bool expanded, bool list, bool blocking)
    {
        if (list && !choicesPane.gameObject.activeInHierarchy) choicesContent.anchoredPosition = Vector2.zero;
        gameObject.SetActive(visible);
        titleRow.gameObject.SetActive(visible);
        window.gameObject.SetActive(visible && expanded);
        choicesPane.gameObject.SetActive(list);
        bool block = visible && expanded && blocking;
        blocker.interactable = block;
        blocker.blocksRaycasts = block;
        SetSourcePreview(false);
    }

    // Let the player read the card through the modal overlay. Input stays blocked.
    public void SetSourcePreview(bool previewing) =>
        blocker.alpha = blocker.blocksRaycasts && !previewing ? 1f : 0f;

    // Fixed controls stay hidden until a prompt binds them.
    public void HideControls()
    {
        titleHover.Bind(null);
        foldButton.gameObject.SetActive(false);
        confirmButton.gameObject.SetActive(false);
        fieldButton.gameObject.SetActive(false);
        undoButton.gameObject.SetActive(false);
        passButton.gameObject.SetActive(false);
    }
}
