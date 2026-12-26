using System.Collections.Generic;
using CardCombat;
using UnityEngine;

// Definitions of the combat with cards (Docs/Combat/Plan_CardsUnityPort.md), loaded from "CardCombat" in def files, see Data/Combat/card_*.json

[System.Serializable]
public class Index_CardCombat : I_IndexHasID, I_IndexMergeable
{
    /// <summary>Numbers. The last file that has it wins</summary>
    public CardRules rules = null;
    public List<CardDef> cards = new List<CardDef>();
    public List<CardWeapon> weapons = new List<CardWeapon>();
    public List<CardFoe> foes = new List<CardFoe>();

    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Index_CardCombat;
        if (l == null) return;
        if (l.rules != null) rules = l.rules;
        cards.AddRange(l.cards);
        weapons.AddRange(l.weapons);
        foes.AddRange(l.foes);
        library = null;
    }

    CardLibrary library = null;
    /// <summary>What the engine works with. Built once</summary>
    public CardLibrary GetLibrary()
    {
        if (library != null) return library;
        library = new CardLibrary { Rules = rules ?? new CardRules(), Cards = cards, Weapons = weapons, Foes = foes };
        library.Prepare();
        return library;
    }

    public void RegisterAllID(List<string> s)
    {
        s.Add($"Index_CardCombat : {cards.Count} cards, {weapons.Count} weapons, {foes.Count} foes");
        var lib = GetLibrary();
        var known = new HashSet<string>();
        foreach (var w in weapons)
        {
            if (!known.Add(w.ID)) Debug.LogError($"duplicate card weapon ID {w.ID}");
            CheckCards(lib, w.ID, w.Pool);
            CheckCards(lib, w.ID, w.Extra);
        }
        known.Clear();
        foreach (var f in foes)
        {
            if (!known.Add(f.ID)) Debug.LogError($"duplicate card foe ID {f.ID}");
            CheckSets(lib, f, f.Sets);
            CheckSets(lib, f, f.Close);
            CheckSets(lib, f, f.Stall);
        }
    }

    static void CheckCards(CardLibrary lib, string id, List<CardCount> l)
    {
        foreach (var c in l) if (c.Kind > 127 || lib.Card(c.Kind) == null) Debug.LogError($"card weapon {id}: unknown card [{c.Kind}]");
    }

    static void CheckSets(CardLibrary lib, CardFoe f, List<CardSet> l)
    {
        foreach (var s in l) foreach (var x in s.Parts)
        {
            char k = x.Length > 0 ? x[x.Length - 1] : CardKind.None;
            if (x == "M" || x == "B" || x == "g") continue;
            if (k > 127 || lib.Card(k) == null || lib.Card(k).Type == CardKind.None) Debug.LogError($"card foe {f.ID}, set {s.ID}: unknown step [{x}]");
        }
    }
}
