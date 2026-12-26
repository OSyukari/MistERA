using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A character on the battlefield. Faded = where they end up</summary>
public class prefab_CardToken : MonoBehaviour
{
    public CanvasGroup group;
    public Image background;
    public UIOutline outline;
    public scr_HoverableText charaName;
    public Color allyColor, enemyColor;

    public void Draw(CardUiToken t)
    {
        group.alpha = t.Down ? 0.25f : t.Ghost ? 0.45f : 1;
        background.color = t.Ally ? allyColor : enemyColor;
        outline.Display = t.Broken;
        charaName.Show((t.Alone ? BoardCanvasUtility.Paint("⚠ ", "gold") : "") + (t.Down ? $"<s>{t.Name}</s>" : t.Name));
    }
}
