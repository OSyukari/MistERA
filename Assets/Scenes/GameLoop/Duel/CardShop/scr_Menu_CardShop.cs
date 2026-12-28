using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using Counter = MistEra.Duels.CardShop.Counter;

public sealed class scr_Menu_CardShop : scr_Menu
{
    [Header("Counter")]
    public scr_HoverableText heading, notice, summary;
    public scr_SelectableText exit, submit;
    public scr_SelectableText packTab, singleTab, requestTab, deckTab;
    public ScrollRect offers, results;
    public initScript_CardShopOffer offerTemplate;
    public initScript_CardShopTile tileTemplate;

    [Header("Printing inspection")]
    public RectTransform inspector;
    public prefab_DuelCardView preview;
    public scr_HoverableText description;
    public Texture2D heart, star;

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

    readonly Dictionary<string, int> basket = new();
    readonly List<(initScript_CardShopOffer row, CardShop.Offer offer, CardPacks.Pool pool)> rows = new();
    readonly List<initScript_CardShopTile> tiles = new();
    readonly DuelArtwork art = new();
    int nextId, selection;
    Character_Trainable buyer, clerk;
    DeckCatalog catalog;
    CardPacks packs;
    CardShop.Stock stock;
    string venue;
    Counter counter;
    bool busy, closing, confirming;

    static string T(string key, params object[] values)
    {
        var text = LocalizeDictionary.QueryThenParse("cardshop_" + key);
        return values.Length == 0 ? text : string.Format(text, values);
    }

    public override void Initialize()
    {
        base.Initialize();
        art.SetPlaceholders(heart, star);
        offerTemplate.gameObject.SetActive(false);
        tileTemplate.gameObject.SetActive(false);
        heading.gameObject.SetActive(true);
        notice.gameObject.SetActive(true);
        summary.gameObject.SetActive(true);
        offers.gameObject.SetActive(true);
        results.gameObject.SetActive(false);
        inspector.gameObject.SetActive(false);
        Register(exit);
        Register(submit);
        Register(packTab);
        Register(singleTab);
        Register(requestTab);
        Register(deckTab);
        Set(exit, "X", Close, T("exit"));
        Set(submit, T("purchase"), null, T("choose"));
    }

    public void InitializeShop(string venue, Character_Trainable buyer, CardPacks packs, DeckCatalog catalog, Character_Trainable clerk)
    {
        gameObject.SetActive(true);
        if (!initialized) Initialize();
        this.venue = venue;
        this.buyer = buyer;
        this.clerk = clerk;
        this.packs = packs;
        this.catalog = catalog;
        closing = false;
        counter = Counter.Packs;
        Reload();
    }

