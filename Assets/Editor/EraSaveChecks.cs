using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Vector2 = UnityEngine.Vector2;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

public static class EraSaveChecks
{
    static UnityEngine.GameObject LoadDuelCanvas(string page)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
            "Assets/Scenes/GameLoop/Duel/" + page + ".prefab");
        Assert.IsNotNull(prefab, page);
        return prefab;
    }

    static void CheckFixedControls(UnityEngine.GameObject prefab)
    {
        string expected;
        switch (prefab.name)
        {
            case "Canvas_DeckBuilder":
                expected = "ReloadDecks ExitBuilder SaveDeck DeckInfo CopyDeck " +
                    "OpenLibraryFilters ClearLibraryFilters RuleAll RuleMaster RuleNone BanAll BanNone CloseLibraryFilters " +
                    "CloseName CloseFilters " +
                    "NewDeck " +
                    "TestHand RelatedCards " +
                    "Filters ClearSearch " +
                    "DrawAgain HandLess HandMore ProbabilityTab ComboTab MinLess MinMore MaxLess MaxMore " +
                    "ClearSignature0 ClearSignature1 ClearSignature2 " +
                    "ConfirmName " +
                    "EraAllow EraExclude " +
                    "SignatureL SignatureM SignatureR " +
                    "SwitchArtwork";
                break;
            case "Canvas_PracticeDuel":
                expected = "SelectDeck0 SelectDeck1 SelectDuelist1 FirstTurn StartDuel AlreadyActive SetupDone Back " +
                    "CustomDecks PresetDecks ReloadDecks OpenLibraryFilters ClearLibraryFilters " +
                    "RuleAll RuleMaster RuleNone BanAll BanNone EraAllow EraExclude CloseLibraryFilters";
                break;
            case "Canvas_Duel":
                expected = "OpenPhase " +
                    "HeaderConfirm HeaderOptions UndoPlacement HeaderBack Resolve Chain Response " +
                    "PickConfirm PickField PickBack PickClose " +
                    "Resume ConfirmLeave Inspect Stack CommandBack " +
                    "MatchBack DebugHistory MatchDone Leave " +
                    "Newer Older " +
                    "SwitchArtwork " +
                    "CloseCardInfo";
                break;
            default: throw new System.ArgumentException(prefab.name);
        }
        var bindings = prefab.GetComponent<DuelCanvasControls>().Controls;
        var expectedIds = expected.Split(' ').ToList();
        if (prefab.name == "Canvas_DeckBuilder")
            CheckCardFilters(prefab, expectedIds);
        CollectionAssert.AreEquivalent(expectedIds, bindings.Select(b => b.id), prefab.name);
        foreach (var binding in bindings)
        {
            Assert.IsNotNull(binding.button, binding.id);
            Assert.IsTrue(binding.button.transform.IsChildOf(prefab.transform), binding.id);
            if (prefab.name == "Canvas_DeckBuilder" || prefab.name == "Canvas_PracticeDuel")
            {
                Assert.IsTrue(binding.button.showBrackets, binding.id);
                Assert.IsFalse(binding.button.showOptionID, binding.id);
            }
        }
        var extra = prefab.GetComponentsInChildren<DuelFixedParts>(true).SelectMany(p => p.Parts).ToArray();
        var actions = new List<scr_SelectableText>();
        foreach (var part in extra)
        {
            Assert.IsNotNull(part.root, part.id);
            Assert.IsTrue(part.root.transform.IsChildOf(prefab.transform), part.id);
            if (part.root.TryGetComponent<scr_SelectableText>(out var action))
            {
                Assert.AreEqual(prefab.name == "Canvas_DeckBuilder" || part.id == "GoalClose", action.showBrackets, part.id);
                Assert.IsFalse(action.showOptionID, part.id);
                actions.Add(action);
            }
        }
        CollectionAssert.AllItemsAreUnique(extra.Select(p => p.id).ToArray());
        CollectionAssert.AllItemsAreUnique(extra.Select(p => p.root).ToArray());
        CollectionAssert.AreEquivalent(prefab.GetComponentsInChildren<scr_SelectableText>(true),
            bindings.Select(b => b.button).Concat(actions), prefab.name);
        // Transform is enumerable. Compare parent objects, not their child sequences.
        var anchors = bindings.Where(b => b.insertRowsBefore).Select(b => b.button.transform.parent.gameObject);
        CollectionAssert.AllItemsAreUnique(anchors);
    }

    static void CheckCardFilters(UnityEngine.GameObject prefab, List<string> expectedIds)
    {
        var buttons = prefab.GetComponent<DuelCanvasControls>().Controls.ToDictionary(b => b.id, b => b.button);
        var overlay = (UnityEngine.RectTransform)prefab.transform.Find("FilterOverlay");
        Assert.IsNotNull(overlay);
        var copy = prefab.transform.Find("NamePane");
        Assert.AreSame(copy, prefab.transform.GetChild(prefab.transform.childCount - 1));
        Assert.AreSame(overlay, prefab.transform.GetChild(prefab.transform.childCount - 2));
        Assert.IsTrue(overlay.GetComponent<UnityEngine.UI.Image>().raycastTarget);
        var catalogArea = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/CatalogColumn");
        var main = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/DeckColumn");
        Assert.AreEqual(Vector2.zero, overlay.anchorMin);
        Assert.AreEqual(1f, overlay.anchorMax.y);
        Assert.That(overlay.anchorMax.x, Is.InRange(main.anchorMax.x, catalogArea.anchorMin.x));
        Assert.IsNull(prefab.transform.Find("MenuPane"));
        Assert.IsNull(prefab.transform.Find("ValuesPane"));
        Assert.IsNull(prefab.transform.Find("ValuesHeader"));
        Assert.IsNull(prefab.transform.Find("FiltersHeader"));
        Assert.AreSame(overlay.Find("FilterHeader"), buttons["CloseFilters"].transform.parent);
        Assert.IsNotNull(overlay.Find("FilterHeader/FilterOverlayTitle").GetComponent<scr_HoverableText>());
        var content = overlay.Find("FilterPane/FilterContent");
        Assert.IsNotNull(content);
        Assert.IsNotNull(content.parent.GetComponent<UnityEngine.EventSystems.IScrollHandler>());
        var catalog = DuelCatalog.Current;
        var type = typeof(scr_panel_Cellphone);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static;
        var filterType = type.GetNestedType("CardFilter", System.Reflection.BindingFlags.NonPublic);
        var values = type.GetMethod("FilterValues", flags);
        void CheckInput(UnityEngine.Transform host, string name)
        {
            Assert.AreEqual(name, host.name);
            Assert.IsTrue(host.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth,
                name + " must provide its width to the input");
        }
        int next = 0;
        var sections = new[] { "Type", "Race", "SpellTrap", "Attribute", "Ability", "Level", "Rank", "Link",
            "Arrow", "Attack", "Defense", "Gender", "Series" };
        CollectionAssert.AreEquivalent(sections, System.Enum.GetNames(filterType));
        foreach (string key in sections)
        {
            string prefix = "Filter" + key;
            var heading = content.GetChild(next++);
            Assert.AreEqual(prefix + "Header", heading.name);
            Assert.AreEqual(prefix + "Title", heading.GetChild(0).name);
            Assert.IsNotNull(heading.GetChild(0).GetComponent<scr_HoverableText>());
            bool range = key == "Attack" || key == "Defense";
            bool resetOnly = range || key == "Series";
            foreach (string action in resetOnly ? new[] { "Reset" } : new[] { "All", "None", "Reset" })
            {
                string id = prefix + action;
                expectedIds.Add(id);
                Assert.AreSame(heading, buttons[id].transform.parent, id);
            }
            if (resetOnly || key == "Gender")
            {
                Assert.IsNotNull(heading.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>(), key);
                Assert.AreSame(buttons[prefix + "Reset"].transform, heading.GetChild(heading.childCount - 1));
            }
            if (range)
            {
                Assert.AreEqual(6, heading.childCount, key);
                foreach (var bound in new[] { "Lower", "Upper" })
                {
                    int index = bound == "Lower" ? 1 : 3;
                    var label = heading.GetChild(index);
                    Assert.AreEqual(prefix + bound + "Label", label.name);
                    Assert.IsNotNull(label.GetComponent<scr_HoverableText>());
                    CheckInput(heading.GetChild(index + 1), prefix + bound);
                }
                continue;
            }
            if (key == "Series")
            {
                Assert.AreEqual(5, heading.childCount, key);
                var selected = heading.GetChild(1);
                Assert.AreEqual("SeriesSelected", selected.name);
                Assert.IsNotNull(selected.GetComponent<scr_HoverableText>());
                Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, selected.GetComponent<TMPro.TMP_Text>().overflowMode);
                CheckInput(heading.GetChild(2), "FilterSeriesSearch");
                var results = heading.GetChild(3);
                Assert.AreEqual("SeriesResults", results.name);
                // The project and Unity UI both define UnityEngine.UI.ScrollRect.
                var scroll = results.GetComponent<UnityEngine.EventSystems.IScrollHandler>();
                object ScrollProperty(string property) => scroll.GetType().GetProperty(property).GetValue(scroll);
                Assert.AreEqual(true, ScrollProperty("horizontal"));
                Assert.AreEqual(false, ScrollProperty("vertical"));
                Assert.AreEqual("Clamped", ScrollProperty("movementType").ToString());
                Assert.IsNotNull(results.GetComponent<UnityEngine.UI.RectMask2D>());
                Assert.IsTrue(results.Find("SeriesHitArea").GetComponent<UnityEngine.UI.Image>().raycastTarget);
                foreach (string zone in new[] { "SeriesHitArea", "FilterSeriesOptions", "SeriesEmpty" })
                    Assert.IsNotNull(results.Find(zone).GetComponent<FieldResultScroll>(), zone);
                var strip = results.Find("FilterSeriesOptions");
                Assert.AreSame(strip, ScrollProperty("content"));
                Assert.IsNotNull(strip.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
                Assert.AreEqual(UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize,
                    strip.GetComponent<UnityEngine.UI.ContentSizeFitter>().horizontalFit);
                Assert.AreEqual(0, strip.childCount, "Series options come from the active catalog");
                var empty = results.Find("SeriesEmpty");
                Assert.IsNotNull(empty.GetComponent<scr_HoverableText>());
                continue;
            }
            var options = key == "Gender" ? heading : content.GetChild(next++);
            string optionPrefix = prefix + "Option:";
            var placed = buttons.Keys.Where(id => id.StartsWith(optionPrefix, System.StringComparison.Ordinal)).ToArray();
            if (key == "Gender")
            {
                Assert.AreEqual(3, placed.Length);
                Assert.AreEqual(7, heading.childCount);
                Assert.AreSame(buttons[prefix + "All"].transform, heading.GetChild(4));
                Assert.AreSame(buttons[prefix + "None"].transform, heading.GetChild(5));
            }
            else
            {
                Assert.AreEqual(prefix + "Options", options.name);
                Assert.IsNotNull(options.GetComponent<UnityEngine.UI.GridLayoutGroup>());
                Assert.AreEqual(placed.Length, options.childCount, key);
            }
            var filter = System.Enum.Parse(filterType, key);
            var keys = catalog.AllCards.SelectMany(card => (IEnumerable<string>)values.Invoke(null, new[] { card, filter }))
                .Where(value => !string.IsNullOrEmpty(value)).Distinct().Select(value => optionPrefix + value);
            CollectionAssert.IsSubsetOf(keys, placed, key);
            // These options must remain available even if the current catalog has no examples.
            var required = key switch
            {
                "Type" => "Normal Monster|Effect Monster|Ritual Monster|Fusion Monster|Synchro Monster|XYZ Monster|" +
                    "Link Monster|Token|Spell Card|Trap Card|Pendulum Normal Monster|Pendulum Effect Monster|" +
                    "Pendulum Effect Fusion Monster|Synchro Pendulum Effect Monster|XYZ Pendulum Effect Monster|" +
                    "Pendulum Effect Ritual Monster",
                "Race" => "Aqua|Beast|Beast-Warrior|Creator God|Cyberse|Dinosaur|Divine-Beast|Dragon|Fairy|Fiend|Fish|Illusion|Insect|Machine|Plant|Psychic|Pyro|Reptile|Rock|Sea Serpent|Spellcaster|Thunder|Warrior|Winged Beast|Wyrm|Zombie",
                "SpellTrap" => "Normal|Quick-Play|Continuous|Equip|Field|Ritual|Counter",
                "Attribute" => "DARK|EARTH|FIRE|LIGHT|WATER|WIND|DIVINE",
                "Ability" => "Tuner|SpecialOnly|Flip|Toon|Spirit|Union|Gemini|TrapMonster|Pendulum|NonEffect",
                "Level" => "1|2|3|4|5|6|7|8|9|10|11|12",
                "Rank" => "1|2|3|4|5|6|7|8|9|10|11|12|13",
                "Link" => "1|2|3|4|5|6",
                "Arrow" => "64|128|256|8|32|1|2|4",
                _ => null
            };
            if (required != null)
                CollectionAssert.IsSubsetOf(required.Split('|').Select(value => optionPrefix + value), placed, key);
            if (key == "Arrow")
            {
                var grid = options.GetComponent<UnityEngine.UI.GridLayoutGroup>();
                Assert.AreEqual(UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount, grid.constraint);
                Assert.AreEqual(8, grid.constraintCount);
                int index = 0;
                foreach (string arrow in required.Split('|'))
                    Assert.AreSame(buttons[optionPrefix + arrow].transform, options.GetChild(index++));
            }
            foreach (string id in placed)
            {
                Assert.Greater(id.Length, optionPrefix.Length);
                expectedIds.Add(id);
                Assert.AreSame(options, buttons[id].transform.parent, id);
            }
        }
        Assert.AreEqual(next, content.childCount);
        CheckFilterMatching(catalog, filterType);
    }

    static void CheckFilterMatching(DeckCatalog catalog, System.Type filterType)
    {
        var type = typeof(scr_panel_Cellphone);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static;
        var match = type.GetMethod("MatchesCardFilters", flags);
        var conditions = (System.Collections.IDictionary)System.Activator.CreateInstance(match.GetParameters()[2].ParameterType);
        void Set(string key, params string[] selected) =>
            conditions[System.Enum.Parse(filterType, key)] = new HashSet<string>(selected);
        var aluber = catalog.AllCards.Single(c => c.id == 62962630);
        var fusion = catalog.AllCards.Single(c => c.id == 44362883);
        bool Matches(CardsDB.CardInfo card) => (bool)match.Invoke(null, new object[] { card, catalog, conditions });
        var rangeChoices = type.GetMethod("RangeChoices", flags);
        string[] stats = { "0", "100", "900", "1700", "1800", "1900" };
        HashSet<string> Range(string lower, string upper) =>
            (HashSet<string>)rangeChoices.Invoke(null, new object[] { stats, lower, upper });
        Assert.IsNull(Range("", ""));
        CollectionAssert.AreEquivalent(new[] { "0", "100", "900" }, Range("", "900"));
        CollectionAssert.AreEquivalent(new[] { "1800", "1900" }, Range("1800", ""));
        CollectionAssert.AreEquivalent(new[] { "900", "1700", "1800" }, Range("900", "1800"));
        CollectionAssert.AreEquivalent(new[] { "0" }, Range("0", "0"));
        Assert.IsEmpty(Range("1800", "900"));
        var toggle = type.GetMethod("ToggleChoice", flags);
        HashSet<string> Toggle(string key, HashSet<string> current, string value) =>
            (HashSet<string>)toggle.Invoke(null, new[] { System.Enum.Parse(filterType, key), current, value });
        var types = Toggle("Type", null, "Effect Monster");
        CollectionAssert.AreEquivalent(new[] { "Effect Monster", "Spell Card" }, Toggle("Type", types, "Spell Card"));
        Assert.IsTrue(Matches(aluber));
        Set("Type");
        Assert.IsFalse(Matches(aluber), "None excludes even a card with a value in this category");
        Set("Type", "Spell Card", "Effect Monster");
        Assert.IsTrue(Matches(aluber));
        Assert.IsTrue(Matches(fusion));
        Set("Attribute", "DARK", "LIGHT");
        Assert.IsTrue(Matches(aluber));
        Assert.IsFalse(Matches(fusion), "Different categories are combined with AND");
        Set("Attack", Range("0", "1700").ToArray());
        Assert.IsFalse(Matches(aluber));
        Set("Attack", Range("1700", "1800").ToArray());
        Set("Defense", Range("0", "0").ToArray());
        Assert.IsTrue(Matches(aluber));
        Set("Defense", Range("1800", "900").ToArray());
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        Set("SpellTrap", "Normal");
        Assert.IsTrue(Matches(fusion));
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        Set("Race", "Normal");
        Assert.IsFalse(Matches(fusion), "Spell properties do not count as monster races");
        Set("Race", "Fairy");
        Assert.IsTrue(Matches(aluber));
        conditions.Clear();
        var link = new CardsDB.CardInfo { type = "Link Monster", linkRating = 2, linkMarkers = 5 };
        Set("Arrow", "1", "4");
        Assert.IsTrue(Matches(link));
        Set("Arrow", "1", "2");
        Assert.IsFalse(Matches(link), "All selected link directions are required");
        Set("Arrow", "2");
        Assert.IsFalse(Matches(link));
        Set("Arrow", "4");
        Assert.IsTrue(Matches(link));
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        var tuner = new CardsDB.CardInfo { type = "Effect Monster", tuner = true };
        Set("Ability", "Tuner");
        Assert.IsTrue(Matches(tuner));
        Set("Ability", "SpecialOnly");
        Assert.IsFalse(Matches(tuner));
        tuner.specialOnly = true;
        Assert.IsTrue(Matches(tuner));
        foreach (string trait in new[] { "Flip", "Toon", "Spirit", "Union", "Gemini", "Trap Monster" })
        {
            Set("Ability", trait.Replace(" ", ""));
            Assert.IsTrue(Matches(new CardsDB.CardInfo { type = "Effect Monster", typeline = new List<string> { trait } }), trait);
        }
        Set("Ability", "Toon");
        Assert.IsTrue(Matches(catalog.AllCards.Single(c => c.id == 21296502)), "Toon Dark Magician");
        Assert.IsFalse(Matches(catalog.AllCards.Single(c => c.id == 15259703)), "Toon World is a spell");
        Set("Ability", "NonEffect");
        Assert.IsTrue(Matches(new CardsDB.CardInfo { type = "Normal Monster" }));
        Assert.IsFalse(Matches(fusion));
        var pendulum = new CardsDB.CardInfo { type = "XYZ Pendulum Effect Monster", level = 13 };
        Set("Ability", "Pendulum");
        Set("Rank", "13");
        Assert.IsTrue(Matches(pendulum));
        Set("Level", "13");
        Assert.IsFalse(Matches(pendulum));
        conditions.Clear();
        var field = Toggle("Series", null, "Despia");
        CollectionAssert.AreEquivalent(new[] { "Despia" }, field);
        field = Toggle("Series", field, "Branded");
        CollectionAssert.AreEquivalent(new[] { "Branded" }, field);
        Set("Series", field.ToArray());
        Assert.IsTrue(Matches(aluber), "Field references match alongside members");
        Assert.IsTrue(Matches(fusion));
        Assert.IsNull(Toggle("Series", field, "Branded"));
        conditions.Clear();
        Assert.IsTrue(Matches(fusion));
        var query = type.GetMethod("MatchesFieldQuery", flags);
        bool Search(string text) => (bool)query.Invoke(null, new object[] { text, "烙印融合", "Branded Fusion" });
        Assert.IsTrue(Search(" "));
        Assert.IsTrue(Search(" 印融 "));
        Assert.IsTrue(Search(" ANded fU "));
        Assert.IsFalse(Search("Despia"));
    }

    static void CheckLibraryFilters(scr_panel_Cellphone phone)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = phone.GetType();
        var catalog = DuelCatalog.Current;
        bool Matches(DuelDecks.Ruleset rule, string ban, bool custom, int cardId = 0)
        {
            var draft = new DuelDecks.Draft { Name = "Example", Ruleset = rule, Banlist = ban };
            if (cardId != 0) Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == cardId)));
            var entry = System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
                new object[] { "Example", custom, draft.Json(), draft, null }, null);
            return (bool)type.GetMethod("MatchesLibraryDeck", flags).Invoke(phone, new[] { entry });
        }
        var master = DuelDecks.Ruleset.MasterRule;
        var free = DuelDecks.Ruleset.NoRules;
        const int eraMain = 79695, eraExtra = 59645, ordinary = 62962630, genderOnly = 15005145;
        var sample = new DuelDecks.Draft { Ruleset = free, Banlist = "Example" };
        var ordinaryCard = catalog.AllCards.Single(c => c.id == ordinary);
        var fillers = DuelDeckChecks.DistinctMain(catalog, ordinaryCard).Take(14).ToArray();
        for (int i = 1; i <= 40; i++)
        {
            Assert.IsTrue(sample.Add(fillers[(i - 1) / 3]));
            if (i != 1 && i != 29 && i != 30) continue;
            var entry = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
                new object[] { "Boundary", true, sample.Json(), sample, null }, null);
            Assert.AreEqual(i >= 30, entry.Playable(free, "Example"));
            Assert.IsFalse(entry.Playable(master, "Example"));
        }
        sample.Ruleset = master;
        var configDeck = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
            new object[] { "Config", true, sample.Json(), sample, null }, null);
        Assert.IsTrue(configDeck.Playable(master, "Example"));
        Assert.IsFalse(configDeck.Playable(free, "None"));
        Assert.IsTrue(configDeck.Playable(free, "example"));
        var active = catalog.FromJson(configDeck.MatchJson(free));
        Assert.AreEqual(40, active.data.Sum(c => c.copies));
        Assert.AreEqual(3, active.data.Single(c => c.id == ordinary).copies);
        Assert.AreEqual(master, configDeck.ruleset);
        var legacy = JObject.Parse(sample.Json());
        legacy["side"] = new JArray(new JObject { ["id"] = ordinary, ["copies"] = 1 });
        var invalid = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
            new object[] { "Legacy", true, legacy.ToString(), catalog.Preview(legacy.ToString()), null }, null);
        foreach (var rule in new[] { master, free })
        {
            Assert.AreEqual(DuelDecks.DeckIssue.Copies, invalid.IssueFor(rule));
            Assert.IsFalse(invalid.Playable(rule, "Example"));
        }
        Assert.IsTrue(Matches(master, "None", true, eraMain));
        Assert.IsTrue(Matches(free, "Example", false, eraExtra));
        type.GetField("excludeEra", flags).SetValue(phone, true);
        Assert.IsFalse(Matches(master, "None", true, eraMain));
        Assert.IsFalse(Matches(free, "Example", false, eraExtra));
        // Ordinary OCG cards carrying eraGender metadata alone are not E.R.A cards.
        Assert.IsTrue(Matches(master, "None", false, genderOnly));
        Assert.IsTrue(Matches(master, "None", false, ordinary));
        Assert.IsTrue(Matches(master, "None", true));
        Assert.IsTrue(Matches(free, "Example", false));
        type.GetField("libraryRule", flags).SetValue(phone, free);
        Assert.IsFalse(Matches(master, "Example", false));
        type.GetField("libraryBan", flags).SetValue(phone, "example");
        Assert.IsFalse(Matches(free, "Example", true, eraMain));
        Assert.IsTrue(Matches(free, "Example", true, ordinary));
        Assert.IsTrue(Matches(free, "Example", false));
        Assert.IsTrue(Matches(free, "Example", true));
        Assert.IsFalse(Matches(master, "Example", true));
        Assert.IsFalse(Matches(free, "None", false));
        type.GetField("libraryBan", flags).SetValue(phone, "None");
        Assert.IsTrue(Matches(free, "", true));
        Assert.IsFalse(Matches(free, "Example", true));
        type.GetMethod("ResetLibraryFilters", flags).Invoke(phone, null);
        Assert.IsTrue(Matches(master, "None", false, eraExtra));
        Assert.IsTrue(Matches(master, "Example", false));
    }

    static void CheckDeckInfoControls(UnityEngine.Transform menu, DuelCanvasControls controls)
    {
        int prior = -1;
        foreach (var key in new[] { "RulesetDropdown", "BanlistDropdown" })
        {
            var row = menu.Find(key);
            Assert.IsNotNull(row, key);
            Assert.Greater(row.GetSiblingIndex(), prior, key);
            prior = row.GetSiblingIndex();
            var dropdown = row.GetComponent<TMPro.TMP_Dropdown>();
            var style = row.GetComponent<scr_dropdown>();
            Assert.IsNotNull(dropdown, key);
            Assert.IsNotNull(style, key);
            Assert.IsTrue(style.enabled && (style.dropdown == null || style.dropdown == dropdown), key);
            Assert.IsNotNull(dropdown.captionText, key);
            Assert.IsNotNull(dropdown.template, key);
            Assert.IsFalse(dropdown.template.gameObject.activeSelf, key);
            Assert.IsNotNull(dropdown.itemText, key);
            Assert.IsTrue(dropdown.itemText.transform.IsChildOf(dropdown.template), key);
            Assert.IsNotNull(dropdown.itemText.GetComponentInParent<UnityEngine.UI.Toggle>(true), key);
        }
        var names = menu.Find("SignatureNames");
        Assert.IsNotNull(names);
        Assert.Greater(names.GetSiblingIndex(), prior);
        Assert.IsTrue(names.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childControlWidth);
        Assert.AreEqual(DuelDecks.MaxSignatures, names.childCount);
        for (int i = 0; i < names.childCount; i++)
        {
            var slot = names.GetChild(i);
            Assert.AreEqual("SignatureSlot" + i, slot.name);
            var layout = slot.GetComponent<UnityEngine.UI.LayoutElement>();
            Assert.AreEqual(0f, layout.preferredWidth);
            Assert.AreEqual(1f, layout.flexibleWidth);
            var label = slot.Find("SignatureName" + i);
            Assert.AreSame(slot.GetChild(0), label);
            Assert.IsNotNull(label.GetComponent<scr_HoverableText>());
            Assert.IsNull(label.GetComponent<scr_SelectableText>());
            var text = label.GetComponent<TMPro.TMP_Text>();
            Assert.IsTrue(text.raycastTarget);
            Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, text.overflowMode);
            Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, text.textWrappingMode);
            Assert.AreSame(slot.GetChild(1), controls["ClearSignature" + i].transform);
        }
    }

    static void CheckBuilderHandAndSearch(DuelCanvasControls controls,
        System.Collections.Generic.Dictionary<string, UnityEngine.Transform> zones)
    {
        UnityEngine.RectTransform Rect(string key) => (UnityEngine.RectTransform)zones[key];
        void CheckRow(string row, params string[] cells)
        {
            Assert.IsNotNull(zones[row].GetComponent<UnityEngine.UI.HorizontalLayoutGroup>(), row);
            Assert.AreEqual(cells.Length, zones[row].childCount, row);
            for (int i = 0; i < cells.Length; i++)
            {
                var child = zones[row].GetChild(i);
                if (zones.TryGetValue(cells[i], out var label))
                {
                    Assert.AreSame(label, child);
                    Assert.IsNotNull(label.GetComponent<scr_HoverableText>(), cells[i]);
                }
                else Assert.AreSame(controls[cells[i]].transform, child, cells[i]);
            }
        }

        Assert.AreSame(zones["HandHeader"], zones["HandHeaderTitle"].parent);
        Assert.AreSame(zones["CalculatorColumn"], zones["CalculatorTabs"].parent);
        Assert.AreSame(zones["CalculatorColumn"], zones["ComboCalculator"].parent);
        Assert.AreEqual(2, zones["CalcHeader"].childCount);
        Assert.AreSame(controls.Part("CalcTitle").transform, zones["CalcHeader"].GetChild(0));
        Assert.AreSame(controls["CalcAction"].transform, zones["CalcHeader"].GetChild(1));
        Assert.AreSame(zones["HandTools"], controls["DrawAgain"].transform.parent);
        CheckRow("CalculatorTabs", "ProbabilityTab", "ComboTab");
        foreach (var id in new[] { "ProbabilityTab", "ComboTab" })
        {
            Assert.IsTrue(controls[id].isButtonToggle, id);
            Assert.IsTrue(controls[id].useDisabledColorWhenUntoggled, id);
        }
        Assert.AreSame(zones["HandColumn"], zones["HandSizeRow"].parent);
        Assert.AreEqual(Rect("HandTitle").anchorMin.y, Rect("HandTools").anchorMin.y);
        Assert.LessOrEqual(Rect("HandTitle").anchorMax.x, Rect("HandSizeRow").anchorMin.x);
        Assert.LessOrEqual(Rect("HandSizeRow").anchorMax.x, Rect("HandTools").anchorMin.x);
        Assert.IsNull(zones["SamplePane"].GetComponent<UnityEngine.EventSystems.IScrollHandler>());
        Assert.IsNull(zones["SamplePane"].GetComponent<UnityEngine.UI.RectMask2D>());
        Assert.IsNull(zones["SamplePane"].GetComponent<UnityEngine.UI.Mask>());
        Assert.IsNull(zones["Sample"].GetComponent<UnityEngine.UI.ContentSizeFitter>());
        Assert.AreEqual(Vector2.zero, Rect("Sample").anchorMin);
        Assert.AreEqual(Vector2.one, Rect("Sample").anchorMax);
        CheckOpeningHand(Rect("Sample"));
        foreach (string prefix in new[] { "", "Preview" })
        {
            var main = Rect(prefix + "Main");
            CheckDeckRows(main, 10, 1);
            CheckDeckRows(main, 10, 10, 10, 9);
            CheckDeckRows(main, 10, 10, 10, 10);
            CheckDeckRows(main, 11, 10, 10, 10);
            CheckDeckRows(main, 13, 13, 12, 12);
            CheckDeckRows(main, 15, 15, 15, 15);
            CheckDeckRows(main, 13, 12, 12, 12, 12);
            CheckDeckRows(main, 15, 15, 15, 15, 15);
            CheckDeckRows(main, 13, 13, 13, 13, 12, 12);
            CheckDeckRows(main, Enumerable.Repeat(15, 20).ToArray());
            CheckDeckRows(Rect(prefix + "Extra"), 16);
            CheckDeckRows(Rect(prefix + "Side"), 16);
        }
        Assert.LessOrEqual(Rect("SamplePane").anchorMax.y, Rect("HandTitle").anchorMin.y);
        Assert.LessOrEqual(Rect("HandResultsPane").anchorMax.y, Rect("SamplePane").anchorMin.y);
        Assert.LessOrEqual(Rect("HandColumn").anchorMax.x, Rect("CalculatorColumn").anchorMin.x);
        foreach (string key in new[] { "HandResults", "HandCalculator" })
        {
            var pane = zones[key + "Pane"];
            Assert.AreSame(zones[key == "HandResults" ? "HandColumn" : "CalculatorColumn"], pane.parent);
            Assert.AreSame(pane, zones[key].parent);
            Assert.IsNotNull(pane.GetComponent<UnityEngine.EventSystems.IScrollHandler>());
            Assert.AreEqual(UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize,
                zones[key].GetComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit);
        }
        foreach (string key in new[] { "HandResults", "HandCalculator", "CategoriesList", "CategoryControls", "CategoryCards" })
            Assert.IsNotNull(zones[key].GetComponent<UnityEngine.UI.VerticalLayoutGroup>(), key);
        foreach (string key in new[] { "CategoriesList", "CategoryControls" })
            Assert.AreSame(zones["HandCalculator"], zones[key].parent, key);
        foreach (string key in new[] { "CategoryName", "RequirementsRow", "CategoryCards" })
            Assert.AreSame(zones["CategoryControls"], zones[key].parent, key);
        Assert.IsNotNull(zones["CategoryName"].GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        CheckRow("HandSizeRow", "HandLess", "HandCount", "HandMore");
        CheckRow("RequirementsRow", "MinLess", "MinMore", "RequirementsText", "MaxLess", "MaxMore");

        CheckRow("Search", "SearchTitle", "Filters", "ClearSearch");
        Assert.IsNotNull(zones["SearchLabel"].GetComponent<scr_HoverableText>());
        Assert.LessOrEqual(Rect("SearchLabel").anchorMax.x, Rect("SearchBar").anchorMin.x);
        Assert.AreEqual(Rect("SearchLabel").anchorMin.y, Rect("SearchBar").anchorMin.y);
        Assert.LessOrEqual(Rect("SearchBar").anchorMax.y, Rect("Search").anchorMin.y);
        var area = Rect("CatalogArea");
        Assert.LessOrEqual(area.anchorMax.y, Rect("SearchBar").anchorMin.y);
        Assert.IsFalse(area.GetComponent<UnityEngine.UI.VerticalLayoutGroup>().childForceExpandHeight);
        Assert.AreSame(zones["CatalogPane"], area.GetChild(0));
        Assert.AreEqual(1, area.childCount);
        Assert.IsFalse(zones.ContainsKey("CatalogFooter"));
        Assert.Greater(zones["CatalogPane"].GetComponent<UnityEngine.UI.LayoutElement>().flexibleHeight, 0f);
        var grid = zones["Catalog"].GetComponent<UnityEngine.UI.GridLayoutGroup>();
        float width = controls.GetComponent<UnityEngine.UI.CanvasScaler>().referenceResolution.x *
            (Rect("CatalogColumn").anchorMax.x - Rect("CatalogColumn").anchorMin.x) *
            (area.anchorMax.x - area.anchorMin.x);
        Assert.AreEqual(7, UnityEngine.Mathf.FloorToInt((width - grid.padding.horizontal + grid.spacing.x) /
            (grid.cellSize.x + grid.spacing.x)), "Card search columns at reference resolution");
    }

    static void CheckDeckRows(UnityEngine.RectTransform source, params int[] lengths)
    {
        var pane = UnityEngine.Object.Instantiate(source);
        try
        {
            bool main = source.name.EndsWith("Main");
            int count = lengths.Sum();
            pane.gameObject.SetActive(true);
            pane.sizeDelta = new Vector2(640, main ? 512 : 128);
            var layout = pane.GetComponent<OpeningHandLayout>();
            Assert.IsNotNull(layout);
            for (int i = 0; i < count; i++)
                new UnityEngine.GameObject("Deck card", typeof(UnityEngine.RectTransform)).transform.SetParent(pane, false);
            var face = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DuelCardView")
                .GetComponentInChildren<DuelCardView>(true);
            var firstFace = UnityEngine.Object.Instantiate(face, pane.GetChild(0), false);
            var lastFace = UnityEngine.Object.Instantiate(face, pane.GetChild(count - 1), false);
            layout.CalculateLayoutInputHorizontal();
            layout.SetLayoutHorizontal();
            layout.SetLayoutVertical();
            foreach (string part in new[] { "Face/SmallHeader", "Face/SmallHeader/AttributeBadge" })
            {
                var template = (UnityEngine.RectTransform)face.transform.Find(part);
                foreach (var instance in new[] { firstFace, lastFace })
                {
                    var rect = (UnityEngine.RectTransform)instance.transform.Find(part);
                    Assert.AreEqual(template.anchorMax, rect.anchorMax, part);
                    Assert.AreEqual(template.anchorMin, rect.anchorMin, part);
                    Assert.AreEqual(template.anchoredPosition, rect.anchoredPosition, part);
                }
            }
            float height = (pane.rect.height - layout.padding.vertical) / (main ? System.Math.Max(4, lengths.Length) : 1);
            int index = 0;
            for (int row = 0; row < lengths.Length; row++)
            {
                int slots = main ? System.Math.Max(10, lengths[row]) : lengths[row];
                float last = 0;
                for (int col = 0; col < lengths[row]; col++)
                {
                    var card = (UnityEngine.RectTransform)pane.GetChild(index++);
                    float left = card.anchoredPosition.x - card.rect.width * card.pivot.x;
                    float top = -card.anchoredPosition.y - card.rect.height * (1 - card.pivot.y);
                    Assert.AreEqual(height, card.rect.height, 0.01f);
                    Assert.AreEqual(layout.padding.top + row * height, top, 0.01f, source.name + " " + count);
                    Assert.GreaterOrEqual(left, 0f);
                    Assert.LessOrEqual(left + card.rect.width, pane.rect.width + 0.01f);
                    if (main)
                    {
                        float span = pane.rect.width - layout.padding.horizontal - card.rect.width;
                        Assert.AreEqual(layout.padding.left + col * span / (slots - 1), left, 0.01f);
                    }
                    if (col > 0)
                    {
                        Assert.Greater(left, last);
                        if (!main || slots > 10 && lengths.Length <= 6) Assert.Less(left - last, card.rect.width);
                    }
                    last = left;
                }
            }
            if (count > 1)
            {
                var first = (UnityEngine.RectTransform)pane.GetChild(0);
                var next = (UnityEngine.RectTransform)pane.GetChild(1);
                Vector2 a = first.anchoredPosition, b = next.anchoredPosition;
                bool overlapping = b.y == a.y && b.x - a.x < first.rect.width;
                var neighbor = layout.Reveal(first);
                Assert.AreSame(overlapping ? next : null, neighbor);
                Assert.AreEqual(overlapping ? count - 1 : 0, first.GetSiblingIndex());
                layout.CalculateLayoutInputHorizontal();
                layout.SetLayoutHorizontal();
                layout.SetLayoutVertical();
                Assert.AreEqual(a, first.anchoredPosition);
                Assert.AreEqual(b, next.anchoredPosition);
                layout.Restore(first);
                Assert.AreSame(first, pane.GetChild(0));
                Assert.AreSame(next, pane.GetChild(1));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(pane.gameObject); }
    }

    static void CheckOpeningHand(UnityEngine.RectTransform source)
    {
        var sample = UnityEngine.Object.Instantiate(source);
        try
        {
            var layout = sample.GetComponent<OpeningHandLayout>();
            Assert.IsNotNull(layout);
            sample.gameObject.SetActive(true);
            sample.sizeDelta = new Vector2(800, 240);
            float width = 0;
            foreach (int count in new[] { 1, 5, 60 })
            {
                while (sample.childCount < count)
                    new UnityEngine.GameObject("Hand card", typeof(UnityEngine.RectTransform)).transform.SetParent(sample, false);
                layout.CalculateLayoutInputHorizontal();
                layout.SetLayoutHorizontal();
                layout.SetLayoutVertical();
                var first = (UnityEngine.RectTransform)sample.GetChild(0);
                if (count == 1) width = first.rect.width;
                Assert.Greater(width, 0f);
                float last = 0;
                foreach (UnityEngine.RectTransform card in sample)
                {
                    Assert.AreEqual(width, card.rect.width, 0.01f);
                    Assert.AreEqual(first.rect.height, card.rect.height, 0.01f);
                    float left = card.anchoredPosition.x - card.rect.width * card.pivot.x;
                    Assert.GreaterOrEqual(left, 0f);
                    Assert.LessOrEqual(left + width, sample.rect.width);
                    if (card != first)
                    {
                        Assert.Greater(left, last);
                        Assert.Less(left, last + width, "Each card must overlap its left neighbor.");
                    }
                    last = left;
                }
            }
            var target = (UnityEngine.RectTransform)sample.GetChild(0);
            var hit = target.anchoredPosition;
            var art = (UnityEngine.RectTransform)new UnityEngine.GameObject("Art", typeof(UnityEngine.RectTransform)).transform;
            art.SetParent(target, false);
            var next = sample.GetChild(1);
            Assert.AreSame(next, layout.Reveal(target));
            Assert.AreSame(target, sample.GetChild(sample.childCount - 1));
            layout.CalculateLayoutInputHorizontal();
            layout.SetLayoutHorizontal();
            layout.SetLayoutVertical();
            Assert.AreEqual(Vector2.zero, art.anchoredPosition);
            Assert.AreEqual(hit, target.anchoredPosition);
            layout.Restore(target);
            Assert.AreSame(target, sample.GetChild(0));
            Assert.AreSame(next, sample.GetChild(1));
            Assert.AreEqual(Vector2.zero, art.anchoredPosition);
        }
        finally { UnityEngine.Object.DestroyImmediate(sample.gameObject); }
    }

    internal static void CheckBuilderPages()
    {
        var builder = LoadDuelCanvas("Canvas_DeckBuilder");
        CheckPreviewText(builder);
        foreach (string name in new[] { "DeckButton", "CardButton", "CardText", "DeckHeading", "DeckEntry",
            "ComboCalculator", "ComboResult", "ComboOperation", "DuelGoals", "CardTile", "DuelBoardTile", "DuelCardView" })
            CheckPreviewText(UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/" + name));
        CheckFixedControls(builder);
        CheckFixedControls(LoadDuelCanvas("Canvas_Duel"));
        CheckBuilderPages(builder);
    }

    static void CheckPreviewText(UnityEngine.GameObject prefab)
    {
        Assert.IsNotNull(prefab);
        var missing = new List<string>();
        var labels = prefab.GetComponentsInChildren<TMPro.TMP_Text>(true);
        Assert.IsNotEmpty(labels, prefab.name);
        foreach (var label in labels)
        {
            string caption = new UnityEditor.SerializedObject(label).FindProperty("m_text").stringValue ?? "";
            var plain = System.Text.RegularExpressions.Regex.Replace(caption, "<[^>]*>", "");
            if (!plain.Any(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') ||
                plain == "Enter text..." || plain == "Option A" || plain == "link here" ||
                plain.Contains("Party Name") || plain.Contains("%%") || plain.StartsWith("deck_builder_"))
                missing.Add(UnityEditor.AnimationUtility.CalculateTransformPath(label.transform, prefab.transform) +
                    " [" + caption + "]");
        }
        foreach (var input in prefab.GetComponentsInChildren<TMPro.TMP_InputField>(true))
            Assert.IsTrue(string.IsNullOrEmpty(input.text), input.name + " must not contain preview data");
        foreach (var hover in prefab.GetComponentsInChildren<scr_HoverableText>(true))
            Assert.IsNotNull(hover.GetComponent<TMPro.TMP_Text>(), hover.name);
        foreach (var button in prefab.GetComponentsInChildren<scr_SelectableText>(true))
            Assert.IsNotNull(button.GetComponent<TMPro.TMP_Text>(), button.name);
        Assert.IsEmpty(missing, prefab.name + " needs English preview text on " + string.Join(", ", missing));
    }

    static void CheckBuilderPages(UnityEngine.GameObject prefab)
    {
        var entry = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DeckEntry");
        var heading = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DeckHeading");
        Assert.IsNotNull(entry.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(heading.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        var title = heading.transform.Find("Title");
        Assert.IsNotNull(title.GetComponent<scr_HoverableText>());
        Assert.Greater(title.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth, 0f);
        foreach (var control in new[] { entry.transform.Find("Select"), entry.transform.Find("Edit"),
            entry.transform.Find("Delete"), heading.transform.Find("New"),
            UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DeckButton").transform })
        {
            var button = control.GetComponent<scr_SelectableText>();
            Assert.IsTrue(button.showBrackets, control.name);
            Assert.IsFalse(button.showOptionID, control.name);
        }
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = typeof(scr_panel_Cellphone);
        var root = UnityEngine.Object.Instantiate(prefab);
        try
        {
            root.SetActive(false);
            var phone = root.AddComponent<scr_panel_Cellphone>();
            var zones = (System.Collections.Generic.Dictionary<string, UnityEngine.Transform>)
                type.GetField("cardZones", flags).GetValue(phone);
            var controls = root.GetComponent<DuelCanvasControls>();
            var newDeck = controls.Controls.Single(b => b.id == "NewDeck").button;
            newDeck.name = "LibraryHeader";
            controls.Initialize();
            controls.IndexZones(zones);
            type.GetField("canvasControls", flags).SetValue(phone, controls);
            type.GetField("liveBuilder", flags).SetValue(phone, true);
            Assert.AreSame(root.transform.Find("NamePane"), zones["NamePane"]);
            foreach (var panel in root.GetComponentsInChildren<DuelFixedParts>(true))
                foreach (var part in panel.Parts) Assert.IsFalse(part.root.activeSelf, part.id);
            var visible = ("LibraryPage LibraryHeader Sidebar LibraryDetailsPane Signatures BuilderExit " +
                "LibraryColumn PreviewColumn DeckColumn CatalogColumn HandColumn CalculatorColumn NameDialog " +
                "LibraryRules LibraryBans LibraryBanPane LibraryBanChoices LibraryEra LibraryFilterSummary " +
                "LibraryRuleLabel LibraryBanLabel LibraryEraLabel InfoMenu CategoriesList CategoryCards " +
                "SearchBar CatalogArea CatalogPane HandResultsPane HandResults HandSizeRow HandTools GoalTools GoalActions").Split(' ');
            var hidden = ("DeckHeader HandHeader EditorPage TestHandPage NamePane CardInfo " +
                "BuilderDisplay BuilderSwitch BuilderDetailsPane BuilderDetails CardSignature SignatureTitle " +
                "HandCalculatorPane CategoryControls ComboCalculator HandPool FilterOverlay LibraryFilterOverlay InfoPane").Split(' ');
            var dropdowns = root.GetComponentsInChildren<TMPro.TMP_Dropdown>(true);
            var palettes = new[] { "SignatureLeft", "SignatureMiddle", "SignatureRight" }
                .Select(key => zones[key].GetComponentInChildren<DuelCardView>(true).transform.parent.Find("Palette"))
                .ToArray();
            foreach (bool initial in new[] { true, false })
            {
                foreach (var palette in palettes) palette.gameObject.SetActive(initial);
                foreach (var dropdown in dropdowns) dropdown.template.gameObject.SetActive(initial);
                foreach (string key in visible.Concat(hidden)) zones[key].gameObject.SetActive(initial);
                controls.PrepareBuilderLayout();
                foreach (var palette in palettes) Assert.IsFalse(palette.gameObject.activeSelf, "Palette obscures signature card");
                foreach (var dropdown in dropdowns) Assert.IsFalse(dropdown.template.gameObject.activeSelf, dropdown.name);
                type.GetMethod("SelectBuilderPage", flags).Invoke(phone, null);
                foreach (string key in visible) Assert.IsTrue(zones[key].gameObject.activeSelf, key);
                foreach (string key in hidden) Assert.IsFalse(zones[key].gameObject.activeSelf, key);
            }
            foreach (string key in ("UndoEdit AddCopy RemoveCopy HandClear HandAddAny AddCategory RemoveCategory " +
                "CalcAction SelectGoal CalcPreset CalcLearn CalcTurn GoalNone GoalNew GoalDelete GoalClose " +
                "GoalOwn GoalOpponent GoalAttached GoalAsMonster GoalAnyHost GoalChooseHost GoalAny GoalFaceUp GoalFaceDown " +
                "GoalAttack GoalDefense GoalCancel GoalModifyLess GoalModifyMore GoalRemove GoalApply GoalClear GoalClearPlacements " +
                "GoalCopy GoalPrevious GoalNext GoalDuplicateBoard GoalRemoveBoard GoalMirrorBoard GoalUnlimited " +
                "GoalFive GoalSummonsLess GoalSummonsMore").Split(' '))
                Assert.AreSame(controls.Part(key), controls[key].gameObject, key);
            foreach (string key in "DeckNameInput DeckCommentInput CategoryNameInput HandPickerInput".Split(' '))
                Assert.IsNotNull(controls.Part(key).GetComponent<scr_menu_inputField>().inputField, key);
            foreach (string key in "SearchBar FilterSeriesSearch FilterAttackLower FilterAttackUpper FilterDefenseLower FilterDefenseUpper".Split(' '))
                Assert.IsNotNull(controls.Part(key + "Input").GetComponent<scr_inputFieldLink>().self_inputfield, key);
            Assert.IsNotNull(controls.Part("GoalNameInput").GetComponent<TMPro.TMP_InputField>());
            Assert.IsNotNull(controls.Part("OpeningPreset").GetComponent<TMPro.TMP_Dropdown>().template);
            var holder = (UnityEngine.RectTransform)controls.Part("SidebarCard").transform;
            Assert.AreEqual(Vector2.zero, holder.anchorMin);
            Assert.AreEqual(Vector2.one, holder.anchorMax);
            Assert.AreEqual(Vector2.zero, holder.sizeDelta);
            var sidebar = new UnityEditor.SerializedObject(holder.GetComponentInChildren<DuelCardView>(true));
            Assert.AreSame(((UnityEngine.UI.Image)sidebar.FindProperty("art").objectReferenceValue).transform,
                controls.Part("SidebarPortrait").GetComponent<scr_CharPortraitBox>().transform.parent);
            Assert.IsFalse(zones["NamePane"].gameObject.activeSelf);
            Assert.IsTrue(zones["NamePane"].GetComponent<UnityEngine.UI.Image>().raycastTarget);
            Assert.AreSame(root.transform.Find("LibraryHeader"), zones["LibraryHeader"]);
            var exit = (UnityEngine.RectTransform)zones["BuilderExit"];
            Assert.AreSame(exit, controls["ExitBuilder"].transform.parent);
            Assert.AreSame(root.transform, exit.parent);
            Assert.Greater(exit.anchorMin.x, 0.95f);
            Assert.Greater(exit.anchorMin.y, 0.9f);
            foreach (string action in new[] { "TestHand", "CopyDeck", "SaveDeck" })
                Assert.AreSame(zones["DeckHeader"], controls[action].transform.parent, action);
            Assert.Less(controls["TestHand"].transform.GetSiblingIndex(), controls["CopyDeck"].transform.GetSiblingIndex());
            Assert.Less(controls["CopyDeck"].transform.GetSiblingIndex(), controls["SaveDeck"].transform.GetSiblingIndex());
            Assert.Less(zones["DeckHeader"].GetSiblingIndex(), exit.GetSiblingIndex());
            Assert.AreSame(zones["NameClose"], controls["CloseName"].transform.parent);
            Assert.AreSame(zones["NameMenu"], controls["ConfirmName"].transform.parent);
            Assert.AreSame(zones["NameMenu"], controls.CopyName.transform.parent);
            Assert.AreSame(zones["DeckHeader"].GetChild(0), controls["DeckInfo"].transform);
            Assert.IsFalse(zones.ContainsKey("LeftFooter"));
            Assert.IsFalse(zones.ContainsKey("Tools"));
            Assert.IsFalse(zones["InfoPane"].gameObject.activeSelf);
            CheckDeckInfoControls(zones["InfoMenu"], controls);
            CheckBuilderHandAndSearch(controls, zones);
            CheckSampleEdits(phone);
            var signatureSlots = new[] { "SignatureLeft", "SignatureMiddle", "SignatureRight" };
            var acePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
                "Assets/Scenes/GameLoop/Duel/AceCard.prefab");
            Assert.IsNotNull(acePrefab);
            var signatureButtons = new[] { "SignatureL", "SignatureM", "SignatureR" };
            var fan = (UnityEngine.RectTransform)zones["SignatureFan"];
            Assert.AreSame(zones["Signatures"], fan.parent);
            Assert.AreEqual(signatureSlots.Length, fan.childCount);
            var fanFit = fan.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            Assert.IsTrue(fanFit.enabled);
            Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent, fanFit.aspectMode);
            Assert.AreEqual(1.61f, fanFit.aspectRatio, 0.001f);
            // Unity draws the last sibling on top. Slot indices remain left, middle, right.
            var preview = (UnityEngine.RectTransform)zones["Signatures"];
            Assert.AreSame(zones["Sidebar"], preview.parent);
            foreach (string pane in new[] { "LibraryDetailsPane", "InfoPane" })
            {
                var details = (UnityEngine.RectTransform)zones[pane];
                Assert.AreEqual(preview.anchorMin.x, details.anchorMin.x, pane);
                Assert.AreEqual(preview.anchorMax.x, details.anchorMax.x, pane);
                Assert.LessOrEqual(details.anchorMax.y, preview.anchorMin.y, pane);
            }
            for (int i = 0; i < signatureSlots.Length; i++)
            {
                var slot = (UnityEngine.RectTransform)zones[signatureSlots[i]];
                Assert.AreSame(slot, fan.GetChild(signatureSlots.Length - 1 - i));
                Assert.AreEqual(0.156f + i * 0.344f, slot.anchorMin.x, 0.001f);
                Assert.AreEqual(slot.anchorMin.x, slot.anchorMax.x);
                Assert.AreEqual(i == 1 ? 0.5f : 0.427f, (slot.anchorMin.y + slot.anchorMax.y) / 2, 0.001f);
                Assert.IsTrue(slot.gameObject.activeSelf, slot.name);
                Assert.AreEqual(UnityEngine.Vector3.one, slot.localScale, slot.name);
                Assert.AreSame(controls[signatureButtons[i]].transform, zones["CardSignature"].GetChild(i));
                var view = slot.GetComponentsInChildren<DuelCardView>(true).Single();
                var ace = (UnityEngine.RectTransform)view.transform.parent.parent;
                Assert.AreSame(slot, ace.parent, slot.name);
                Assert.AreEqual(Vector2.zero, ace.anchorMin, slot.name);
                Assert.AreEqual(Vector2.one, ace.anchorMax, slot.name);
                Assert.AreEqual(Vector2.zero, ace.sizeDelta, slot.name);
                var sourceSlot = prefab.transform.Find("Sidebar/Signatures/SignatureFan/" + slot.name);
                Assert.AreSame(acePrefab, UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(
                    sourceSlot.GetChild(0).gameObject), slot.name);
                var mode = new UnityEditor.SerializedObject(view).FindProperty("mode");
                Assert.AreEqual((int)DuelCardView.DisplayMode.Large, mode.enumValueIndex, slot.name);
                Assert.IsTrue(view.transform.Find("Face/Inscriptions").gameObject.activeSelf, slot.name);
                Assert.IsFalse(view.transform.Find("Face/SmallHeader").gameObject.activeSelf, slot.name);
                Assert.IsTrue(view.transform.Find("Face/Plate").GetComponent<UnityEngine.UI.Image>().raycastTarget, slot.name);
                // An empty foreground slot must block tooltips on the cards underneath it.
                Assert.IsTrue(view.transform.Find("Back").GetComponent<UnityEngine.UI.Image>().raycastTarget, slot.name);
                Assert.IsTrue(view.transform.Find("FallbackBack").GetComponent<UnityEngine.UI.RawImage>().raycastTarget, slot.name);
                var viewFit = view.GetComponent<UnityEngine.UI.AspectRatioFitter>();
                Assert.IsTrue(viewFit.enabled, slot.name);
                Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent, viewFit.aspectMode);
            }
            Assert.AreSame(zones["RelatedAction"], controls["RelatedCards"].transform.parent);
            Assert.AreSame(zones["BuilderSwitch"], zones["SignatureTitle"].parent);
            Assert.AreSame(zones["BuilderSwitch"], zones["CardSignature"].parent);
            Assert.AreSame(zones["BuilderSwitch"], zones["RelatedAction"].parent);
            Assert.LessOrEqual(((UnityEngine.RectTransform)zones["SignatureTitle"]).anchorMax.x,
                ((UnityEngine.RectTransform)zones["CardSignature"]).anchorMin.x);
            Assert.LessOrEqual(((UnityEngine.RectTransform)zones["CardSignature"]).anchorMax.x,
                ((UnityEngine.RectTransform)zones["RelatedAction"]).anchorMin.x);
            Assert.AreSame(zones["BuilderDetails"], controls["SwitchArtwork"].transform.parent);
            foreach (string pane in new[] { "BuilderDetailsPane", "InfoPane" })
                Assert.AreEqual(((UnityEngine.RectTransform)zones["SidePane"]).anchorMin.y,
                    ((UnityEngine.RectTransform)zones[pane]).anchorMin.y, pane);
            Assert.Less(((UnityEngine.RectTransform)zones["SideTitle"]).anchorMax.y,
                ((UnityEngine.RectTransform)zones["ExtraPane"]).anchorMin.y);
            Assert.AreSame(zones["LibraryToolbar"], controls["ReloadDecks"].transform.parent);
            Assert.AreSame(controls["ReloadDecks"].transform, zones["LibraryToolbar"].GetChild(zones["LibraryToolbar"].childCount - 1));
            Assert.IsTrue(zones["LibraryFilterOverlay"].GetComponent<UnityEngine.UI.Image>().raycastTarget);
            Assert.IsFalse(zones["LibraryFilterOverlay"].gameObject.activeSelf);
            Assert.IsTrue(controls["RuleMaster"].transform.IsChildOf(zones["LibraryFilterOverlay"]));
            Assert.IsTrue(controls["BanNone"].transform.IsChildOf(zones["LibraryFilterOverlay"]));
            Assert.AreSame(zones["LibraryEra"], controls["EraAllow"].transform.parent);
            Assert.AreSame(zones["LibraryEra"], controls["EraExclude"].transform.parent);
            Assert.IsFalse(zones.ContainsKey("DeletePane"));
            Assert.IsFalse(zones.ContainsKey("DeleteHeader"));
            Assert.AreSame(newDeck, controls["NewDeck"]);
            var list = root.transform.Find("LibraryPage/LibraryColumn/DeckListPane/DeckList");
            Assert.IsNotNull(list);
            var marker = new UnityEngine.GameObject("Existing preset").transform;
            marker.SetParent(list, false);
            controls.PlaceRow(controls.Part("LibraryEmpty").transform);
            controls.PlaceRow(controls.Part("DefaultHeading").transform);
            var headingRow = list.Find("DeckHeading");
            Assert.IsNotNull(headingRow);
            Assert.AreSame(headingRow.GetComponentInChildren<scr_SelectableText>(true), newDeck);
            var page = type.GetField("builderPage", flags);
            var showingInfo = type.GetField("showingDeckInfo", flags);
            var filtersOpen = type.GetField("cardFiltersOpen", flags);
            foreach (var state in new[] { "Library", "Deck", "Library", "Deck", "CardFilters", "Deck", "DeckInfo", "Deck",
                "Copy", "DeckInfo", "CopyInfo", "Hand", "DeckInfo", "Library" })
            {
                bool copy = state == "Copy" || state == "CopyInfo";
                bool info = state == "DeckInfo" || state == "CopyInfo";
                bool filtering = state == "CardFilters";
                filtersOpen.SetValue(phone, filtering);
                string name = info || filtering || copy ? "Deck" : state;
                zones["NamePane"].gameObject.SetActive(copy);
                // Trial draws can open directly from deck info. The fan belongs to the editor and library only.
                showingInfo.SetValue(phone, info || name == "Hand");
                page.SetValue(phone, System.Enum.Parse(page.FieldType, name));
                type.GetMethod("SelectBuilderPage", flags).Invoke(phone, null);
                Assert.AreEqual(name == "Library", zones["LibraryPage"].gameObject.activeSelf);
                Assert.AreEqual(name == "Library", zones["LibraryDetailsPane"].gameObject.activeSelf);
                Assert.AreEqual(!filtering, exit.gameObject.activeSelf);
                Assert.AreEqual(copy, zones["NamePane"].gameObject.activeSelf, state);
                foreach (string other in System.Enum.GetNames(page.FieldType))
                {
                    var header = zones[other + "Header"];
                    Assert.AreEqual(name == other && !filtering, header.gameObject.activeSelf, other);
                    Assert.AreSame(header, other == "Deck" ? controls["DeckInfo"].transform.parent
                        : zones[other + "HeaderTitle"].parent);
                }
                Assert.AreEqual(info, zones["InfoPane"].gameObject.activeSelf, state);
                Assert.AreEqual(name == "Library" || info, preview.gameObject.activeSelf, state);
                Assert.AreEqual(name != "Library" && !info, zones["BuilderDetailsPane"].gameObject.activeSelf, state);
                Assert.AreEqual(name != "Library" && !info, zones["BuilderDisplay"].gameObject.activeSelf, state);
                Assert.AreEqual(name == "Deck" && !info, zones["BuilderSwitch"].gameObject.activeSelf, state);
                Assert.AreEqual(name == "Deck", zones["EditorPage"].gameObject.activeSelf);
                Assert.AreEqual(name == "Hand", zones["TestHandPage"].gameObject.activeSelf);
                Assert.AreEqual(filtering, zones["FilterOverlay"].gameObject.activeSelf, state);
                Assert.IsTrue(list.parent.gameObject.activeSelf && list.gameObject.activeSelf);
                Assert.AreSame(headingRow, list.GetChild(0));
                Assert.AreSame(marker, list.GetChild(1));
            }
            foreach (var path in new[] { "LibraryPage/PreviewColumn/PreviewMainPane/PreviewMain",
                "LibraryPage/PreviewColumn/PreviewExtraPane/PreviewExtra", "EditorPage/CatalogColumn/SearchBar",
                "EditorPage/CatalogColumn/CatalogArea/CatalogPane/Catalog" })
                Assert.IsNotNull(root.transform.Find(path), path);
            Assert.IsNotNull(zones["CatalogPane"].GetComponent<UnityEngine.EventSystems.IScrollHandler>());
            Assert.IsNotNull(zones["CardCopyActions"].GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
            foreach (string slot in new[] { "CardTitle", "CardTypeData", "CardStats", "CardActorName",
                "MemberFields", "ReferenceFields", "ExclusionFields", "CardDescription", "ParentCards", "ChildCards" })
            {
                Assert.AreSame(zones["BuilderDetails"], zones[slot].parent, slot);
                if (slot.EndsWith("Fields") || slot.EndsWith("Cards"))
                    Assert.IsNotNull(zones[slot].GetComponent<DuelFieldLayout>(), slot);
            }
            var description = zones["CardDescription"].GetSiblingIndex();
            Assert.AreSame(zones["ParentCards"], zones["BuilderDetails"].GetChild(description + 1));
            Assert.AreSame(zones["ChildCards"], zones["BuilderDetails"].GetChild(description + 2));
            CheckFieldWrapping((UnityEngine.RectTransform)zones["MemberFields"]);
            CheckLibraryFilters(phone);
            var terms = (System.Collections.Generic.Dictionary<int, string[]>)type.GetMethod("BuildBuilderSearchTerms",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { DuelCatalog.Current });
            CollectionAssert.Contains(terms[62962630], "Branded");
            CollectionAssert.Contains(terms[44362883], "Branded");
            CollectionAssert.DoesNotContain(terms[62962630], "62962630");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckSampleEdits(scr_panel_Cellphone phone)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = typeof(scr_panel_Cellphone);
        var main = DuelCatalog.Current.AllCards.Where(c => DuelDecks.Deckable(c) && c.recipe == null).Take(2).ToArray();
        var extra = DuelCatalog.Current.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe != null);
        var deck = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        Assert.IsTrue(deck.Add(main[0]));
        Assert.IsTrue(deck.Add(main[1]));
        Assert.IsTrue(deck.Add(main[1]));
        Assert.IsTrue(deck.Add(extra));
        string before = deck.Json();
        type.GetField("draft", flags).SetValue(phone, deck);
        var hand = (List<CardsDB.CardInfo>)type.GetField("sampleHand", flags).GetValue(phone);
        var add = type.GetMethod("TryAddSample", flags);
        bool TryAdd(CardsDB.CardInfo card) => (bool)add.Invoke(phone, new object[] { card });
        Assert.IsFalse(TryAdd(extra));
        Assert.IsTrue(TryAdd(new CardsDB.CardInfo { id = 0 }));
        Assert.IsTrue(TryAdd(main[0]));
        Assert.IsFalse(TryAdd(main[0]), "Cannot reuse the only copy.");
        Assert.IsTrue(TryAdd(main[1]));
        Assert.IsFalse(TryAdd(main[1]), "The hand already has as many cards as the main deck.");
        hand.RemoveAt(0);
        Assert.IsTrue(TryAdd(main[1]));
        CollectionAssert.AreEqual(new[] { main[0].id, main[1].id, main[1].id }, hand.Select(c => c.id));
        Assert.AreEqual(before, deck.Json());
        hand.Clear();
        type.GetField("draft", flags).SetValue(phone, null);
    }

    static void CheckFieldWrapping(UnityEngine.RectTransform template)
    {
        var group = UnityEngine.Object.Instantiate(template);
        try
        {
            group.gameObject.SetActive(true);
            var layout = group.GetComponent<DuelFieldLayout>();
            var children = new UnityEngine.RectTransform[3];
            for (int i = 0; i < children.Length; ++i)
            {
                var item = new UnityEngine.GameObject("Field", typeof(UnityEngine.RectTransform),
                    typeof(UnityEngine.UI.LayoutElement));
                children[i] = (UnityEngine.RectTransform)item.transform;
                children[i].SetParent(group, false);
                var size = item.GetComponent<UnityEngine.UI.LayoutElement>();
                size.preferredWidth = 80;
                size.preferredHeight = 30;
            }
            void Fit(float width)
            {
                group.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, width);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(group);
            }
            Fit(300);
            float singleLine = layout.preferredHeight;
            Assert.Greater(singleLine, 0);
            Assert.AreEqual(children[0].anchoredPosition.y, children[2].anchoredPosition.y);
            Assert.Greater(children[1].anchoredPosition.x, children[0].anchoredPosition.x);
            Fit(190);
            Assert.AreEqual(children[0].anchoredPosition.y, children[1].anchoredPosition.y);
            Assert.Less(children[2].anchoredPosition.y, children[0].anchoredPosition.y);
            Assert.Greater(layout.preferredHeight, singleLine);
            Fit(60);
            Assert.LessOrEqual(children[0].rect.width, group.rect.width);
        }
        finally { UnityEngine.Object.DestroyImmediate(group.gameObject); }
    }

    static EraDuelHost RoundTrip(EraDuelHost host)
    {
        var json = JsonConvert.SerializeObject(host.Save);
        var copy = JsonConvert.DeserializeObject<EraDuelSave>(json);
        var restored = EraDuelHost.Restore(copy);
        Assert.AreSame(copy, restored.Save);
        Assert.AreEqual(host.Save.moves.Count, restored.Save.moves.Count, "Replay must not record moves again");
        Assert.AreEqual(host.Status, restored.Status);
        CollectionAssert.AreEqual(host.History(true).ToArray(),restored.History(true).ToArray());
        CollectionAssert.AreEqual(host.Board().ToArray(), restored.Board().ToArray());
        CollectionAssert.AreEqual(host.Options().Select(row => row.label).ToArray(),
            restored.Options().Select(row => row.label).ToArray());
        Assert.IsFalse(restored.Busy);
        return restored;
    }

    static void Play(EraDuelHost host, string text)
    {
        var row = host.Options().FirstOrDefault(r => r.run != null && r.label.Contains(text));
        Assert.IsNotNull(row.run, text + " at " + host.Status);
        row.run();
    }

    static void CheckComboExecution()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var frames = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var goal = new DuelDecks.Goal { Name = "Twin columns" };
        goal.Requirements.Add(new DuelDecks.Requirement { CardId = 36326160, Zone = CardZone.Monster, Column = 4 });
        goal.Requirements.Add(new DuelDecks.Requirement { CardId = 73810864, Zone = CardZone.Monster, Column = 0 });
        EraDuelHost Start(bool bot) => new EraDuelHost(twins, frames, new EraDuelRoster(),
            "Fixture", "Fixture", bot, false);
        EraDuelHost host = Start(false);
        object Call(string method, params object[] args) =>
            typeof(EraDuelHost).GetMethod(method, flags).Invoke(host, args);
        object Value(string property) => typeof(EraDuelHost).GetProperty(property, flags).GetValue(host);
        object Calculate()
        {
            var task = (System.Threading.Tasks.Task)Call("CalculateGoalAsync", System.Threading.CancellationToken.None, goal);
            task.GetAwaiter().GetResult();
            var hints = (System.Collections.IList)task.GetType().GetProperty("Result").GetValue(task);
            Assert.IsNotEmpty(hints, "The two twins can reach the required columns from hand.");
            return hints[0];
        }
        void Advance(Kind kind)
        {
            int before = host.Save.moves.Count;
            Assert.AreEqual(true, Call("StepCombo"), host.Status + " / " + Value("ComboReason"));
            Assert.AreEqual(before + 1, host.Save.moves.Count);
            Assert.AreEqual(kind, host.Save.moves.Last().kind);
        }

        var route = Calculate();
        Assert.AreEqual(true, Call("StartCombo", route));
        Assert.AreEqual(0, Value("ComboStepIndex"));
        Call("StopCombo");
        Assert.AreEqual("stopped", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsEmpty(host.Save.moves);
        var commands = (List<Move>)route.GetType().GetField("moves", flags).GetValue(route);
        var first = commands[0];
        var invalid = first;
        invalid.columns = new[] { 99 };
        commands[0] = invalid;
        Assert.AreEqual(true, Call("StartCombo", route));
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.AreEqual("reasonChanged", Value("ComboReason"));
        Assert.IsEmpty(host.Save.moves, "An invalid location must fail on a fork before paying any cost.");
        commands[0] = first;
        Assert.AreEqual(true, Call("StartCombo", route));
        Advance(Kind.Normal);
        Assert.AreEqual(1, Value("ComboStepIndex"));
        var original = host;
        host = RoundTrip(host);
        Assert.IsNull(Value("RunningCombo"));
        Assert.AreEqual(false, Call("StartCombo", route), "A restored session cannot resume stale execution.");
        host = original;
        Advance(Kind.Activate);
        Advance(Kind.Review);
        Assert.AreEqual("waiting", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StepCombo"), "Gamma's owner must choose whether to respond.");
        Play(host, "Review responses");
        Advance(Kind.Resolve);
        Advance(Kind.Accept);
        Assert.AreEqual("completed", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StartCombo", route), "A previous board revision cannot be replayed.");
        host = RoundTrip(host);
        var state = (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        Assert.IsTrue(goal.Matches(state, 0), "Exact placements must survive ordinary journal replay.");

        // In practice the same response belongs to the existing bot. Its private
        // Driver choice must never be consumed as a planned twin selection.
        host = Start(true);
        Assert.AreEqual(true, Call("StartCombo", Calculate()));
        Advance(Kind.Normal);
        Advance(Kind.Activate);
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Review, host.Save.moves.Last().kind);
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Activate, host.Save.moves.Last().kind);
        Advance(Kind.Resolve);
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Accept, host.Save.moves.Last().kind);
        int committed = host.Save.moves.Count;
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.AreEqual("interrupted", Value("ComboStatus"));
        Assert.AreEqual("reasonNegated", Value("ComboReason"));
        Assert.IsNull(Value("RunningCombo"));
        Assert.AreEqual(committed, host.Save.moves.Count);
        RoundTrip(host);
    }

    static void CheckBoardSelection()
    {
        var paidAttack = new DuelBoardSelection(new[] {
            new Move(Kind.Attack, 7, 2, new[] { 0 }),
            new Move(Kind.Attack, 7, 3, new[] { 1 }),
            new Move(Kind.Attack, 7, -1, new[] { 0 })
        }, 0, true);
        CollectionAssert.AreEquivalent(new[] { 0, 1 }, paidAttack.Eligible);
        Assert.IsTrue(paidAttack.Toggle(0) && paidAttack.Advance());
        CollectionAssert.AreEqual(new[] { 2 }, paidAttack.Eligible);
        Assert.IsTrue(paidAttack.Toggle(2));
        CollectionAssert.AreEqual(new[] { 0 }, paidAttack.Matches);
        var moves = new[] {
            default(Move), new Move(Kind.Review),
            new Move(Kind.Summon, 7, materials: new[] { 0, 1 }),
            new Move(Kind.Summon, 7, materials: new[] { 0, 2, 3 }),
            new Move(Kind.SummonDefense, 7, materials: new[] { 0, 1 }),
            new Move(Kind.Normal, 7), new Move(Kind.Set, 7),
            new Move(Kind.Attack, 7), new Move(Kind.Attack, 7, 0), new Move(Kind.Attack, 7, 1),
            new Move(Kind.Protect, 7), new Move(Kind.Protect, 7, 2), new Move(Kind.Protect, 7, 3),
            new Move(Kind.Position, 7), new Move(Kind.Summon, 8)
        };
        CollectionAssert.IsEmpty(DuelBoardSelection.Groups(moves, 0), "Prompt row has a default slot of zero");
        CollectionAssert.IsEmpty(DuelBoardSelection.Groups(moves, -1));
        CollectionAssert.AreEqual(new[] { 2, 4, 5, 6, 7, 8, 10, 11, 13 }, DuelBoardSelection.Groups(moves, 7));
        var picks = new DuelBoardSelection(moves, 2);
        Assert.AreEqual(2, picks.Minimum);
        Assert.AreEqual(3, picks.Maximum);
        Assert.IsTrue(picks.Toggle(2));
        Assert.AreEqual(3, picks.Minimum);
        CollectionAssert.AreEquivalent(new[] { 0, 3 }, picks.Eligible);
        Assert.IsFalse(picks.Toggle(1), "Can't combine materials from incompatible offers");
        Assert.IsTrue(picks.Toggle(0));
        CollectionAssert.IsEmpty(picks.Matches);
        Assert.IsTrue(picks.Toggle(3));
        CollectionAssert.AreEqual(new[] { 2, 0, 3 }, picks.Selected);
        CollectionAssert.AreEqual(new[] { 3 }, picks.Matches);
        Assert.IsTrue(picks.Toggle(2));
        Assert.IsTrue(picks.Toggle(3));
        CollectionAssert.AreEqual(new[] { 2, 3 }, picks.Candidates);
        Assert.IsTrue(picks.Toggle(1));
        CollectionAssert.AreEqual(new[] { 2 }, picks.Matches);
        picks.Clear();
        CollectionAssert.IsEmpty(picks.Selected);
        CollectionAssert.IsEmpty(picks.Matches);
        CollectionAssert.AreEqual(new[] { 7 }, new DuelBoardSelection(moves, 7).Matches);
        CollectionAssert.AreEqual(new[] { 0, 1 }, new DuelBoardSelection(moves, 8).Eligible);
        CollectionAssert.AreEqual(new[] { 2, 3 }, new DuelBoardSelection(moves, 11).Eligible);

        var choices = new[] {
            new Move(Kind.Activate, 4, 1) { cost = 0, secondTarget = -1, ability = "A" },
            new Move(Kind.Activate, 4, 0) { cost = 1, secondTarget = -1, ability = "A" },
            new Move(Kind.Activate, 4, 1, new[] { 0, 2 }) { cost = 0, targets = new[] { 1, 3 }, ability = "A" },
            new Move(Kind.Activate, 4, 4) { cost = 4, secondTarget = 2, ability = "B", abilityIndex = 1 },
            new Move(Kind.Activate, 4) { cost = 4, secondTarget = -1, ability = "C", abilityIndex = 2 },
            new Move(Kind.Accept, 5, materials: new[] { 0, 2 }),
            new Move(Kind.Accept, 5, materials: new[] { 1, 2 }),
            new Move(Kind.Accept, 6), new Move(Kind.Decline)
        };
        CollectionAssert.AreEqual(new[] { 0, 3, 4 }, DuelBoardSelection.Groups(choices, 4));
        var effect = new DuelBoardSelection(choices, 0);
        Assert.IsTrue(effect.Toggle(1));
        Assert.IsTrue(effect.Toggle(0));
        CollectionAssert.AreEqual(new[] { 0, 1 }, effect.Matches, "Preserve both payment/target orders");
        CollectionAssert.AreEqual(new[] { 2, 3 }, effect.Eligible, "A larger legal group can still be chosen");
        Assert.IsTrue(effect.Toggle(3));
        CollectionAssert.IsEmpty(effect.Matches);
        Assert.IsTrue(effect.Toggle(2));
        CollectionAssert.AreEqual(new[] { 2 }, effect.Matches);
        CollectionAssert.AreEqual(new[] { 4, 2 }, new DuelBoardSelection(choices, 3).Eligible);
        CollectionAssert.AreEqual(new[] { 4 }, new DuelBoardSelection(choices, 4).Matches);
        var fusion = new DuelBoardSelection(choices, 5);
        CollectionAssert.AreEqual(new[] { 5, 6 }, fusion.Candidates);
        Assert.IsTrue(fusion.Toggle(1));
        CollectionAssert.AreEqual(new[] { 2 }, fusion.Eligible);
        // A top-of-deck offer is accepted directly. Never ask for another card
        // or use default scalar fields as card slots.
        CollectionAssert.AreEqual(new[] { 7 }, new DuelBoardSelection(choices, 7).Matches);

        var stages = new DuelBoardSelection(choices, 0, true);
        Assert.AreEqual("cost", stages.StageLabel);
        Assert.IsFalse(stages.Advance());
        Assert.IsTrue(stages.Toggle(1) && stages.Advance());
        CollectionAssert.AreEqual(new[] { 0 }, stages.Eligible);
        Assert.IsTrue(stages.Toggle(0));
        CollectionAssert.AreEqual(new[] { 1 }, stages.Matches);

        Move Pair(int id, int first, int second)
        {
            object move = new Move(Kind.Activate, 8, first) { secondTarget = second, cost = -1 };
            typeof(Move).GetField("boardCardId", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(move, id);
            return (Move)move;
        }
        var pair = new[] { Pair(29301450, 2, 4), Pair(29301450, 4, 2) };
        var ordered = new DuelBoardSelection(pair, 0, true);
        Assert.IsTrue(ordered.Toggle(4) && ordered.Advance());
        Assert.AreEqual("second target", ordered.StageLabel);
        Assert.IsTrue(ordered.Toggle(2));
        CollectionAssert.AreEqual(new[] { 1 }, ordered.Matches);
        var together = new DuelBoardSelection(new[] { Pair(5800323, 2, 4), Pair(5800323, 4, 2) }, 0, true);
        Assert.IsTrue(together.Toggle(4) && together.Toggle(2));
        Assert.IsFalse(together.HasNextStage);
        CollectionAssert.AreEqual(new[] { 1 }, together.Matches);
        var grouped = new DuelBoardSelection(new[] {
            new Move(Kind.Accept, materials: new[] { 3, 7 }),
            new Move(Kind.Accept, materials: new[] { 3, 8 }),
            new Move(Kind.Decline)
        }, 0, true);
        Assert.IsTrue(grouped.Toggle(8));
        CollectionAssert.AreEqual(new[] { 3 }, grouped.Eligible);
        Assert.IsTrue(grouped.Toggle(3));
        CollectionAssert.AreEqual(new[] { 1 }, grouped.Matches);
    }

    static void CheckAttributeBadge(UnityEngine.Transform labels, string name)
    {
        var badge = labels.Find("AttributeBadge").GetComponent<DuelAttributeBadge>();
        Assert.IsNotNull(badge);
        var title = (UnityEngine.RectTransform)labels.Find(name);
        var seal = badge.rectTransform;
        Assert.AreEqual(title.anchorMin.y + title.anchorMax.y, seal.anchorMin.y + seal.anchorMax.y, 0.001f, name);
        Assert.AreEqual(title.anchoredPosition.y, seal.anchoredPosition.y, 0.001f, name);
        Assert.AreEqual(title.anchorMax.x, seal.anchorMin.x, 0.001f, name);
        if (name == "SmallName")
        {
            Assert.LessOrEqual(title.offsetMax.x, seal.offsetMin.x, "Reserve the icon width");
            Assert.GreaterOrEqual(seal.rect.width, 15f);
        }
        else Assert.Greater(title.offsetMax.x, seal.offsetMin.x, "The name can extend under the badge");
        Assert.Greater(seal.GetSiblingIndex(), title.GetSiblingIndex(), "Draw the badge in front of long names");
        if (name == "Name") Assert.GreaterOrEqual(title.rect.height, 34f, "Allow a full CJK line before ellipsis");
        Assert.IsFalse(badge.raycastTarget);
        Assert.IsTrue(badge.transform.Find("AttributeIcon").GetComponent<UnityEngine.UI.Image>().preserveAspect);
        var dictionary = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(Path.Combine(
            UnityEngine.Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelFace.json"))).Dictionary;
        var fills = new System.Collections.Generic.HashSet<UnityEngine.Color>();
        float Luminance(UnityEngine.Color color)
        {
            var c = color.linear;
            return .2126f * c.r + .7152f * c.g + .0722f * c.b;
        }
        void Check(string key, string glyph, CardAttribute attribute, string type = "Effect Monster")
        {
            Assert.AreEqual(glyph, dictionary.Entries["default"]["duel_face_attr_" + key]);
            var card = new CardsDB.CardInfo { type = type, attribute = attribute };
            Assert.IsTrue(badge.TryColors(card, out var fill, out var ink), key);
            Assert.IsTrue(fills.Add(fill), key);
            float a = Luminance(fill), b = Luminance(ink);
            Assert.GreaterOrEqual((System.Math.Max(a, b) + .05f) / (System.Math.Min(a, b) + .05f), 4.5f, key);
        }
        Check("dark", "暗", CardAttribute.DARK);
        Check("light", "光", CardAttribute.LIGHT);
        Check("earth", "地", CardAttribute.EARTH);
        Check("water", "水", CardAttribute.WATER);
        Check("fire", "炎", CardAttribute.FIRE);
        Check("wind", "風", CardAttribute.WIND);
        Check("divine", "神", CardAttribute.DIVINE);
        Check("spell", "魔", CardAttribute.None, "Spell Card");
        Check("trap", "罠", CardAttribute.None, "Trap Card");
        Assert.IsFalse(badge.TryColors(new CardsDB.CardInfo(), out _, out _));
    }

    static void CheckStarMesh(DuelStarLine stars, bool rank)
    {
        Assert.IsTrue(stars.gameObject.activeSelf);
        Assert.IsFalse(stars.raycastTarget);
        Assert.AreEqual(rank, stars.transform.parent.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().reverseArrangement);
        var populate = typeof(DuelStarLine).GetMethod("OnPopulateMesh",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
            new[] { typeof(UnityEngine.UI.VertexHelper) }, null);
        using var mesh = new UnityEngine.UI.VertexHelper();
        populate.Invoke(stars, new object[] { mesh });
        Assert.Greater(mesh.currentVertCount, 0);
        var bounds = stars.rectTransform.rect;
        var vertex = new UnityEngine.UIVertex();
        var colors = new HashSet<UnityEngine.Color32>();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            colors.Add(vertex.color);
            Assert.That(vertex.position.x, Is.InRange(bounds.xMin - .001f, bounds.xMax + .001f));
            Assert.That(vertex.position.y, Is.InRange(bounds.yMin - .001f, bounds.yMax + .001f));
            if (rank) Assert.Less(vertex.position.x, bounds.center.x);
            else Assert.Greater(vertex.position.x, bounds.center.x);
        }
        Assert.AreEqual(2, colors.Count, "The star and its background should be distinct");
        if (rank) Assert.IsTrue(colors.Any(c => c.r < 100 && c.g < 100 && c.b < 100 && c.a > 0), "Dark rank disk");
        else Assert.IsTrue(colors.Any(c => c.r > 2 * c.g && c.g > c.b && c.a > 0), "Orange level disk");
    }

    static void CheckSignaturePreviews()
    {
        var builderCanvas = LoadDuelCanvas("Canvas_DeckBuilder");
        var pickerBody = LoadDuelCanvas("Canvas_PracticeDuel").transform.Find("PickerOverlay/PickerPanel/PickerBody");
        var deckSidebar = pickerBody.Find("DeckSidebar");
        var builderSidebar = (UnityEngine.RectTransform)builderCanvas.transform.Find("Sidebar");
        var builderBox = (UnityEngine.RectTransform)builderSidebar.Find("Signatures");
        var pickerBox = (UnityEngine.RectTransform)deckSidebar.Find("Signatures");
        var panel = (UnityEngine.RectTransform)pickerBody.parent;
        var row = pickerBody.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        var sidebarWeight = deckSidebar.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth;
        var listWeight = pickerBody.Find("PickerList").GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth;
        // Match both dimensions because FitInParent limits the visible width by height on wide screens.
        var column = panel.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
        var bar = panel.Find("PickerBar").GetComponent<UnityEngine.UI.LayoutElement>();
        foreach (var viewport in new[] { new Vector2(1440, 1080), new Vector2(1920, 1080), new Vector2(2170, 930) })
        {
            var available = Vector2.Scale(viewport, panel.anchorMax - panel.anchorMin)
                - new Vector2(column.padding.horizontal + row.spacing,
                    column.padding.vertical + column.spacing + bar.preferredHeight);
            available.x *= sidebarWeight / (sidebarWeight + listWeight);
            var sidebarSize = Vector2.Scale(viewport, builderSidebar.anchorMax - builderSidebar.anchorMin) + builderSidebar.sizeDelta;
            var builderSize = Vector2.Scale(sidebarSize, builderBox.anchorMax - builderBox.anchorMin) + builderBox.sizeDelta;
            var pickerSize = Vector2.Scale(available, pickerBox.anchorMax - pickerBox.anchorMin) + pickerBox.sizeDelta;
            Assert.Less(Vector2.Distance(builderSize, pickerSize), 0.01f);
        }
        var fan = builderBox.Find("SignatureFan");
        var pickerFan = pickerBox.Find("SignatureFan");
        var fanFit = fan.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        foreach (var preview in new[] { fan, pickerFan })
        {
            var mask = preview.GetComponent<UnityEngine.UI.Mask>();
            Assert.IsTrue(mask.enabled);
            Assert.IsFalse(mask.showMaskGraphic);
            Assert.IsFalse(preview.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            var fitter = preview.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            Assert.IsTrue(fitter.enabled);
            Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent, fitter.aspectMode);
            Assert.AreEqual(fanFit.aspectRatio, fitter.aspectRatio);
        }
        var signatureSlots = new[] { "SignatureLeft", "SignatureMiddle", "SignatureRight" };
        for (int i = 0; i < signatureSlots.Length; i++)
        {
            string slotName = signatureSlots[i];
            var actualSlot = (UnityEngine.RectTransform)pickerFan.Find(slotName);
            var expectedSlot = (UnityEngine.RectTransform)fan.Find(slotName);
            Assert.AreEqual(0f, UnityEngine.Mathf.DeltaAngle((1 - i) * 15f, expectedSlot.localEulerAngles.z), 0.01f);
            Assert.IsNotNull(actualSlot.GetComponentInChildren<DuelCardView>(true));
            Assert.AreEqual(expectedSlot.anchorMin, actualSlot.anchorMin);
            Assert.AreEqual(expectedSlot.anchorMax, actualSlot.anchorMax);
            Assert.AreEqual(expectedSlot.localRotation, actualSlot.localRotation);
        }
        // Project the actual art corners into the shared preview, in units of preview height.
        foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 21f / 9f })
        {
            float panelWidth = aspect * (builderBox.anchorMax.x - builderBox.anchorMin.x) /
                (builderBox.anchorMax.y - builderBox.anchorMin.y);
            float fanHeight = UnityEngine.Mathf.Min(1f, panelWidth / fanFit.aspectRatio);
            float fanWidth = fanHeight * fanFit.aspectRatio;
            float previousTitleEnd = 0, previousBottomEnd = 0;
            foreach (string slotName in signatureSlots)
            {
                var slot = (UnityEngine.RectTransform)fan.Find(slotName);
                var view = slot.GetComponentInChildren<DuelCardView>(true);
                var art = (UnityEngine.RectTransform)view.transform.parent;
                var fit = slot.GetComponent<UnityEngine.UI.AspectRatioFitter>();
                Assert.IsTrue(fit.enabled, slot.name);
                Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.HeightControlsWidth, fit.aspectMode);
                float height = (slot.anchorMax.y - slot.anchorMin.y) * fanHeight;
                var size = new Vector2(height * fit.aspectRatio, height);
                // Layout the full face before projecting its scaled-down ace into the fan.
                Assert.Greater(art.anchorMax.y - art.anchorMin.y, 2f, slotName);
                Assert.That(art.localScale.x, Is.InRange(0.01f, 0.99f), slotName);
                Assert.AreEqual(art.localScale.x, art.localScale.y, slotName);
                Vector2 Project(Vector2 point) => art.pivot + (point - art.pivot) * art.localScale.x;
                var min = Project(art.anchorMin);
                var max = Project(art.anchorMax);
                var faceSize = Vector2.Scale(max - min, size);
                Assert.AreEqual(Vector2.zero, art.sizeDelta, slotName);
                Assert.AreEqual(Vector2.zero, art.anchoredPosition, slotName);
                Assert.AreEqual(view.GetComponent<UnityEngine.UI.AspectRatioFitter>().aspectRatio,
                    faceSize.x / faceSize.y, 0.001f, slotName);
                var origin = new Vector2((panelWidth - fanWidth) / 2 + slot.anchorMin.x * fanWidth,
                    (1 - fanHeight) / 2 + slot.anchorMin.y * fanHeight + height * slot.pivot.y);
                Vector2 Corner(float x, float y) => origin + (Vector2)(slot.localRotation *
                    Vector2.Scale(new Vector2(x, y) - slot.pivot, size));
                var topLeft = Corner(min.x, max.y);
                var topRight = Corner(max.x, max.y);
                var bottomLeft = Corner(min.x, min.y);
                var bottomRight = Corner(max.x, min.y);
                Assert.AreEqual(fanHeight, faceSize.y, 0.003f, slotName);
                float left = (panelWidth - fanWidth) / 2;
                float bottom = (1 - fanHeight) / 2;
                if (slotName == "SignatureMiddle")
                {
                    Assert.GreaterOrEqual(bottomLeft.y, bottom);
                    Assert.LessOrEqual(topRight.y, bottom + fanHeight);
                    Assert.Greater(topLeft.x, left);
                    Assert.Less(topRight.x, left + fanWidth);
                }
                else
                {
                    bool isLeft = slotName == "SignatureLeft";
                    float crop = isLeft ? left - topLeft.x : topRight.x - left - fanWidth;
                    Assert.That(crop / faceSize.x, Is.InRange(0.25f, 0.35f), slotName);
                    Assert.That((isLeft ? topRight : topLeft).y,
                        Is.InRange(bottom + 0.99f * fanHeight, bottom + fanHeight), slotName);
                    Assert.Less((isLeft ? bottomLeft : bottomRight).y, bottom);
                    Assert.Greater((isLeft ? bottomRight : bottomLeft).y, bottom);
                }
                if (slotName == "SignatureLeft") Assert.Less(topLeft.x, bottomLeft.x);
                if (slotName == "SignatureRight") Assert.Greater(topRight.x, bottomRight.x);
                // The fan leaves all three title edges exposed while the lower edges overlap.
                if (slotName != "SignatureLeft")
                {
                    Assert.Greater(topLeft.x, previousTitleEnd, slotName);
                    Assert.Less(bottomLeft.x, previousBottomEnd, slotName);
                }
                previousTitleEnd = topRight.x;
                previousBottomEnd = bottomRight.x;
            }
        }
    }

    public static void CheckArtwork()
    {
        CheckSignaturePreviews();
        var type = typeof(scr_panel_Cellphone).Assembly.GetType("MistEra.Duels.DuelArtwork", true);
        var artwork = System.Activator.CreateInstance(type);
        var face = type.GetMethod("Face");
        UnityEngine.Sprite Resolve(CardsDB.CardInfo card, UnityEngine.Sprite image = null) =>
            (UnityEngine.Sprite)face.Invoke(artwork, new object[] { card, image });
        var normal = new CardsDB.CardInfo { id = 1, type = "Normal Monster", attribute = CardAttribute.LIGHT };
        var era = new CardsDB.CardInfo { id = 59645, tags = new System.Collections.Generic.List<string> { "E.R.A" } };
        var star = Resolve(normal);
        var heart = Resolve(era);
        var root = new UnityEngine.GameObject("Card art check", typeof(UnityEngine.Canvas));
        try
        {
            Assert.AreSame(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/StarFace"), star.texture);
            Assert.AreSame(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/HeartFace"), heart.texture);
            Assert.AreNotSame(star.texture, heart.texture);
            Assert.AreSame(star, Resolve(normal));
            Assert.AreSame(star, Resolve(era, star), "Loaded artwork takes priority");
            Assert.IsNull(Resolve(null));
            var back = UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/CelestialBack");
            Assert.Greater(back.height, back.width);
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
            const System.Reflection.BindingFlags instance = hidden | System.Reflection.BindingFlags.Instance;
            var viewType = typeof(DuelCardView);
            var view = viewType.GetMethod("Create", hidden | System.Reflection.BindingFlags.Static)
                .Invoke(null, new object[] { root.transform, DuelCardView.DisplayMode.Small });
            var art = (UnityEngine.UI.Image)viewType.GetField("art", instance).GetValue(view);
            var badge = ((DuelCardView)view).transform.Find("Face/DeckCountBadge");
            badge.gameObject.SetActive(true);
            var numeral = badge.Find("Count").GetComponent<TMPro.TextMeshProUGUI>();
            // EditMode skips HoverableText.Awake. Bind its TMP target as the player does.
            typeof(scr_HoverableText).GetField("m_TextMeshPro", instance)
                .SetValue(numeral.GetComponent<scr_HoverableText>(), numeral);
            void Copies(int count, bool maxed) => viewType.GetMethod("SetDeckCopies", instance)
                .Invoke(view, new object[] { count, maxed });
            Copies(0, false);
            Assert.IsFalse(badge.gameObject.activeSelf);
            Copies(1, false);
            Assert.IsTrue(badge.gameObject.activeSelf);
            numeral.ForceMeshUpdate(true);
            Assert.AreEqual("1", numeral.GetParsedText(),
                $"Source '{numeral.text}', size {numeral.rectTransform.rect}, active {numeral.isActiveAndEnabled}, font {numeral.fontSize}");
            Assert.IsTrue(numeral.textInfo.characterInfo[0].isVisible);
            Assert.AreEqual(UnityEngine.Color.white, numeral.color);
            Copies(1, true);
            Assert.AreEqual(new UnityEngine.Color(1, 1, 0, 1), numeral.color);
            Copies(0, false);
            Assert.IsFalse(badge.gameObject.activeSelf);
            var sleeve = (UnityEngine.UI.RawImage)viewType.GetField("defaultSleeve", instance).GetValue(view);
            void Bind(bool concealed) => viewType.GetMethod("Bind", instance)
                .Invoke(view, new object[] { normal, star, null, back, concealed, false });
            Bind(false);
            Assert.AreSame(star, art.sprite);
            var smallBadge = (DuelAttributeBadge)viewType.GetField("smallAttributeBadge", instance).GetValue(view);
            Assert.IsTrue(smallBadge.enabled);
            viewType.GetMethod("SetAttributeIcon", instance).Invoke(view, new object[] { star });
            Assert.IsFalse(smallBadge.enabled);
            Assert.AreSame(star, smallBadge.transform.Find("AttributeIcon").GetComponent<UnityEngine.UI.Image>().sprite);
            Bind(true);
            Assert.IsNull(art.sprite);
            Assert.AreSame(back, sleeve.texture);
            Bind(false);
            Assert.IsTrue(smallBadge.enabled, "A new card should clear the previous icon");
            Assert.IsNull(sleeve.texture);
            Bind(true);
            ((DuelCardView)view).SetMode(DuelCardView.DisplayMode.Large);
            var footer = ((DuelCardView)view).transform.Find("Face/Inscriptions/Footer").gameObject;
            var stars = (DuelStarLine)viewType.GetField("stars", instance).GetValue(view);
            normal.level = 1;
            Bind(false);
            Assert.IsTrue(((DuelAttributeBadge)viewType.GetField("attributeBadge", instance).GetValue(view)).enabled);
            CheckStarMesh(stars, false);
            normal.type = "XYZ Monster";
            Bind(false);
            CheckStarMesh(stars, true);
            var starSettings = new UnityEditor.SerializedObject(stars);
            var multiplier = stars.transform.Find("Multiplier").GetComponent<scr_HoverableText>();
            var allocation = stars.GetComponent<UnityEngine.UI.LayoutElement>();
            Assert.Greater(allocation.flexibleWidth, 0);
            Assert.Greater(allocation.minWidth, starSettings.FindProperty("diameter").floatValue);
            normal.level = 12;
            float full = normal.level * starSettings.FindProperty("diameter").floatValue +
                (normal.level - 1) * starSettings.FindProperty("spacing").floatValue;
            foreach (bool rank in new[] { true, false })
            {
                normal.type = rank ? "XYZ Monster" : "Normal Monster";
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, full);
                Bind(false);
                Assert.AreEqual("× 12", multiplier.replaceText, "Exact fit uses the compact form");
                Assert.IsTrue(multiplier.gameObject.activeSelf);
                Assert.AreEqual(rank ? 0f : 1f, multiplier.SelfRect.anchorMin.x);
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, full + 1);
                Assert.AreEqual("", multiplier.replaceText, "Expansion restores the full line");
                Assert.IsTrue(multiplier.gameObject.activeSelf, "Expansion must not unregister TMP during layout");
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, allocation.minWidth);
                Assert.AreEqual("× 12", multiplier.replaceText);
                Assert.GreaterOrEqual(multiplier.SelfRect.offsetMin.x + multiplier.SelfRect.anchorMin.x * allocation.minWidth, 0);
                Assert.LessOrEqual(multiplier.SelfRect.offsetMax.x + multiplier.SelfRect.anchorMax.x * allocation.minWidth, allocation.minWidth);
            }
            // Exercise the canvas registry's layout pass, not just direct rect changes.
            var row = (UnityEngine.RectTransform)stars.transform.parent;
            var caption = multiplier.GetComponent<TMPro.TextMeshProUGUI>();
            typeof(scr_HoverableText).GetField("m_TextMeshPro", instance).SetValue(multiplier, caption);
            foreach (float width in new[] { full * 4, allocation.minWidth })
            {
                row.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, width);
                UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(row);
                UnityEngine.Canvas.ForceUpdateCanvases();
                Assert.IsTrue(caption.isActiveAndEnabled);
                Assert.AreEqual(width < full, caption.text.Contains("× 12"), "Multiplier after canvas layout");
            }
            foreach (string kind in new[] { "Spell Card", "Trap Card", "Normal Monster" })
            {
                normal.type = kind;
                Bind(false);
                Assert.AreEqual(kind == "Normal Monster", footer.activeSelf, kind);
                Assert.AreEqual(kind == "Normal Monster", stars.gameObject.activeSelf, kind);
            }
            // Empty ace slots have no card ID. Reuse the same face across both back sources.
            var customBack = ((DuelCardView)view).transform.Find("Back").GetComponent<UnityEngine.UI.Image>();
            void BindEmpty(UnityEngine.Sprite image) => viewType.GetMethod("Bind", instance)
                .Invoke(view, new object[] { null, null, image, back, true, false });
            BindEmpty(heart);
            Assert.IsTrue(customBack.enabled);
            Assert.AreSame(heart, customBack.sprite);
            Assert.IsFalse(sleeve.enabled);
            BindEmpty(null);
            Assert.IsFalse(customBack.enabled);
            Assert.IsTrue(sleeve.enabled);
            Assert.AreSame(back, sleeve.texture);
            Assert.IsFalse(((DuelCardView)view).transform.Find("Face").gameObject.activeSelf);
            Bind(false);
            Assert.IsFalse(sleeve.enabled);
            Assert.IsFalse(customBack.enabled);
            Assert.AreSame(star, art.sprite);
            System.Action<int, UnityEngine.Sprite> ready = (id, loaded) =>
            {
                Assert.AreEqual(era.id, id);
                Assert.IsNull(loaded);
                viewType.GetMethod("SetArt", instance).Invoke(view, new object[] { Resolve(era, loaded), false });
            };
            type.GetMethod("RequestAsync").Invoke(artwork, new object[] { era, ready });
            Assert.AreSame(heart, art.sprite);
            Assert.IsNull(type.GetMethod("Get").Invoke(artwork, new object[] { normal }));
            Assert.IsFalse((bool)type.GetMethod("CanCycle").Invoke(artwork, new object[] { normal }));
            var next = type.GetMethod("NextPrint", hidden | System.Reflection.BindingFlags.Static);
            int Next(int current, bool wrap) => (int)next.Invoke(null,
                new object[] { new[] { 17, 22, 23 }, current, wrap });
            Assert.AreEqual(22, Next(17, true));
            Assert.AreEqual(23, Next(22, true));
            Assert.AreEqual(17, Next(23, true));
            Assert.AreEqual(0, Next(23, false), "The portrait follows the last available print.");
            Assert.AreEqual(17, Next(99, true), "Missing artwork falls back to the first available print.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(star);
            UnityEngine.Object.DestroyImmediate(heart);
        }
    }

    public static void Run()
    {
        CheckBoardSelection();
        Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/Astrolabe"));
        var board = LoadDuelCanvas("Canvas_Duel");
        Assert.IsNull(board.transform.Find("ActionsPane"));
        Assert.IsNull(board.transform.Find("Phases"));
        foreach (string name in new[] { "Hand", "OppHand" })
        {
            var content = board.transform.Find(name + "Pane/" + name);
            var strip = content.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            Assert.IsFalse(strip.childForceExpandWidth);
            Assert.IsFalse(strip.childForceExpandHeight);
            Assert.AreEqual(UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize,
                content.GetComponent<UnityEngine.UI.ContentSizeFitter>().horizontalFit);
            var scroll = content.parent.GetComponents<UnityEngine.MonoBehaviour>().Single(c =>
                c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect");
            Assert.AreEqual(true, scroll.GetType().GetProperty("horizontal").GetValue(scroll));
            Assert.AreEqual(false, scroll.GetType().GetProperty("vertical").GetValue(scroll));
        }
        var view = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DuelCardView").transform.Find("View");
        var size = view.GetComponent<UnityEngine.UI.LayoutElement>();
        Assert.Greater(size.preferredWidth, 0);
        Assert.Greater(size.preferredHeight, size.preferredWidth);
        Assert.IsNotNull(view.Find("Face/Aperture/Art"));
        Assert.IsNotNull(view.Find("Back"));
        Assert.IsNull(view.Find("Face/Frame"));
        Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent,
            view.Find("Face/Aperture/Art").GetComponent<UnityEngine.UI.AspectRatioFitter>().aspectMode);
        var bindings = new UnityEditor.SerializedObject(view.GetComponent<DuelCardView>());
        foreach (var field in new[] { "plate", "sleeve", "art", "cardName", "cardType", "attributeBadge", "attribute", "attributeIcon",
            "stars", "link", "attack", "defense", "counters", "bottomLeft", "bottom", "bottomRight",
            "left", "right", "topLeft", "top", "topRight", "smallHeader", "smallName", "edgeOverlay", "inscriptions",
            "smallAttributeBadge", "smallAttribute", "smallAttributeIcon" })
            Assert.IsNotNull(bindings.FindProperty(field).objectReferenceValue, field);
        var labels = view.Find("Face/Inscriptions");
        var title = labels.Find("Name").GetComponent<TMPro.TextMeshProUGUI>();
        Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, title.overflowMode);
        Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, title.textWrappingMode);
        Assert.AreEqual(18f, title.fontSize);
        CheckAttributeBadge(labels, "Name");
        var aperture = (UnityEngine.RectTransform)view.Find("Face/Aperture");
        var header = (UnityEngine.RectTransform)labels.Find("Header");
        var footer = (UnityEngine.RectTransform)labels.Find("Footer");
        foreach (var strip in new[] { header, footer })
        {
            Assert.AreEqual(aperture.anchorMin.x, strip.anchorMin.x);
            Assert.AreEqual(aperture.anchorMax.x, strip.anchorMax.x);
            Assert.AreEqual(aperture.offsetMin.x, strip.offsetMin.x);
            Assert.AreEqual(aperture.offsetMax.x, strip.offsetMax.x);
        }
        Assert.AreEqual(aperture.anchorMax.y, header.anchorMax.y);
        Assert.AreEqual(aperture.offsetMax.y, header.offsetMax.y);
        Assert.AreEqual(aperture.anchorMin.y, footer.anchorMin.y);
        Assert.AreEqual(aperture.offsetMin.y, footer.offsetMin.y);
        Assert.IsTrue(labels.Find("TypeRow/Type").GetComponent<TMPro.TMP_Text>().richText);
        Assert.IsNull(labels.Find("StarRibbon"));
        Assert.IsNotNull(labels.Find("TypeRow/Stars").GetComponent<DuelStarLine>());
        foreach (string field in new[] { "TypeRow/Type", "Attack", "Defense", "LinkRating", "AttributeBadge/Attribute" })
            Assert.AreEqual(16f, labels.Find(field).GetComponent<TMPro.TextMeshProUGUI>().fontSize, field);
        var edge = view.Find("Face/EdgeOverlay");
        Assert.AreEqual(8, edge.GetComponentsInChildren<DuelLinkMarker>(true).Length);
        var small = view.Find("Face/SmallHeader/SmallName").GetComponent<TMPro.TextMeshProUGUI>();
        var smallHeader = (UnityEngine.RectTransform)small.transform.parent;
        Assert.AreEqual(aperture.anchorMax.y, smallHeader.anchorMax.y);
        Assert.AreEqual(aperture.offsetMax.y, smallHeader.offsetMax.y);
        Assert.AreEqual(TMPro.HorizontalAlignmentOptions.Left, small.horizontalAlignment);
        CheckAttributeBadge(small.transform.parent, "SmallName");
        Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, small.overflowMode);
        Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, small.textWrappingMode);
        Assert.IsFalse(labels.gameObject.activeSelf);
        Assert.IsTrue(small.transform.parent.gameObject.activeSelf);
        var icon = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/CardIcon");
        Assert.IsNotNull(icon.GetComponent<scr_CharIconBox>().picture);
        Assert.IsNotNull(icon.GetComponent<UnityEngine.UI.AspectRatioFitter>());
        var section = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DuelChoiceSection");
        Assert.IsNotNull(section.transform.Find("Location"));
        Assert.IsNotNull(section.transform.Find("Cards").GetComponent<UnityEngine.UI.GridLayoutGroup>());
        foreach (string path in new[] { "Mat", "HistoryPane/History", "Dismiss",
            "Phase", "TopPlate/TopLP", "BottomPlate/BottomCount",
            "Picker/ChoicesPane/Choices", "Command/CommandsPane/Commands" })
            Assert.IsNotNull(board.transform.Find(path), path);
        var operation = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/ComboOperation");
        Assert.IsNotNull(operation);
        Assert.IsNotNull(operation.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(operation.GetComponentsInChildren<scr_HoverableText>(true)
            .SingleOrDefault(label => label.name == "OperationLabel"));
        foreach (var part in new[] { "OperationCard", "OperationCard2" })
            Assert.IsNotNull(operation.GetComponentsInChildren<scr_SelectableText>(true)
                .SingleOrDefault(button => button.name == part && button.showBrackets), part);
        Assert.IsNotNull(operation.GetComponentsInChildren<UnityEngine.UI.Image>(true)
            .SingleOrDefault(image => image.name == "CurrentStep"));
        var comboResult = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/ComboResult");
        Assert.IsNotNull(comboResult);
        Assert.IsNotNull(comboResult.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
        var resultHeader = comboResult.transform.Find("ResultHeader");
        Assert.IsNotNull(resultHeader.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(resultHeader.Find("ResultTitle").GetComponent<scr_HoverableText>());
        foreach (string part in new[] { "ResultToggle", "ResultExecute" })
            Assert.IsNotNull(resultHeader.Find(part).GetComponent<scr_SelectableText>(), part);
        Assert.IsNotNull(comboResult.transform.Find("ResultSummary").GetComponent<scr_HoverableText>());
        foreach (string part in new[] { "ResultField", "ResultSteps" })
            Assert.IsNotNull(comboResult.transform.Find(part).GetComponent<UnityEngine.UI.VerticalLayoutGroup>(), part);
        Assert.IsFalse(comboResult.transform.Find("ResultSteps").gameObject.activeSelf);
        var calculator = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/ComboCalculator");
        Assert.IsNotNull(calculator);
        foreach (string zone in new[] { "CalcHeader", "CalculatorGoals", "CalcLinesPane/CalcLines" })
            Assert.IsNotNull(calculator.transform.Find(zone), zone);
        var tile = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DuelBoardTile");
        var activeStat = tile.transform.Find("ActiveStat");
        Assert.IsFalse(activeStat.gameObject.activeSelf);
        Assert.IsNotNull(activeStat.Find("Attack").GetComponent<scr_HoverableText>());
        Assert.IsNotNull(activeStat.Find("Defense").GetComponent<scr_HoverableText>());
        foreach (string path in new[] { "Art", "Concealed", "Playable", "Target", "Chosen", "Badge/Number",
            "OpponentPlayable", "OpponentTarget", "OpponentChosen" })
            Assert.IsNotNull(tile.transform.Find(path), path);
        foreach (string page in new[] { "Canvas_Duel", "Canvas_DeckBuilder", "Canvas_PracticeDuel" })
        {
            var prefab = LoadDuelCanvas(page);
            CheckFixedControls(prefab);
            Assert.IsNotNull(prefab.GetComponent<UnityEngine.Canvas>(), page);
            Assert.IsNotNull(prefab.GetComponent<scr_Canvas_tooltipHandler>().TextPopup_Prefab_01, page);
            foreach (string zone in new[] { page == "Canvas_DeckBuilder" ? "LibraryHeader" : "Header",
                page == "Canvas_DeckBuilder" ? "NamePane/NameDialog/NameMenu" : "Footer",
                page == "Canvas_DeckBuilder" ? "FilterOverlay/FilterPane/FilterContent" :
                page == "Canvas_PracticeDuel" ? "PickerOverlay/PickerPanel/PickerBody/PickerList/MenuPane/Menu" : "MenuPane/Menu" })
                Assert.IsNotNull(prefab.transform.Find(zone), page + "/" + zone);
            if (page == "Canvas_PracticeDuel")
            {
                var setup = prefab.transform.Find("Setup");
                Assert.IsNotNull(setup);
                var settings = setup.Find("Settings");
                Assert.IsNotNull(settings.Find("DuelRuleLabel"));
                Assert.IsNotNull(settings.Find("DuelBanLabel"));
                foreach (string name in new[] { "RulesetDropdown", "BanlistDropdown" })
                {
                    var control = settings.Find(name).GetComponent<TMPro.TMP_Dropdown>();
                    Assert.IsNotNull(control.template);
                    Assert.IsNotNull(control.captionText);
                }
                var picker = prefab.transform.Find("PickerOverlay");
                var deckControls = prefab.GetComponent<DuelCanvasControls>().Controls.ToDictionary(b => b.id, b => b.button);
                Assert.IsFalse(picker.gameObject.activeSelf);
                Assert.IsTrue(picker.GetComponent<UnityEngine.UI.Image>().raycastTarget);
                var tabBar = picker.Find("PickerPanel/PickerBar/DeckTabs");
                Assert.IsNotNull(tabBar.Find("DeckPrefix"));
                Assert.IsNotNull(tabBar.Find("DeckSuffix"));
                Assert.AreSame(tabBar, deckControls["CustomDecks"].transform.parent);
                Assert.AreSame(tabBar, deckControls["PresetDecks"].transform.parent);
                var pickerBody = picker.Find("PickerPanel/PickerBody");
                var deckSidebar = pickerBody.Find("DeckSidebar");
                Assert.Less(deckSidebar.GetSiblingIndex(), pickerBody.Find("PickerList").GetSiblingIndex());
                Assert.IsNotNull(deckSidebar.Find("LibraryDetailsPane/LibraryDetails"));
                Assert.IsTrue(deckControls["OpenLibraryFilters"].transform.IsChildOf(pickerBody.Find("PickerList")));
                var pickerEntry = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DeckPickerEntry");
                Assert.IsNotNull(pickerEntry);
                Assert.IsNotNull(pickerEntry.transform.Find("Select").GetComponent<scr_SelectableText>());
                var summaryLabel = pickerEntry.transform.Find("Composition");
                Assert.IsNotNull(summaryLabel.GetComponent<scr_HoverableText>());
                Assert.IsNull(summaryLabel.GetComponent<scr_SelectableText>());
                Assert.AreEqual(1, pickerEntry.GetComponentsInChildren<scr_SelectableText>(true).Length);
                var filters = picker.Find("LibraryFilterOverlay");
                Assert.IsFalse(filters.gameObject.activeSelf);
                Assert.IsTrue(filters.GetComponent<UnityEngine.UI.Image>().raycastTarget);
                foreach (var key in new[] { "RuleMaster", "BanNone", "EraExclude", "CloseLibraryFilters" })
                    Assert.IsTrue(deckControls[key].transform.IsChildOf(filters), key);
                foreach (var key in new[] { "CustomDecks", "PresetDecks", "OpenLibraryFilters", "SetupDone" })
                    Assert.IsTrue(deckControls[key].transform.IsChildOf(picker), key);
                Assert.AreSame(prefab.transform.Find("Footer"),
                    prefab.GetComponent<DuelCanvasControls>().Controls.Single(b => b.id == "Back").button.transform.parent);
                foreach (string seat in new[] { "0", "1" })
                {
                    var nameBar = (UnityEngine.RectTransform)setup.Find("Seat" + seat);
                    var selector = (UnityEngine.RectTransform)setup.Find("Player" + seat);
                    Assert.AreSame(selector, deckControls["SelectDeck" + seat].transform.parent);
                    Assert.AreEqual(nameBar.anchorMin.y, selector.anchorMin.y);
                    Assert.AreEqual(nameBar.anchorMax.y, selector.anchorMax.y);
                    Assert.LessOrEqual(nameBar.anchorMax.x, selector.anchorMin.x);
                    foreach (string deckSection in new[] { "Main", "Extra", "Side" })
                    {
                        Assert.IsNotNull(setup.Find(deckSection + "Title" + seat));
                        Assert.IsNotNull(setup.Find(deckSection + "Pane" + seat + "/" + deckSection + seat));
                    }
                }
                continue;
            }
            var preview = prefab.transform.Find("CardInfo/InfoPanel");
            Assert.IsNotNull(preview, page);
            foreach (string zone in new[] { "Display", "Switch", "DetailsPane/Details" })
                Assert.IsNotNull(preview.Find(zone), page + "/" + zone);
            {
                var nested = prefab.transform.Find(page == "Canvas_DeckBuilder"
                    ? "TestHandPage/CalculatorColumn/ComboCalculator" : "ComboCalculator");
                Assert.IsNotNull(nested, page);
                Assert.AreSame(calculator, UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(nested.gameObject), page);
                Assert.IsNull(prefab.transform.Find("DetailsPane"));
                Assert.IsNotNull(preview.Find("CloseInfo"));
            }
            if (page == "Canvas_DeckBuilder")
            {
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane/BuilderDetails" })
                    Assert.IsNotNull(prefab.transform.Find("Sidebar/" + zone), page + "/Sidebar/" + zone);
                CheckBuilderPages(prefab);
                var main = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/DeckColumn");
                var sidebar = (UnityEngine.RectTransform)prefab.transform.Find("Sidebar");
                Assert.LessOrEqual(sidebar.anchorMax.x, main.anchorMin.x);
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane" })
                {
                    var rect = (UnityEngine.RectTransform)sidebar.Find(zone);
                    Assert.AreSame(sidebar, rect.parent, zone);
                    Assert.Greater(rect.anchorMax.x, rect.anchorMin.x, zone);
                    Assert.LessOrEqual(rect.anchorMax.x, 1f, zone);
                }
            }
        }
        Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/Portrait")
            .GetComponent<scr_CharPortraitBox>().picture);
        CheckComboExecution();
        var machines = EraDuelHost.LoadDeck("EraMachines");
        var second = new EraDuelHost(machines, EraDuelHost.LoadDeck("EraGoblin"), new EraDuelRoster(),
            "EraMachines", "EraGoblin", true, false, 1);
        StringAssert.Contains("P2", RoundTrip(second).Status);
        Assert.AreEqual(1, second.Save.firstSeat);
        var save = new EraDuelHost(machines, EraDuelHost.LoadDeck("EraGoblin"), new EraDuelRoster(),
            "EraMachines", "EraGoblin").Save;
        // Seed 3 opens with #7, the third copy of 39903.
        save.seed = 3;
        save.genders[39903] = false;
        save.firstGender = "Female";
        var host = EraDuelHost.Restore(save);
        var concealed = EraDuelHost.Restore(JsonConvert.DeserializeObject<EraDuelSave>(
            JsonConvert.SerializeObject(save)));
        var set = concealed.Options().FirstOrDefault(r => r.label.StartsWith("Set "));
        for (uint seed = 4; set.run == null && seed < 12; seed++)
        {
            concealed.Save.seed = seed;
            concealed = EraDuelHost.Restore(concealed.Save);
            set = concealed.Options().FirstOrDefault(r => r.label.StartsWith("Set "));
        }
        Assert.IsNotNull(set.run);
        {
            set.run();
            Play(concealed, "Review responses");
            var hidden = concealed.Board().Single(row => row.label.Contains("BackRow"));
            StringAssert.DoesNotContain("#",hidden.label);
            Assert.AreEqual("Set",hidden.tooltip);
        }
        var visible = host.History(false).ToArray();
        int recorded = host.History(true).Count();
        Play(host, "Review responses");
        CollectionAssert.AreEqual(visible,host.History(false).ToArray());
        Assert.AreEqual(recorded+1,host.History(true).Count());
        host.Save.firstModule = "Custom/NoLongerPresent";
        host = RoundTrip(host);
        Assert.IsFalse(host.Save.genders[39903]);
        Assert.AreEqual("Female", host.Save.firstGender);
        Play(host, "Review responses");
        Play(host, "Summon " + machines.GetDefinition(39903).name);
        Play(host, "Search monster");
        Assert.IsTrue(host.History(false).Any(line => line.Contains("Search monster")));
        StringAssert.Contains("Chain 1", host.Status);
        host = RoundTrip(host);
        Play(host, "Resolve");
        StringAssert.Contains("choosing", host.Status);
        var fork = RoundTrip(host);
        var choice = host.Options().Last(r => r.run != null && r.label.Contains("#"));
        choice.run();
        Play(fork, choice.label);
        Assert.AreEqual(host.Status, fork.Status);
        CollectionAssert.AreEqual(host.Board().ToArray(), fork.Board().ToArray());
        Play(host, "Proceed · End");
        Play(host, "Next turn");
        StringAssert.Contains("Turn 2", host.Status);
        host = RoundTrip(host);
        var badMove = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        badMove.log.Add(null);
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(badMove));
        badMove.log.RemoveAt(badMove.log.Count - 1);
        int normal = badMove.moves.FindIndex(move => move.kind == EraDuelSave.Kind.Normal);
        badMove.moves[normal] = new EraDuelSave.Move(EraDuelSave.Kind.Normal, 55);
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(badMove));
        var badPhase = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        badPhase.moves[0] = new Move(Kind.NextTurn);
        StringAssert.Contains("Move 1 (NextTurn)", Assert.Throws<InvalidDataException>(
            () => EraDuelHost.Restore(badPhase)).Message);
        var badPick = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        int accepted = badPick.moves.FindIndex(move => move.kind == Kind.Accept);
        Assert.GreaterOrEqual(accepted, 0);
        badPick.moves[accepted] = new Move(Kind.Accept, int.MaxValue);
        StringAssert.Contains($"Move {accepted + 1} (Accept)", Assert.Throws<InvalidDataException>(
            () => EraDuelHost.Restore(badPick)).Message);
        host.Save.initialCards[0] = -1;
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(host.Save));
        save.format++;
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(save));
    }
}
