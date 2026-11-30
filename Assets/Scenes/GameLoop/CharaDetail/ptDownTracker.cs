using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ptDownTracker : MonoBehaviour, IScrollHandler//, IDragHandler
{
    public scr_Menu_CharaDetail Parent;
    public RectTransform SelfRect, targetRect;
#pragma warning disable CS0436 // Type conflicts with imported type
    public ScrollRect parentScroll;
#pragma warning restore CS0436 // Type conflicts with imported type

    public void NotifyScrollViewUpdate(Vector2 scrollPos)
    {
        //Debug.Log("scroolupdate!!");
        UpdatePosition();
    }

    protected void UpdatePosition()
    {
        if (!Application.isPlaying) return;

        var p = scr_System_CampaignManager.current.CurrentTargetEXPortrait;
        if (p != currentPortrait) SetRectPosition(p);
        var box = scr_System_CampaignManager.current.CurrentTargetEX_Box;
        if (box != null && box.isShowingLandscape) return;   // landscape images are fixed, don't save offsets
        if (currentPortrait != null && init)
        {
            currentPortrait.SetPortraitOffsets(x + targetRect.anchoredPosition.x, y + targetRect.anchoredPosition.y, s + (targetRect.localScale.x - 1));
            scr_System_CampaignManager.current.UpdateCurrentTargetAnchor(currentPortrait);
        }
    }
    public void OnScroll(PointerEventData eventData)
    {
        parentScroll.OnScroll(eventData);

        Debug.Log("Scrolled!!!");
        UpdatePosition();
    }

    public PortraitManager.CharaPortrait currentPortrait = null;

    public bool init = false;

    public void SetRectPosition(PortraitManager.CharaPortrait p)
    {
        if (targetRect.gameObject.activeInHierarchy) init = true;
        this.currentPortrait = p;

        if (targetRect != null)
        {
            targetRect.anchoredPosition = Vector2.zero;
            targetRect.localScale = Vector3.one;
        }
        if (p == null)
        {
            x = 0f;
            y = 0f;
            s = 1f;
            return;
        }

        x = p.portrait_offset_x;
        y = p.portrait_offset_y;
        s = Mathf.Approximately(p.portrait_offset_size, 0f) ? 1f : p.portrait_offset_size;
    }

    public float x, y, s;

    void Start()
    {
        if (!init && this.currentPortrait != null) SetRectPosition(this.currentPortrait);
    }
}
