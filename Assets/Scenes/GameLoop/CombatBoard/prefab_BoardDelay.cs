using CombatBoard;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Act earlier or later, with the speed that results. The mouse wheel does the same: down = later, up = earlier</summary>
public class prefab_BoardDelay : MonoBehaviour, IScrollHandler
{
    public scr_SelectableText btn_earlier, btn_speed, btn_later;

    const float WheelPause = 0.09f;
    scr_Canvas_BoardCombat board;
    UiButton earlier, later;
    float wheelAt = 0;

    /// <summary>Hidden without arrows. speed = null: only the arrows</summary>
    public void Draw(scr_Canvas_BoardCombat board, UiButton earlier, UiButton speed, UiButton later)
    {
        this.board = board; this.earlier = earlier; this.later = later;
        if (gameObject.activeSelf != (earlier != null)) gameObject.SetActive(earlier != null);
        if (earlier == null) return;
        board.Show(btn_earlier, earlier);
        board.Show(btn_speed, speed);
        board.Show(btn_later, later);
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (eventData.scrollDelta.y == 0 || Time.unscaledTime - wheelAt < WheelPause) return;
        wheelAt = Time.unscaledTime;
        var b = eventData.scrollDelta.y > 0 ? earlier : later;
        if (b != null && b.Enabled) board.Do(b.Command);
    }
}
