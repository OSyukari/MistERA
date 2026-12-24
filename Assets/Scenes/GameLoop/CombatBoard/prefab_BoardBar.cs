using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>HP or posture</summary>
public class prefab_BoardBar : MonoBehaviour
{
    public scr_HoverableText label;
    public Image fill;
    public Color hpColor, postureColor;

    public void Draw(UiBar b, bool posture)
    {
        label.Show($"{b.Label} {b.Value}/{b.Max}");
        fill.color = posture ? postureColor : hpColor;
        fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(b.Value / (float)Mathf.Max(1, b.Max)), 1);
    }
}
