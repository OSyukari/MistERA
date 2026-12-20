using UnityEngine;
using UnityEngine.UI;

// One labelled group of card tiles in a duel card list (decision panel or folder picker).
[DisallowMultipleComponent]
public sealed class DuelChoiceSection : MonoBehaviour
{
    [Tooltip("Row that holds the group's heading.")]
    public RectTransform location;
    [Tooltip("Grid the group's card tiles are spawned into.")]
    public RectTransform cards;

    public GridLayoutGroup cardsLayoutGroup;
}
