using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Shared by the two text rows so moving between them keeps the same preview.
public sealed class DuelDecisionHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Action<bool> preview;
    private bool inside;

    public void Bind(Action<bool> next)
    {
        if (inside) preview?.Invoke(false);
        preview = next;
        if (inside) preview?.Invoke(true);
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (inside) return;
        inside = true;
        preview?.Invoke(true);
    }

    public void OnPointerExit(PointerEventData data) => Leave();
    private void OnDisable() => Leave();

    private void Leave()
    {
        if (!inside) return;
        inside = false;
        preview?.Invoke(false);
    }
}
