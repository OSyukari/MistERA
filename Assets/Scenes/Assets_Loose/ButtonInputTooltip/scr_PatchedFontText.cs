using UnityEngine;
using TMPro;

/// <summary>
/// Swaps a prefab-baked TMP text to the runtime font from scr_System_CentralControl (the one with
/// the code-added fallback chain), same as scr_HoverableText does for itself. Used on Text Popup.
/// </summary>
[RequireComponent(typeof(TextMeshProUGUI))]
public class scr_PatchedFontText : MonoBehaviour
{
    void Awake()
    {
        if (scr_System_CentralControl.current == null) return;
        TextMeshProUGUI text = GetComponent<TextMeshProUGUI>();
        text.font = scr_System_CentralControl.current.Font;
        text.UpdateFontAsset();
    }
}
