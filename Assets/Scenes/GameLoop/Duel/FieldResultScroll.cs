using UnityEngine;
using UnityEngine.EventSystems;

// Catch drags on the results and their empty space. Wheel events still bubble
// to the horizontal ScrollRect, and ordinary clicks go to the option buttons.
public sealed class FieldResultScroll : MonoBehaviour, IDragHandler
{
    public void OnDrag(PointerEventData eventData) => eventData.Use();
}
