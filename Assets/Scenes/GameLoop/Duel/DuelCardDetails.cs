using UnityEngine;

// The card detail slots of a sidebar. The builder and duel canvases each wire their own copy.
[DisallowMultipleComponent]
public sealed class DuelCardDetails : MonoBehaviour
{
    [System.Serializable]
    public struct Slot
    {
        [Tooltip("Hidden while the slot is empty.")]
        public GameObject root;
        public scr_HoverableText label;
    }

    [System.Serializable]
    public struct ListSlot
    {
        [Tooltip("Hidden while the list is empty.")]
        public GameObject root;
        [Tooltip("Heading above the rows.")]
        public scr_HoverableText heading;
        [Tooltip("Rows are added here.")]
        public RectTransform rows;
    }

    public Slot title, typeData, stats, actorName, description;
    public ListSlot memberFields, referenceFields, parentCards, childCards;
}
