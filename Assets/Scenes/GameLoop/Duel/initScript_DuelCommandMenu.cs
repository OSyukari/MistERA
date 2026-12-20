using UnityEngine;
using UnityEngine.UI;

// Subsection of Canvas_Duel: full-screen overlay containing the click-catcher blocker and floating command menu.
[DisallowMultipleComponent]
public sealed class initScript_DuelCommandMenu : MonoBehaviour
{
    private static readonly Vector3[] WorldCorners = new Vector3[4];

    [Header("Containers")]
    public RectTransform menuBounds;
    [Tooltip("Full-screen click catcher behind commandPanel inside menuBounds. Blocks interaction outside the command menu.")]
    public RectTransform dismissOverlay;
    public RectTransform commandPanel;
    public RectTransform commandsPane;
    public RectTransform commandsContent;
    public RectTransform closeInfoRow;
    [Tooltip("Maximum menu size used when sizing without a ContentSizeFitter.")]
    public Vector2 maxMenuSize = new Vector2(308f, 412f);

    [Tooltip("Short title in the close row (the card name). Hidden when the menu has none.")]
    public scr_HoverableText title;

    [Header("Buttons")]
    public scr_SelectableText closeInfoButton;
    public scr_SelectableText confirmLeaveButton;
    [Tooltip("Spawned once per command row in commandsContent.")]
    public scr_SelectableText commandButtonPrefab;

    // Measure only after binding rows at their final width. Keeps commandPanel fully inside the visible canvas.
    public void FitMatchCommands(RectTransform decisionTitle, RectTransform cardInfo, Vector2? click)
    {
        if (menuBounds == null || commandPanel == null) return;
        var canvas = menuBounds.parent as RectTransform ?? menuBounds;
        var visible = InsetForOutline(canvas.rect);

        commandsPane.gameObject.SetActive(true);
        RectTransform first = null;
        foreach (RectTransform row in commandsContent)
            if (row.gameObject.activeSelf) { first = row; break; }
        if (first == null)
            commandsPane.gameObject.SetActive(false);

        LayoutRebuilder.ForceRebuildLayoutImmediate(commandsContent);
        bool autoSized = commandPanel.TryGetComponent<ContentSizeFitter>(out var fitter) && fitter.enabled &&
            (fitter.horizontalFit != ContentSizeFitter.FitMode.Unconstrained ||
             fitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained);
        if (autoSized)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(commandPanel);
        }
        else
        {
            float maxWidth = maxMenuSize.x > 0f ? Mathf.Min(maxMenuSize.x, visible.width) : visible.width;
            float maxHeight = maxMenuSize.y > 0f ? Mathf.Min(maxMenuSize.y, visible.height) : visible.height;
            float width = maxWidth;
            commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            LayoutRebuilder.ForceRebuildLayoutImmediate(commandsContent);
            float rows = first == null ? 0f : LayoutUtility.GetPreferredHeight(commandsContent);
            if (first == null)
            {
                float closeWidth = -closeInfoRow.offsetMin.x - closeInfoRow.offsetMax.x;
                if (closeWidth > 0f) width = Mathf.Min(width, closeWidth);
                commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            }
            float height = Mathf.Clamp(
                commandsPane.offsetMin.y - commandsPane.offsetMax.y + rows,
                closeInfoRow.rect.height,
                maxHeight);
            commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            LayoutRebuilder.ForceRebuildLayoutImmediate(commandPanel);
        }

        float panelWidth = commandPanel.rect.width;
        float panelHeight = commandPanel.rect.height;

