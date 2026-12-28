using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    private const double BuilderTextSearchFrameMs = 4.0;

    private TMP_InputField builderSearchInput;
    private Coroutine builderSearchDelay;
    private Coroutine builderTextSearch;
    private int builderTextSearchToken;
    private bool builderTextSearching;
    private DeckCatalog builderSearchCatalog;
    private IReadOnlyList<Card> builderSearchCards;
    private string builderSearchLanguage;
    private Dictionary<int, string[]> builderSearchTerms;
    private Dictionary<int, (string localized, string english)> builderSearchDescriptions;
    private Dictionary<int, Card> builderSearchById;

    private void BindBuilderSearch()
    {
        if (builderSearchInput == null)
        {
            var link = BuilderCanvas.editorSection.searchBarInput;
            link.gameObject.SetActive(true);
            builderSearchInput = link.self_inputfield;
            BindSearchClick(builderSearchInput.gameObject);
            builderSearchInput.SetTextWithoutNotify(builderSearch);
            builderSearchInput.onValueChanged.AddListener(QueueBuilderSearch);
        }

        var catalog = DuelCatalog.Current;
        string language = LocalizeDictionary.Instance?.Index?.cachedLang;
        if (catalog == builderSearchCatalog && language == builderSearchLanguage && builderSearchCards == catalog.AllCards) return;
        CancelBuilderTextSearch();
        builderSearchCatalog = catalog;
        builderSearchCards = catalog.AllCards;
        builderSearchLanguage = language;
        builderSearchTerms = null;
        builderSearchDescriptions = null;
        builderSearchById = null;
        ((TMP_Text)builderSearchInput.placeholder).SetText(BuilderText("query"));
        catalogDirty = true;
    }

    private void BindBuilderClearQueryButton()
    {
        var ed = BuilderCanvas?.editorSection;
        if (ed == null || ed.clearQueryButton == null) return;
        bool hasText = !string.IsNullOrEmpty(builderSearchInput != null ? builderSearchInput.text : builderSearch);
        System.Action clearQuery = hasText ? ClearBuilderQuery : (System.Action)null;
        BindButton(ed.editorPageRoot, ed.clearQueryButton, BuilderText("clear_query"),
            clearQuery, BuilderText("clear_query_hint"));
    }

    private void ClearBuilderQuery()
    {
        CancelBuilderSearchDelay();
        CancelBuilderTextSearch();
        if (builderSearchInput != null) builderSearchInput.SetTextWithoutNotify("");
        bool changed = !string.IsNullOrEmpty(builderSearch);
        builderSearch = "";
        BindBuilderClearQueryButton();
        if (changed)
        {
            catalogDirty = true;
            if (liveBuilder && builderPage == BuilderPage.Deck) RefreshFilteredCards();
        }
    }

    private void QueueBuilderSearch(string value)
    {
        bool interrupted = builderTextSearching;
        CancelBuilderSearchDelay();
        CancelBuilderTextSearch();
        if (interrupted)
        {
            catalogDirty = true;
            UpdateBuilderSearchDisplay(resetScroll: false, updateGrid: false);
        }
        BindBuilderClearQueryButton();
        if (runner != null) builderSearchDelay = runner.StartCoroutine(ApplyBuilderSearch());
    }

    private IEnumerator ApplyBuilderSearch()
    {
        yield return new WaitForSecondsRealtime(0.18f);
        builderSearchDelay = null;
        if (builderSearchInput == null || !liveBuilder || builderPage == BuilderPage.Library) yield break;
        string query = builderSearchInput.text.Trim().Replace("<", "").Replace(">", "");
        if (query == builderSearch && !catalogDirty) yield break;
        builderSearch = query;
        catalogDirty = true;
        if (builderPage == BuilderPage.Deck) Refresh();
    }

    private void CancelBuilderSearchDelay()
    {
        if (builderSearchDelay != null && runner != null) runner.StopCoroutine(builderSearchDelay);
        builderSearchDelay = null;
    }

    private void CancelBuilderTextSearch()
    {
        builderTextSearchToken++;
        if (builderTextSearch != null && runner != null) runner.StopCoroutine(builderTextSearch);
        builderTextSearch = null;
        builderTextSearching = false;
    }

    private void StartBuilderTextSearch(DeckCatalog catalog, string query, Card related,
        Dictionary<CardFilter, HashSet<string>> filterConditions)
    {
        CancelBuilderTextSearch();
        if (catalog == null || string.IsNullOrEmpty(query) || cachedCatalog == null || runner == null) return;
        int token = builderTextSearchToken;
        builderTextSearching = true;
        builderTextSearch = runner.StartCoroutine(
            RunBuilderTextSearch(catalog, query, related, SnapshotCardFilters(filterConditions), token));
    }

    private static Dictionary<CardFilter, HashSet<string>> SnapshotCardFilters(
        Dictionary<CardFilter, HashSet<string>> source)
    {
        var copy = new Dictionary<CardFilter, HashSet<string>>(source.Count);
        foreach (var pair in source)
            copy[pair.Key] = new HashSet<string>(pair.Value, StringComparer.Ordinal);
        return copy;
    }

    private IEnumerator RunBuilderTextSearch(DeckCatalog catalog, string query, Card related,
        Dictionary<CardFilter, HashSet<string>> filterSnapshot, int token)
    {
        var shown = new HashSet<int>();
        foreach (var card in cachedCatalog) shown.Add(card.id);

        var cards = catalog.AllCards;
        long budgetTicks = Math.Max(1L, (long)(Stopwatch.Frequency * (BuilderTextSearchFrameMs / 1000.0)));
        long frameStart = Stopwatch.GetTimestamp();
        bool addedThisFrame = false;

        for (int i = 0; i < cards.Count; i++)
        {
            if (token != builderTextSearchToken || !liveBuilder || builderPage != BuilderPage.Deck || cachedCatalog == null)
                yield break;

            var card = cards[i];
            if (DuelDecks.Deckable(card))
            {
                if (!shown.Contains(card.id) &&
                    (related == null || RelatedCards(card, related)) &&
                    MatchesOwnership(card, catalog) &&
                    MatchesCardFilters(card, catalog, filterSnapshot) &&
                    MatchesBuilderCardText(card, query))
                {
                    shown.Add(card.id);
                    cachedCatalog.Add(card);
                    addedThisFrame = true;
                }
            }
            else
            {
                var parents = catalog.Fields.ParentCards(CustomCards.BaseId(card.id));
                bool anyUnshownParent = false;
                for (int p = 0; p < parents.Count; p++)
                {
                    if (!shown.Contains(parents[p])) { anyUnshownParent = true; break; }
                }
                if (anyUnshownParent && MatchesBuilderCardText(card, query))
                {
                    var byId = BuilderCardById(catalog);
                    for (int p = 0; p < parents.Count; p++)
                    {
                        int parentId = parents[p];
                        if (shown.Contains(parentId)) continue;
                        if (!byId.TryGetValue(parentId, out var parent) || !DuelDecks.Deckable(parent)) continue;
                        if ((related != null && !RelatedCards(parent, related)) ||
                            !MatchesOwnership(parent, catalog) ||
                            !MatchesCardFilters(parent, catalog, filterSnapshot)) continue;
                        shown.Add(parentId);
                        cachedCatalog.Add(parent);
                        addedThisFrame = true;
                    }
                }
            }

            if (Stopwatch.GetTimestamp() - frameStart >= budgetTicks)
            {
                if (addedThisFrame)
                {
                    addedThisFrame = false;
                    UpdateBuilderSearchDisplay(resetScroll: false);
                }
                yield return null;
                frameStart = Stopwatch.GetTimestamp();
            }
        }

        if (token != builderTextSearchToken) yield break;
        builderTextSearching = false;
        builderTextSearch = null;
        UpdateBuilderSearchDisplay(resetScroll: false, updateGrid: addedThisFrame);
    }

    private Dictionary<int, Card> BuilderCardById(DeckCatalog catalog)
    {
        if (builderSearchById != null && catalog == builderSearchCatalog) return builderSearchById;
        var map = new Dictionary<int, Card>(catalog.AllCards.Count);
        foreach (var card in catalog.AllCards) map[card.id] = card;
        if (catalog == builderSearchCatalog) builderSearchById = map;
        return map;
    }

    private (string localized, string english) BuilderCardText(Card card)
    {
        if (card == null) return (string.Empty, string.Empty);
        if (builderSearchDescriptions == null)
            builderSearchDescriptions = new Dictionary<int, (string localized, string english)>();
        if (builderSearchDescriptions.TryGetValue(card.id, out var cached)) return cached;

        string localized = DuelNames.Description(card) ?? string.Empty;
        string english = string.Empty;
        var entriesByLang = LocalizeDictionary.Instance?.Index?.Entries;
        if (entriesByLang != null && entriesByLang.TryGetValue("en-us", out var enEntries) &&
            enEntries.TryGetValue("duel_card_desc_" + card.id.ToString(CultureInfo.InvariantCulture), out string enText) &&
            !string.IsNullOrWhiteSpace(enText))
        {
            english = enText;
        }
        else if (!string.IsNullOrEmpty(card.desc))
        {
            english = card.desc;
        }
        else
        {
            english = LocalCardText.GetEnglish(card.id);
        }
        localized = DuelNames.FormatHeaders(localized, plain: true);
        english = DuelNames.FormatHeaders(english, plain: true);
        if (english == localized) english = string.Empty;

        var entry = (localized, english);
        builderSearchDescriptions[card.id] = entry;
        return entry;
    }

    private bool MatchesBuilderCardText(Card card, string query)
    {
        if (string.IsNullOrEmpty(query)) return false;
        var text = BuilderCardText(card);
        if (!string.IsNullOrEmpty(text.localized) &&
            text.localized.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (!string.IsNullOrEmpty(text.english) &&
            text.english.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private void ResetBuilderSearchInput()
    {
        CancelBuilderSearchDelay();
        CancelBuilderTextSearch();
        if (builderSearchInput != null) builderSearchInput.SetTextWithoutNotify(builderSearch);
    }

    private void ReleaseBuilderSearch()
    {
        CancelBuilderSearchDelay();
        CancelBuilderTextSearch();
        if (builderSearchInput != null) builderSearchInput.onValueChanged.RemoveListener(QueueBuilderSearch);
        builderSearchInput = null;
        builderSearchTerms = null;
        builderSearchDescriptions = null;
        builderSearchById = null;
        builderSearchCatalog = null;
        builderSearchCards = null;
        builderSearchLanguage = null;
    }

    // Resolve child matches before applying restrictions to the cards the player can add.
    private static IEnumerable<Card> SearchableCards(DeckCatalog catalog, Func<Card, bool> matchesText)
    {
        var parents = new HashSet<int>();
        foreach (var card in catalog.AllCards)
            if (!DuelDecks.Deckable(card) && matchesText(card))
                parents.UnionWith(catalog.Fields.ParentCards(CustomCards.BaseId(card.id)));
        foreach (var card in catalog.AllCards)
            if (DuelDecks.Deckable(card) && (parents.Contains(card.id) || matchesText(card)))
                yield return card;
    }

    private bool MatchesBuilderText(Card card)
    {
        if (string.IsNullOrEmpty(builderSearch)) return true;
        if (builderSearchTerms == null)
        {
            long start = BuilderClock();
            builderSearchTerms = BuildBuilderSearchTerms(builderSearchCatalog ?? DuelCatalog.Current);
            BuilderLog("BuildBuilderSearchTerms", start, null, builderSearchTerms.Count);
        }
        if (!builderSearchTerms.TryGetValue(card.id, out var terms)) return false;
        foreach (string term in terms)
            if (term.IndexOf(builderSearch, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    // Both searches resolve named-card links to localized names rather than internal #IDs.
    private static Dictionary<string, (string localized, string english)> BuilderSearchNames(DeckCatalog catalog)
    {
        var english = LocalizeDictionary.Instance?.Index?.Entries;
        string English(string key, string fallback)
        {
            if (english != null && english.TryGetValue("en-us", out var entries) &&
                entries.TryGetValue(key, out string label) && !string.IsNullOrWhiteSpace(label)) return label;
            return fallback;
        }

        var fields = catalog.Fields;
        var names = new Dictionary<string, (string localized, string english)>();
        foreach (var card in catalog.AllCards)
        {
            string id = card.id.ToString(CultureInfo.InvariantCulture);
            names["#" + id] = (DuelNames.Card(card), English("duel_card_" + id, card.name));
            string alt = DuelNames.AlternateName(card);
            string altEn = English("duel_card_alt_" + id, string.Empty);
            if (!string.IsNullOrEmpty(alt) || !string.IsNullOrEmpty(altEn))
                names["#alt:" + id] = (alt, altEn);
        }
        foreach (string key in fields.Keys)
            if (!key.StartsWith("#", StringComparison.Ordinal))
                names[key] = (fields.Label(key), English("deck_value_" + key, key));

        return names;
    }

    private static Dictionary<int, string[]> BuildBuilderSearchTerms(DeckCatalog catalog)
    {
        var names = BuilderSearchNames(catalog);
        var fields = catalog.Fields;
        var result = new Dictionary<int, string[]>(catalog.AllCards.Count);
        var terms = new List<string>();
        void Add(string key)
        {
            if (!names.TryGetValue(key, out var labels)) return;
            if (!string.IsNullOrEmpty(labels.localized)) terms.Add(labels.localized);
            if (!string.IsNullOrEmpty(labels.english) && labels.english != labels.localized) terms.Add(labels.english);
        }
        foreach (var card in catalog.AllCards)
        {
            terms.Clear();
            int id = CustomCards.BaseId(card.id);
            string idKey = id.ToString(CultureInfo.InvariantCulture);
            Add("#" + idKey);
            Add("#alt:" + idKey);
            foreach (string key in fields.Members(id)) Add(key);
            foreach (string key in fields.References(id)) Add(key);
            foreach (string key in fields.Exclusions(id)) Add(key);
            result[card.id] = terms.ToArray();
        }
        return result;
    }
}
