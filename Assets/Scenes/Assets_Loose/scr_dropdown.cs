using UnityEngine;
using UnityEngine.UI;
using TMPro;
/// <summary>
/// Applies the global display style to a TMP_Dropdown, same as scr_HoverableText does for plain texts:
/// font, text color, optional font size, and the background image color of the dropdown and its list.
/// Item rows are cloned from the template's itemText at Show(), so styling the template covers every row.
/// </summary>
public class scr_dropdown : MonoBehaviour
{
    public TMP_Dropdown dropdown;

    /// <summary> 0 = keep the prefab's font size </summary>
    public float fontSize = 0;
    public bool transparentBackground = false;

    void Awake()
    {
        if (dropdown == null) dropdown = GetComponent<TMP_Dropdown>();
        Apply();
    }

    /// <summary> Re-apply after a display setting change (font selection, colors). </summary>
    public void Apply()
    {
        if (dropdown == null) return;
        var setting = scr_System_CentralControl.current.DisplaySetting;
        TMP_FontAsset font = scr_System_CentralControl.current.Font;
        Color32 textColor = setting.TextColor_neutral.Color;
        Color32 backColor = transparentBackground ? setting.BackgroundColor_Transparent.Color : setting.BackgroundColor_Opaque.Color;

        ApplyText(dropdown.captionText, font, textColor);
        ApplyText(dropdown.itemText, font, textColor);

        // dropdown box: white graphic, the ColorBlock tint gives the transparent background color
        if (dropdown.targetGraphic != null) dropdown.targetGraphic.color = Color.white;
        ColorBlock boxColors = dropdown.colors;
        boxColors.normalColor = setting.BackgroundColor_Transparent.Color;
        boxColors.highlightedColor = setting.BackgroundColor_Transparent.Color;
        boxColors.selectedColor = setting.BackgroundColor_Transparent.Color;
        dropdown.colors = boxColors;
        if (dropdown.template != null)
        {
            Image templateImage = dropdown.template.GetComponent<Image>();
            if (templateImage != null) templateImage.color = backColor;

            ScrollRect scroll = dropdown.template.GetComponent<ScrollRect>();
            if (scroll != null && scroll.verticalScrollbar != null)
            {
                Scrollbar bar = scroll.verticalScrollbar;
                Image track = bar.GetComponent<Image>();
                if (track != null) track.color = backColor;
                if (bar.targetGraphic != null) bar.targetGraphic.color = setting.TextColor_disabled.Color;
            }
        }

        // item row: its Toggle's graphic is white, the ColorBlock tint sets the row color (normal / hover)
        if (dropdown.itemText != null)
        {
            Toggle item = dropdown.itemText.GetComponentInParent<Toggle>(true);
            if (item != null)
            {
                if (item.targetGraphic != null) item.targetGraphic.color = Color.white;
                ColorBlock colors = item.colors;
                Color hover = Color.Lerp(backColor, Color.white, 0.25f);
                hover.a = ((Color)backColor).a;
                colors.normalColor = backColor;
                colors.selectedColor = backColor;
                colors.highlightedColor = hover;
                colors.pressedColor = hover;
                item.colors = colors;
                if (item.graphic != null) item.graphic.color = textColor;
            }
        }
    }

    void ApplyText(TMP_Text text, TMP_FontAsset font, Color32 color)
    {
        if (text == null) return;
        if (font != null)
        {
            text.font = font;
            if (text is TextMeshProUGUI ugui) ugui.UpdateFontAsset();
        }
        text.color = color;
        if (fontSize > 0) text.fontSize = fontSize;
    }
}
