using UnityEngine;

// Subsection of Canvas_DuelSetup: one duelist seat's name, deck selector button, and Main/Extra/Side previews.
[DisallowMultipleComponent]
public sealed class initScript_DuelSeat : MonoBehaviour
{
    [Header("Seat header")]
    public RectTransform seatNameRow;
    public RectTransform playerRow;
    public scr_SelectableText selectDeckButton;

    [Header("Deck preview strips")]
    public RectTransform mainTitleRow;
    public RectTransform mainCards;
    public RectTransform extraTitleRow;
    public RectTransform extraCards;
    public RectTransform sideTitleRow;
    public RectTransform sideCards;
}
