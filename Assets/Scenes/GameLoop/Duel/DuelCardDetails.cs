using UnityEngine;

// Shared by the deck builder and the duel sidebar.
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
        [Tooltip("Heading for the rows.")]
        public scr_HoverableText heading;
        [Tooltip("Rows are added here.")]
        public RectTransform rows;
    }

    public Slot title, ids, typeData, stats, description;
    public ListSlot linkedCharacters, memberFields, referenceFields, parentCards, childCards;
    public scr_HoverableText duelEffect;
    public GameObject exclusionFields;
}
