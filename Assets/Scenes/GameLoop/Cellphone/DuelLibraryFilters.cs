using System;
using System.Collections.Generic;
using MistEra.Duels;
using Ruleset = MistEra.Duels.DuelDecks.Ruleset;

public abstract partial class scr_Menu_DuelCanvas
{
    // Null means unrestricted. The named "None" banlist is a specific choice.
    private Ruleset? libraryRule;
    private string libraryBan;
    private bool excludeEra;
    private bool libraryFiltersOpen;

    private bool MatchesLibraryDeck(DuelDecks.Entry deck) =>
        deck.loadError != null ? !excludeEra && !libraryRule.HasValue && libraryBan == null :
        (!excludeEra || !deck.hasEraCards) &&
        (!libraryRule.HasValue || libraryRule.Value == deck.ruleset) &&
        (libraryBan == null || string.Equals(libraryBan, deck.banlist, StringComparison.OrdinalIgnoreCase));

    private void ResetLibraryFilters()
    {
        libraryRule = null;
        libraryBan = null;
        excludeEra = false;
        libraryFiltersOpen = false;
    }

    private void SetLibraryFilters(Ruleset? rule, string ban, bool exclude)
    {
        if (libraryRule == rule && excludeEra == exclude &&
            string.Equals(libraryBan, ban, StringComparison.OrdinalIgnoreCase)) return;
        libraryRule = rule;
        libraryBan = ban;
        excludeEra = exclude;
        if (liveBuilder) RefreshLibrarySelection();
        else DrawDuelDeckRows();
        DrawLibraryFilters();
    }

    private bool CloseLibraryFilters()
    {
        if (!libraryFiltersOpen) return false;
        libraryFiltersOpen = false;
        DrawLibraryFilters();
        return true;
    }

    private string LibraryFilterSummary()
    {
        string summary = null;
        if (libraryRule.HasValue) summary = BuilderText("info_ruleset", BuilderText("ruleset_" + libraryRule.Value));
        if (libraryBan != null) Append(BuilderText("info_banlist", BanlistLabel(libraryBan)));
        if (excludeEra) Append(BuilderText("library_no_era"));
        return summary ?? BuilderText("library_all");

        void Append(string label) => summary = summary == null ? label : BuilderText("filter", summary, label);
    }

    protected virtual initScript_DuelLibraryFilters LibraryFiltersView => null;

    private void DrawLibraryFilters()
    {
        var view = LibraryFiltersView;
        if (view == null) return;
        ClearRows(view.toolbarRow);
        BindButton(view.toolbarRow, view.openFiltersButton, BuilderText("library_filters"), () =>
        {
            libraryFiltersOpen = true;
            DrawLibraryFilters();
        }, BuilderText("library_filters_hint"));
        BindButton(view.toolbarRow, view.clearFiltersButton, BuilderText("library_clear"),
            () => SetLibraryFilters(null, null, false), BuilderText("library_clear_hint"));
        BindButton(view.toolbarRow, view.reloadDecksButton, BuilderText("reload"), () =>
        {
            if (liveBuilder) ReloadLibrary();
            else
            {
                library = DuelDecks.ListForPicker();
                DrawDuelDeckRows();
                DrawLibraryFilters();
            }
        }, BuilderText("reload_hint"));
        view.filterSummaryLabel.SetText(LibraryFilterSummary());

        ClearRows(view.overlayRoot);
        ClearRows(view.banChoicesContainer);
        view.overlayRoot.gameObject.SetActive(libraryFiltersOpen);
        if (!libraryFiltersOpen) return;

        view.ruleLabel.SetText(BuilderText("library_rules"));
        view.banLabel.SetText(BuilderText("library_banlist"));
        view.eraLabel.SetText(BuilderText("library_era"));
        BindButton(view.overlayRoot, view.eraAllowButton, BuilderText("library_era_allow"),
            () => SetLibraryFilters(libraryRule, libraryBan, false), BuilderText("library_era_allow_hint"), !excludeEra);
        BindButton(view.overlayRoot, view.eraExcludeButton, BuilderText("library_era_exclude"),
            () => SetLibraryFilters(libraryRule, libraryBan, true), BuilderText("library_era_exclude_hint"), excludeEra);

        Rule(view.ruleAllButton, null);
        Rule(view.ruleMasterButton, Ruleset.MasterRule);
        Rule(view.ruleNoneButton, Ruleset.NoRules);
        Ban(view.banAllButton, null);
        Ban(view.banNoneButton, DuelDecks.DefaultBanlist);

        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var deck in library)
            if (deck.loadError == null) names.Add(deck.banlist);
        if (libraryBan != null) names.Add(libraryBan);
        names.Remove(DuelDecks.DefaultBanlist);
        foreach (string name in names) Ban(null, name);

        BindButton(view.overlayRoot, view.closeFiltersButton, liveBuilder ? ExitCaption() : BuilderText("library_done"),
            () => CloseLibraryFilters(), BuilderText("library_done_hint"));

        void Rule(scr_SelectableText btn, Ruleset? rule)
        {
            string label = rule.HasValue ? BuilderText("ruleset_" + rule.Value) : BuilderText("any");
            string hint = rule.HasValue ? BuilderText("library_rule_hint", label) : BuilderText("library_rule_all_hint");
            BindButton(view.overlayRoot, btn, label, () => SetLibraryFilters(rule, libraryBan, excludeEra), hint, libraryRule == rule);
        }

        void Ban(scr_SelectableText btn, string ban)
        {
            string label = ban == null ? BuilderText("any") : BanlistLabel(ban);
            string hint = ban == null ? BuilderText("library_ban_all_hint") : BuilderText("library_ban_hint", label);
            void Apply() => SetLibraryFilters(libraryRule, ban, excludeEra);
            bool selected = string.Equals(libraryBan, ban, StringComparison.OrdinalIgnoreCase);
            if (btn == null) AddRow(view.banChoicesContainer, label, Apply, hint, toggled: selected);
            else BindButton(view.overlayRoot, btn, label, Apply, hint, selected);
        }
    }
}
