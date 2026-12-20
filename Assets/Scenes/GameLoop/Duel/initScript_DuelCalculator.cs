using TMPro;
using UnityEngine;

// Shared combo calculator subsection on ComboCalculator.prefab (used by Canvas_Duel and Canvas_DeckBuilder).
[DisallowMultipleComponent]
public sealed class initScript_DuelCalculator : MonoBehaviour
{
    [Header("Containers")]
    public RectTransform root;
    public RectTransform headerRow;
    public RectTransform goalsRow;
    public RectTransform linesContent;

    [Header("Header")]
    public scr_HoverableText titleLabel;
    public scr_SelectableText actionButton;

    [Header("Controls")]
    public scr_SelectableText selectGoalButton;
    public scr_SelectableText presetButton;
    public TMP_Dropdown openingPresetDropdown;
    public scr_SelectableText learnButton;
    public scr_SelectableText turnButton;

    [Header("Status")]
    public scr_HoverableText statusLabel;
    public scr_HoverableText reasonLabel;

    [Header("Item prefabs and compute")]
    public GameObject comboResultPrefab;
    public GameObject comboOperationPrefab;
    public ComputeShader comboRankShader;
}
