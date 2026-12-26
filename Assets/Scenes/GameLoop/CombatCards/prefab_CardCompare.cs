using CardCombat;
using UnityEngine;

/// <summary>Attacker and target side by side, and what comes of the attack</summary>
public class prefab_CardCompare : MonoBehaviour
{
    public scr_HoverableText title, left, right, verdict;

    public void Draw(CardUiCompare c)
    {
        title.Show($"<b>{c.Title}</b>");
        left.Show(c.Left);
        right.Show(c.Right);
        verdict.Show($"<b>{BoardCanvasUtility.Paint(c.Verdict, c.Good ? "good" : "bad")}</b>");
    }
}
