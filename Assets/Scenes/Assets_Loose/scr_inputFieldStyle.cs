using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Applies the current display settings without changing input content or layout.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_InputField))]
public sealed class scr_inputFieldStyle : MonoBehaviour
{
    private TMP_InputField input;

    private void OnEnable() => Apply();

    public void Apply()
    {
        if (input == null) input = GetComponent<TMP_InputField>();
        var control = scr_System_CentralControl.current;
        if (control == null) return;

        var settings = control.DisplaySetting;
        var font = control.Font;
        ApplyText(input.textComponent, font, settings.TextColor_neutral.Color);
        ApplyText(input.placeholder as TMP_Text, font, settings.TextColor_disabled.Color);
        input.customCaretColor = true;
        input.caretColor = settings.TextColor_neutral.Color;

        // Keep the prefab's highlight opacity so selected text remains readable.
        Color highlight = settings.TextColor_toggle.Color;
        highlight.a = input.selectionColor.a;
        input.selectionColor = highlight;

        var background = settings.BackgroundColor_Transparent.Color;
        if (input.transition == Selectable.Transition.ColorTint)
        {
            var colors = input.colors;
            colors.normalColor = colors.highlightedColor = colors.disabledColor = background;
            colors.pressedColor = colors.selectedColor = settings.BackgroundColor_Opaque.Color;
            input.colors = colors;
        }
        else if (input.targetGraphic != null) input.targetGraphic.color = background;
    }

    private static void ApplyText(TMP_Text text, TMP_FontAsset font, Color32 color)
    {
        if (text == null) return;
        if (font != null && text.font != font)
        {
            text.font = font;
            if (text is TextMeshProUGUI label) label.UpdateFontAsset();
        }
        text.color = color;
    }
}
