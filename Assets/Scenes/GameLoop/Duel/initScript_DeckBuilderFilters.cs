using System;
using UnityEngine;

// Subsection of Canvas_DeckBuilder: card filter overlay with section containers (option buttons are instantiated from data).
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderFilters : MonoBehaviour
{
    [Serializable]
    public struct Section
    {
        public string key;
        public scr_HoverableText titleLabel;
        public scr_SelectableText resetButton;
        public scr_SelectableText allButton;
        public scr_SelectableText noneButton;
        public RectTransform optionsContainer;
    }

    [Header("Overlay")]
    public RectTransform overlayRoot;
    public scr_HoverableText overlayTitleLabel;
    public scr_SelectableText closeFiltersButton;

    [Header("Series search")]
    public scr_inputFieldLink seriesSearchInput;
    public scr_HoverableText seriesSelectedLabel;
    public scr_HoverableText seriesEmptyLabel;
    public scr_SelectableText eraButton;
    public scr_SelectableText originalButton;
    public scr_SelectableText gameOriginalButton;

    [Header("Attack / Defense range inputs")]
    public scr_HoverableText attackLowerLabel;
    public scr_HoverableText attackUpperLabel;
    public scr_inputFieldLink attackLowerInput;
    public scr_inputFieldLink attackUpperInput;
    public scr_HoverableText defenseLowerLabel;
    public scr_HoverableText defenseUpperLabel;
    public scr_inputFieldLink defenseLowerInput;
    public scr_inputFieldLink defenseUpperInput;

    [Header("Filter sections")]
    public Section[] sections;

    public bool TryGetSection(string key, out Section found)
    {
        if (sections != null)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                if (sections[i].key == key)
                {
                    found = sections[i];
                    return true;
                }
            }
        }
        found = default;
        return false;
    }
}
