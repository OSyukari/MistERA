using UnityEngine;

[DisallowMultipleComponent]
public sealed class DuelSourceHighlight : MonoBehaviour
{
    [SerializeField] private RectTransform frame;

    private void OnEnable() => SetHighlighted(false);

    public void SetHighlighted(bool highlighted)
    {
        if (frame != null && frame.gameObject.activeSelf != highlighted)
            frame.gameObject.SetActive(highlighted);
    }
}