        var rootCanvas = canvas.GetComponentInParent<Canvas>();
        Camera cam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? rootCanvas.worldCamera : null;
        Vector2 cursor = default;
        bool hasCursor = click.HasValue &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, click.Value, cam, out cursor);

        var room = visible;
        if (click.HasValue && cardInfo != null && cardInfo.gameObject.activeInHierarchy)
        {
            float sidebarRight = Mathf.Max(room.xMin, RectInCanvas(canvas, cardInfo).xMax);
            if (room.xMax - sidebarRight >= panelWidth)
                room.xMin = sidebarRight;
        }

        if (decisionTitle != null && decisionTitle.gameObject.activeInHierarchy)
        {
            if (decisionTitle.parent is RectTransform dtParent)
                LayoutRebuilder.ForceRebuildLayoutImmediate(dtParent);
            var titleRect = RectInCanvas(canvas, decisionTitle);
            float aboveMin = Mathf.Max(room.yMin, titleRect.yMax);
            float belowMax = Mathf.Min(room.yMax, titleRect.yMin);
            float above = room.yMax - aboveMin;
            float below = belowMax - room.yMin;

            bool useAbove = false;
            bool useBelow = false;
            if (hasCursor)
            {
                if (cursor.y >= titleRect.yMax && above >= panelHeight) useAbove = true;
                else if (cursor.y <= titleRect.yMin && below >= panelHeight) useBelow = true;
            }
            if (!useAbove && !useBelow)
            {
                if (above >= below && above >= panelHeight) useAbove = true;
                else if (below > above && below >= panelHeight) useBelow = true;
            }

            if (useAbove) room.yMin = aboveMin;
            else if (useBelow) room.yMax = belowMax;
        }

        var center = room.center;
        if (hasCursor)
        {
            center.x = cursor.x;
            var target = first == null ? closeInfoRow : first;
            var targetCenter = commandPanel.InverseTransformPoint(target.TransformPoint(target.rect.center));
            center.y = cursor.y - targetCenter.y;
        }

        center.x = ClampRange(center.x, room.xMin + panelWidth * 0.5f, room.xMax - panelWidth * 0.5f);
        center.y = ClampRange(center.y, room.yMin + panelHeight * 0.5f, room.yMax - panelHeight * 0.5f);
        center.x = ClampRange(center.x, visible.xMin + panelWidth * 0.5f, visible.xMax - panelWidth * 0.5f);
        center.y = ClampRange(center.y, visible.yMin + panelHeight * 0.5f, visible.yMax - panelHeight * 0.5f);

        MovePanelCenterTo(canvas, center);
    }

    private void LateUpdate()
    {
        if (commandPanel == null || !commandPanel.gameObject.activeInHierarchy || menuBounds == null)
            return;
        ClampPanelIntoVisibleCanvas();
    }

    private void ClampPanelIntoVisibleCanvas()
    {
        var canvas = menuBounds.parent as RectTransform ?? menuBounds;
        var visible = InsetForOutline(canvas.rect);
        var panelRect = RectInCanvas(canvas, commandPanel);

        float dx = 0f;
        if (panelRect.width >= visible.width)
            dx = visible.center.x - panelRect.center.x;
        else if (panelRect.xMin < visible.xMin)
            dx = visible.xMin - panelRect.xMin;
        else if (panelRect.xMax > visible.xMax)
            dx = visible.xMax - panelRect.xMax;

        float dy = 0f;
        if (panelRect.height >= visible.height)
            dy = visible.center.y - panelRect.center.y;
        else if (panelRect.yMin < visible.yMin)
            dy = visible.yMin - panelRect.yMin;
        else if (panelRect.yMax > visible.yMax)
            dy = visible.yMax - panelRect.yMax;

        if (Mathf.Abs(dx) > 0.01f || Mathf.Abs(dy) > 0.01f)
            MovePanelCenterTo(canvas, panelRect.center + new Vector2(dx, dy));
    }

    private Rect InsetForOutline(Rect rect)
    {
        float margin = 0f;
        if (commandPanel.TryGetComponent<UIOutline>(out var outline) &&
            outline.enabled && outline.Display && outline.Outward && outline.Size > 0f)
            margin = outline.Size;
        if (margin > 0f)
        {
            if (rect.width > margin * 2f) { rect.xMin += margin; rect.xMax -= margin; }
            if (rect.height > margin * 2f) { rect.yMin += margin; rect.yMax -= margin; }
        }
        return rect;
    }

    private void MovePanelCenterTo(RectTransform canvas, Vector2 canvasCenter)
    {
        Vector3 desiredWorld = canvas.TransformPoint(new Vector3(canvasCenter.x, canvasCenter.y, 0f));
        Vector3 currentWorld = commandPanel.TransformPoint(commandPanel.rect.center);
        Vector3 localDelta = menuBounds.InverseTransformVector(desiredWorld - currentWorld);
        commandPanel.anchoredPosition += new Vector2(localDelta.x, localDelta.y);
    }

    private static float ClampRange(float value, float min, float max) =>
        min <= max ? Mathf.Clamp(value, min, max) : (min + max) * 0.5f;

    private static Rect RectInCanvas(RectTransform canvas, RectTransform target)
    {
        target.GetWorldCorners(WorldCorners);
        float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity;
        float xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = canvas.InverseTransformPoint(WorldCorners[i]);
            if (p.x < xMin) xMin = p.x;
            if (p.y < yMin) yMin = p.y;
            if (p.x > xMax) xMax = p.x;
            if (p.y > yMax) yMax = p.y;
        }
        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }
}
