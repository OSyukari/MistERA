using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Shared by the two text rows so moving between them keeps the same preview.
public sealed class DuelDecisionHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private Action<bool> preview;
    private bool inside;
    private Action inspect;

    public void OnPointerClick(PointerEventData data)
    {
        if (data.dragging) return;
        if (data.button == PointerEventData.InputButton.Left) inspect?.Invoke();
        else if (data.button == PointerEventData.InputButton.Right)
            GetComponentInParent<scr_Menu_DuelCanvas>()?.HandleRightClick(data);
    }

    public void Bind(Action<bool> next, Action click = null)
    {
        if (inside) preview?.Invoke(false);
        preview = next;
        inspect = click;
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
