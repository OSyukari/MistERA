using UnityEngine;

/// <summary>One setting of the combat simulation: name, value and a button to each side of it</summary>
public class prefab_BoardSimOption : MonoBehaviour
{
    public scr_HoverableText label, value;
    public scr_SelectableText btn_prev, btn_next;
}
