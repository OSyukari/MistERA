using MistEra.Duels;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(scr_HoverableText), typeof(TextMeshProUGUI))]
public sealed class DuelStarLine : MonoBehaviour
{
    [SerializeField] Color levelColor;
    [SerializeField] Color rankColor;
    [SerializeField] UnityEngine.UI.Image ribbon;
    [SerializeField] Color levelBackground;
    [SerializeField] Color rankBackground;
    string expanded, compact, displayed;
    TextMeshProUGUI label;
    scr_HoverableText line;

    internal void Bind(int count, bool rank)
    {
        gameObject.SetActive(count > 0);
        ribbon.enabled = count > 0;
        if (count <= 0) return;
        label = GetComponent<TextMeshProUGUI>();
        line = GetComponent<scr_HoverableText>();
        label.color = rank ? rankColor : levelColor;
        ribbon.color = rank ? rankBackground : levelBackground;
        expanded = DuelFaceLabels.Stars(count, rank, false);
        compact = DuelFaceLabels.Stars(count, rank, true);
        OnRectTransformDimensionsChange();
    }

    void OnEnable() => OnRectTransformDimensionsChange();

    void OnRectTransformDimensionsChange()
    {
        if (label == null || !isActiveAndEnabled) return;
        float available = label.rectTransform.rect.width - label.margin.x - label.margin.z;
        string value = label.GetPreferredValues(expanded, Mathf.Infinity, Mathf.Infinity).x <= available
            ? expanded : compact;
        if (displayed == value) return;
        displayed = value;
        line.SetText(value);
    }
}
