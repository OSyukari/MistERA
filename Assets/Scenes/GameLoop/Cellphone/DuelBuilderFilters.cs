using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    // An absent section is unrestricted. An explicitly empty section matches nothing.
    private readonly Dictionary<CardFilter, HashSet<string>> conditions = new Dictionary<CardFilter, HashSet<string>>();
    private readonly Dictionary<CardFilter, string[]> filterChoices = new Dictionary<CardFilter, string[]>();
    private Dictionary<string, (string localized, string english)> fieldNames;
    private HashSet<string> placedOptions;
    private TMP_InputField fieldQueryInput;
    private readonly Dictionary<CardFilter, (TMP_InputField lower, TMP_InputField upper)> rangeInputs =
        new Dictionary<CardFilter, (TMP_InputField lower, TMP_InputField upper)>();
    private bool cardFiltersOpen;

    private static bool MatchesCardFilters(Card card, DeckCatalog catalog, Dictionary<CardFilter, HashSet<string>> conditions)
    {
        foreach (var section in conditions)
        {
            if (section.Value.Count == 0) return false;
            if (section.Key == CardFilter.Arrow)
            {
                foreach (string direction in section.Value)
                    if (!int.TryParse(direction, out int mask) || (card.linkMarkers & mask) == 0) return false;
            }
            else if (section.Key == CardFilter.Series)
            {
                var fields = catalog.Fields;
                if (!section.Value.Overlaps(fields.Members(card.id)) &&
                    !section.Value.Overlaps(fields.References(card.id)) &&
                    !section.Value.Overlaps(fields.Exclusions(card.id))) return false;
            }
            else if (!section.Value.Overlaps(FilterValues(card, section.Key))) return false;
        }
        return true;
    }

    private static bool MatchesFieldQuery(string query, string localized, string english)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        query = query.Trim();
        return localized?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            english?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Selectable buttons already relay right-click to GoBackInBuilder. Tiles handle
    // both buttons in DrawBuilderTile. These handlers cover backgrounds and text inputs.
    private sealed class FilterDismissal : MonoBehaviour, IPointerClickHandler
    {
        internal scr_panel_Cellphone owner;
        internal bool left, right;
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || !owner.cardFiltersOpen) return;
            if (right && e.button == PointerEventData.InputButton.Right)
            {
                owner.CloseCardFilters();
                e.Use();
            }
            else if (left && e.button == PointerEventData.InputButton.Left)
                owner.CloseCardFilters();
        }
    }

    private void BindSearchClick(GameObject target, bool left = true, bool right = true)
    {
        var listener = target.AddComponent<FilterDismissal>();
        listener.owner = this;
        listener.left = left;
        listener.right = right;
    }

    private void BindFilterDismissal()
    {
        BindSearchClick(cardPage);
        BindSearchClick(Zone("CatalogPane").gameObject);
        BindSearchClick(Zone("FilterOverlay").gameObject, left: false);
        // Even a disabled clear button is part of the exposed search panel.
        BindSearchClick(canvasControls["ClearSearch"].gameObject, right: false);
    }

    private void ReleaseCardFilters()
    {
        cardFiltersOpen = false;
        fieldQueryInput = null;
        rangeInputs.Clear();
        fieldNames = null;
        placedOptions = null;
        filterChoices.Clear();
    }

    private bool CloseCardFilters()
    {
        if (!cardFiltersOpen) return false;
        cardFiltersOpen = false;
        Zone("FilterOverlay").gameObject.SetActive(false);
        Zone("DeckHeader").gameObject.SetActive(true);
        Zone("BuilderExit").gameObject.SetActive(true);
        return true;
    }

    private void ClearCardFilters()
    {
        CloseCardFilters();
        ResetCardFilters();
        RefreshFilteredCards();
    }

    private void ResetCardFilters()
    {
        conditions.Clear();
        relatedTo = null;
        if (fieldQueryInput != null) fieldQueryInput.SetTextWithoutNotify("");
        foreach (var inputs in rangeInputs.Values)
        {
            inputs.lower.SetTextWithoutNotify("");
            inputs.upper.SetTextWithoutNotify("");
        }
    }

    private void RefreshFilteredCards()
    {
        catalogDirty = true;
        DrawBuilderCatalog();
        TrimBuilderArtwork();
    }

    private void ToggleCardFilters()
    {
        if (CloseCardFilters()) return;
        cardFiltersOpen = true;
        Zone("DeckHeader").gameObject.SetActive(false);
        Zone("BuilderExit").gameObject.SetActive(false);
        Zone("FilterOverlay").gameObject.SetActive(true);
        BuilderLabel("FilterOverlayTitle", BuilderText("page_Filters"), BuilderText("section_hint"));
        FixedButton("FilterOverlay", "CloseFilters", ExitCaption(),
            () => CloseCardFilters(), BuilderText("filter_close_hint"));
        if (fieldQueryInput == null)
        {
            fieldQueryInput = BindFilterInput("FilterSeriesSearchInput");
            fieldQueryInput.onValueChanged.AddListener(_ => {
                ((RectTransform)Zone("FilterSeriesOptions")).anchoredPosition = Vector2.zero;
                DrawFilterOptions(CardFilter.Series);
            });
        }
        ((TMP_Text)fieldQueryInput.placeholder).SetText(BuilderText("field_query"));
        var catalog = DuelCatalog.Current;
        fieldNames = BuilderSearchNames(catalog);
        placedOptions ??= new HashSet<string>(canvasControls.Controls.Select(c => c.id));
        foreach (CardFilter section in Enum.GetValues(typeof(CardFilter)))
        {
            string prefix = "Filter" + section;
            string optionPrefix = prefix + "Option:";
            // Authored choices remain visible even when no installed card matches.
            IEnumerable<string> options = section == CardFilter.Series ? catalog.Fields.Keys :
                placedOptions.Where(id => id.StartsWith(optionPrefix, StringComparison.Ordinal))
                    .Select(id => id.Substring(optionPrefix.Length))
                    .Concat(catalog.AllCards.SelectMany(card => FilterValues(card, section)));
            filterChoices[section] = options.Where(key => !string.IsNullOrEmpty(key)).Distinct()
                .OrderBy(key => int.TryParse(key, out int n) ? n : int.MaxValue)
                .ThenBy(key => FilterLabel(section, key)).ToArray();
            FixedButton("FilterOverlay", prefix + "Reset", BuilderText("filter_reset"),
                () => ResetSection(section), BuilderText("filter_reset_hint"));
            if (section == CardFilter.Attack || section == CardFilter.Defense)
            {
                BindRangeInputs(section, prefix);
                continue;
            }
            if (section == CardFilter.Series)
            {
                DrawFilterOptions(section);
                continue;
            }
            FixedButton("FilterOverlay", prefix + "All", BuilderText("filter_all"),
                () => SetCardFilter(section, new HashSet<string>(filterChoices[section])), BuilderText("filter_all_hint"));
            FixedButton("FilterOverlay", prefix + "None", BuilderText("filter_none"),
                () => SetCardFilter(section, new HashSet<string>()), BuilderText("filter_none_hint"));
            DrawFilterOptions(section);
        }
    }

    private TMP_InputField BindFilterInput(string id)
    {
        var link = FixedPart<scr_inputFieldLink>(id);
        link.gameObject.SetActive(true);
        var input = link.self_inputfield;
        input.lineType = TMP_InputField.LineType.SingleLine;
        BindSearchClick(input.gameObject, left: false);
        input.SetTextWithoutNotify("");
        return input;
    }

    private void BindRangeInputs(CardFilter section, string prefix)
    {
        string hint = BuilderText("range_hint");
        BuilderLabel(prefix + "Title", BuilderText(section.ToString()), hint);
        BuilderLabel(prefix + "LowerLabel", BuilderText("lower"), hint);
        BuilderLabel(prefix + "UpperLabel", BuilderText("upper"), hint);
        if (rangeInputs.ContainsKey(section)) return;
        var lower = BindFilterInput(prefix + "LowerInput");
        var upper = BindFilterInput(prefix + "UpperInput");
        rangeInputs.Add(section, (lower, upper));
        foreach (var input in new[] { lower, upper })
        {
            ((TMP_Text)input.placeholder).SetText("");
            input.characterValidation = TMP_InputField.CharacterValidation.Digit;
            input.onValueChanged.AddListener(_ =>
                SetCardFilter(section, RangeChoices(filterChoices[section], lower.text, upper.text)));
        }
    }

    private static HashSet<string> RangeChoices(IEnumerable<string> values, string lower, string upper)
    {
        if (string.IsNullOrEmpty(lower) && string.IsNullOrEmpty(upper)) return null;
        int min = int.MinValue, max = int.MaxValue;
        var matches = new HashSet<string>();
        if (!string.IsNullOrEmpty(lower) && !int.TryParse(lower, out min)) return matches;
        if (!string.IsNullOrEmpty(upper) && !int.TryParse(upper, out max)) return matches;
        foreach (string value in values)
            if (int.TryParse(value, out int stat) && stat >= min && stat <= max) matches.Add(value);
        return matches;
    }

    private void ResetSection(CardFilter section)
    {
        if (rangeInputs.TryGetValue(section, out var inputs))
        {
            inputs.lower.SetTextWithoutNotify("");
            inputs.upper.SetTextWithoutNotify("");
        }
        if (section == CardFilter.Series)
        {
            fieldQueryInput.SetTextWithoutNotify("");
            ((RectTransform)Zone("FilterSeriesOptions")).anchoredPosition = Vector2.zero;
        }
        SetCardFilter(section, null);
    }

    private static HashSet<string> ToggleChoice(CardFilter section, HashSet<string> selected, string key)
    {
        if (section == CardFilter.Series)
            return selected?.Contains(key) == true ? null : new HashSet<string> { key };
        selected ??= new HashSet<string>();
        if (!selected.Add(key)) selected.Remove(key);
        return selected;
    }

    private void ToggleCardFilter(CardFilter section, string key)
    {
        conditions.TryGetValue(section, out var selected);
        SetCardFilter(section, ToggleChoice(section, selected, key));
    }

    private void SetCardFilter(CardFilter section, HashSet<string> selected)
    {
        if (selected == null) conditions.Remove(section);
        else conditions[section] = selected;
        if (cardFiltersOpen && !rangeInputs.ContainsKey(section)) DrawFilterOptions(section);
        RefreshFilteredCards();
    }

    private void DrawFilterOptions(CardFilter section)
    {
        if (!cardFiltersOpen) return;
        string prefix = "Filter" + section;
        string grid = prefix + (section == CardFilter.Gender ? "Header" : "Options");
        string title = BuilderText(section.ToString());
        bool fields = section == CardFilter.Series;
        if (conditions.TryGetValue(section, out var selected) && !fields)
            title = BuilderText("filter_count", title, selected.Count);
        BuilderLabel(prefix + "Title", title, BuilderText(fields ? "field_query_hint" :
            section == CardFilter.Arrow ? "arrow_hint" : "section_hint"));
        if (fields)
        {
            string chosen = selected == null ? BuilderText("field_none") : FilterLabel(section, selected.Single());
            BuilderLabel("SeriesSelected", chosen, chosen + "\n" + BuilderText("field_select_hint"));
        }
        ClearBoardRows(grid);
        string query = fields ? fieldQueryInput.text.Trim() : null;
        bool any = false;
        foreach (string key in filterChoices[section])
        {
            string label = FilterLabel(section, key);
            if (fields)
            {
                fieldNames.TryGetValue(key, out var names);
                if (!MatchesFieldQuery(query, label, names.english)) continue;
            }
            any = true;
            bool on = selected != null && selected.Contains(key);
            string hint = BuilderText(fields ? "field_hint" : "option_hint", label);
            string id = prefix + "Option:" + key;
            void Select() => ToggleCardFilter(section, key);
            if (!fields && placedOptions.Contains(id))
                FixedButton(grid, id, label, Select, hint, on);
            else
            {
                // Fields and any additional values supplied by external catalogs.
                var button = Row(grid, label, Select, hint);
                button.isButtonToggle = true;
                button.useDisabledColorWhenUntoggled = true;
                button.Toggle(true, on);
                button.Validate();
                button.SetText(label);
            }
        }
        if (fields)
        {
            Zone("SeriesEmpty").gameObject.SetActive(!any);
            if (!any) BuilderLabel("SeriesEmpty", BuilderText("field_empty"), BuilderText("field_query_hint"));
        }
    }
}
