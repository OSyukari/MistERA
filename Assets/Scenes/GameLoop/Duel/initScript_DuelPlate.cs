using UnityEngine;
using System.Collections.Generic;
using UnityEngine.UI;

// Subsection of Canvas_Duel: one duelist's nameplate (portrait icon, name, life bar, LP, card counts, turn marker).
[DisallowMultipleComponent]
public sealed class initScript_DuelPlate : MonoBehaviour
{
    public List<Image> images;
    public RectTransform iconRoot;
    public scr_CharIconBox icon;
    public scr_HoverableText nameRow;
    public DuelDecisionHover nameClick;
    public RectTransform lifeFill;
    public scr_HoverableText lpRow;
    public scr_HoverableText countRow;
    public GameObject turnIndicator;

    PortraitManager boundPortrait;

    public bool HasNameBinding { get; private set; }

    public void BindName(string label, string tooltip, System.Action inspect)
    {
        nameRow.gameObject.SetActive(true);
        nameRow.SetText(label);
        nameRow.SetExternalTooltip(tooltip);
        nameClick.Bind(null, inspect);
        HasNameBinding = true;
    }

    public void ShowIcon(PortraitManager portrait)
    {
        // Playback can build the first snapshot before the plate ever draws.
        // Keep the binding on this plate so redraws don't restart icon loading.
        if (portrait != boundPortrait)
        {
            boundPortrait = portrait;
            if (portrait != null) icon.BindCardIcon(portrait);
        }
        bool show = portrait != null;
        if (icon.gameObject.activeSelf != show) icon.gameObject.SetActive(show);
        if (iconRoot.gameObject.activeSelf != show) iconRoot.gameObject.SetActive(show);
    }
}
