using System;
using System.Collections.Generic;
using MistEra.Duels;
using TMPro;
using Ruleset = MistEra.Duels.DuelDecks.Ruleset;

public abstract partial class scr_Menu_DuelCanvas
{
    // Null means unrestricted. The named "None" banlist is a specific choice.
    private Ruleset? libraryRule;
    private string libraryBan;
    // prefab_deckSelect's inline banlist filter. Index 0 is the unrestricted choice.
    private TMP_Dropdown libraryBanDropdown;
    private readonly List<string> libraryBanOptions = new List<string>();

    private bool MatchesLibraryDeck(DuelDecks.Entry deck) =>
        deck.loadError != null ? !libraryRule.HasValue && libraryBan == null :
        (!libraryRule.HasValue || libraryRule.Value == deck.ruleset) &&
        (libraryBan == null || string.Equals(libraryBan, deck.banlist, StringComparison.OrdinalIgnoreCase));

    private void ResetLibraryFilters()
    {
        libraryRule = null;
        libraryBan = null;
    }

    private void SetLibraryFilters(Ruleset? rule, string ban)
    {
        if (libraryRule == rule && string.Equals(libraryBan, ban, StringComparison.OrdinalIgnoreCase)) return;
        libraryRule = rule;
        libraryBan = ban;
        RefreshLibrarySelection();
        DrawLibraryFilters();
    }

    // Banlists named by loaded decks and the current filter, except the default "None" banlist.
    private SortedSet<string> LibraryBanlistNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var deck in library)
            if (deck.loadError == null) names.Add(deck.banlist);
        if (libraryBan != null) names.Add(libraryBan);
        names.Remove(DuelDecks.DefaultBanlist);
        return names;
    }

    private void BindLibraryRule(scr_SelectableText btn, Ruleset? rule)
    {
        string label = rule.HasValue ? BuilderText("ruleset_" + rule.Value) : BuilderText("any");
        string hint = rule.HasValue ? BuilderText("library_rule_hint", label) : BuilderText("library_rule_all_hint");
        BindButton(null, btn, label, () => SetLibraryFilters(rule, libraryBan), hint, libraryRule == rule);
    }

    // prefab_deckSelect: rule buttons, banlist dropdown, clear and reload on the library page itself.
    private void DrawLibraryFilters()
    {
        var lib = DeckSelect;
        BindButton(null, lib.reloadDecksButton, BuilderText("reload"),
            liveBuilder ? (System.Action)ReloadLibrary : ReloadPickerLibrary, BuilderText("reload_hint"));
        BindLibraryRule(lib.ruleAnyButton, null);
        BindLibraryRule(lib.ruleMasterButton, Ruleset.MasterRule);
        BindLibraryRule(lib.ruleEraOcgButton, Ruleset.NoRules);
        BindButton(null, lib.clearFiltersButton, BuilderText("library_clear"),
            () => SetLibraryFilters(null, null), BuilderText("library_clear_hint"));

        if (libraryBanDropdown == null)
        {
            libraryBanDropdown = lib.banlistFilterDropdown;
            libraryBanDropdown.onValueChanged.AddListener(index =>
                SetLibraryFilters(libraryRule, libraryBanOptions[index]));
        }
        libraryBanOptions.Clear();
        libraryBanOptions.Add(null);
        libraryBanOptions.Add(DuelDecks.DefaultBanlist);
        libraryBanOptions.AddRange(LibraryBanlistNames());
        var labels = new List<string>(libraryBanOptions.Count);
        foreach (string ban in libraryBanOptions) labels.Add(ban == null ? BuilderText("any") : BanlistLabel(ban));
        libraryBanDropdown.ClearOptions();
        libraryBanDropdown.AddOptions(labels);
        libraryBanDropdown.SetValueWithoutNotify(libraryBanOptions.FindIndex(
            ban => string.Equals(ban, libraryBan, StringComparison.OrdinalIgnoreCase)));
    }
}
