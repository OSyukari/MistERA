using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class scr_Menu_CardWorkshop : scr_Menu
{
    public scr_HoverableText heading, notice, summary;
    public scr_SelectableText exit, submit;
    public ScrollRect offers;
    public initScript_CardWorkshopRow offerTemplate;

    sealed class Command : ButtonValidator
    {
        public System.Action execute;
        public Command(scr_Menu owner) : base(owner) { }
        public void Set(System.Action command, string hint)
        {
            execute = command;
            tooltip = hint;
        }
        public override bool IsButtonValid()
        {
            state = execute != null ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return execute != null;
        }
    }

    readonly List<initScript_CardWorkshopRow> rows = new();
    CardCollection collection;
    CardWorkshop workshop;
    DeckCatalog catalog;
    DuelDecks.Draft draft;
    List<DuelDecks.Entry> library;
    int nextId, selected;
    bool busy, closing;

    static string T(string key, params object[] values)
    {
        var text = LocalizeDictionary.QueryThenParse("workshop_" + key);
        return values.Length == 0 ? text : string.Format(text, values);
    }

    public override void Initialize()
    {
        base.Initialize();
        offerTemplate.gameObject.SetActive(false);
        Register(exit);
        Register(submit);
    }

    internal void Open(CardCollection owner, CardPacks packs, DeckCatalog index, int cardId,
        DuelDecks.Draft current, System.Action refresh, List<DuelDecks.Entry> entries, bool craftMissing,
        System.Action<CardsDB.CardInfo> addMerged = null)
    {
        gameObject.SetActive(true);
        if (!initialized) Initialize();
        heading.gameObject.SetActive(true);
        notice.gameObject.SetActive(true);
        summary.gameObject.SetActive(true);
        offers.gameObject.SetActive(true);
        offers.content.gameObject.SetActive(true);
        collection = owner;
        workshop = new CardWorkshop(packs, index, owner);
        catalog = index;
        draft = current;
        library = entries;
        selected = cardId;
        insertMerge = addMerged;
        onSelfExit = () => refresh?.Invoke();
        if (craftMissing) PreviewMissing();
        else Browse();
    }

    void Register(scr_SelectableText button)
    {
        var command = new Command(this);
        button.gameObject.SetActive(true);
        button.optionID = ++nextId;
        button.Initialize(this, command);
        button.Hover.UseButtonBounds = true;
        buttonsByID.Add(button.optionID, button);
        validatorsByID.Add(button.optionID, command);
    }

    void Remove(scr_SelectableText button)
    {
        button.Hover.DismissTooltip();
        buttonsByID.Remove(button.optionID);
        validatorsByID.Remove(button.optionID);
    }

    static void Set(scr_SelectableText button, string label, System.Action command, string hint)
    {
        ((Command)button.Validator).Set(command, hint);
        button.Validate();
        button.SetText(label);
    }

    public override void Notify(int optionID)
    {
        if (busy || closing || !validatorsByID.TryGetValue(optionID, out var handler)) return;
        if (buttonsByID[optionID].isActiveAndEnabled) ((Command)handler).execute?.Invoke();
    }

    void Close()
    {
        closing = true;
        var manager = scr_System_SceneManager.current;
        if (manager == null) Destroy(gameObject);
        else manager.UnloadLastCanvasFromScene(GetType());
    }

    static void Top(ScrollRect scroll)
    {
        scroll.StopMovement();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.verticalNormalizedPosition = 1;
    }

    void Clear()
    {
        foreach (var row in rows)
        {
            if (row.craft.gameObject.activeSelf)
            {
                Remove(row.craft);
                Remove(row.decrease);
                Remove(row.increase);
                Remove(row.dismantle);
            }
            row.gameObject.SetActive(false);
            Destroy(row.gameObject);
        }
        rows.Clear();
    }

    initScript_CardWorkshopRow Row(string label, bool editable)
    {
        var row = Instantiate(offerTemplate, offers.content, false);
        rows.Add(row);
        row.gameObject.SetActive(true);
        row.details.gameObject.SetActive(true);
        row.details.SetText(label);
        row.quantity.gameObject.SetActive(editable);
        foreach (var button in new[] { row.craft, row.decrease, row.increase, row.dismantle })
        {
            if (editable) Register(button);
            else button.gameObject.SetActive(false);
        }
        return row;
    }

    string Name(int id) => DuelNames.Card(catalog.Definition(id));
    static string Source(CardWorkshop.Option item) => string.IsNullOrEmpty(item.productName)
        ? T("standard") : T("source", item.productName, item.number, item.rarity);

    void Browse(string result = null)
    {
        Clear();
        Set(exit, "X", Close, T("close"));
        heading.SetText(T("heading", selected > 0 ? Name(selected) : T("collection"), collection.Points));
        var options = selected > 0 && !MergeParents.IsMerge(selected) ? workshop.Options(selected) : null;
        MergeRows(options);
        if (options != null)
            foreach (var item in options) Printing(item);
        notice.SetText(result ?? CollectionInfo());
        var bulk = workshop.Surplus();
        summary.SetText(bulk == null ? T("none") : T("bulk", bulk.items.Sum(x => (long)x.quantity), bulk.delta));
        Set(submit, T("surplus"), bulk == null ? null : () => Preview(bulk), T("keep"));
        Top(offers);
    }

    void Printing(CardWorkshop.Option item)
    {
        var row = Row(T("printing", item.tier, item.owned, Source(item)), true);
        int quantity = 1;
        void UpdateQuantity(int n)
        {
            quantity = n;
            row.quantity.SetText(n.ToString());
            var craft = workshop.Quote(item, n, true);
            var scrap = workshop.Quote(item, n, false);
            Set(row.decrease, "-", n > 1 ? () => UpdateQuantity(n - 1) : null, T("less"));
            Set(row.increase, "+", n < int.MaxValue && (n < item.owned || item.craft > 0 && n < collection.Points / item.craft)
                ? () => UpdateQuantity(n + 1) : null, T("more"));
            Set(row.craft, item.craft == 0 ? T("premium") : T("craft", (long)n * item.craft),
                craft == null ? null : () => Preview(craft),
                T(item.craft == 0 ? "premiumHint" : craft == null ? "poor" : "craftHint"));
            Set(row.dismantle, T("scrap", (long)n * item.refund), scrap == null ? null : () => Preview(scrap),
                T(scrap == null ? "missing" : "scrapHint"));
        }
        UpdateQuantity(quantity);
    }

    void PreviewMissing(bool stale = false)
    {
        Clear();
        var plan = workshop.QuoteMissing(draft);
        long count = plan.items.Sum(x => (long)x.quantity) + plan.unavailable.Sum(x => (long)x.quantity);
        heading.SetText(T("deck", count));
        Set(exit, "X", Close, T("close"));
        long balance = collection.Points + plan.delta;
        string message = T(stale ? "stale" : count == 0 ? "complete" : "cheapest");
        if (plan.unavailable.Count > 0) message = T("blocked");
        if (balance < 0) message += " " + T("short", -balance);
        notice.SetText(message);
        summary.SetText(plan.unavailable.Count > 0 ? T("partial", -plan.delta, collection.Points) :
            balance < 0 ? T("cost", -plan.delta, collection.Points, -balance) :
            T("balance", collection.Points, plan.delta, balance));
        bool ready = workshop.CanCommit(plan);
        Set(submit, T("confirm"), ready ? () => Commit(plan) : null, ready ? T("confirmHint") : message);
        foreach (var item in plan.unavailable)
            Row(T("unavailable", Name(item.id), item.quantity), false);
        foreach (var item in plan.items)
            Row(T("deckLine", Name(item.cardId), item.tier, item.quantity, (long)item.craft * item.quantity,
                Source(item)), false);
        Top(offers);
    }

    void Preview(CardWorkshop.Plan plan)
    {
        Clear();
        bool craft = plan.delta < 0;
        heading.SetText(T(craft ? "confirmCraft" : "confirmScrap", plan.items.Sum(x => (long)x.quantity)));
        Set(exit, "X", () => Browse(), T("cancel"));
        Set(submit, T("confirm"), () => Commit(plan), T("confirmHint"));
        summary.SetText(T("balance", collection.Points, plan.delta, collection.Points + plan.delta));
        int warnings = 0;
        if (!craft)
        {
            var remaining = new Dictionary<int, int>();
            foreach (var item in plan.items)
                remaining[item.cardId] = (remaining.TryGetValue(item.cardId, out int count)
                    ? count : collection.Count(item.cardId)) - item.quantity;

            void Warn(string name, Dictionary<int,int> needed)
            {
                foreach (var pair in remaining)
                    if (needed.TryGetValue(pair.Key, out var required) && required > pair.Value)
                    {
                        Row(T("affected", name, Name(pair.Key), pair.Value, required), false);
                        warnings++;
                        break;
                    }
            }
            if (draft != null) Warn(T("current"), DeckOwnership.Required(draft, catalog));
            var registered = ShopTournament.ActiveDeck(catalog);
            if (registered != null)
                Warn(LocalizeDictionary.QueryThenParse("phone_duel_local_event") + " · " + registered.name,
                    DeckOwnership.Required(registered, catalog));
            library ??= DuelDecks.List();
            foreach (var deck in library)
                if (deck.custom && string.IsNullOrEmpty(deck.loadError))
                    Warn(deck.name, DeckOwnership.Required(deck, catalog));
        }
        notice.SetText(warnings > 0 ? T("warnings", warnings) : T("review"));
        foreach (var item in plan.items)
            Row(T("line", Name(item.cardId), item.tier, Source(item), item.quantity,
                item.owned, item.owned + (craft ? item.quantity : -item.quantity)), false);
        Top(offers);
    }

    void Commit(CardWorkshop.Plan plan)
    {
        busy = true;
        try
        {
            if (scr_System_CampaignManager.current?.Player?.CardCollection != collection) { Close(); return; }
            bool success = workshop.Commit(plan);
            if (plan.draft == null) Browse(success ? T("done", plan.delta) : T("stale"));
            else if (success) Close();
            else PreviewMissing(true);
        }
        finally { busy = false; }
    }
}
