using System.Collections.Generic;
using CardCombat;
using CombatBoard;
using UnityEngine;

/// <summary>The cards of the selected ally in a fan, what can be done with the chosen one, extra deck and draw pile</summary>
public class initScript_CardHand : MonoBehaviour
{
    public scr_HoverableText hint, searchHint, empty, extraTitle, pile, pileText, gains;
    public RectTransform actionList, searchRow, searchList, fan, extraList;
    /// <summary>Extra deck and draw pile, hidden while no cards are shown</summary>
    public GameObject extraBox, pileBox;
    public prefab_CardButton prefab_button;
    public prefab_Card prefab_card;

    /// <summary>Shape of the fan: most space between two cards and for all of them, degrees and drop towards the outside, space below</summary>
    public float gap = 128, width = 440, turn = 3.5f, drop = 3, bottom = 22;

    readonly List<prefab_CardButton> actions = new List<prefab_CardButton>(), searches = new List<prefab_CardButton>(), extras = new List<prefab_CardButton>();
    readonly List<prefab_Card> cards = new List<prefab_Card>();
    prefab_Card lifted = null;
    int shown = 0;

    public void Draw(scr_Canvas_CardCombat board, CardUiHand h)
    {
        hint.Show((h.Name != "" ? $"<b>{h.Name}</b>  " : "") + BoardCanvasUtility.Paint(h.Hint, h.HintKind));
        Fill(board, actions, actionList, h.Actions);
        searchRow.gameObject.SetActive(h.SearchHint != "" || h.Search.Count > 0);
        searchHint.Show(BoardCanvasUtility.Paint(h.SearchHint, "good"));
        Fill(board, searches, searchList, h.Search);

        extraBox.SetActive(h.ExtraTitle != "");
        pileBox.SetActive(h.ExtraTitle != "");
        extraTitle.Show(BoardCanvasUtility.Paint(h.ExtraTitle, "dim"));
        Fill(board, extras, extraList, h.Extra);
        pile.Show(h.Pile);
        pileText.Show(BoardCanvasUtility.Paint(h.PileText, "dim"));
        gains.Show(BoardCanvasUtility.Paint(h.Gains, "good"));
        empty.Show(BoardCanvasUtility.Paint(h.Empty, "dim"));

        shown = h.Cards.Count;
        float space = Mathf.Min(gap, width / Mathf.Max(1, shown - 1));
        for (int i = 0; i < shown; i++)
        {
            float off = i - (shown - 1) / 2f;
            var c = BoardCanvasUtility.Item(cards, i, prefab_card, fan);
            var place = (RectTransform)c.transform;
            place.anchoredPosition = new Vector2(off * space, bottom - off * off * drop);
            place.localRotation = Quaternion.Euler(0, 0, -off * turn);
            c.Draw(board, this, h.Cards[i]);
        }
        BoardCanvasUtility.Trim(cards, shown);
        Order();
    }

    void Fill(scr_Canvas_CardCombat board, List<prefab_CardButton> items, RectTransform parent, List<UiButton> list)
    {
        for (int i = 0; i < list.Count; i++) BoardCanvasUtility.Item(items, i, prefab_button, parent).Draw(board, list[i]);
        BoardCanvasUtility.Trim(items, list.Count);
    }

    /// <summary>The pointer is on this card, or has left it</summary>
    public void Lift(prefab_Card card, bool on)
    {
        if (on) lifted = card;
        else if (lifted == card) lifted = null;
        Order();
    }
    /// <summary>From left to right, the chosen card above its neighbours and the one under the pointer above all</summary>
    void Order()
    {
        prefab_Card chosen = null;
        for (int i = 0; i < shown; i++)
        {
            cards[i].transform.SetSiblingIndex(i);
            if (cards[i].Selected) chosen = cards[i];
        }
        if (chosen != null) chosen.transform.SetAsLastSibling();
        if (lifted != null && lifted.gameObject.activeSelf) lifted.transform.SetAsLastSibling();
    }
}