    void Tabs(bool display)
    {
        void Tab(scr_SelectableText button, Counter target)
        {
            button.gameObject.SetActive(display);
            if (display) Set(button, T(target.ToString()), target == counter ? null : () =>
            {
                counter = target;
                Reload();
            }, T("browse" + target));
        }
        Tab(packTab, Counter.Packs);
        Tab(singleTab, Counter.Singles);
        Tab(requestTab, Counter.Requests);
        Tab(deckTab, Counter.Decks);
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

    void Reload(bool failed = false)
    {
        ClearTiles();
        basket.Clear();
        foreach (var (row, _, _) in rows)
        {
            Remove(row.inspect);
            Remove(row.decrease);
            Remove(row.increase);
            Remove(row.bulk);
            row.gameObject.SetActive(false);
            Destroy(row.gameObject);
        }
        rows.Clear();
        offers.gameObject.SetActive(true);
        offers.content.gameObject.SetActive(true);
        stock = CardShop.GetStock(venue, packs, catalog);
        CardShop.Prepare(stock, counter, packs, catalog.PlayablePackCard, buyer.CardCollection, new System.Random());
        foreach (var offer in stock.Offers(counter) ?? Enumerable.Empty<CardShop.Offer>())
        {
            var pool = CardShop.Contents(counter, offer, packs, catalog.PlayablePackCard);
            if (pool == null || !pool.CanOpen) continue;
            var row = Instantiate(offerTemplate, offers.content, false);
            row.gameObject.SetActive(true);
            row.details.gameObject.SetActive(true);
            row.quantity.gameObject.SetActive(true);
            Register(row.inspect);
            Register(row.decrease);
            Register(row.increase);
            Register(row.bulk);
            rows.Add((row, offer, pool));
            if (counter == Counter.Singles || counter == Counter.Requests)
            {
                var p = pool.Printings.Single();
                string label = T("single", p.Tier.id, DuelNames.Card(catalog.Definition(p.CardId)));
                string info = T("singleInfo", p.Printing.number, p.Printing.rarity, buyer.CardCollection.Count(p.CardId));
                row.details.SetText(T("singlePrice", offer.price, offer.remaining, buyer.CardCollection.Count(offer.productId)));
                Set(row.inspect, label, () => Preview(label, pool, info), info);
                continue;
            }
            var product = packs.GetProduct(offer.productId);
            var cards = pool.Printings.Select(p => p.CardId).Distinct().ToList();
            var owned = cards.Count(id => buyer.CardCollection.Count(id) > 0);
            var missing = cards.Where(id => buyer.CardCollection.Count(id) == 0)
                .Select(id => DuelNames.Card(catalog.Definition(id))).ToList();
            var infoText = counter == Counter.Decks
                ? T("deckInfo", pool.Size - pool.BonusCount, pool.BonusCount, product.deckPreset)
                : Odds(pool);
            var hint = counter == Counter.Decks ? infoText : T("packInfo", pool.Size, infoText, string.Join(", ", missing.Take(8)),
                missing.Count > 8 ? T("more", missing.Count - 8) : "");
            Set(row.inspect, product.name, () => Preview(product.name, pool, infoText), hint);
            row.details.SetText(T("details", offer.price, offer.remaining, owned, cards.Count));
        }
        ShowCounter();
        if (failed) notice.SetText(T("failed"));
        Top(offers);
    }

    static string Odds(CardPacks.Pool pool)
    {
        return string.Join("   ", pool.Chances().Select(c => T("chance", c.count, c.tier.id, c.probability * 100)));
    }

    void ShowCounter()
    {
        ClearTiles();
        Tabs(true);
        confirming = false;
        offers.gameObject.SetActive(true);
        heading.SetText(T("heading", CardShop.Funds(buyer, venue)));
        notice.SetText(T((rows.Count > 0 ? "browse" : "empty") + counter));
        Refresh();
    }

    void Change(string key, int quantity)
    {
        if (confirming) notice.SetText(T("browseRequests"));
        confirming = false;
        if (quantity > 0) basket[key] = quantity;
        else basket.Remove(key);
        Refresh();
    }

    void Refresh()
    {
        long price = 0;
        int count = 0, cards = 0;
        foreach (var (row, offer, pool) in rows)
        {
            string key = offer.productId;
            int available = offer.remaining;
            if (counter == Counter.Requests) available = System.Math.Min(available, buyer.CardCollection.Count(key));
            basket.TryGetValue(key, out int n);
            row.quantity.SetText(n.ToString());
            Set(row.decrease, T("minus"), n > 0 ? () => Change(key, n - 1) : null, T("remove"));
            Set(row.increase, T("plus"), n < available ? () => Change(key, n + 1) : null, T("add"));
            bool clear = n == available;
            row.bulk.gameObject.SetActive(counter == Counter.Packs || counter == Counter.Decks);
            Set(row.bulk, T(clear ? "clear" : "all"),
                available > 0 ? () => Change(key, clear ? 0 : available) : null, T(clear ? "reset" : "max"));
            price += (long)n * offer.price;
            cards += n * pool.Size;
            count += n;
        }
        summary.SetText(T("totals" + counter, count, cards, price));
        if (counter == Counter.Requests)
        {
            Set(submit, T(confirming ? "sell" : "review"), count == 0 ? null : confirming ? Purchase : ReviewSale,
                T(count == 0 ? "choose" : DeckOwnership.Enabled ? "reviewHint" : "saleOnly"));
            return;
        }
        bool afford = price <= CardShop.Funds(buyer, venue);
        Set(submit, T(counter == Counter.Packs ? "purchase" : "buy"), count > 0 && afford ? Purchase : null,
            T(count == 0 ? "choose" : afford ? counter == Counter.Packs ? "open" : "buyHint" : "poor"));
    }

    void ReviewSale()
    {
        if (!DeckOwnership.Enabled)
        {
            notice.SetText(T("saleOnly"));
            confirming = true;
            Refresh();
            return;
        }
        var sold = new Dictionary<int, int>();
        foreach (var (_, offer, _) in rows)
            if (basket.TryGetValue(offer.productId, out int n))
            {
                sold.TryGetValue(offer.cardId, out int previous);
                sold[offer.cardId] = n + previous;
            }
        var collection = buyer.CardCollection;
        var affected = DuelDecks.List().Where(deck => deck.custom && string.IsNullOrEmpty(deck.loadError)
            && DeckOwnership.Required(deck, catalog).Any(pair => sold.TryGetValue(pair.Key, out int n)
                && collection.Count(pair.Key) - n < pair.Value)).Select(deck => deck.name).ToList();
        var registered = ShopTournament.ActiveDeck(catalog);
        if (registered != null && DeckOwnership.Required(registered, catalog).Any(pair =>
            sold.TryGetValue(pair.Key, out int n) && collection.Count(pair.Key) - n < pair.Value))
            affected.Insert(0, LocalizeDictionary.QueryThenParse("phone_duel_local_event") + " · " + registered.name);
        notice.SetText(T("confirm", affected.Count == 0 ? T("none") : string.Join(", ", affected)));
        confirming = true;
        Refresh();
    }

    void Purchase()
    {
        busy = true;
        try
        {
            int count = basket.Values.Sum();
            if (!CardShop.Buy(venue, stock, packs, catalog, buyer, basket, clerk, out var receipt, counter))
            {
                Reload(true);
                return;
            }
            basket.Clear();
            var tiers = receipt.cards.GroupBy(c => c.pull.Tier.id).Select(g => T("tier", g.Key, g.Sum(c => c.quantity)));
            bool sale = counter == Counter.Requests;
            string title = counter == Counter.Packs ? T("opened", count, receipt.cardCount,
                receipt.cards.Count(c => c.firstCard), receipt.spirits.Count) :
                T(sale ? "sold" : "bought", receipt.cardCount, receipt.cost);
            StartGrid(title, sale ? T("balance", CardShop.Funds(buyer, venue)) :
                T("spirits", receipt.spirits.Count == 0 ? T("none") : string.Join(", ", receipt.spirits.Select(SpiritName))),
                string.Join("    ", tiers), () => Reload());
            foreach (var card in receipt.cards)
                Tile(card.pull, T("obtained", card.pull.Tier.id, card.quantity, card.firstCard ? T("new") : "",
                    card.previous, buyer.CardCollection.Count(card.pull.Printing.id)));
            Top(results);
        }
        finally { busy = false; }
    }

    static string SpiritName(string id) =>
        scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(id)?.FullName ?? id;

    void Preview(string title, CardPacks.Pool pool, string info)
    {
        StartGrid(title, info, T("printings", pool.PrintingCount, pool.Size), ShowCounter);
        foreach (var pull in pool.Printings.OrderByDescending(p => packs.Rank(p.Printing.rarity)))
            Tile(pull, T("owned", pull.Tier.id, buyer.CardCollection.Count(pull.Printing.id)), pool);
        Top(results);
    }

    void StartGrid(string title, string details, string totals, System.Action back)
    {
        offers.gameObject.SetActive(false);
        Tabs(false);
        heading.SetText(title);
        notice.SetText(details);
        summary.SetText(totals);
        Set(submit, T("back"), back, T("return"));
        results.gameObject.SetActive(true);
        results.content.gameObject.SetActive(true);
        inspector.gameObject.SetActive(true);
        preview.gameObject.SetActive(true);
        preview.Palette.gameObject.SetActive(false);
        preview.View.gameObject.SetActive(true);
        description.gameObject.SetActive(true);
        art.BeginPage();
    }

    void Tile(CardPacks.Pull pull, string caption, CardPacks.Pool pool = null)
    {
        var card = catalog.Definition(pull.CardId);
        var tile = Instantiate(tileTemplate, results.content, false);
        tile.gameObject.SetActive(true);
        tile.thumbnail.gameObject.SetActive(true);
        Register(tile.inspect);
        tiles.Add(tile);
        var label = DuelNames.Card(card);
        string odds = "";
        if (pool != null && (counter == Counter.Packs || counter == Counter.Decks))
        {
            string key = pool.RollsSpirit(pull) ? CardShop.Spirit(catalog, pull.CardId) : null;
            string spirit = key == null ? T("noSpirit") : buyer.CardCollection.HasSpirit(key)
                ? T("awake", SpiritName(key)) : T("spiritChance", SpiritName(key), pull.Tier.spiritPercent);
            odds = T("odds", pool.Chance(pull) * 100, spirit);
        }
        var details = T("card", label, pull.Printing.number, pull.Printing.rarity, odds, DuelNames.Description(card));
        string choice = pull.Printing.cardId == pull.CardId ? null : DeckCatalog.OcgArtChoice(pull.Printing.cardId);
        Set(tile.inspect, T("caption", label, caption), () => Inspect(card, details, pull.Tier.id, choice), details);
        tile.thumbnail.sprite = art.Face(card, null);
        art.RequestAsync(card, choice, (_, sprite) =>
        {
            if (tile != null) tile.thumbnail.sprite = art.Face(card, sprite);
        }, true);
        if (tiles.Count == 1) Inspect(card, details, pull.Tier.id, choice);
    }

    void Inspect(CardsDB.CardInfo card, string details, string tier, string choice)
    {
        int token = ++selection;
        description.SetText(details);
        var view = preview.View;
        view.Artwork = art;
        view.SetMode(DuelCardView.DisplayMode.Large);
        view.Fit();
        void Draw(Sprite image)
        {
            view.Bind(card, art.Face(card, image), null, null, false, false);
            view.SetInventory(false, tier);
            view.SetName(DuelNames.Card(card));
            view.SetAttributeIcon(art.Attribute(card));
        }
        Draw(null);
        art.RequestAsync(card, choice, (_, sprite) => { if (selection == token && sprite != null) Draw(sprite); });
    }

    void ClearTiles()
    {
        selection++;
        art.CancelPending();
        foreach (var tile in tiles)
        {
            Remove(tile.inspect);
            tile.gameObject.SetActive(false);
            Destroy(tile.gameObject);
        }
        tiles.Clear();
        inspector.gameObject.SetActive(false);
        results.gameObject.SetActive(false);
        art.BeginPage();
        art.Trim();
    }

    void Update()
    {
        if (tiles.Count > 0) art.PumpAsync(out _);
    }

    protected override void OnDestroy()
    {
        art.Dispose();
        base.OnDestroy();
    }
}
