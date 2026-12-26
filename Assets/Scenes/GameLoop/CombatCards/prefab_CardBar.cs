using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>HP or posture. What the step shown takes away is white</summary>
public class prefab_CardBar : MonoBehaviour
{
    public scr_HoverableText label;
    public Image lost, fill;
    public Color hpColor, postureColor;

    public void Draw(CardUiBar b, bool posture)
    {
        label.Show($"{b.Label} {b.Value}{(b.To != b.Value ? " → " + b.To : "")}/{b.Max}");
        fill.color = posture ? postureColor : hpColor;
        Fill(lost, b.Value, b.Max);
        Fill(fill, Mathf.Min(b.Value, b.To), b.Max);
    }
    static void Fill(Image image, int value, int max) { image.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(value / (float)Mathf.Max(1, max)), 1); }
}
