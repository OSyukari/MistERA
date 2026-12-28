using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using Card = CardsDB.CardInfo;

public sealed partial class scr_Menu_CardWorkshop
{
    Action<Card> insertMerge;

    string CollectionInfo()
    {
        if (selected <= 0 || MergeParents.IsMerge(selected)) return T("choose");
        string key = CardShop.Spirit(catalog, selected);
        bool eligible = !string.IsNullOrEmpty(key);
        return T("stock", collection.Count(selected), collection.Reserved(selected),
            T(!eligible ? "noSpirit" : collection.HasSpirit(key) ? "awake" : "asleep"));
    }

    void Choice(string text, string action, System.Action select, string hint, string other = null, System.Action second = null)
    {
        var row = Row(text, true);
        row.quantity.gameObject.SetActive(false);
        row.decrease.gameObject.SetActive(false);
        row.increase.gameObject.SetActive(false);
        Set(row.craft, action, select, hint);
        row.dismantle.gameObject.SetActive(other != null);
        if (other != null) Set(row.dismantle, other, second, T("returnHint"));
    }

    void MergeRows(List<CardWorkshop.Option> options)
    {
        if (options != null && catalog.Definition(selected).type?.EndsWith("Monster", StringComparison.Ordinal) == true)
        {
            bool supported = MonsterMerge.Supported(selected);
            bool owned = options.Any(x => x.owned > 0);
            Choice(T(supported ? "mergeHint" : "notMapped"), T("merge"),
                supported && owned ? () => ChooseMaterial(selected, null, null) : null,
                T(!supported ? "notMapped" : owned ? "mergeHint" : "missing"));
        }
        if (CustomCards.TryGetInstance(selected, out var variant) && variant.merge != null)
            Choice(T("localCopy", collection.Count(selected)), T("merge"),
                () => ChooseMaterial(variant.baseCardId, null, variant), T("mergeHint"));
        foreach (var r in collection.Reservations)
        {
            Card card = null;
            try { card = catalog.Variant(r.recipe); }
            catch (Newtonsoft.Json.JsonException) { }
            bool add = card != null && insertMerge != null && draft != null && draft.CanAdd(card) &&
                draft.Count(card.id) + draft.SideCount(card.id) < collection.Count(card.id);
            string label = card == null ? T("changed", r.primary, r.secondary) : DuelNames.Card(card);
            Choice(label + " · " + r.tier, T("insert"), add ? () => { insertMerge(card); Close(); } : null,
                label + "\n" + MaterialLabel(r.primary, r.first) + "\n" + MaterialLabel(r.secondary, r.second) + "\n" + T("mergeHint"),
                T("release"), () => ConfirmRelease(r, label));
        }
    }

    void MergePage(string title, string help)
    {
        Clear();
        heading.SetText(title);
        notice.SetText(help);
        Set(exit, "X", Close, T("close"));
        Set(submit, T("backMerge"), () => Browse(), T("backMerge"));
        summary.SetText(T("mergeHint"));
    }

    string MaterialLabel(int id, string printing)
    {
        var option = workshop.Options(id).Find(o => o.printingId == printing);
        return option == null ? printing : Name(id) + " · " + option.tier + " · " + Source(option);
    }

    void ConfirmRelease(CardCollection.Reservation r, string label)
    {
        MergePage(label, T("returnHint"));
        Row(MaterialLabel(r.primary, r.first), false);
        Row(MaterialLabel(r.secondary, r.second), false);
        Set(exit, "X", () => Browse(), T("backMerge"));
        Set(submit, T("release"), () => Browse(T(collection.Release(r) ? "returned" : "stale")), T("returnHint"));
        Top(offers);
    }

    void ChooseMaterial(int id, CardWorkshop.Option first, CardInstance existing)
    {
        MergePage(Name(id), T("pickPrint"));
        foreach (var option in workshop.Options(id))
        {
            if (option.owned == 0) continue;
            Choice(T("printing", option.tier, option.owned, Source(option)), T("pick"), () =>
            {
                if (first == null && existing == null) ChoosePartner(option);
                else if (first == null) ChooseMaterial(existing.merge.secondaryId, option, existing);
                else ReviewMerge(first, option, existing, existing.uuid == pendingId);
            }, Source(option));
        }
        if (rows.Count == 0) notice.SetText(T("missing"));
        Top(offers);
    }

