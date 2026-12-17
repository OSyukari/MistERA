using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    private TMP_InputField builderSearchInput;
    private Coroutine builderSearchDelay;
    private DeckCatalog builderSearchCatalog;
    private string builderSearchLanguage;
    private Dictionary<int, string[]> builderSearchTerms;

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
        if (catalog == builderSearchCatalog && language == builderSearchLanguage) return;
        builderSearchCatalog = catalog;
        builderSearchLanguage = language;
        builderSearchTerms = null;
        ((TMP_Text)builderSearchInput.placeholder).SetText(BuilderText("query"));
        catalogDirty = true;
    }

    private void QueueBuilderSearch(string value)
    {
        CancelBuilderSearchDelay();
        builderSearchDelay = runner.StartCoroutine(ApplyBuilderSearch());
    }

    private IEnumerator ApplyBuilderSearch()
    {
        yield return new WaitForSecondsRealtime(0.18f);
        builderSearchDelay = null;
        if (builderSearchInput == null || !liveBuilder || builderPage == BuilderPage.Library) yield break;
        string query = builderSearchInput.text.Trim().Replace("<", "").Replace(">", "");
        if (query == builderSearch) yield break;
        builderSearch = query;
        catalogDirty = true;
        if (builderPage == BuilderPage.Deck) Refresh();
    }

    private void CancelBuilderSearchDelay()
    {
        if (builderSearchDelay != null && runner != null) runner.StopCoroutine(builderSearchDelay);
        builderSearchDelay = null;
    }

    private void ResetBuilderSearchInput()
    {
        CancelBuilderSearchDelay();
        if (builderSearchInput != null) builderSearchInput.SetTextWithoutNotify(builderSearch);
    }

    private void ReleaseBuilderSearch()
    {
        CancelBuilderSearchDelay();
        if (builderSearchInput != null) builderSearchInput.onValueChanged.RemoveListener(QueueBuilderSearch);
        builderSearchInput = null;
        builderSearchTerms = null;
        builderSearchCatalog = null;
        builderSearchLanguage = null;
    }

    // Resolve child matches before applying restrictions to the cards the player can add.
    private static IEnumerable<Card> SearchableCards(DeckCatalog catalog, Func<Card, bool> matchesText)
    {
        var parents = new HashSet<int>();
        foreach (var card in catalog.AllCards)
            if (!DuelDecks.Deckable(card) && matchesText(card))
                parents.UnionWith(catalog.Fields.ParentCards(card.id));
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
            string idKey = card.id.ToString(CultureInfo.InvariantCulture);
            Add("#" + idKey);
            Add("#alt:" + idKey);
            foreach (string key in fields.Members(card.id)) Add(key);
            foreach (string key in fields.References(card.id)) Add(key);
            foreach (string key in fields.Exclusions(card.id)) Add(key);
            result[card.id] = terms.ToArray();
        }
        return result;
    }
}
