using System;
using System.Collections.Generic;
using MistEra.Duels;
using Ruleset = MistEra.Duels.DuelDecks.Ruleset;

public partial class scr_panel_Cellphone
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

    private void DrawLibraryFilters()
    {
        ClearBoardRows("LibraryToolbar");
        FixedButton("LibraryToolbar", "OpenLibraryFilters", BuilderText("library_filters"), () =>
        {
            libraryFiltersOpen = true;
            DrawLibraryFilters();
        }, BuilderText("library_filters_hint"));
        FixedButton("LibraryToolbar", "ClearLibraryFilters", BuilderText("library_clear"),
            () => SetLibraryFilters(null, null, false), BuilderText("library_clear_hint"));
        FixedButton("LibraryToolbar", "ReloadDecks", BuilderText("reload"), () =>
        {
            if (liveBuilder) ReloadLibrary();
            else
            {
                library = DuelDecks.ListForPicker();
                DrawDuelDeckRows();
                DrawLibraryFilters();
            }
        }, BuilderText("reload_hint"));
        Zone("LibraryFilterSummary").GetComponent<scr_HoverableText>().SetText(LibraryFilterSummary());

        const string overlay = "LibraryFilterOverlay";
        ClearBoardRows(overlay);
        ClearBoardRows("LibraryBanChoices");
        Zone(overlay).gameObject.SetActive(libraryFiltersOpen);
        if (!libraryFiltersOpen) return;

        Zone("LibraryRuleLabel").GetComponent<scr_HoverableText>().SetText(BuilderText("library_rules"));
        Zone("LibraryBanLabel").GetComponent<scr_HoverableText>().SetText(BuilderText("library_banlist"));
        Zone("LibraryEraLabel").GetComponent<scr_HoverableText>().SetText(BuilderText("library_era"));
        FixedButton(overlay, "EraAllow", BuilderText("library_era_allow"),
            () => SetLibraryFilters(libraryRule, libraryBan, false), BuilderText("library_era_allow_hint"), !excludeEra);
        FixedButton(overlay, "EraExclude", BuilderText("library_era_exclude"),
            () => SetLibraryFilters(libraryRule, libraryBan, true), BuilderText("library_era_exclude_hint"), excludeEra);
        Rule("RuleAll", null);
        Rule("RuleMaster", Ruleset.MasterRule);
        Rule("RuleNone", Ruleset.NoRules);
        Ban("BanAll", null);
        Ban("BanNone", DuelDecks.DefaultBanlist);

        // Retain an active filter after reload even if its last matching deck disappeared.
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var deck in library)
            if (deck.loadError == null) names.Add(deck.banlist);
        if (libraryBan != null) names.Add(libraryBan);
        names.Remove(DuelDecks.DefaultBanlist);
        foreach (string name in names) Ban(null, name);
        FixedButton(overlay, "CloseLibraryFilters", liveBuilder ? ExitCaption() : BuilderText("library_done"),
            () => CloseLibraryFilters(), BuilderText("library_done_hint"));

        void Rule(string id, Ruleset? rule)
        {
            string label = rule.HasValue ? BuilderText("ruleset_" + rule.Value) : BuilderText("any");
            string hint = rule.HasValue ? BuilderText("library_rule_hint", label) : BuilderText("library_rule_all_hint");
            FixedButton(overlay, id, label, () => SetLibraryFilters(rule, libraryBan, excludeEra), hint, libraryRule == rule);
        }

        void Ban(string id, string ban)
        {
            string label = ban == null ? BuilderText("any") : BanlistLabel(ban);
            string hint = ban == null ? BuilderText("library_ban_all_hint") : BuilderText("library_ban_hint", label);
            void Apply() => SetLibraryFilters(libraryRule, ban, excludeEra);
            bool selected = string.Equals(libraryBan, ban, StringComparison.OrdinalIgnoreCase);
            if (id == null) BoardRow("LibraryBanChoices", label, Apply, hint, toggled: selected);
            else FixedButton(overlay, id, label, Apply, hint, selected);
        }
    }
}
