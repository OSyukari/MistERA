using System;
using System.Collections.Generic;
using CardCombat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A card in hand. Only its picture moves when the pointer is on it, the area that can be clicked stays where it is</summary>
public class prefab_Card : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Serializable]
    public class Look
    {
        /// <summary>Letter of the card, see CardKind</summary>
        public string kind = "";
        public Color color = Color.white;
        public Sprite art = null;
    }

    public scr_CardClickArea click;
    public RectTransform visual;
    public CanvasGroup group;
    public UIOutline outline;
    /// <summary>Everything in the color of the card</summary>
    public Image frame, art, speedBox, typeBox;
    public Image body;
    public scr_HoverableText speed, cardName, type, text, note;
    public Color bodyColor, costBodyColor, selectedColor, plannedColor, costColor;
    public List<Look> looks = new List<Look>();

    initScript_CardHand hand = null;
    bool hovered = false;
    public bool Selected { get; private set; }

    public void Draw(scr_Canvas_CardCombat board, initScript_CardHand hand, CardUiCard c)
    {
        this.hand = hand;
        Selected = c.Selected;
        click.Set(board, c.Enabled ? c.Command : "", c.Tip);
        group.alpha = c.Enabled ? 1 : 0.6f;
        outline.Display = c.Selected || c.Planned || c.Cost;
        outline.color = c.Selected ? selectedColor : c.Cost ? costColor : plannedColor;
        body.color = c.Cost ? costBodyColor : bodyColor;
        foreach (var l in looks)
        {
            if (l.kind.Length == 0 || l.kind[0] != c.Kind) continue;
            frame.color = art.color = speedBox.color = typeBox.color = l.color;
            art.sprite = l.art;
        }
        speed.Show($"<b>{c.Speed}</b>");
        cardName.Show($"<b>{c.Name}</b>");
        type.Show($"<b>{c.Type}</b>");
        text.Show(c.Text);
        note.Show(BoardCanvasUtility.Paint(c.Note, c.Gained ? "good" : "gold"));
        Raise();
    }

    void Raise()
    {
        visual.anchoredPosition = new Vector2(0, Selected ? 18 : hovered ? 14 : 0);
        visual.localScale = Vector3.one * (Selected || hovered ? 1.06f : 1);
    }
    public void OnPointerEnter(PointerEventData eventData) { Hover(true); }
    public void OnPointerExit(PointerEventData eventData) { Hover(false); }
    void OnDisable() { hovered = false; }
    void Hover(bool on)
    {
        hovered = on;
        Raise();
        if (hand != null) hand.Lift(this, on);
    }
}
