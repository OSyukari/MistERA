using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A button with a background: planned steps, uses of a card, searches, extra deck</summary>
public class prefab_CardButton : MonoBehaviour
{
    public Image background;
    public scr_SelectableText button;
    public Color normalColor, onColor;

    public void Draw(scr_Canvas_CardCombat board, UiButton b)
    {
        background.color = b.On ? onColor : normalColor;
        board.Show(button, b);
    }
}
