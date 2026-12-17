using UnityEngine;

// Subsection of Canvas_Duel: decision banner and folder/choice picker popup.
[DisallowMultipleComponent]
public sealed class initScript_DuelPickerPopup : MonoBehaviour
{
    [Header("Decision header")]
    public RectTransform decisionTitleRow;
    public scr_SelectableText foldButton;

    [Header("Picker popup")]
    public RectTransform pickerRoot;
    public RectTransform choicesPane;
    public RectTransform choicesContent;
    public RectTransform pickTitleRow;
    public RectTransform pickButtonsRow;

    [Header("Buttons")]
    public scr_SelectableText pickConfirmButton;
    public scr_SelectableText pickFieldButton;
    public scr_SelectableText pickBackButton;
    public scr_SelectableText pickCloseButton;

    [Header("Decision layout anchors")]
    public Vector2 decisionMin;
    public Vector2 decisionMax;
    public Vector2 decisionViewportMin;
    public Vector2 decisionViewportMax;

    private bool initializedAnchors;
    private Vector2 folderMin, folderMax, folderViewportMin, folderViewportMax;

    public void CaptureFolderAnchors()
    {
        if (initializedAnchors || pickerRoot == null || choicesPane == null) return;
        initializedAnchors = true;
        folderMin = pickerRoot.anchorMin;
        folderMax = pickerRoot.anchorMax;
        folderViewportMin = choicesPane.anchorMin;
        folderViewportMax = choicesPane.anchorMax;
    }

    public void SetPickerLayout(bool decisionPending, bool showDecisionBody, bool showFolder)
    {
        CaptureFolderAnchors();
        decisionTitleRow.gameObject.SetActive(decisionPending);
        bool visible = showDecisionBody || showFolder;
        if (visible && (!pickerRoot.gameObject.activeSelf || pickTitleRow.gameObject.activeSelf != showFolder))
        {
            choicesPane.gameObject.SetActive(false);
            choicesContent.anchoredPosition = Vector2.zero;
        }
        pickerRoot.anchorMin = showFolder ? folderMin : decisionMin;
        pickerRoot.anchorMax = showFolder ? folderMax : decisionMax;
        choicesPane.anchorMin = showFolder ? folderViewportMin : decisionViewportMin;
        choicesPane.anchorMax = showFolder ? folderViewportMax : decisionViewportMax;
        choicesPane.gameObject.SetActive(visible);
        pickTitleRow.gameObject.SetActive(showFolder);
        pickButtonsRow.gameObject.SetActive(showDecisionBody && !showFolder);
        pickerRoot.gameObject.SetActive(visible);
    }
}
