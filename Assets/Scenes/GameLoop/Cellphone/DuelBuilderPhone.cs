using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using UnityEngine;
using Callback = System.Action;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    private enum BuilderPage { Library, Deck, Hand, Info, Description, Filters, Values, Name, Delete, Discard }
    private enum NameAction { Create, Duplicate, Rename }
    private enum CardFilter { Type, Race, Attribute, Level, Rank, Link, Attack, Defense, Series, Gender }
    private enum CardSort { Type, Name, Attack, Id }

    private BuilderPage builderPage;
    private NameAction builderAction;
    private CardFilter editingFilter;
    private CardSort builderSort;
    private DuelDecks.Entry selectedDeck, hoveredDeck;
    private DuelDecks.Draft draft;
    private List<DuelDecks.Entry> library;
    private List<Card> cachedCatalog;
    private bool catalogDirty = true;
    private readonly Dictionary<CardFilter, string> conditions = new Dictionary<CardFilter, string>();
    private readonly Stack<(Card card, bool add)> builderUndo = new Stack<(Card, bool)>();
    private readonly Stack<(Card card, bool add)> builderRedo = new Stack<(Card, bool)>();
    private readonly List<Card> sampleHand = new List<Card>(5);
    private readonly System.Random handRandom = new System.Random();
    private Card selectedCard, relatedTo;
    private bool pinnedCard;
    private FieldMode fieldMode = FieldMode.Related;
    private string builderInput = "", builderSearch = "", builderNotice, savedDeck;
    private bool deckListBound;
    private readonly Dictionary<DuelDecks.Entry, List<Card>> libraryCards = new Dictionary<DuelDecks.Entry, List<Card>>();
    private readonly Dictionary<BuilderPage, scr_menu_inputField> builderInputs = new Dictionary<BuilderPage, scr_menu_inputField>();
    private bool draftDirty;
    private bool ReadOnlyDeck => selectedDeck != null && !selectedDeck.custom;

    private static string BuilderText(string key, params object[] args)
    {
        var text = LocalizeDictionary.QueryThenParse("deck_builder_" + key);
        return args.Length == 0 ? text : string.Format(text, args);
    }

    private static string BuilderValue(string value)
    {
        var key = "deck_value_" + value;
        return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : value;
    }

    private void ShowBuilder(BuilderPage page, string notice = null)
    {
        builderPage = page;
        builderNotice = notice;
        if (page == BuilderPage.Library)
        {
            pinnedCard = false;
            selectedDeck = null;
            draft = null;
            builderUndo.Clear();
            builderRedo.Clear();
            sampleHand.Clear();
            ResetBuilderSearch();
        }
        RefreshPhone();
    }

    private void ResetBuilderSearch()
    {
        builderSearch = "";
        ResetBuilderSearchInput();
        conditions.Clear();
        relatedTo = null;
        catalogDirty = true;
    }

    private bool GoBackInBuilder()
    {
        switch (builderPage)
        {
            case BuilderPage.Library: library = null; return false;
            case BuilderPage.Deck:
                ShowBuilder(draftDirty ? BuilderPage.Discard : BuilderPage.Library);
                break;
            case BuilderPage.Values: ShowBuilder(BuilderPage.Filters); break;
            case BuilderPage.Description: ShowBuilder(BuilderPage.Info); break;
            default: ShowBuilder(BuilderPage.Deck); break;
        }
        return true;
    }

    private void EditDeck(DuelDecks.Entry entry)
    {
        pinnedCard = false;
        selectedDeck = entry;
        draft = entry == null ? new DuelDecks.Draft() :
            new DuelDecks.Draft(DuelCatalog.Current.FromJson(entry.json), entry.json);
        savedDeck = draft.Json();
        draftDirty = false;
        selectedCard = DuelCatalog.Current.AllCards.FirstOrDefault(c => draft.Count(c.id) > 0);
        ShowBuilder(BuilderPage.Deck);
    }

    private string CurrentDeckTitle() =>
        !string.IsNullOrWhiteSpace(draft?.Name) ? draft.Name : (selectedDeck?.name ?? BuilderText("new"));

    private static string BanlistLabel(string banlist)
    {
        string normalized = DuelDecks.NormalizeBanlist(banlist);
        if (string.Equals(normalized, DuelDecks.DefaultBanlist, StringComparison.OrdinalIgnoreCase))
            return BuilderText("banlist_none");
        return normalized;
    }

    private string BuilderMenuZone => builderPage == BuilderPage.Filters ? "Menu" : builderPage + "Menu";

    private void SelectBuilderPage()
    {
        bool libraryOpen = builderPage == BuilderPage.Library;
        Zone("LibraryPage").gameObject.SetActive(libraryOpen);
        Zone("EditorPage").gameObject.SetActive(builderPage == BuilderPage.Deck);
        Zone("TestHandPage").gameObject.SetActive(builderPage == BuilderPage.Hand);
        Zone("BuilderDisplay").gameObject.SetActive(!libraryOpen);
        Zone("BuilderSwitch").gameObject.SetActive(!libraryOpen);
        Zone("BuilderDetailsPane").gameObject.SetActive(!libraryOpen);
        Zone("MenuPane").gameObject.SetActive(builderPage == BuilderPage.Filters);
        foreach (var page in new[] { BuilderPage.Values, BuilderPage.Info, BuilderPage.Description,
            BuilderPage.Name, BuilderPage.Delete, BuilderPage.Discard })
            Zone(page + "Pane").gameObject.SetActive(builderPage == page);
        if (!libraryOpen && builderPage != BuilderPage.Deck && builderPage != BuilderPage.Hand)
            ClearBoardRows(BuilderMenuZone);
    }

    private void InvalidateDeckList()
    {
        library = null;
        deckListBound = false;
        hoveredDeck = null;
        libraryCards.Clear();
    }

    private void RebuildBuilder()
    {
        var catalog = DuelCatalog.Current;
        if (catalog == null) return;
        SelectBuilderPage();
        if (builderPage == BuilderPage.Library)
        {
            previewCard = null;
            previewActor = null;
            previewName = null;
            Row("Header", LocalizeDictionary.QueryThenParse("phone_app_builder"));
            Row("Header", BuilderText("new"), () => EditDeck(null));
            if (!string.IsNullOrEmpty(builderNotice)) Row("Footer", builderNotice);
            Row("Header", BuilderText("reload"), () => {
                InvalidateDeckList();
                ShowBuilder(BuilderPage.Library);
            });
            if (deckListBound)
            {
                DrawLibraryIcons(hoveredDeck);
                return;
            }
            ClearBoardRows("DeckList");
            library ??= DuelDecks.List();
            if (hoveredDeck == null || !library.Contains(hoveredDeck))
                hoveredDeck = library.FirstOrDefault();
            foreach (bool custom in new[] { true, false })
            {
                Row("DeckList", BuilderText(custom ? "custom" : "default"));
                foreach (var deck in library)
                {
                    if (deck.custom != custom) continue;
                    var captured = deck;
                    var row = Row("DeckList", BuilderText(deck.legal ? "ready" : "draft", deck.name, deck.main, deck.extra),
                        () => EditDeck(captured), BuilderText(custom ? "edit_hint" : "preset_hint"));
                    AttachRowHover(row, () => ShowLibraryDeckInfo(captured));
                }
            }
            deckListBound = true;
            DrawLibraryDeckInfo(hoveredDeck);
        }
        else
        {
            selectedCard ??= catalog.AllCards.FirstOrDefault();
            if (selectedCard != null)
            {
                if (previewCard == selectedCard)
                {
                    if (previewActions != BuilderActions(selectedCard)) DrawPreviewText("BuilderDetails");
                    if (!artwork.TryGetCached(selectedCard.id, out _)) DrawPreviewImage();
                }
                else Preview(selectedCard);
            }
            string title = CurrentDeckTitle();
            Row("Header", BuilderText(draftDirty ? "modified" : "title", title, draft.Main, draft.Extra),
                null, BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules"));
            if (builderPage == BuilderPage.Deck) DrawBuilderDeck();
            else if (builderPage == BuilderPage.Hand)
            {
                Row("HandTools", BuilderText("draw_again"), SampleOpeningHand);
                Row("HandTitle", BuilderText("test_hand"));
                foreach (var card in sampleHand) DrawBuilderTile("Sample", card, false);
            }
            else DrawBuilderMenu();
        }
        if (builderPage == BuilderPage.Deck) DrawBuilderCatalog();
    }

    private static void AttachRowHover(scr_SelectableText row, System.Action onHover)
    {
        if (row == null) return;
        var ptr = row.GetComponent<CardPointer>() ?? row.gameObject.AddComponent<CardPointer>();
        ptr.hover = onHover;
    }

    private void ShowLibraryDeckInfo(DuelDecks.Entry deck)
    {
        if (builderPage != BuilderPage.Library || hoveredDeck == deck) return;
        hoveredDeck = deck;
        DrawLibraryDeckInfo(deck);
    }

    private void DrawLibraryIcons(DuelDecks.Entry deck)
    {
        if (deck != null)
        {
            if (!libraryCards.TryGetValue(deck, out var cards))
            {
                var contents = new DuelDecks.Draft(DuelCatalog.Current.FromJson(deck.json), deck.json);
                cards = new List<Card>(deck.main + deck.extra);
                foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => contents.Count(c.id) > 0)))
                    for (int i = 0; i < contents.Count(card.id); i++) cards.Add(card);
                libraryCards.Add(deck, cards);
            }
            foreach (var card in cards)
                DrawBuilderTile(card.recipe == null ? "PreviewMain" : "PreviewExtra", card, false);
            if (deck.signatures != null)
                foreach (int id in deck.signatures)
                {
                    var card = cards.Find(c => c.id == id);
                    if (card != null) DrawBuilderTile("Signatures", card, false);
                }
        }
        foreach (string zone in new[] { "PreviewMain", "PreviewExtra", "Signatures" })
            if (boardStrips.TryGetValue(zone, out var strip)) strip.Trim();
    }

    private void DrawLibraryDeckInfo(DuelDecks.Entry deck)
    {
        artwork.CancelPending();
        artwork.BeginPage();
        DrawLibraryIcons(deck);
        artwork.Trim();
        ClearBoardRows("LibraryDetails");
        ClearBoardRows("PreviewMainTitle");
        ClearBoardRows("PreviewExtraTitle");
        ((RectTransform)Zone("PreviewMain")).anchoredPosition = Vector2.zero;
        ((RectTransform)Zone("PreviewExtra")).anchoredPosition = Vector2.zero;
        if (deck == null) return;
        Row("PreviewMainTitle", BuilderText("main", deck.main));
        Row("PreviewExtraTitle", BuilderText("extra", deck.extra));
        var catalog = DuelCatalog.Current;
        Row("LibraryDetails", deck.name);
        Row("LibraryDetails", BuilderText(deck.custom ? "custom" : "default") + " · " +
            BuilderText(deck.legal ? "status_ready" : "status_draft"));
        Row("LibraryDetails", BuilderText("info_ruleset", BuilderText("ruleset_" + deck.ruleset)));
        Row("LibraryDetails", BuilderText("info_banlist", BanlistLabel(deck.banlist)));
        if (deck.signatures != null && deck.signatures.Count > 0)
        {
            var names = new List<string>(deck.signatures.Count);
            foreach (int id in deck.signatures)
            {
                var card = catalog.AllCards.FirstOrDefault(c => c.id == id);
                if (card != null) names.Add(DuelNames.Card(card));
            }
            if (names.Count > 0)
                Row("LibraryDetails", BuilderText("info_signatures_list", string.Join(" · ", names)));
        }
        foreach (string line in DeckBreakdownLines(deck.details))
            Row("LibraryDetails", line);
        if (!string.IsNullOrWhiteSpace(deck.description))
            Row("LibraryDetails", deck.description);
        ((RectTransform)Zone("LibraryDetails")).anchoredPosition = Vector2.zero;
    }

    private static IEnumerable<string> DeckBreakdownLines(DuelDecks.Breakdown b)
    {
        yield return BuilderText("main", b.Main) + " — " + BuilderText("stats", b.Monsters, b.Spells, b.Traps);
        var monsterParts = new List<string>(4);
        if (b.NormalMonsters > 0) monsterParts.Add(BuilderValue("Normal Monster") + " " + b.NormalMonsters);
        if (b.EffectMonsters > 0) monsterParts.Add(BuilderValue("Effect Monster") + " " + b.EffectMonsters);
        if (b.RitualMonsters > 0) monsterParts.Add(BuilderValue("Ritual Monster") + " " + b.RitualMonsters);
        if (b.PendulumMonsters > 0) monsterParts.Add(BuilderValue("Pendulum Effect Monster") + " " + b.PendulumMonsters);
        if (monsterParts.Count > 0) yield return "  " + string.Join(" · ", monsterParts);

        var extraParts = new List<string>(4);
        if (b.Fusion > 0) extraParts.Add(BuilderValue("Fusion Monster") + " " + b.Fusion);
        if (b.Synchro > 0) extraParts.Add(BuilderValue("Synchro Monster") + " " + b.Synchro);
        if (b.Xyz > 0) extraParts.Add(BuilderValue("XYZ Monster") + " " + b.Xyz);
        if (b.Link > 0) extraParts.Add(BuilderValue("Link Monster") + " " + b.Link);
        if (b.OtherExtra > 0) extraParts.Add(BuilderText("other_extra", b.OtherExtra));
        yield return extraParts.Count > 0
            ? BuilderText("extra", b.Extra) + " — " + string.Join(" · ", extraParts)
            : BuilderText("extra", b.Extra);
    }

    private void DrawBuilderMenu()
    {
        if (!string.IsNullOrEmpty(builderNotice)) Row(BuilderMenuZone, builderNotice);
        switch (builderPage)
        {
            case BuilderPage.Filters:
                foreach (CardFilter filter in Enum.GetValues(typeof(CardFilter)))
                {
                    string value = conditions.TryGetValue(filter, out var v) ? FilterLabel(filter, v) : BuilderText("any");
                    Row(BuilderMenuZone, BuilderText("filter", BuilderText(filter.ToString()), value),
                        () => { editingFilter = filter; ShowBuilder(BuilderPage.Values); });
                }
                Row(BuilderMenuZone, BuilderText("results"), () => ShowBuilder(BuilderPage.Deck));
                break;
            case BuilderPage.Values:
                Row(BuilderMenuZone, BuilderText("any"), () => ApplyFilter(null));
                var catalog = DuelCatalog.Current;
                IEnumerable<string> choices = editingFilter == CardFilter.Series ? catalog.Fields.Keys :
                    catalog.AllCards.SelectMany(c => FilterValues(c, editingFilter));
                var values = choices
                    .Where(s => !string.IsNullOrEmpty(s)).Distinct()
                    .OrderBy(s => int.TryParse(s, out int n) ? n : int.MaxValue).ThenBy(s => FilterLabel(editingFilter, s));
                foreach (var value in values)
                    Row(BuilderMenuZone, FilterLabel(editingFilter, value), () => ApplyFilter(value));
                break;
            case BuilderPage.Info:
                DrawBuilderInfo();
                break;
            case BuilderPage.Description:
                DrawBuilderInput("description_prompt", () => {
                    draft.Description = (builderInput ?? "").Trim().Replace("<", "").Replace(">", "");
                    draftDirty = draft.Json() != savedDeck;
                    ShowBuilder(BuilderPage.Info);
                });
                break;
            case BuilderPage.Name:
                DrawBuilderInput("name", () => PersistDeck(() => {
                    string name = (builderInput ?? "").Trim().Replace("<", "").Replace(">", "");
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        ShowBuilder(BuilderPage.Name, BuilderText("invalid"));
                        return;
                    }
                    if (builderAction == NameAction.Rename)
                    {
                        draft.Name = name;
                        draftDirty = draft.Json() != savedDeck;
                        ShowBuilder(BuilderPage.Info);
                    }
                    else
                    {
                        draft.Name = name;
                        library ??= DuelDecks.List();
                        string fileName = DuelDecks.DeriveFileName(name, library);
                        SaveBuilderDeck(fileName, null);
                    }
                }));
                break;
            case BuilderPage.Delete:
                Row(BuilderMenuZone, BuilderText("delete_confirm", selectedDeck.name), () => PersistDeck(() => {
                    DuelDecks.Delete(selectedDeck);
                    InvalidateDeckList();
                    ShowBuilder(BuilderPage.Library, BuilderText("deleted"));
                }));
                break;
            case BuilderPage.Discard:
                Row(BuilderMenuZone, BuilderText("discard"), () => ShowBuilder(BuilderPage.Library));
                break;
        }
    }

    private void DrawBuilderInfo()
    {
        string title = CurrentDeckTitle();
        if (!ReadOnlyDeck)
            Row(BuilderMenuZone, BuilderText("info_name", title), () => AskDeckName(NameAction.Rename));
        else
            Row(BuilderMenuZone, BuilderText("info_name", title));

        string rulesetText = BuilderText("info_ruleset", BuilderText("ruleset_" + draft.Ruleset));
        if (!ReadOnlyDeck)
            Row(BuilderMenuZone, rulesetText, () => {
                if (draft.Ruleset == DuelDecks.Ruleset.NoRules && draft.HasOverThreeCopies())
                {
                    ShowBuilder(BuilderPage.Info, BuilderText("ruleset_trim_copies"));
                    return;
                }
                draft.Ruleset = draft.Ruleset == DuelDecks.Ruleset.MasterRule
                    ? DuelDecks.Ruleset.NoRules : DuelDecks.Ruleset.MasterRule;
                draftDirty = draft.Json() != savedDeck;
                ShowBuilder(BuilderPage.Info);
            }, BuilderText("ruleset_hint"));
        else
            Row(BuilderMenuZone, rulesetText);

        Row(BuilderMenuZone, BuilderText("info_banlist", BanlistLabel(draft.Banlist)), null, BuilderText("banlist_hint"));

        Row(BuilderMenuZone, BuilderText("info_signatures", draft.Signatures.Count, DuelDecks.MaxSignatures),
            null, BuilderText("signature_hint"));
        var catalog = DuelCatalog.Current;
        foreach (int id in draft.Signatures.ToArray())
        {
            var card = catalog.AllCards.FirstOrDefault(c => c.id == id);
            if (card == null) continue;
            string label = "  ★ " + DuelNames.Card(card);
            if (!ReadOnlyDeck)
                Row(BuilderMenuZone, label, () => {
                    draft.ToggleSignature(id);
                    draftDirty = draft.Json() != savedDeck;
                    ShowBuilder(BuilderPage.Info);
                }, BuilderText("signature_remove"));
            else
                Row(BuilderMenuZone, label);
        }

        foreach (string line in DeckBreakdownLines(draft.GetBreakdown()))
            Row(BuilderMenuZone, line);

        string descLabel = string.IsNullOrWhiteSpace(draft.Description)
            ? BuilderText("info_description_empty")
            : BuilderText("info_description", draft.Description);
        if (!ReadOnlyDeck)
            Row(BuilderMenuZone, descLabel, () => {
                builderInput = draft.Description ?? "";
                ShowBuilder(BuilderPage.Description);
            });
        else
            Row(BuilderMenuZone, descLabel);

        Row(BuilderMenuZone, BuilderText("deck"), () => ShowBuilder(BuilderPage.Deck));
    }

    private void DrawBuilderInput(string prompt, System.Action accept)
    {
        if (!builderInputs.TryGetValue(builderPage, out var panel))
        {
            panel = Instantiate(scr_UpdateHandler.current.logsPanel.prefab_inputField, Zone(BuilderMenuZone), false);
            builderInputs.Add(builderPage, panel);
            panel.Grid.gameObject.SetActive(false);
            panel.inputField.onValueChanged.AddListener(value => builderInput = value ?? "");
        }
        panel.transform.SetAsLastSibling();
        panel.Text.SetText(BuilderText(prompt));
        builderInput ??= "";
        panel.inputField.SetTextWithoutNotify(builderInput);
        Row(BuilderMenuZone, BuilderText("confirm"), accept);
    }

    private void AskDeckName(NameAction action)
    {
        builderAction = action;
        string current = CurrentDeckTitle();
        builderInput = action == NameAction.Create ? (draft?.Name ?? "") : action == NameAction.Rename
            ? current : BuilderText("copy_name", current);
        ShowBuilder(BuilderPage.Name);
    }

    private void PersistDeck(System.Action operation)
    {
        try { operation(); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Debug.LogWarning("Deck preset write failed: " + ex.Message);
            ShowBuilder(builderPage, BuilderText("failed"));
        }
    }

    private void SaveBuilderDeck(string name, DuelDecks.Entry original)
    {
        selectedDeck = DuelDecks.Save(name, draft, original);
        InvalidateDeckList();
        savedDeck = selectedDeck.json;
        draftDirty = false;
        ShowBuilder(BuilderPage.Deck, BuilderText(draft.Legal ? "saved" : "saved_draft"));
    }

    private void DrawBuilderDeck()
    {
        if (!ReadOnlyDeck)
        {
            Row("Header", BuilderText("save"), () => {
                if (selectedDeck == null) AskDeckName(NameAction.Create);
                else PersistDeck(() => SaveBuilderDeck(selectedDeck.fileName, selectedDeck));
            });
            Row("Header", BuilderText("rename"), () => AskDeckName(NameAction.Rename));
        }
        Row("Header", BuilderText("info"), () => ShowBuilder(BuilderPage.Info));
        if (selectedDeck != null)
            Row("Header", BuilderText(ReadOnlyDeck ? "copy" : "duplicate"), () => AskDeckName(NameAction.Duplicate));
        if (selectedDeck?.custom == true)
            Row("Header", BuilderText("delete"), () => ShowBuilder(BuilderPage.Delete));

        if (!ReadOnlyDeck)
        {
            if (builderUndo.Count > 0) Row("Tools", BuilderText("undo"), () => ReplayBuilderEdit(true));
            if (builderRedo.Count > 0) Row("Tools", BuilderText("redo"), () => ReplayBuilderEdit(false));
            DropZone("Main", DropIntoDeck);
            DropZone("Extra", DropIntoDeck);
            DropZone("Catalog", DropIntoCatalog);
        }
        Row("Tools", BuilderText("sort_" + builderSort), () => {
            builderSort = builderSort == CardSort.Id ? CardSort.Type : builderSort + 1;
            catalogDirty = true;
            ShowBuilder(BuilderPage.Deck);
        });
        if (draft.Main >= 5) Row("Tools", BuilderText("test_hand"), SampleOpeningHand);
        if (draft.Legal && selectedDeck != null && !draftDirty && scr_System_CampaignManager.current.ActiveDuel == null)
            Row("Tools", LocalizeDictionary.QueryThenParse("phone_app_practice"), () => PracticeWith(selectedDeck.key));
        if (selectedCard != null)
            Row("Tools", BuilderText("related"), () => {
                ResetBuilderSearch();
                relatedTo = selectedCard;
                catalogDirty = true;
                ShowBuilder(BuilderPage.Deck);
            }, BuilderText("related_hint"));

        int spells = 0, traps = 0;
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.Count(c.id) > 0)))
        {
            int count = draft.Count(card.id);
            if (card.type == "Spell Card") spells += count;
            if (card.type == "Trap Card") traps += count;
            for (int i = 0; i < count; ++i)
                DrawBuilderTile(card.recipe == null ? "Main" : "Extra", card, !ReadOnlyDeck);
        }
        Row("MainTitle", BuilderText("main", draft.Main), null,
            BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules"));
        Row("MainTitle", BuilderText("stats", draft.Main - spells - traps, spells, traps));
        Row("ExtraTitle", BuilderText("extra", draft.Extra));
        Row("ExtraTitle", builderNotice ?? BuilderText(ReadOnlyDeck ? "preset_hint" : "controls"));
    }

    private IEnumerable<Card> SortBuilderCards(IEnumerable<Card> cards)
    {
        switch (builderSort)
        {
            case CardSort.Name: return cards.OrderBy(DuelNames.Card).ThenBy(c => c.id);
            case CardSort.Attack: return cards.OrderByDescending(c => c.atk).ThenBy(DuelNames.Card);
            case CardSort.Id: return cards.OrderBy(c => c.id);
            default:
                return cards.OrderBy(c => c.type == "Spell Card" ? 1 : c.type == "Trap Card" ? 2 : 0)
                    .ThenBy(c => c.type).ThenByDescending(c => c.level + c.linkRating)
                    .ThenByDescending(c => c.atk).ThenBy(c => c.id);
        }
    }

    private void SampleOpeningHand()
    {
        // Use a private random stream and a pool of copies, leaving campaign and duel RNG untouched.
        var pool = new List<Card>(draft.Main);
        foreach (var card in DuelCatalog.Current.AllCards)
            if (card.recipe == null)
                for (int i = 0; i < draft.Count(card.id); ++i) pool.Add(card);
        sampleHand.Clear();
        while (sampleHand.Count < 5 && pool.Count > 0)
        {
            int next = handRandom.Next(pool.Count);
            sampleHand.Add(pool[next]);
            pool.RemoveAt(next);
        }
        ShowBuilder(BuilderPage.Hand);
    }

    private static string FilterLabel(CardFilter filter, string value) =>
        filter == CardFilter.Series ? DuelCatalog.Current.Fields.Label(value) : BuilderValue(value);

    private (bool editing, bool owned, bool signature, int signatures) previewActions;

    private (bool, bool, bool, int) BuilderActions(Card card) =>
        (builderPage == BuilderPage.Deck, !ReadOnlyDeck && draft.Count(card.id) > 0,
            draft.IsSignature(card.id), draft.Signatures.Count);

    private void DrawBuilderFields(Card card)
    {
        previewActions = BuilderActions(card);
        const string zone = "BuilderDetails";
        var fields = DuelCatalog.Current.Fields;
        Links("members", fields.Members(card.id));
        Links("references", fields.References(card.id));
        Links("exclusions", fields.Exclusions(card.id));
        Row(zone, BuilderText("enlarge"), () => {
            Zone("CardInfo").gameObject.SetActive(true);
            Preview(card, CardActor(card), inspect: true);
        });
        if (builderPage == BuilderPage.Deck && !ReadOnlyDeck && draft != null && draft.Count(card.id) > 0)
        {
            if (draft.IsSignature(card.id))
                Row(zone, BuilderText("signature_remove"), () => {
                    draft.ToggleSignature(card.id);
                    draftDirty = draft.Json() != savedDeck;
                    ShowBuilder(BuilderPage.Deck);
                });
            else if (draft.Signatures.Count < DuelDecks.MaxSignatures)
                Row(zone, BuilderText("signature_add", draft.Signatures.Count, DuelDecks.MaxSignatures), () => {
                    draft.ToggleSignature(card.id);
                    draftDirty = draft.Json() != savedDeck;
                    ShowBuilder(BuilderPage.Deck);
                });
            else
                Row(zone, BuilderText("signature_full", DuelDecks.MaxSignatures));
        }

        void Links(string group, IEnumerable<string> keys)
        {
            foreach (var key in keys.OrderBy(fields.Label))
            {
                var label = fields.Label(key);
                if (builderPage != BuilderPage.Deck)
                {
                    Row(zone, BuilderText(group, label));
                    continue;
                }
                Row(zone, BuilderText(group, label), () => {
                    selectedCard = card;
                    pinnedCard = true;
                    SetField(key);
                    RefreshPhone();
                }, BuilderText("field_hint", label));
            }
        }
    }

    private void SetField(string key)
    {
        fieldMode = FieldMode.Related;
        relatedTo = null;
        conditions[CardFilter.Series] = key;
        catalogDirty = true;
    }

    private void DrawBuilderTile(string zone, Card card, bool editable)
    {
        bool catalog = zone == "Catalog";
        bool browsingLibrary = builderPage == BuilderPage.Library;
        string label = DuelNames.Card(card);
        if (catalog && draft?.Count(card.id) > 0) label = BuilderText("copies", label, draft.Count(card.id));
        void Inspect()
        {
            pinnedCard = true;
            selectedCard = card;
            Preview(card);
        }
        void Hover()
        {
            if (pinnedCard) return;
            selectedCard = card;
            Preview(card);
        }
        Callback remove = null;
        string drag = null;
        System.Action<string> drop = null;
        if (editable)
        {
            remove = () => ChangeDraft(card, false);
            drag = (catalog ? "catalog:" : "deck:") + card.id;
            if (catalog) drop = DropIntoCatalog;
            else drop = DropIntoDeck;
        }
        var tile = Tile(zone, card, label, browsingLibrary ? null : (Callback)Inspect, remove,
            browsingLibrary ? null : (Callback)Hover, drag, drop);
        if (editable && catalog) tile.GetComponent<CardPointer>().inspect = () => ChangeDraft(card, true);
    }

    private void DropIntoDeck(string payload) => DropBuilderCard(payload, true);
    private void DropIntoCatalog(string payload) => DropBuilderCard(payload, false);

    private void DropBuilderCard(string payload, bool adding)
    {
        string prefix = adding ? "catalog:" : "deck:";
        if (payload == null || !payload.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(payload.Substring(prefix.Length), out int id)) return;
        var card = DuelCatalog.Current.AllCards.FirstOrDefault(c => c.id == id);
        if (card != null) ChangeDraft(card, adding);
    }

    private void ChangeDraft(Card card, bool adding)
    {
        if (builderPage != BuilderPage.Deck || ReadOnlyDeck) return;
        selectedCard = card;
        if (!ApplyBuilderEdit(card, adding))
        {
            if (adding) ShowBuilder(BuilderPage.Deck, BuilderText(DuelDecks.Deckable(card) ? "limit" : "generated"));
            return;
        }
        builderUndo.Push((card, adding));
        builderRedo.Clear();
        ShowBuilder(BuilderPage.Deck);
    }

    private bool ApplyBuilderEdit(Card card, bool adding)
    {
        if (!(adding ? draft.Add(card) : draft.Remove(card.id))) return false;
        draftDirty = draft.Json() != savedDeck;
        return true;
    }

    private void ReplayBuilderEdit(bool undo)
    {
        var source = undo ? builderUndo : builderRedo;
        var destination = undo ? builderRedo : builderUndo;
        if (source.Count == 0 || ReadOnlyDeck) return;
        var edit = source.Peek();
        if (!ApplyBuilderEdit(edit.card, undo ? !edit.add : edit.add)) return;
        destination.Push(source.Pop());
        selectedCard = edit.card;
        ShowBuilder(BuilderPage.Deck);
    }

    private void DrawBuilderCatalog()
    {
        BindBuilderSearch();
        Row("Search", BuilderText("filters", conditions.Count), () => ShowBuilder(BuilderPage.Filters));
        if (conditions.Count > 0 || !string.IsNullOrEmpty(builderSearch) || relatedTo != null)
            Row("Search", BuilderText("clear"), () => {
                ResetBuilderSearch();
                ShowBuilder(BuilderPage.Deck);
            }, BuilderText("reset"));

        if (conditions.TryGetValue(CardFilter.Series, out var key))
        {
            var label = FilterLabel(CardFilter.Series, key);
            Row("Footer", BuilderText("filter", label, BuilderText("mode_" + fieldMode)), () => {
                fieldMode = fieldMode switch
                {
                    FieldMode.Related => FieldMode.Member,
                    FieldMode.Member => FieldMode.Reference,
                    FieldMode.Reference => FieldMode.Exclusion,
                    _ => FieldMode.Related
                };
                catalogDirty = true;
                RefreshPhone();
            }, BuilderText("mode_hint"));
            Row("Footer", BuilderText("clear_field"), () => {
                conditions.Remove(CardFilter.Series);
                catalogDirty = true;
                RefreshPhone();
            });
        }
        bool resetScroll = catalogDirty || cachedCatalog == null;
        if (resetScroll)
        {
            cachedCatalog = SortBuilderCards(DuelCatalog.Current.AllCards.Where(MatchesBuilderSearch)).ToList();
            catalogDirty = false;
        }
        var results = cachedCatalog;
        string count = BuilderText("result_count", results.Count);
        if (relatedTo != null) count = BuilderText("related_count", DuelNames.Card(relatedTo), count);
        else if (!string.IsNullOrEmpty(builderSearch)) count = BuilderText("query_count", builderSearch, count);
        Row("Footer", count);
        BindBuilderGrid(results, !ReadOnlyDeck, resetScroll);
    }

    private bool MatchesBuilderSearch(Card card)
    {
        if (relatedTo != null && !RelatedCards(card, relatedTo)) return false;
        foreach (var filter in conditions)
            if (filter.Key == CardFilter.Series
                ? !DuelCatalog.Current.Fields.Matches(card.id, filter.Value, fieldMode)
                : !FilterValues(card, filter.Key).Contains(filter.Value)) return false;
        return MatchesBuilderText(card);
    }

    private static bool RelatedCards(Card card, Card other)
    {
        if (card.id == other.id) return false;
        if (card.name == other.name || (card.alias > 0 ? card.alias : card.id) ==
            (other.alias > 0 ? other.alias : other.id)) return true;
        return DuelCatalog.Current.Fields.Related(card.id, other.id);
    }

    private static IEnumerable<string> FilterValues(Card card, CardFilter filter)
    {
        switch (filter)
        {
            case CardFilter.Type: yield return card.type; break;
            case CardFilter.Race: yield return card.race; break;
            case CardFilter.Attribute:
                if (card.attribute != CardAttribute.None) yield return card.attribute.ToString();
                break;
            case CardFilter.Level:
                if (card.level > 0 && card.type != "XYZ Monster") yield return card.level.ToString();
                break;
            case CardFilter.Rank:
                if (card.type == "XYZ Monster") yield return card.level.ToString();
                break;
            case CardFilter.Link:
                if (card.linkRating > 0) yield return card.linkRating.ToString();
                break;
            case CardFilter.Attack:
                if (card.type != "Spell Card" && card.type != "Trap Card") yield return card.atk.ToString();
                break;
            case CardFilter.Defense:
                if (card.type != "Spell Card" && card.type != "Trap Card" && card.linkRating == 0)
                    yield return card.def.ToString();
                break;
            case CardFilter.Gender:
                yield return card.eraGender;
                break;
        }
    }

    private void ApplyFilter(string value)
    {
        if (value == null) conditions.Remove(editingFilter);
        else if (editingFilter == CardFilter.Series) SetField(value);
        else conditions[editingFilter] = value;
        catalogDirty = true;
        ShowBuilder(BuilderPage.Filters);
    }
}
