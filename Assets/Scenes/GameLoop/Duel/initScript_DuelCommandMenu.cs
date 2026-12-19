using UnityEngine;
using UnityEngine.UI;

// Subsection of Canvas_Duel: floating command menu positioned under the pointer or centered in bounds.
[DisallowMultipleComponent]
public sealed class initScript_DuelCommandMenu : MonoBehaviour
{
    [Header("Containers")]
    public RectTransform menuBounds;
    public RectTransform commandPanel;
    public RectTransform commandsPane;
    public RectTransform commandsContent;
    public RectTransform closeInfoRow;

    [Tooltip("Short title in the close row (the card name). Hidden when the menu has none.")]
    public scr_HoverableText title;

    [Header("Buttons")]
    public scr_SelectableText closeInfoButton;
    public scr_SelectableText confirmLeaveButton;
    [Tooltip("Spawned once per command row in commandsContent.")]
    public scr_SelectableText commandButtonPrefab;

    // MenuBounds supplies the maximum size. Measure only after binding rows at their final width.
    public void FitMatchCommands(RectTransform decisionTitle, RectTransform cardInfo, Vector2? click)
    {
        var canvas = (RectTransform)menuBounds.parent;
        var room = canvas.rect;
        if (decisionTitle != null && decisionTitle.gameObject.activeSelf)
            room.yMax = canvas.InverseTransformPoint(decisionTitle.TransformPoint(decisionTitle.rect.min)).y;
        if (click.HasValue && cardInfo != null)
            room.xMin = canvas.InverseTransformPoint(cardInfo.TransformPoint(cardInfo.rect.max)).x;
        float width = Mathf.Min(menuBounds.rect.width, room.width);
        commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        commandsPane.gameObject.SetActive(true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(commandsContent);
        RectTransform first = null;
        foreach (RectTransform row in commandsContent)
            if (row.gameObject.activeSelf) { first = row; break; }
        float rows = first == null ? 0 : LayoutUtility.GetPreferredHeight(commandsContent);
        if (first == null)
        {
            commandsPane.gameObject.SetActive(false);
            width = Mathf.Min(width, -closeInfoRow.offsetMin.x - closeInfoRow.offsetMax.x);
            commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
        float height = Mathf.Min(Mathf.Min(menuBounds.rect.height, room.height),
            commandsPane.offsetMin.y - commandsPane.offsetMax.y + rows);
        commandPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        var center = room.center;
        if (click.HasValue && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvas, click.Value, null, out var cursor))
        {
            center.x = cursor.x;
            var target = first == null ? closeInfoRow : first;
            var targetCenter = commandPanel.InverseTransformPoint(target.TransformPoint(target.rect.center));
            center.y = cursor.y - targetCenter.y;
        }
        center.x = Mathf.Clamp(center.x, room.xMin + width / 2, room.xMax - width / 2);
        center.y = Mathf.Clamp(center.y, room.yMin + height / 2, room.yMax - height / 2);
        commandPanel.anchoredPosition = center - canvas.rect.center;
    }
}
