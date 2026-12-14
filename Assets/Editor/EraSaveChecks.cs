using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

public static class EraSaveChecks
{
    static void CheckBuilderPages(UnityEngine.GameObject prefab)
    {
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
            foreach (var rect in root.GetComponentsInChildren<UnityEngine.RectTransform>(true))
                zones.Add(rect.name, rect);
            var list = root.transform.Find("LibraryPage/DeckListPane/DeckList");
            Assert.IsNotNull(list);
            var marker = new UnityEngine.GameObject("Existing preset").transform;
            marker.SetParent(list, false);
            var page = type.GetField("builderPage", flags);
            foreach (var name in new[] { "Library", "Deck", "Library", "Deck", "Filters", "Values",
                "Filters", "Deck", "Info", "Name", "Description", "Hand", "Discard", "Library" })
            {
                page.SetValue(phone, System.Enum.Parse(page.FieldType, name));
                type.GetMethod("SelectBuilderPage", flags).Invoke(phone, null);
                Assert.AreEqual(name == "Library", zones["LibraryPage"].gameObject.activeSelf);
                Assert.AreEqual(name == "Deck", zones["EditorPage"].gameObject.activeSelf);
                Assert.AreEqual(name == "Filters", zones["MenuPane"].gameObject.activeSelf);
                Assert.IsTrue(list.parent.gameObject.activeSelf && list.gameObject.activeSelf);
                Assert.AreSame(marker, list.GetChild(0));
            }
            foreach (var path in new[] { "LibraryPage/PreviewMainPane/PreviewMain",
                "LibraryPage/PreviewExtraPane/PreviewExtra", "EditorPage/SearchBar", "EditorPage/CatalogPane/Catalog" })
                Assert.IsNotNull(root.transform.Find(path), path);
            Assert.IsNotNull(zones["CatalogPane"].GetComponent<UnityEngine.EventSystems.IScrollHandler>());
            var terms = (System.Collections.Generic.Dictionary<int, string[]>)type.GetMethod("BuildBuilderSearchTerms",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { DuelCatalog.Current });
            CollectionAssert.Contains(terms[62962630], "Branded");
            CollectionAssert.Contains(terms[44362883], "Branded");
            CollectionAssert.DoesNotContain(terms[62962630], "62962630");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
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

    static void CheckBoardSelection()
    {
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

    static void CheckAttributeBadge(UnityEngine.Transform labels)
    {
        var badge = labels.Find("AttributeBadge").GetComponent<DuelAttributeBadge>();
        Assert.IsNotNull(badge);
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

    public static void Run()
    {
        CheckBoardSelection();
        foreach (string asset in new[] { "Astrolabe", "CompassBack" })
            Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/" + asset), asset);
        var board = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/Canvas_Duel");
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
            "left", "right", "topLeft", "top", "topRight", "smallHeader", "smallName", "edgeOverlay", "inscriptions" })
            Assert.IsNotNull(bindings.FindProperty(field).objectReferenceValue, field);
        var labels = view.Find("Face/Inscriptions");
        var title = labels.Find("Name").GetComponent<TMPro.TextMeshProUGUI>();
        Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, title.overflowMode);
        Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, title.textWrappingMode);
        Assert.AreEqual(18f, title.fontSize);
        CheckAttributeBadge(labels);
        foreach (string field in new[] { "Type", "Attack", "Defense", "LinkRating", "Stars", "AttributeBadge/Attribute" })
            Assert.AreEqual(16f, labels.Find(field).GetComponent<TMPro.TextMeshProUGUI>().fontSize, field);
        var edge = view.Find("Face/EdgeOverlay");
        Assert.AreEqual(8, edge.GetComponentsInChildren<DuelLinkMarker>(true).Length);
        var small = edge.Find("SmallHeader/SmallName").GetComponent<TMPro.TextMeshProUGUI>();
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
            "Phase", "TopPlate/TopLP", "BottomPlate/BottomCount", "CalcHeader", "CalcLinesPane/CalcLines",
            "Picker/ChoicesPane/Choices", "Command/CommandsPane/Commands" })
            Assert.IsNotNull(board.transform.Find(path), path);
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
            var prefab = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/" + page);
            Assert.IsNotNull(prefab, page);
            Assert.IsNotNull(prefab.GetComponent<UnityEngine.Canvas>(), page);
            Assert.IsNotNull(prefab.GetComponent<scr_Canvas_tooltipHandler>().TextPopup_Prefab_01, page);
            foreach (string zone in new[] { "Header", "Footer", "MenuPane/Menu" })
                Assert.IsNotNull(prefab.transform.Find(zone), page + "/" + zone);
            bool fixedPreview = page == "Canvas_PracticeDuel";
            var preview = fixedPreview ? prefab.transform : prefab.transform.Find("CardInfo/InfoPanel");
            Assert.IsNotNull(preview, page);
            foreach (string zone in new[] { "Display", "Switch", "DetailsPane/Details" })
                Assert.IsNotNull(preview.Find(zone), page + "/" + zone);
            if (!fixedPreview)
            {
                Assert.IsNull(prefab.transform.Find("DetailsPane"));
                Assert.IsNotNull(preview.Find("CloseInfo"));
            }
            if (page == "Canvas_DeckBuilder")
            {
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane/BuilderDetails" })
                    Assert.IsNotNull(prefab.transform.Find(zone), page + "/" + zone);
                CheckBuilderPages(prefab);
                var main = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/MainPane");
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane" })
                {
                    var rect = (UnityEngine.RectTransform)prefab.transform.Find(zone);
                    Assert.IsTrue(rect.gameObject.activeSelf, zone);
                    Assert.Greater(rect.anchorMax.x, rect.anchorMin.x, zone);
                    Assert.LessOrEqual(rect.anchorMax.x, main.anchorMin.x, zone);
                }
            }
        }
        Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/Portrait")
            .GetComponent<scr_CharPortraitBox>().picture);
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
