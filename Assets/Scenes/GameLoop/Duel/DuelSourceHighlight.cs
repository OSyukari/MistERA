using MistEra.Duels;
using MistEra.Duels.Ocg;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DuelSourceHighlight : MonoBehaviour
{
    [SerializeField] private RectTransform frame;
    public UIOutline pileOutline;

    private void OnEnable() => SetHighlighted(false);

    // The core offers a Pendulum Summon on the left Pendulum card, which it reports in the Spell & Trap Zone.
    public static bool HighlightSpecialSummon(byte location) =>
        location is OcgLocation.Hand or OcgLocation.Extra or OcgLocation.SZone;

    public void SetCommandOutline(DuelCardView view, CardZone zone, bool playable, bool activates)
    {
        // A buried card may be the legal source. The top card only previews the pile.
        bool pile = zone is CardZone.Graveyard or CardZone.Banished or CardZone.ExtraDeck;
        bool showPile = pile && playable && activates;
        pileOutline.Display = showPile;
        if (showPile && !pileOutline.gameObject.activeSelf) pileOutline.gameObject.SetActive(true);
        if (view != null) view.SetPlayOutline(!pile && playable, activates);
    }

    public void SetHighlighted(bool highlighted)
    {
        if (frame != null && frame.gameObject.activeSelf != highlighted)
            frame.gameObject.SetActive(highlighted);
    }
}
