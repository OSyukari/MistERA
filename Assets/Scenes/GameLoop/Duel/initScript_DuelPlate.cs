using UnityEngine;
using System.Collections.Generic;
using UnityEngine.UI;

// Subsection of Canvas_Duel: one duelist's nameplate (portrait icon, name, life bar, LP, card counts, turn marker).
[DisallowMultipleComponent]
public sealed class initScript_DuelPlate : MonoBehaviour
{
    public List<Image> images;
    public RectTransform iconRoot;
    public scr_HoverableText nameRow;
    public RectTransform lifeFill;
    public scr_HoverableText lpRow;
    public scr_HoverableText countRow;
    public GameObject turnIndicator;
}
