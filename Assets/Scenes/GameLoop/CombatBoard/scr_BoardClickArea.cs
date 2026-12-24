using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>A whole box of the combat canvas that can be clicked: character panel, action row, column, character on the field</summary>
public class scr_BoardClickArea : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    /// <summary>Only for boxes with a tooltip of their own</summary>
    public TextMeshProUGUI tooltipAnchor;

    scr_Canvas_BoardCombat board = null;
    string command = "", tip = "";

    /// <summary>Empty command = a click goes to the box around this one</summary>
    public void Set(scr_Canvas_BoardCombat board, string command, string tip = "")
    {
        this.board = board;
        this.command = command;
        this.tip = tip;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (board == null || !UtilityEX.isClickBelowDragThreshold(eventData)) return;
        if (eventData.button == PointerEventData.InputButton.Right) board.Back();
        else if (eventData.button != PointerEventData.InputButton.Left) return;
        else if (command != "") board.Do(command);
        else ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, eventData, ExecuteEvents.pointerClickHandler);
    }
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (board == null) return;
        board.Point(command);
        if (tip != "") board.tooltip.NotifyHover(tooltipAnchor, tip);
    }
    public void OnPointerExit(PointerEventData eventData)
    {
        if (board == null) return;
        board.Point("");
        if (tip != "") board.tooltip.NotifyExit();
    }
}
