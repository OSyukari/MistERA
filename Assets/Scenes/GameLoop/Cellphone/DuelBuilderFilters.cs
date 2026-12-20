using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    // An absent section is unrestricted. An explicitly empty section matches nothing.
    private readonly Dictionary<CardFilter, HashSet<string>> conditions = new Dictionary<CardFilter, HashSet<string>>();
    private readonly Dictionary<CardFilter, string[]> filterChoices = new Dictionary<CardFilter, string[]>();
    private Dictionary<string, (string localized, string english)> fieldNames;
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

    // Selectable buttons already relay right-click to HandleRightClick. Tiles handle
    // both buttons in DrawBuilderTile. These handlers cover backgrounds and text inputs.
    private sealed class FilterDismissal : MonoBehaviour, IPointerClickHandler
    {
        internal scr_Menu_DuelCanvas owner;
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
        var b = BuilderCanvas;
        BindSearchClick(cardPage);
        BindSearchClick(b.editorSection.catalogPane.gameObject);
        BindSearchClick(b.filtersSection.overlayRoot.gameObject, left: false);
        // Even a disabled clear button is part of the exposed search panel.
        BindSearchClick(b.editorSection.clearSearchButton.gameObject, right: false);
        if (b.editorSection.clearQueryButton != null)
            BindSearchClick(b.editorSection.clearQueryButton.gameObject, right: false);
    }

    private void ReleaseCardFilters()
    {
        cardFiltersOpen = false;
        fieldQueryInput = null;
        rangeInputs.Clear();
        fieldNames = null;
        filterChoices.Clear();
    }

    private bool CloseCardFilters()
    {
        if (!cardFiltersOpen) return false;
        var b = BuilderCanvas;
        cardFiltersOpen = false;
        b.filtersSection.overlayRoot.gameObject.SetActive(false);
        b.editorSection.deckHeaderRow.gameObject.SetActive(true);
        b.builderExitRow.gameObject.SetActive(true);
        return true;
    }

    private void ClearCardFilters()
    {
        long start = BuilderClock();
        CloseCardFilters();
        ResetCardFilters();
        RefreshFilteredCards();
        BuilderLog("ClearCardFilters", start);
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
        long start = BuilderClock();
        catalogDirty = true;
        DrawBuilderCatalog();
        TrimBuilderArtwork();
        BuilderLog("RefreshFilteredCards", start);
    }

    private void ToggleCardFilters()
    {
        if (CloseCardFilters()) return;
        long start = BuilderClock();
        var b = BuilderCanvas;
        var f = b.filtersSection;
        cardFiltersOpen = true;
        b.editorSection.deckHeaderRow.gameObject.SetActive(false);
        b.builderExitRow.gameObject.SetActive(false);
        f.overlayRoot.gameObject.SetActive(true);
        SetBuilderLabel(f.overlayTitleLabel, BuilderText("page_Filters"), BuilderText("section_hint"));
        BindButton(f.overlayRoot, f.closeFiltersButton, ExitCaption(),
            () => CloseCardFilters(), BuilderText("filter_close_hint"));
        if (fieldQueryInput == null)
        {
            fieldQueryInput = BindFilterInput(f.seriesSearchInput);
            fieldQueryInput.onValueChanged.AddListener(_ => {
                if (f.TryGetSection("Series", out var seriesSec) && seriesSec.optionsContainer != null)
                    seriesSec.optionsContainer.anchoredPosition = Vector2.zero;
                DrawFilterOptions(CardFilter.Series);
            });
        }
        ((TMP_Text)fieldQueryInput.placeholder).SetText(BuilderText("field_query"));
        var catalog = DuelCatalog.Current;
        long step = BuilderClock();
        fieldNames = BuilderSearchNames(catalog);
        BuilderLog("Filters BuilderSearchNames", step, null, fieldNames.Count);
        foreach (CardFilter section in Enum.GetValues(typeof(CardFilter)))
        {
            step = BuilderClock();
            string key = section.ToString();
            if (!f.TryGetSection(key, out var sec)) continue;
            IEnumerable<string> options = section == CardFilter.Series ? catalog.Fields.Keys :
                catalog.AllCards.SelectMany(card => FilterValues(card, section));
            filterChoices[section] = options.Where(v => !string.IsNullOrEmpty(v)).Distinct()
                .OrderBy(v => int.TryParse(v, out int n) ? n : int.MaxValue)
                .ThenBy(v => FilterLabel(section, v)).ToArray();
            BuilderLog("Filters choices", step, "Filter" + key, filterChoices[section].Length);
            BindButton(f.overlayRoot, sec.resetButton, BuilderText("filter_reset"),
                () => ResetSection(section), BuilderText("filter_reset_hint"));
            if (section == CardFilter.Attack || section == CardFilter.Defense)
            {
                BindRangeInputs(section, sec);
                continue;
            }
            if (section == CardFilter.Series)
            {
                DrawFilterOptions(section);
                continue;
            }
            BindButton(f.overlayRoot, sec.allButton, BuilderText("filter_all"),
                () => SetCardFilter(section, new HashSet<string>(filterChoices[section])), BuilderText("filter_all_hint"));
            BindButton(f.overlayRoot, sec.noneButton, BuilderText("filter_none"),
                () => SetCardFilter(section, new HashSet<string>()), BuilderText("filter_none_hint"));
            DrawFilterOptions(section);
        }
        BuilderLog("Filters open total", start);
    }

    private TMP_InputField BindFilterInput(scr_inputFieldLink link)
    {
        link.gameObject.SetActive(true);
        var input = link.self_inputfield;
        input.lineType = TMP_InputField.LineType.SingleLine;
        BindSearchClick(input.gameObject, left: false);
        input.SetTextWithoutNotify("");
        return input;
    }

    private void BindRangeInputs(CardFilter section, initScript_DeckBuilderFilters.Section sec)
    {
        var f = BuilderCanvas.filtersSection;
        string hint = BuilderText("range_hint");
        SetBuilderLabel(sec.titleLabel, BuilderText(section.ToString()), hint);
        bool atk = section == CardFilter.Attack;
        SetBuilderLabel(atk ? f.attackLowerLabel : f.defenseLowerLabel, BuilderText("lower"), hint);
        SetBuilderLabel(atk ? f.attackUpperLabel : f.defenseUpperLabel, BuilderText("upper"), hint);
        if (rangeInputs.ContainsKey(section)) return;
        var lower = BindFilterInput(atk ? f.attackLowerInput : f.defenseLowerInput);
        var upper = BindFilterInput(atk ? f.attackUpperInput : f.defenseUpperInput);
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
            if (BuilderCanvas.filtersSection.TryGetSection("Series", out var seriesSec) && seriesSec.optionsContainer != null)
                seriesSec.optionsContainer.anchoredPosition = Vector2.zero;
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
        long start = BuilderClock();
        if (selected == null) conditions.Remove(section);
        else conditions[section] = selected;
        if (cardFiltersOpen && !rangeInputs.ContainsKey(section)) DrawFilterOptions(section);
        RefreshFilteredCards();
        BuilderLog("SetCardFilter total", start, section.ToString(), selected?.Count ?? -1);
    }

    private void DrawFilterOptions(CardFilter section)
    {
        if (!cardFiltersOpen) return;
        var f = BuilderCanvas.filtersSection;
        if (!f.TryGetSection(section.ToString(), out var sec) || sec.optionsContainer == null) return;
        long start = BuilderClock();
        int drawn = 0;
        string title = BuilderText(section.ToString());
        bool fields = section == CardFilter.Series;
        if (conditions.TryGetValue(section, out var selected) && !fields)
            title = BuilderText("filter_count", title, selected.Count);
        SetBuilderLabel(sec.titleLabel, title, BuilderText(fields ? "field_query_hint" :
            section == CardFilter.Arrow ? "arrow_hint" : "section_hint"));
        if (fields)
        {
            string chosen = selected == null ? BuilderText("field_none") : FilterLabel(section, selected.Single());
            SetBuilderLabel(f.seriesSelectedLabel, chosen, chosen + "\n" + BuilderText("field_select_hint"));

            void BindShortcut(scr_SelectableText button, string key)
            {
                string label = FilterLabel(section, key);
                button.useDisabledColorWhenUntoggled = true;
                BindButton(f.overlayRoot, button, label, () => ToggleCardFilter(section, key),
                    BuilderText("field_hint", label), toggled: selected?.Contains(key) == true);
            }
            BindShortcut(f.eraButton, "E.R.A");
            BindShortcut(f.originalButton, "MistEraOriginal");
            BindShortcut(f.gameOriginalButton, "ゲームオリジナル");
        }
        ClearRows(sec.optionsContainer);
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
            drawn++;
            bool on = selected != null && selected.Contains(key);
            string hint = BuilderText(fields ? "field_hint" : "option_hint", label);
            void Select() => ToggleCardFilter(section, key);
            var button = AddRow(sec.optionsContainer, label, Select, hint, toggled: on);
            button.useDisabledColorWhenUntoggled = true;
            button.Toggle(true, on);
            button.Validate();
            button.SetText(label);
        }
        if (fields)
        {
            f.seriesEmptyLabel.gameObject.SetActive(!any);
            if (!any) SetBuilderLabel(f.seriesEmptyLabel, BuilderText("field_empty"), BuilderText("field_query_hint"));
        }
        BuilderLog("DrawFilterOptions", start, "Filter" + section, drawn);
    }
}
