using TMPro;
using UnityEngine;

// Subsection of Canvas_DuelSetup: ruleset, banlist, opponent selection, turn order, and start button.
[DisallowMultipleComponent]
public sealed class initScript_DuelSettings : MonoBehaviour
{
    [Header("Container")]
    public RectTransform settingsRoot;

    [Header("Rules and banlist")]
    public RectTransform ruleLabelRow;
    public TMP_Dropdown rulesSelect;
    public RectTransform banLabelRow;
    public TMP_Dropdown banlistSelect;

    [Header("Buttons")]
    public scr_SelectableText selectDuelistButton;
    public scr_SelectableText firstTurnButton;
    public scr_SelectableText startDuelButton;
}
