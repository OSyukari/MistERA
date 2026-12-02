using UnityEngine;
using TMPro;

/// <summary>
/// Debug sprite state panel row: [ &lt; ] axis value [ &gt; ] for one state axis of a tree ImageSprite config.
/// Buttons are handled by scr_Panel_SexComTarget's ButtonValidator_SpriteStateStep.
/// </summary>
public class scr_box_SpriteState : MonoBehaviour
{
    public scr_SelectableText prevButton, nextButton;
    public TMP_Text valueText;

    [System.NonSerialized] public int axis = -1;
}
