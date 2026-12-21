using UnityEngine;

// The deck picker previews three signatures without a card inspector.
[DisallowMultipleComponent]
public sealed class initScript_DeckSignatureFan : MonoBehaviour
{
    public RectTransform signaturesRoot;
    public RectTransform signatureLeft;
    public RectTransform signatureMiddle;
    public RectTransform signatureRight;
}