    Guid pendingId;
    void ChoosePartner(CardWorkshop.Option first)
    {
        var primary = catalog.Definition(first.cardId);
        MergePage(Name(first.cardId), T("partner"));
        foreach (var holding in collection.Holdings.OrderBy(x => x.Key))
        {
            if (holding.Key == primary.id || !MonsterMerge.Supported(holding.Key) || catalog.PlayablePackCard(holding.Key) == 0) continue;
            var second = catalog.Definition(holding.Key);
            if (second.type != primary.type) continue;
            bool valid = MonsterMerge.TryCreate(primary, second, out var recipe, out var reason);
            Choice(Name(second.id), T("pick"), valid ? () =>
            {
                pendingId = recipe.uuid;
                ChooseMaterial(second.id, first, recipe);
            } : null, reason ?? T("partner"));
        }
        if (rows.Count == 0) notice.SetText(T("noPartner"));
        Top(offers);
    }

    void ReviewMerge(CardWorkshop.Option first, CardWorkshop.Option second, CardInstance instance, bool editable)
    {
        var a = catalog.Definition(first.cardId);
        var b = catalog.Definition(second.cardId);
        var m = instance.merge;
        MergePage(Name(a.id) + " + " + Name(b.id), T(editable ? "toggle" : "lockedRecipe"));
        Row(first.tier + " · " + Source(first) + " + " + second.tier + " · " + Source(second), false);
        void Toggle(string label, bool on, System.Action switchValue, bool property = false)
        {
            var row = Row(label, true);
            row.quantity.gameObject.SetActive(false);
            row.decrease.gameObject.SetActive(false);
            row.increase.gameObject.SetActive(false);
            row.dismantle.gameObject.SetActive(false);
            void Draw() => Set(row.craft, property ? (on ? "B" : "A") : T(on ? "keepEffect" : "omitEffect"),
                editable ? () => { switchValue(); on = !on; Draw(); } : null, label);
            Draw();
        }
        Toggle(T("statAtk", a.atk, b.atk), m.secondaryAtk, () => m.secondaryAtk = !m.secondaryAtk, true);
        if (CardOverrides.HasDefense(a))
            Toggle(T("statDef", a.def, b.def), m.secondaryDef, () => m.secondaryDef = !m.secondaryDef, true);
        string Value(string value) => LocalizeDictionary.HasKey("deck_value_" + value)
            ? LocalizeDictionary.QueryThenParse("deck_value_" + value) : value;
        Toggle(T("race", Value(a.race), Value(b.race)), m.secondaryRace, () => m.secondaryRace = !m.secondaryRace, true);
        Toggle(T("attribute", Value(a.attribute.ToString()), Value(b.attribute.ToString())),
            m.secondaryAttribute, () => m.secondaryAttribute = !m.secondaryAttribute, true);
        void Effects(int id, bool donor)
        {
            var effects = MonsterMerge.Effects(id);
            for (int i = 0; i < effects.Length; ++i)
            {
                int bit = 1 << i;
                Toggle((donor ? "B" : "A") + (i + 1) + " · " + effects[i],
                    ((donor ? m.secondaryMask : m.primaryMask) & bit) != 0,
                    () => { if (donor) m.secondaryMask ^= bit; else m.primaryMask ^= bit; });
            }
        }
        Effects(a.id, false);
        Effects(b.id, true);
        Set(exit, "X", () => Browse(), T("backMerge"));
        Set(submit, T("merge"), () =>
        {
            try { Browse(T(collection.Reserve(catalog, instance, first, second) ? "merged" : "stale")); }
            catch (Newtonsoft.Json.JsonException ex) { Browse(ex.Message); }
        }, T("mergeHint"));
        Top(offers);
    }
}
