using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using NUnit.Framework;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

public static class EraPracticeChecks
{
    [Test]
    public static void DuelCopiesKeepDistinctAnatomyAcrossGenderChangesAndReload()
    {
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var oldCampaign = scr_System_CampaignManager.current;
        var host = new UnityEngine.GameObject("Duel anatomy fixture");
        host.SetActive(false);
        var actors = new List<Character_Trainable>();
        Character_Trainable Actor(bool temporary)
        {
            var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
            actors.Add(actor);
            actor.isTemporaryActor = temporary;
            actor.Appearance = Humanoid_GenderAppearance.Female;
            actor.Template = new CharaTrainableTemplate { Appearance = actor.Appearance };
            typeof(Character_Trainable).GetField("Portrait", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(actor, new PortraitManager());
            return actor;
        }
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(scr_System_CampaignManager).GetField("Index_ItemReferenceID", fields)
                .SetValue(campaign, new Dictionary<int, Item_Instance>());
            typeof(scr_System_CampaignManager).GetField("deletedRefIDs", fields)
                .SetValue(campaign, new List<int> { 101, 102 });
            var master = scr_System_Serializer.current.MasterList = new MasterList();
            var messages = new List<string>();
            master.Items = JsonConvert.DeserializeObject<Index_Item_Base>(@"{'list':[{
                'id':'clothing_fixture','itemComps_Template':[{'compType':'ItemComponent_Equippable',
                'comp_Equippable':{'equipSlot':['Lower'],'equipLayer':'Skin'}}]}]}");
            master.Items.RegisterAllID(messages);
            master.humanoid_Races = JsonConvert.DeserializeObject<Humanoid_Race_Index>(
                @"{'list':[{'ID':'humanRace_human','RaceType':['humanRace'],'bodyPartRoot':'core'}]}");
            master.humanoid_Races.RegisterAllID(messages);
            master.humanoid_RaceTemplates.RegisterAllID(messages);
            var definitions = File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "..", "Data", "PawnDefs", "Traits_nsfw.json"));
            master.Traits_Groups.traits_BODY_SEX = JsonConvert.DeserializeObject<MasterList>(definitions).Traits_Groups.traits_BODY_SEX;
            master.Traits_Groups.RegisterAllID(messages);
            master.Traits_Groups.LateInitialize();
            master.BodyPartBases = JsonConvert.DeserializeObject<Index_BodyPartBase>(@"{
                'BodyPart_Base':[{'id':'core','AvailableSlots':['Lower'],'internalID':['shared','vagina','penis']}],
                'BodyInternal_Base':[{'id':'shared'},{'id':'vagina','tags':['vagina']},{'id':'penis','tags':['penis']}] }");
            master.BodyPartBases.RegisterAllID(messages);

            var source = Actor(false);
            source.Body = JsonConvert.DeserializeObject<Character_Body>(@"{'Height':173,
                'bodyTraits':['trait_Size_P_none','trait_Size_V_1'],
                'body':[{'baseID':'core','contentsIndex':{'Skin||Lower':17},
                    'internals':[{'baseID':'shared'},{'baseID':'vagina','volume_capacity':45}]}]}");
            source.Body.ReEstablishParent(source);
            var first = Actor(true);
            var second = Actor(true);
            void Mount(Character_Trainable actor, string id)
            {
                actor.BaseID = id;
                actor.Inventory.ReEstablishParent(actor);
                actor.Template.initialInventory.Add(new presetInventory { ID = "clothing_fixture" });
                actor.Template.initialInventory.Add(new presetInventory { ID = "unrelated_item" });
                actor.Template.overrideInventory.Add(new presetInventory { ID = "clothing_spare", equipOnSpawn = false });
                typeof(scr_System_CampaignManager).GetMethod("InitializeStartingEquipment", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { actor, source.Body });
            }
            Mount(first, "era_duel_2000");
            Mount(second, "era_duel_human_Female");
            var unrelated = Actor(true);
            Mount(unrelated, "resident");
            Assert.IsEmpty(unrelated.Inventory.Contents);
            var a = first.Body;
            var b = second.Body;
            int firstItem = first.Inventory.Contents.Single().RefID;
            int secondItem = second.Inventory.Contents.Single().RefID;
            Assert.AreNotEqual(firstItem, secondItem);
            Assert.IsTrue(a.IsEquipped(firstItem));
            Assert.IsTrue(b.IsEquipped(secondItem));
            Assert.AreEqual(173, a.Height);
            Assert.IsTrue(source.Body.IsEquipped(17));
            Assert.IsFalse(a.IsEquipped(17));
            Assert.AreSame(first, a.Internals[1].Owner);
            a.Internals[1].volume_capacity = 51;
            var shared = a.Internals[0];
            a.ApplyDuelGender("Male");
            Assert.AreEqual(Humanoid_GenderAppearance.Male, first.Appearance);
            Assert.IsTrue(a.HasBodyTag("penis"));
            Assert.IsFalse(a.HasBodyTag("vagina"));
            Assert.AreSame(shared, a.Internals[0]);
            Assert.IsTrue(b.HasBodyTag("vagina"));
            Assert.IsFalse(b.HasBodyTag("penis"));
            Assert.AreEqual(45, b.Internals[1].volume_capacity);
            Assert.AreEqual(45, source.Body.Internals[1].volume_capacity);

            first.Body = JsonConvert.DeserializeObject<Character_Body>(JsonConvert.SerializeObject(a, UtilityEX.SerializerSettings), UtilityEX.SerializerSettings);
            first.Body.ReEstablishParent(first);
            Assert.IsTrue(first.Body.IsEquipped(firstItem));
            first.Body.ApplyDuelGender("Futanari");
            Assert.IsTrue(first.Body.HasBodyTag("penis"));
            Assert.IsTrue(first.Body.HasBodyTag("vagina"));
            first.Body.ApplyDuelGender(null);
            Assert.AreEqual(Humanoid_GenderAppearance.Female, first.Appearance);
            Assert.IsFalse(first.Body.HasBodyTag("penis"));
            Assert.AreEqual(51, first.Body.Internals.Single(x => x.baseID == "vagina").volume_capacity);
            first.Inventory.Destroy();
            Assert.IsNull(campaign.FindItemInstanceByID(firstItem));
            Assert.IsTrue(b.IsEquipped(secondItem));
            Assert.IsTrue(source.Body.IsEquipped(17));
            second.Inventory.Destroy();
            Assert.IsEmpty(campaign.InstancedItems);
        }
        finally
        {
            foreach (var actor in actors) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
            scr_System_Serializer.current = oldSerializer;
            scr_System_CampaignManager.current = oldCampaign;
            scr_System_CentralControl.current = oldControl;
        }
    }

    // Test the same redacted snapshot the canvas receives, including the
    // bot's private turn. Keep engine slots and command metadata internal.
    static void CheckCanvas(EraDuelHost host, bool opening = false)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var args = new object[] { null };
        var rows = (System.Collections.IList)typeof(EraDuelHost).GetMethod("BoardOptions", flags).Invoke(host, args);
        var moves = (IReadOnlyList<EraDuelSave.Move>)args[0];
        Assert.AreEqual(rows.Count, moves.Count);
        var options = host.Options();
        Assert.AreEqual(options.Count, moves.Count);
        for (int i = 0; i < moves.Count; i++)
        {
            if (options[i].label == "Pass") Assert.AreEqual(Kind.Review, moves[i].kind);
            if (options[i].label == "Proceed · End")
            {
                Assert.AreEqual(Kind.Phase, moves[i].kind);
                Assert.AreEqual((int)Phase.End, moves[i].target);
            }
        }
        if (!opening) return;
        var board = (System.Array)typeof(EraDuelHost).GetMethod("ReadBoard", flags).Invoke(host, args);
        int mine = 0, hidden = 0;
        foreach (object card in board)
        {
            object Field(string name) => card.GetType().GetField(name, flags).GetValue(card);
            var zone = (CardZone)Field("zone");
            int seat = (int)Field("seat");
            if (zone == CardZone.Hand && seat == 0)
            {
                mine++;
                Assert.IsNotNull(Field("card"));
            }
            if (zone == CardZone.Hand && seat == 1) hidden++;
            if (zone == CardZone.Deck || seat == 1 && (zone == CardZone.Hand || zone == CardZone.ExtraDeck))
            {
                Assert.IsNull(Field("card"));
                Assert.IsNull(Field("name"));
                Assert.AreEqual(0, Field("actorId"));
            }
        }
        Assert.AreEqual(5, mine);
        Assert.AreEqual(5, hidden);
    }

    static EraDuelHost Reload(EraDuelHost host)
    {
        var saved = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        var copy = EraDuelHost.Restore(saved);
        Assert.AreEqual(host.Status,copy.Status);
        CollectionAssert.AreEqual(host.Options().Select(x => x.label),copy.Options().Select(x => x.label));
        CollectionAssert.AreEqual(host.Board(),copy.Board());
        Assert.AreEqual(host.Save.moves.Count,copy.Save.moves.Count);
        return copy;
    }

    static bool[] PositionChoices(EraDuelHost host, Move move)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object plan = typeof(EraDuelHost).GetMethod("BoardPlan", flags).Invoke(host, new object[] { move });
        var steps = (System.Collections.IEnumerable)plan.GetType().GetField("steps", flags).GetValue(plan);
        return steps.Cast<object>().Select(step =>
            (bool)step.GetType().GetField("choosePosition", flags).GetValue(step)).ToArray();
    }

    static bool Defending(EraDuelHost host, int slot)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var board = (System.Array)typeof(EraDuelHost).GetMethod("ReadBoard", flags)
            .Invoke(host, new object[] { System.Array.Empty<Move>() });
        object card = board.GetValue(slot);
        Assert.AreEqual(CardZone.Monster, card.GetType().GetField("zone", flags).GetValue(card));
        return (bool)card.GetType().GetField("defending", flags).GetValue(card);
    }

    static void CheckPlacement()
    {
        // Seed 2 leaves one Machine in the deck to pay Customize's cost.
        var deck = DuelCatalog.Current.FromYdk("#main\n39905\n39905\n39905\n79892\n79892\n79892");
        var save = new EraDuelHost(deck,deck,new EraDuelRoster(),"Fixture","Fixture").Save;
        save.seed = 2;
        var host = EraDuelHost.Restore(save);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(string name, params object[] args) =>
            typeof(EraDuelHost).GetMethod(name, flags).Invoke(host, args);
        DuelState State() => (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        IReadOnlyList<Move> Offers()
        {
            var args = new object[] { null };
            Call("BoardOptions", args);
            return (IReadOnlyList<Move>)args[0];
        }

        var normal = Offers().First(x => x.kind == Kind.Normal);
        CollectionAssert.AreEqual(new[] { false }, PositionChoices(host, normal));
        CollectionAssert.AreEqual(new[] { 0,1,2,3,4 }, (int[])Call("BoardPlacements", normal));
        Assert.AreEqual(false, Call("BoardBackRow", normal));
        Assert.AreEqual(0, Call("BoardSeat", normal));
        Call("PlaceOnBoard", normal, 5);
        Assert.AreEqual(CardZone.Hand, State().Zone(normal.slot));
        Assert.AreEqual(0, host.Save.moves.Count);
        Call("PlaceOnBoard", normal, 4);
        Call("PlaceOnBoard", normal, 3);
        Assert.AreEqual(1, host.Save.moves.Count);
        Assert.AreEqual(4, State().MonsterPosition(normal.slot));

        var set = Offers().First(x => x.kind == Kind.Set);
        Assert.AreEqual(true, Call("BoardBackRow", set));
        Call("PlaceOnBoard", set, 3);
        var offers = Offers();
        var activate = offers.First(x => x.kind == Kind.Activate && x.ability == "Customize" &&
            State().Zone(x.slot) == CardZone.Hand);
        Assert.AreEqual(CardZone.Deck, State().Zone(activate.cost));
        var board = (System.Array)Call("ReadBoard", offers);
        foreach (int slot in Enumerable.Range(0,board.Length).Where(i => State().Zone(i) == CardZone.Deck))
        {
            var card = board.GetValue(slot);
            Assert.AreEqual(slot == activate.cost, card.GetType().GetField("card", flags).GetValue(card) != null);
        }
        CollectionAssert.AreEqual(new[] { 0,1,2,4 }, (int[])Call("BoardPlacements", activate));
        Assert.AreEqual(CardZone.Deck, State().Zone(activate.cost));
        Call("PlaceOnBoard", activate, 2);
        Assert.AreEqual(3, host.Save.moves.Count);
        host = Reload(host);
        Assert.AreEqual(4, State().MonsterPosition(normal.slot));
        Assert.AreEqual(3, State().Column(set.slot));
        Assert.AreEqual(2, State().Column(activate.slot));
        Assert.AreEqual(CardZone.Graveyard, State().Zone(activate.cost));

        var aces = DuelCatalog.Current.FromYdk("#main\n26077387\n26077387\n26077387\n37351133\n37351133\n#extra\n25072579");
        host = new EraDuelHost(aces,aces,new EraDuelRoster(),"Fixture","Fixture");
        var ace = Offers().First(x => x.kind == Kind.Normal);
        Call("PlaceOnBoard", ace, 0);
        var link = Offers().First(x => x.kind == Kind.Summon);
        CollectionAssert.AreEqual(new[] { false }, PositionChoices(host, link));
        CollectionAssert.AreEqual(new[] { 5,6 }, (int[])Call("BoardPlacements", link));
        link.columns = new[] { 6 };
        link.defenses = new[] { true };
        Assert.AreEqual(false, Call("CommitPlacements", link), "Link monsters cannot defend.");
        link.defenses = null;
        Call("PlaceOnBoard", link, 6);
        host = Reload(host);
        Assert.AreEqual(6, State().MonsterPosition(link.slot));
        Assert.IsFalse(Defending(host, link.slot));
        Assert.AreEqual(CardZone.Graveyard, State().Zone(ace.slot));

        var centerDeck = DuelCatalog.Current.FromYdk("#main\n85976588\n85976588\n85976588\n36326160\n36326160");
        host = new EraDuelHost(centerDeck, centerDeck, new EraDuelRoster(), "Fixture", "Fixture");
        var center = Offers().First(x => x.kind == Kind.Activate && x.ability == "center");
        CollectionAssert.AreEqual(new[] { 2 }, (int[])Call("BoardPlacements", center));
        CollectionAssert.AreEqual(new[] { true }, PositionChoices(host, center));
        center.columns = new[] { 2 };
        center.defenses = new[] { true };
        Assert.AreEqual(true, Call("CommitPlacements", center));
        host = Reload(host);
        Assert.AreEqual(2, State().MonsterPosition(center.slot));
        Assert.IsTrue(Defending(host, center.slot));

        // Same contact materials, but only 39908 mandates defense.
        var machines = DuelCatalog.Current.FromYdk("#main\n39903\n39903\n39903\n39905\n39905\n#extra\n39908\n39909");
        foreach (int id in new[] { 39908, 39909 })
        {
            host = new EraDuelHost(machines, machines, new EraDuelRoster(), "Fixture", "Fixture");
            State().Add(39903, 0, CardZone.Monster);
            State().Add(39905, 0, CardZone.Monster);
            var choices = Offers();
            var summon = choices.First(x => x.kind == Kind.Summon && State().VisibleId(0, x.slot) == id);
            CollectionAssert.AreEqual(new[] { Kind.Summon }, DuelBoardSelection.Groups(choices, summon.slot)
                .Select(i => choices[i].kind).Where(kind => kind == Kind.Summon || kind == Kind.SummonDefense));
            CollectionAssert.AreEqual(new[] { id == 39909 }, PositionChoices(host, summon));
            summon.columns = new[] { 3 };
            summon.defenses = new[] { id == 39909 };
            Assert.AreEqual(true, Call("CommitPlacements", summon));
            Assert.IsTrue(Defending(host, summon.slot));
        }
    }

    // Resolve Gamma in response to Ki-sikil. Driver and Gamma are summoned
    // simultaneously, with consecutive zone prompts for the responding seat.
    static void CheckMultiplePlacements()
    {
        const int ki = 36326160, gamma = 38814750, driver = 49036338;
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var frames = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var host = new EraDuelHost(twins, frames, new EraDuelRoster(), "Fixture", "Fixture");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(string name, params object[] args) =>
            typeof(EraDuelHost).GetMethod(name, flags).Invoke(host, args);
        DuelState State() => (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        Move Offer(Kind kind, int cardId = 0)
        {
            var args = new object[] { null };
            Call("BoardOptions", args);
            var moves = (IReadOnlyList<Move>)args[0];
            int index = Enumerable.Range(0, moves.Count).First(i => moves[i].kind == kind &&
                (cardId == 0 || host.Save.initialCards[moves[i].slot] == cardId));
            var move = moves[index];
            if (kind != Kind.Accept) host.Options()[index].run();
            return move;
        }
        Offer(Kind.Normal, ki);
        Offer(Kind.Activate, ki);
        Offer(Kind.Review);
        var response = Offer(Kind.Activate, gamma);
        Offer(Kind.Resolve);
        Assert.IsTrue(State().PendingChoice);
        var pair = Offer(Kind.Accept, driver);
        CollectionAssert.AreEqual(new[] { true, true }, PositionChoices(host, pair));
        // Driver has two destinations. Its first choice blocks Gamma. A third,
        // optional placement reserves the other column but never arrives.
        var layout = new DuelDecks.Goal();
        foreach (var item in new[] { (driver, 0), (driver, 1), (gamma, 0), (ki, 1) })
            layout.Placements.Add(new DuelDecks.Requirement {
                CardId = item.Item1, Zone = CardZone.Monster, Column = item.Item2
            });
        var plan = typeof(EraDuelHost).GetMethod("TryPlanPlacement", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (int[] prior in new int[][] { null, new[] { 0, 1 } })
        {
            object[] args = { State(), 1, layout, pair, null, prior };
            Assert.AreEqual(true, plan.Invoke(null, args));
            CollectionAssert.AreEqual(new[] { 1, 0 }, ((Move)args[3]).columns);
            Assert.IsTrue(State().PendingChoice);
        }
        int before = host.Save.moves.Count;
        Assert.AreEqual(1, Call("BoardSeat", pair));
        Assert.AreEqual(false, Call("BoardBackRow", pair));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, (int[])Call("BoardPlacements", pair));
        pair.columns = new[] { 4 };
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, (int[])Call("BoardPlacements", pair));
        Assert.AreEqual(1, Call("BoardSeat", pair));
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Missing second placement");
        pair.columns = new[] { 4, 4 };
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Duplicate column");
        pair.columns = new[] { 4, 0, 2 };
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Excess placement");
        Assert.AreEqual(before, host.Save.moves.Count);
        Assert.IsTrue(State().PendingChoice);
        Assert.AreEqual(CardZone.Hand, State().Zone(pair.slot));
        Assert.AreEqual(CardZone.Hand, State().Zone(response.slot));

        pair.columns = new[] { 4, 0 };
        pair.defenses = new[] { true };
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Missing second battle position");
        pair.defenses = new[] { true, false };
        Assert.AreEqual(true, Call("CommitPlacements", pair));
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Stale offer");
        Assert.AreEqual(before + 1, host.Save.moves.Count);
        CollectionAssert.AreEqual(pair.columns, host.Save.moves.Last().columns);
        CollectionAssert.AreEqual(pair.defenses, host.Save.moves.Last().defenses);
        pair.defenses[0] = false;
        Assert.IsTrue(host.Save.moves.Last().defenses[0], "The journal must own its battle positions.");
        pair.columns[1] = 4;
        Assert.AreEqual(0, host.Save.moves.Last().columns[1], "The journal must own its column list.");
        Assert.AreEqual(4, State().MonsterPosition(pair.slot));
        Assert.AreEqual(0, State().MonsterPosition(response.slot));
        Assert.IsTrue(Defending(host, pair.slot));
        Assert.IsFalse(Defending(host, response.slot));
        host = Reload(host);
        Assert.AreEqual(4, State().MonsterPosition(pair.slot));
        Assert.AreEqual(0, State().MonsterPosition(response.slot));
        Assert.IsTrue(Defending(host, pair.slot));
        Assert.IsFalse(Defending(host, response.slot));
        Assert.IsTrue(State().TopActivationNegated);

        var saved = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        var last = saved.moves.Last();
        last.defenses = new[] { false };
        saved.moves[before] = last;
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(saved));
        last.defenses = null;
        saved.moves[before] = last;
        var legacy = EraDuelHost.Restore(saved);
        Assert.IsFalse(Defending(legacy, pair.slot));
        Assert.IsFalse(Defending(legacy, response.slot));
        last.columns = new[] { 4 };
        saved.moves[before] = last;
        Assert.Throws<System.IO.InvalidDataException>(() => EraDuelHost.Restore(saved));
        // A single saved column is incomplete for a two-placement command.
        last.columns = null;
        last.column = 4;
        saved.moves[before] = last;
        Assert.Throws<System.IO.InvalidDataException>(() => EraDuelHost.Restore(saved));
    }

    static void CheckCalculator()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var ready = typeof(EraDuelHost).GetProperty("CanCalculateCombo", flags);
        var search = typeof(EraDuelHost).GetMethod("CalculateComboAsync", flags);
        var deck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var hidden = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        for (int seat = 0; seat < 2; seat++)
        {
            var host = new EraDuelHost(seat == 0 ? deck : hidden, seat == 0 ? hidden : deck,
                new EraDuelRoster(), "Fixture", "Fixture", false, false, seat);
            string original = JsonConvert.SerializeObject(host.Save);
            var board = host.Board().ToArray();
            Assert.AreEqual(true, ready.GetValue(host));
            var pending = (System.Threading.Tasks.Task)search.Invoke(host,
                new object[] { System.Threading.CancellationToken.None });
            pending.GetAwaiter().GetResult();
            var lines = (System.Collections.IList)pending.GetType().GetProperty("Result").GetValue(pending);
            Assert.That(lines.Count, Is.InRange(1, 3));
            foreach (object line in lines)
            {
                var steps = (System.Collections.IList)line.GetType().GetField("steps", flags).GetValue(line);
                Assert.IsNotEmpty(steps);
                var first = steps[0];
                Assert.AreEqual("Normal summon", first.GetType().GetField("action", flags).GetValue(first));
                var card = (CardsDB.CardInfo)first.GetType().GetField("card", flags).GetValue(first);
                CollectionAssert.Contains(new[] { 36326160, 73810864 }, card.id);
            }
            Assert.AreEqual(original, JsonConvert.SerializeObject(host.Save));
            CollectionAssert.AreEqual(board, host.Board());
            CheckTwinPlan(Reload(host), seat);
            host.Options().First(x => x.label.Contains("Review responses")).run();
            Assert.AreEqual(false, ready.GetValue(host));
        }
        var bot = new EraDuelHost(deck, hidden, new EraDuelRoster(), "Fixture", "Fixture", true, false, 1);
        Assert.AreEqual(false, ready.GetValue(bot));
    }

    // Exercise the physical seat, card slots and command journal after the planner
    // has interpreted both seats from the acting player's point of view.
    static void CheckTwinPlan(EraDuelHost host, int seat)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(string method, params object[] args) =>
            typeof(EraDuelHost).GetMethod(method, flags).Invoke(host, args);
        string Status() => (string)typeof(EraDuelHost).GetProperty("ComboStatus", flags).GetValue(host);
        const string target = @"{""goals"":[{""name"":""Columns"",""maxSummons"":2,
            ""requirements"":[{""cardId"":36326160,""zone"":""Monster"",""column"":4},
                              {""cardId"":73810864,""zone"":""Monster"",""column"":0}]}]}";
        System.Collections.IList Search(DuelDecks.Goal board)
        {
            var task = (System.Threading.Tasks.Task)Call("CalculateGoalAsync", System.Threading.CancellationToken.None, board);
            task.GetAwaiter().GetResult();
            return (System.Collections.IList)task.GetType().GetProperty("Result").GetValue(task);
        }
        var goal = DuelDecks.ReadGoals(target).Single();
        var limited = Newtonsoft.Json.Linq.JObject.Parse(target);
        limited["goals"][0]["maxSummons"] = 1;
        Assert.IsEmpty(Search(DuelDecks.ReadGoals(limited.ToString()).Single()));
        var plans = Search(goal);
        Assert.IsNotEmpty(plans, $"Both twins should be reachable for seat {seat}.");
        var first = plans[0];
        Assert.AreEqual(2, first.GetType().GetField("summons", flags).GetValue(first));
        var moves = (List<Move>)first.GetType().GetField("moves", flags).GetValue(first);
        Assert.AreEqual(true, Call("StartCombo", first));
        for (int i = 0; i < moves.Count * 3 && Status() != "completed"; i++)
        {
            if (Status() == "waiting")
                host.Options().Single(o => o.label.Contains("Review responses")).run();
            else
                Assert.AreEqual(true, Call("StepCombo"), $"Seat {seat}, command {i}.");
        }
        Assert.AreEqual("completed", Status());
        CollectionAssert.AreEqual(moves.Select(m => m.kind),
            host.Save.moves.Where(m => m.kind != Kind.Review).Select(m => m.kind));
        var restored = Reload(host);
        var state = (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(restored);
        Assert.AreEqual(2, state.SummonCount(seat));
        Assert.AreEqual(0, state.SummonCount(1 - seat));
        Assert.IsTrue(goal.Matches(state, seat), "The journal must restore the selected columns.");

        // The same monsters can change position on their next turn. A new
        // summon is forbidden by the cap and cannot stand in for this move.
        state.BeginPhase(Phase.End);
        state.BeginPhase(Phase.Main, true);
        state.BeginPhase(Phase.End);
        state.BeginPhase(Phase.Main, true);
        state.BeginPhase(Phase.Battle);
        state.BeginPhase(Phase.Main);
        host = restored;
        limited["goals"][0]["maxSummons"] = 0;
        limited["goals"][0]["requirements"][0]["position"] = "Defense";
        limited["goals"][0]["requirements"][1]["position"] = "Attack";
        var positionPlans = Search(DuelDecks.ReadGoals(limited.ToString()).Single());
        Assert.IsNotEmpty(positionPlans);
        var turn = (List<Move>)positionPlans[0].GetType().GetField("moves", flags).GetValue(positionPlans[0]);
        Assert.That(turn.Select(m => m.kind).ToArray(), Is.EqualTo(new[] { Kind.Position }));
        Assert.AreEqual(36326160, state.VisibleId(seat, turn.Single().slot));
    }

    [Test]
    public static void DuelDiagnostics()
    {
        var root = Path.Combine(UnityEngine.Application.temporaryCachePath, "DuelChecks_" + System.Guid.NewGuid().ToString("N"));
        var folder = Directory.CreateDirectory(Path.Combine(root, "DuelLogs"));
        try
        {
            var deck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
            var save = new EraDuelHost(deck, deck, new EraDuelRoster(), "Fixture", "Fixture", true, false, 1).Save;
            save.seed = 3;
            var host = EraDuelHost.Restore(save);
            var control = Reload(host);
            void Open(EraDuelHost duel) => typeof(EraDuelHost)
                .GetMethod("OpenDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(duel, new object[] { root });
            var keep = Path.Combine(folder.FullName, "Duel_notes.log");
            File.WriteAllText(keep, "unrelated");
            for (int i = 0; i < 20; i++)
            {
                string old = Path.Combine(folder.FullName, $"Duel_{i:x32}.log");
                File.WriteAllText(old, "old");
                File.SetLastWriteTimeUtc(old, System.DateTime.UtcNow.Date.AddDays(i-30));
            }
            Open(host);
            Assert.AreEqual(21, folder.GetFiles().Length);
            Assert.IsFalse(File.Exists(Path.Combine(folder.FullName, $"Duel_{0:x32}.log")));
            Assert.AreEqual("unrelated", File.ReadAllText(keep));
            Assert.IsTrue(host.StepBot());
            Assert.IsTrue(control.StepBot());
            Assert.AreEqual(JsonConvert.SerializeObject(control.Save.moves), JsonConvert.SerializeObject(host.Save.moves));
            string path = folder.GetFiles().Single(f => File.ReadAllText(f.FullName).StartsWith("Duel ")).FullName;
            string trace = File.ReadAllText(path);
            StringAssert.Contains("seed=3", trace);
            StringAssert.Contains("Search disruption", trace);
            StringAssert.Contains("by first candidate", trace);
            StringAssert.Contains("Projected P2 LP=", trace);
            StringAssert.Contains("Execute planned step", trace);
            StringAssert.Contains("#1 | Turn", trace);
            StringAssert.DoesNotContain("Projected P2", JsonConvert.SerializeObject(host.Save));
            Open(Reload(host));
            StringAssert.StartsWith(trace + "\nResume after command 1", File.ReadAllText(path));
            Assert.AreEqual(21, folder.GetFiles().Length);
            const BindingFlags methods = BindingFlags.NonPublic | BindingFlags.Static;
            typeof(EraDuelHost).GetNestedType("OpponentTurnPlanner", BindingFlags.NonPublic)
                .GetMethod("CheckLiveResponses", methods).Invoke(null, new object[] { deck });
            var battle = new DuelState(deck);
            battle.BeginPhase(Phase.Main, true);
            battle.Add(60764609, 1, CardZone.Monster);
            battle.Add(36326160, 0, CardZone.Monster);
            var goals = new List<DuelDecks.Goal>();
            var report = new System.Text.StringBuilder();
            var chosen = typeof(EraDuelHost).GetMethod("PlanTurnWithTrace", methods)
                .Invoke(null, new object[] { battle, deck, goals, report });
            Assert.IsNotNull(chosen);
            StringAssert.Contains("Attack ", report.ToString());
            StringAssert.Contains("Search damage", report.ToString());
            StringAssert.Contains("line without attack ranked=", report.ToString());

            // Exercise the phone's asynchronous poll path with a full second-turn hand.
            var twins = DuelCatalog.Current.FromJson(File.ReadAllText(
                DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
            CheckActionHints(twins);
            EndboardChecks.CheckActionHintText(DuelCatalog.Current);
            var opening = new EraDuelHost(EraDuelHost.LoadDeck("EraGoblin"), twins,
                new EraDuelRoster(), "EraGoblin", "EvilTwin", true, false).Save;
            opening.seed = 1;
            var live = EraDuelHost.Restore(opening);
            live.Options().Single(x => x.label == "Proceed · End").run();
            live.Options().Single(x => x.label == "Next turn").run();
            StringAssert.StartsWith("Turn 2 · P2", live.Status);
            var stateField = typeof(EraDuelHost).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < 12 && ((DuelState)stateField.GetValue(live)).CurrentPhase != Phase.Main; i++)
                Assert.IsTrue(live.StepBot(), live.Status);
            Assert.AreEqual(Phase.Main, ((DuelState)stateField.GetValue(live)).CurrentPhase);
            Open(live);
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            var poll = typeof(EraDuelHost).GetMethod("PollPracticeMove", instance);
            var stop = typeof(EraDuelHost).GetMethod("StopPracticePlanning", instance);
            var file = (string)typeof(EraDuelHost).GetField("diagnosticPath", instance).GetValue(live);
            string Timeline() => string.Join("\n", File.ReadLines(file).Where(line => line.StartsWith("AI ")));
            bool Waiting(double now) => (bool)poll.Invoke(live, new object[] { now });
            int openingCount = live.Save.moves.Count;
            var times = new List<string>();
            try
            {
                // Reopening the same revision must neither keep an expired timer
                // nor let the old worker publish into the replacement plan.
                Assert.IsTrue(Waiting(-10));
                var planField = typeof(EraDuelHost).GetField("livePlan", instance);
                var abandoned = planField.GetValue(live);
                stop.Invoke(live, null);
                Assert.IsNull(planField.GetValue(live));
                var prefix = new Move(Kind.Summon, 1, materials: new[] { 2, 3 }) { columns = new[] { 0 } };
                abandoned.GetType().GetMethod("Advance", instance).Invoke(abandoned, new object[] { prefix });
                bool Compatible(Move move) => (bool)abandoned.GetType().GetMethod("Compatible", instance)
                    .Invoke(abandoned, new object[] { new[] { move } });
                Assert.IsTrue(Compatible(prefix));
                var different = prefix;
                different.columns = new[] { 1 };
                Assert.IsFalse(Compatible(different), "Retained a different board layout.");
                different = prefix;
                different.materials = new[] { 3, 2 };
                Assert.IsFalse(Compatible(different), "Retained different material order.");
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                Assert.IsTrue(Waiting(0));
                Assert.AreNotSame(abandoned, planField.GetValue(live));
                Assert.AreEqual(openingCount, live.Save.moves.Count);
                StringAssert.Contains("AI queued", Timeline());
                int strategic = 0;
                double previousPlay = 0;
                bool heartbeat = false;
                while (strategic < 3)
                {
                    System.Threading.Thread.Sleep(16);
                    double now = elapsed.Elapsed.TotalSeconds;
                    if (now > 20) Assert.Fail($"Timed out at {live.Status}\n{Timeline()}");
                    int count = live.Save.moves.Count;
                    bool waiting = Waiting(now);
                    double returned = elapsed.Elapsed.TotalSeconds;
                    if (count == openingCount)
                    {
                        Assert.LessOrEqual(returned, 5.5, "First command missed its deadline.");
                        if (now < 5) Assert.IsTrue(waiting, "First decision ended early.");
                        if (waiting && !heartbeat && now >= 2.5)
                        {
                            string progress = Timeline();
                            Assert.IsTrue(progress.Contains("AI waiting") || progress.Contains("AI RanToCompletion"), progress);
                            heartbeat = true;
                        }
                    }
                    if (waiting)
                    {
                        Assert.AreEqual(count, live.Save.moves.Count, "Polling committed a move while waiting.");
                        continue;
                    }
                    if (count == live.Save.moves.Count)
                    {
                        var pass = live.Options().SingleOrDefault(x => x.label == "Pass");
                        Assert.IsNotNull(pass.run, live.Status);
                        pass.run();
                        continue;
                    }
                    Assert.AreEqual(count + 1, live.Save.moves.Count, "More than one command per frame.");
                    Kind kind = live.Save.moves.Last().kind;
                    times.Add($"{returned:F3}s {kind}");
                    switch (kind)
                    {
                        case Kind.Normal:
                        case Kind.Summon:
                        case Kind.SummonDefense:
                        case Kind.Activate:
                        case Kind.Position:
                        case Kind.Set:
                        case Kind.Attack:
                            Assert.GreaterOrEqual(now - previousPlay, strategic == 0 ? 5 : 1, $"Unpaced {kind}");
                            if (strategic > 0) Assert.Less(now - previousPlay, 3, "Continuation waited for a fresh opening.");
                            previousPlay = now;
                            strategic++;
                            break;
                    }
                }
                Assert.IsTrue(heartbeat, "No checkpoint observed before the first command.");
                string timeline = Timeline();
                StringAssert.Contains("AI live step", timeline);
                StringAssert.Contains("first executable route", timeline);
                Assert.IsTrue(timeline.Split('\n').Any(line => line.StartsWith("AI reused") &&
                    line.Contains("strategic=True")), timeline);
                StringAssert.DoesNotContain("AI Faulted", timeline);
                StringAssert.DoesNotContain("component training", timeline);
                StringAssert.DoesNotContain("budget=55000", timeline);
                StringAssert.DoesNotContain("AI queued", JsonConvert.SerializeObject(live.Save));
            }
            finally
            {
                stop.Invoke(live, null);
                UnityEngine.Debug.Log(string.Join("\n", times) + "\n" + Timeline());
            }
        }
        finally { Directory.Delete(root, true); }
    }

    static void CheckActionHints(CardsDB deck)
    {
        const int sequence = 49867899, desirae = 82135803, engraver = 60764609, tract = 98567237;
        var target = new DuelDecks.Goal { Name = "Guidance", Requirements = {
            new DuelDecks.Requirement { CardId = sequence, Zone = CardZone.BackRow }
        } };
        string SaveGoal() => JsonConvert.SerializeObject(new { goals = DuelDecks.WriteGoals(new List<DuelDecks.Goal> { target }) });
        var legacy = SaveGoal();
        StringAssert.DoesNotContain("actionHints", legacy);
        Assert.IsEmpty(DuelDecks.ReadGoals(legacy).Single().Hints);
        target.Hints.Add(new DuelDecks.ActionHint { CardId = sequence, EffectId = "equip", TargetId = desirae });
        var mirror = target.CopyBoard(true);
        target.Hints.Add(new DuelDecks.ActionHint { CardId = engraver, EffectId = "find" });
        target.Alternatives.Add(mirror);
        var goal = DuelDecks.ReadGoals(SaveGoal()).Single();
        Assert.AreEqual(2, goal.Hints.Count);
        Assert.AreEqual("equip", goal.Hints[0].EffectId);
        Assert.AreEqual(desirae, goal.Hints[0].TargetId);
        Assert.AreEqual(0, goal.Hints[1].TargetId);
        Assert.AreEqual(1, goal.Alternatives.Single().Hints.Count);
        var copy = goal.Copy();
        copy.Hints[0].TargetId = engraver;
        Assert.AreEqual(desirae, goal.Hints[0].TargetId);
        Assert.AreEqual(desirae, copy.Alternatives.Single().Hints.Single().TargetId);

        var board = new DuelState(deck);
        board.BeginPhase(Phase.Main);
        int host = board.Add(desirae, 0, CardZone.Monster);
        int other = board.Add(engraver, 0, CardZone.Monster);
        var ready = board.Fork();
        int source = ready.Add(sequence, 0, CardZone.Graveyard);
        var offers = new List<Activation>();
        ready.CollectActivations(0, offers);
        Activation Equip(int slot) => offers.Single(a => a.source == source && a.abilityIndex == 1 && a.target == slot);
        var chosen = Equip(host);
        var different = Equip(other);
        Assert.IsFalse(goal.Matches(ready, 0));
        foreach (var activation in new[] { chosen, different })
        {
            var end = ready.Fork();
            Assert.IsTrue(end.TryActivate(0, activation) && end.ResolveTop());
            Assert.IsTrue(goal.Matches(end, 0), "Only the final back-row requirement determines completion.");
        }
        var noActivation = board.Fork();
        noActivation.Add(sequence, 0, CardZone.BackRow);
        Assert.IsTrue(goal.Matches(noActivation, 0), "An activation hint must never become a required action.");

        // Exercise the same priority calculation used for targeted and general practice search.
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = typeof(DeckAnalysis).GetNestedType("GoalGuide", BindingFlags.NonPublic);
        var plannerDeck = DuelCatalog.Current.FromJson(File.ReadAllText(
            DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
        var graph = new DeckAnalysis(plannerDeck);
        var preference = new DuelDecks.Goal();
        preference.Hints.AddRange(goal.Hints);
        foreach (bool targeted in new[] { true, false })
        {
            var guide = System.Activator.CreateInstance(type, instance, null, new object[] {
                graph, targeted ? preference : null, targeted ? null : new[] { preference }
            }, null);
            int Score(DuelState state, int history = 0) => (int)type.GetMethod("ScoreWithHistory", instance)
                .Invoke(guide, new object[] { state, 0, history, null });
            int Advance(DuelState state, Activation offer, int history = 0) => (int)type.GetMethod("Advance", instance)
                .Invoke(guide, new object[] { history, state, 0, offer });
            int hit = Advance(ready, chosen);
            Assert.AreNotEqual(0, hit);
            Assert.AreEqual(0, Advance(ready, different));
            Assert.Greater(Score(ready), Score(board));
            Assert.Greater(Score(board, hit), Score(board), "The hint rewards activation without observing resolution.");
            Assert.AreEqual(Score(board, hit), Score(board, Advance(ready, chosen, hit)));
            var hand = new DuelState(deck);
            hand.BeginPhase(Phase.Main);
            int starter = hand.Add(engraver, 0, CardZone.Hand);
            hand.Add(tract, 0, CardZone.Deck);
            var plays = new List<Activation>();
            hand.CollectActivations(0, plays);
            var find = plays.First(a => a.source == starter && a.abilityIndex == 0);
            int both = Advance(hand, find, hit);
            Assert.Greater(Score(board, both), Score(board, hit), "Untargeted effects can guide the same search.");
            Assert.AreEqual(Score(board, both), Score(board, Advance(ready, chosen, Advance(hand, find))));
        }

        // No available effect matches this hint. The final board is still reachable.
        var impossible = target.CopyBoard();
        impossible.Hints.Clear();
        impossible.Hints.Add(new DuelDecks.ActionHint { CardId = sequence, EffectId = "missing" });
        var search = typeof(EraDuelHost).GetMethod("SearchLivePhased", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (var objective in new[] { goal, impossible })
        {
            var lines = (System.Collections.IList)search.Invoke(null, new object[] {
                ready, plannerDeck, objective, "disruption", System.Threading.CancellationToken.None, null,
                (System.Action<object>)(_ => { }), null, new[] { objective }
            });
            Assert.IsNotEmpty(lines, "Both available and missing hints must allow legal solutions.");
        }
        Assert.AreEqual(CardZone.Graveyard, ready.Zone(source), "Search changed the original position.");
    }

    static void CheckBoardPlanning()
    {
        const int a = 36326160, b = 73810864;
        var deck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        EraDuelHost Start(string metadata)
        {
            var save = new EraDuelHost(deck, deck, new EraDuelRoster(), "Fixture", "Fixture",
                true, false, 1, secondMetadata: metadata).Save;
            save.seed = 3;
            return EraDuelHost.Restore(save);
        }
        DuelState State(EraDuelHost host) => (DuelState)typeof(EraDuelHost)
            .GetField("state", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(host);
        int Summon(EraDuelHost host)
        {
            Assert.IsTrue(host.StepBot());
            var move = host.Save.moves.Last();
            Assert.AreEqual(Kind.Normal, move.kind);
            return State(host).VisibleId(1, move.slot);
        }
        int normal = Summon(Start(null));
        int preferred = normal == a ? b : a;
        var goal = new DuelDecks.Goal { Name = "Other twin" };
        goal.Requirements.Add(new DuelDecks.Requirement { CardId = preferred, Zone = CardZone.Monster, Column = 3 });
        string Metadata() => JsonConvert.SerializeObject(new {
            goals = DuelDecks.WriteGoals(new List<DuelDecks.Goal> { goal })
        });
        var guided = Start(Metadata());
        Assert.AreEqual(preferred, Summon(guided), "A matching preset breaks an equal board score.");
        int slot = guided.Save.moves.Last().slot;
        Assert.AreEqual(3, State(guided).MonsterPosition(slot));
        Assert.AreEqual(3, State(Reload(guided)).MonsterPosition(slot));

        // A direct revival resolves without a second selection prompt.
        // Practice must accept an NPC column without exposing it to seat zero.
        var revival = Start(null);
        var position = State(revival);
        position.Add(a, 1, CardZone.Monster);
        int sweet = position.Add(82699999, 1, CardZone.Graveyard);
        Assert.IsTrue(position.TryActivate(1, sweet, 1));
        const BindingFlags privateHost = BindingFlags.NonPublic | BindingFlags.Instance;
        object Call(string method, params object[] args) =>
            typeof(EraDuelHost).GetMethod(method, privateHost).Invoke(revival, args);
        var resolve = new Move(Kind.Resolve) { columns = new[] { 4 } };
        Assert.AreEqual(true, Call("CanChoosePlacement", resolve));
        Assert.AreEqual(true, Call("CanPlayComboMove", resolve, 1, false));
        CollectionAssert.IsEmpty((int[])Call("BoardPlacements", new Move(Kind.Resolve)));
        Call("Apply", resolve);
        Assert.AreEqual(4, position.MonsterPosition(sweet));

        // On turn two the ordinary line follows through with an attack.
        // Stopping immediately at the prescribed summon would lose damage.
        var turnTwo = new DuelState(deck);
        turnTwo.BeginPhase(Phase.Main, true);
        turnTwo.Add(preferred, 1, CardZone.Hand);
        var plan = typeof(EraDuelHost).GetMethod("PlanTurn", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { turnTwo, deck, new List<DuelDecks.Goal> { goal } });
        var path = (List<Move>)plan.GetType().GetField("moves", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(plan);
        Assert.IsTrue(path.Any(m => m.kind == Kind.Attack), "A preset must not outrank higher damage.");

        var many = new DuelDecks.Draft(deck) { Ruleset = DuelDecks.Ruleset.NoRules };
        many.Goals.Add(goal);
        var db = DuelCatalog.Current.FromJson(many.Json());
        var unrestricted = new EraDuelHost(db, db, new EraDuelRoster(), "Fixture", "Fixture",
            firstMetadata: many.Json(), secondMetadata: many.Json());
        Assert.AreEqual(goal.Name, DuelDecks.ReadGoals(Reload(unrestricted).Save.firstDeck).Single().Name);
        goal.Requirements[0].CardId = 39905;
        Assert.AreEqual(normal, Summon(Start(Metadata())), "Missing targets must preserve normal ranking.");
    }

    static void CheckAssignmentPreview()
    {
        var cards = new[]
        {
            new CardsDB.CardInfo { id = 39650, name = "Goblin", type = "Effect Monster", eraGender = "Male" },
            new CardsDB.CardInfo { id = 39774, type = "Effect Monster", eraLinks = new[] { 1880 } },
            new CardsDB.CardInfo { id = 159773, type = "Token", eraLinks = new[] { 1880, 1881, 1888 } },
            new CardsDB.CardInfo { id = 39771, type = "Ritual Monster" }
        };
        var roster = new EraDuelRoster();
        roster.Configure(cards);
        var before = JsonConvert.SerializeObject(roster);
        var preview = typeof(EraDuelRoster).GetMethod("PreviewAssignments", BindingFlags.Instance | BindingFlags.NonPublic);
        var rows = ((IEnumerable<(CardsDB.CardInfo card, string name, bool temporary)>)preview.Invoke(
            roster, new object[] { cards.Concat(cards) })).ToList();
        CollectionAssert.AreEqual(new[] { 39650, 39774, 159773, 159773 }, rows.Select(row => row.card.id));
        Assert.AreEqual(DuelNames.Card(cards[0]), rows[0].name);
        Assert.IsTrue(rows[0].temporary);
        Assert.AreEqual(before, JsonConvert.SerializeObject(roster));
        var identities = new[] { 1880, 1881, 1888 };
        for (int i = 0; i < identities.Length; i++)
        {
            var actor = EraDuelActors.FindProjection(identities[i]);
            Assert.AreEqual(actor == null, rows[i + 1].temporary);
            if (actor != null) Assert.AreEqual(actor.FullName, rows[i + 1].name);
        }
    }

    static void CheckDarkDuelSetup()
    {
        var catalog = DuelCatalog.Current;
        var draft = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        var normal = catalog.AllCards.Single(c => c.id == 26077387);
        foreach (var card in DuelDeckChecks.DistinctMain(catalog, normal).Take(30))
            Assert.IsTrue(draft.Add(card));
        var extra = catalog.AllCards.Single(c => c.id == 59650);
        Assert.IsTrue(draft.AddSide(extra));
        Assert.IsTrue(draft.Legal);
        string plainJson = draft.Json();
        var plain = catalog.FromJson(plainJson);
        Assert.IsTrue(draft.Move(extra, false));
        Assert.IsTrue(draft.Legal);
        string extraOnlyJson = draft.Json();
        var extraOnly = catalog.FromJson(extraOnlyJson);
        Assert.IsTrue(draft.Remove(extra.id));
        Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == 39650)));
        Assert.IsTrue(draft.Legal);
        var mainOnly = catalog.FromJson(draft.Json());
        foreach (bool practice in new[] { false, true })
        {
            var roster = new EraDuelRoster();
            roster.BindDuelist(1, -1);
            Assert.IsNull(roster.ResolveDuelist(1));
            var ordinary = new EraDuelHost(plain, plain, roster, "Fixture", "Fixture", practice, false);
            Assert.IsFalse(ordinary.DarkDuel);
            Assert.IsFalse(ordinary.Save.reflectExperience);
            var left = new EraDuelHost(mainOnly, plain, roster, "Fixture", "Fixture", practice, true);
            Assert.IsTrue(left.DarkDuel);
            var right = new EraDuelHost(plain, extraOnly, roster, "Fixture", "Fixture", practice, true,
                firstMetadata: plainJson, secondMetadata: extraOnlyJson,
                ruleset: practice ? DuelDecks.Ruleset.NoRules : DuelDecks.Ruleset.MasterRule,
                banlist: practice ? "Example" : DuelDecks.DefaultBanlist);
            Assert.IsTrue(right.DarkDuel);
            var restored = EraDuelHost.Restore(JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(right.Save)));
            Assert.AreEqual(right.Save.ruleset, restored.Save.ruleset);
            Assert.AreEqual(right.Save.banlist, restored.Save.banlist);
            Assert.IsTrue(restored.DarkDuel);
            Assert.IsTrue(restored.Save.reflectExperience);
            Assert.IsNull(restored.Save.roster.ResolveDuelist(1));
        }
    }

    [Test]
    public static void DuelSetupMemoryAndControls()
    {
        Assert.IsFalse(DuelSession.CanStartMatch(false, false, 1), "A selected deck cannot fall back to legacy play.");
        Assert.IsFalse(DuelSession.CanStartMatch(false, true, 1));
        Assert.IsFalse(DuelSession.CanStartMatch(true, true, 0));
        Assert.IsTrue(DuelSession.CanStartMatch(true, false, 0));
        Assert.IsTrue(DuelSession.CanStartMatch(true, true, 1));
        CheckCampaignDeckKeys();
        EraSaveChecks.CheckSetupControls();
    }

    static void CheckSetupMemory(System.Action reload)
    {
        var player = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
        player.FirstName = player.MiddleName = player.LastName = string.Empty;
        try
        {
            var practice = new scr_Menu_DuelCanvas.DuelSetupConfig { practice = true };
            var match = new scr_Menu_DuelCanvas.DuelSetupConfig();
            var session = new DuelSession();
            session.PrepareSession(player, practice);
            Assert.IsNull(session.SelectedDeck(0));
            Assert.IsNull(session.SelectedDeck(1));
            Assert.IsTrue(string.IsNullOrEmpty(session.practiceBotBaseID));
            Assert.IsFalse(session.randomDeck);

            // No match starts between these menu choices and the campaign save.
            session.SelectDeck(0, "Default/EraGoblin", true);
            session.SelectDeck(1, "Default/EraMachines", true);
            session.SetPracticeBot("era_duel_2000"); // Raye
            session.SetFirstChoice(2, true);
            session.SetRandomDeck(true, true);
            reload();
            session = new DuelSession();
            session.PrepareSession(player, match);
            Assert.IsTrue(session.onlineRandomOpponent);
            Assert.AreEqual("Default/EraGoblin", session.SelectedDeck(0)?.key);
            Assert.IsNull(session.SelectedDeck(1));
            session.SelectDeck(0, "Default/EraDogmarra", false);
            session.SelectDeck(1, "Default/EraGoblin", false);
            session.SetFirstChoice(1, false);
            session.SetRandomDeck(false, false);
            Assert.IsTrue(session.randomDeck);
            Assert.IsNull(session.SelectedDeck(1));
            reload();
            session = new DuelSession();
            session.PrepareSession(player, practice);
            Assert.AreEqual("Default/EraDogmarra", session.SelectedDeck(0)?.key);
            Assert.AreEqual("era_duel_2000", session.practiceBotBaseID);
            Assert.AreEqual(2, session.firstChoice);
            Assert.IsTrue(session.randomDeck);
            session.SetRandomDeck(false, true);
            Assert.AreEqual("Default/EraMachines", session.SelectedDeck(1)?.key);

            session.SetPracticeBot(null);
            session.SelectDeck(0, "Custom/MissingDuelSetupFixtureA", true);
            session.SelectDeck(1, "Custom/MissingDuelSetupFixtureB", true);
            reload();
            session = new DuelSession();
            session.PrepareSession(player, practice);
            Assert.IsTrue(string.IsNullOrEmpty(session.practiceBotBaseID));
            Assert.IsFalse(session.randomDeck);
            Assert.IsNull(session.SelectedDeck(0));
            Assert.IsNull(session.SelectedDeck(1));
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }

    static void CheckDuelEntryPoints(scr_System_CampaignManager campaign, Dictionary<int, Character_Trainable> actors)
    {
        var player = actors[0];
        player.FirstName = player.MiddleName = player.LastName = string.Empty;
        var session = new DuelSession();
        var phone = new scr_Menu_DuelCanvas.DuelSetupConfig();
        var dialogue = new scr_Menu_DuelCanvas.DuelSetupConfig { opponent = actors[42] };
        session.PrepareSession(player, dialogue);
        Assert.IsFalse(session.onlineRandomOpponent);
        Assert.AreSame(actors[42], session.SelectedOpponent(campaign));
        session.SelectDeck(1, "Default/EraMachines", false);
        Assert.IsFalse(session.randomDeck);
        Assert.AreEqual("Default/EraMachines", session.SelectedDeck(1)?.key);

        session.PrepareSession(player, phone);
        Assert.IsTrue(session.onlineRandomOpponent);
        Assert.IsNull(session.SelectedOpponent(campaign));
        session.SetRandomDeck(false, false);
        session.SelectDeck(1, "Default/EraGoblin", false);
        Assert.IsTrue(session.randomDeck);
        Assert.IsNull(session.SelectedDeck(1));

        dialogue.opponent = actors[44];
        session.PrepareSession(player, dialogue);
        Assert.IsFalse(session.onlineRandomOpponent);
        Assert.AreSame(actors[44], session.SelectedOpponent(campaign));
        Assert.IsFalse(session.randomDeck);
        Assert.AreEqual("Default/EraMachines", session.SelectedDeck(1)?.key);
        session.SetRandomDeck(true, false);
        Assert.AreSame(actors[44], session.SelectedOpponent(campaign));
        actors[44] = actors[42];
        Assert.IsNull(session.SelectedOpponent(campaign));
        Assert.IsFalse(session.onlineRandomOpponent);
        actors[44] = dialogue.opponent;
        session.PrepareSession(player, new scr_Menu_DuelCanvas.DuelSetupConfig { practice = true });
        Assert.IsFalse(session.onlineRandomOpponent);
        Assert.IsFalse(session.randomDeck);
        Assert.IsNull(session.SelectedOpponent(campaign));
    }

    static void CheckPracticeBotRoster(scr_System_CampaignManager campaign,
        System.Action<scr_System_CampaignManager_Serializable> load)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var actors = new Dictionary<int, Character_Trainable>();
        typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
        try
        {
            foreach (int id in new[] { 0, 42, 43, 44 })
            {
                var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                if (id == 42 || id == 43) actor.BaseID = "era_duel_2000";
            }
            CheckDuelEntryPoints(campaign, actors);
            actors[43].isTemporaryActor = true;
            var cards = new[] { new CardsDB.CardInfo { id = 26077387, type = "Monster", eraLinks = new[] { 2000 } } };
            var roster = new EraDuelRoster();
            roster.Configure(cards);
            roster.BindDuelist(1, 42);
            roster.Prepare(cards, _ => actors[42], null);
            Assert.AreSame(actors[42], roster.Resolve(26077387));
            int copies = 0;
            roster.IsolatePractice(source => { copies++; return actors[43]; });
            Assert.AreEqual(1, copies);
            var save = new scr_System_CampaignManager_Serializable
            {
                ActiveOcgDuel = new MistEra.Duels.Ocg.OcgDuelSave { practice = true, opponentRefId = 42 },
                ActiveOcgRoster = roster
            };
            load(JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(JsonConvert.SerializeObject(save)));
            var restored = (EraDuelRoster)typeof(scr_System_CampaignManager).GetProperty("ActiveOcgRoster", fields).GetValue(campaign);
            restored.Configure(cards);
            Assert.AreSame(actors[43], restored.ResolveDuelist(1));
            var originalArt = new PortraitManager();
            var portraitField = typeof(Character_Trainable).GetField("Portrait", fields);
            portraitField.SetValue(actors[42], originalArt);
            portraitField.SetValue(actors[43], new PortraitManager());
            Assert.AreSame(originalArt, restored.ResolveDuelistPortrait(1));
            Assert.IsNull(restored.ResolveDuelistPortrait(0));
            Assert.AreSame(restored.ResolveDuelist(1), restored.Resolve(26077387));
            CollectionAssert.AreEqual(new[] { 42 }, campaign.FindRefIDByBaseID("era_duel_2000"));
            var released = new List<Character_Trainable>();
            restored.Release(released.Add);
            CollectionAssert.AreEqual(new[] { actors[43] }, released);
        }
        finally
        {
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            actors.Clear();
        }
    }

    static void CheckCampaignDeckKeys()
    {
        var root = new UnityEngine.GameObject("Duel deck key checks");
        root.SetActive(false);
        var previousCampaign = scr_System_CampaignManager.current;
        var previousControl = scr_System_CentralControl.current;
        try
        {
            var campaign = root.AddComponent<scr_System_CampaignManager>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Call(string method, object value) =>
                typeof(scr_System_CampaignManager).GetMethod(method, flags).Invoke(campaign, new[] { value });
            scr_System_CampaignManager_Serializable Capture()
            {
                var state = new scr_System_CampaignManager_Serializable();
                Call("SaveDuelState", state);
                return state;
            }
            scr_System_CampaignManager.current = campaign;
            OcgLibrary.InitializeDefault(Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data"));
            var main = Enumerable.Repeat(46986414u, 10).ToArray();
            OcgDuelHost Start(bool practice)
            {
                var host = new OcgDuelHost(42, new[] { main, main }, new[] { new uint[0], new uint[0] }, 0, false, false)
                {
                    Practice = practice,
                    FirstModule = practice ? "Custom/Practice" : "Custom/Match",
                    SecondModule = practice ? "Custom/Bot" : "Custom/Opponent"
                };
                typeof(scr_System_CampaignManager).GetMethod("SetOcgDuelHost", flags)
                    .Invoke(campaign, new object[] { host, new EraDuelRoster() });
                host.Advance();
                Assert.IsTrue(host.AwaitingHuman, host.Error);
                return host;
            }
            using var manual = Start(false);
            Assert.AreEqual(manual.FirstModule, Capture().LastPlayerDeckKey);
            using var practiceHost = Start(true);
            Assert.IsTrue(Capture().ActiveOcgDuel.practice);
            Assert.IsNull(Capture().ActiveDuel);
            var saved = JsonConvert.SerializeObject(Capture());
            Call("LoadDuelState", null);
            Assert.IsNull(Capture().LastPlayerDeckKey);
            Assert.IsNull(Capture().LastOpponentDeckKey);
            Call("LoadDuelState", JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(saved));
            var loaded = Capture();
            Assert.IsNull(loaded.ActiveDuel);
            Assert.AreEqual(practiceHost.FirstModule, loaded.LastPlayerDeckKey);
            Assert.AreEqual(practiceHost.SecondModule, loaded.LastOpponentDeckKey);
            Assert.AreEqual(manual.SecondModule, loaded.LastMatchOpponentDeckKey);
            typeof(scr_System_CampaignManager).GetMethod("RestoreActiveOcgDuel", flags).Invoke(campaign, null);
            var restored = (OcgDuelHost)typeof(scr_System_CampaignManager)
                .GetProperty("ActiveOcgDuelHost", flags).GetValue(campaign);
            Assert.IsNotNull(restored);
            Assert.IsFalse(restored.RestoreFailed);
            Assert.IsTrue(restored.AwaitingHuman);
            Assert.AreEqual(practiceHost.FirstModule, Capture().ActiveOcgDuel.firstModule);
            Call("LoadDuelState", JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>("{}"));
            Assert.IsNull(Capture().LastPlayerDeckKey);
            Assert.IsNull(Capture().LastOpponentDeckKey);
            scr_System_CampaignManager.current = campaign;
            // The setup fixture uses bare characters without a body or gender definitions.
            scr_System_CentralControl.current = root.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            CheckPracticeBotRoster(campaign, state => Call("LoadDuelState", state));
            Call("LoadDuelState", null);
            CheckSetupMemory(() =>
            {
                string json = JsonConvert.SerializeObject(Capture());
                Call("LoadDuelState", null);
                Call("LoadDuelState", JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(json));
            });
        }
        finally
        {
            scr_System_CentralControl.current = previousControl;
            scr_System_CampaignManager.current = previousCampaign;
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    public static void Run()
    {
        CheckAssignmentPreview();
        CheckDarkDuelSetup();
        CheckBoardPlanning();
        CheckCalculator();
        CheckPlacement();
        CheckMultiplePlacements();
        var first = EraDuelHost.LoadDeck("EraGoblin");
        var second = EraDuelHost.LoadDeck("EraMachines");
        var manual = new EraDuelHost(first,first,new EraDuelRoster(),"EraGoblin","EraGoblin");
        Assert.IsFalse(manual.StepBot());
        Assert.AreEqual(0,manual.Save.moves.Count);

        // Private custom deck identifiers deliberately have no corresponding
        // files. Restore must use the two snapshots, including the opponent's.
        var save = new EraDuelHost(first,second,new EraDuelRoster(),
            "Custom/Goblins","Custom/Machines",true,false).Save;
        // Legacy practice journals could have both flags off even with ERA decks.
        save.darkDuel = false;
        save.seed = 1;
        var host = EraDuelHost.Restore(save);
        Assert.IsTrue(host.Save.practice);
        Assert.IsFalse(host.DarkDuel);
        Assert.IsFalse(host.Save.reflectExperience);
        CheckCampaignDeckKeys();
        CheckCanvas(host, true);
        Assert.IsFalse(host.Board().Any(x => x.label.StartsWith("P2 · Hand · #") ||
            x.label.StartsWith("P2 · ExtraDeck · #")));
        Assert.IsFalse(host.StepBot());
        host.Options().Single(x => x.label == "Proceed · End").run();
        host.Options().Single(x => x.label == "Next turn").run();
        Assert.IsTrue(host.Status.StartsWith("Turn 2 · P2"));
        Assert.AreEqual(0,host.Options().Count);
        CheckCanvas(host);
        host = Reload(host);

        // The seeded bot summons a Machine while the player holds Ambush.
        // Pass responses, including one that crosses a save boundary.
        bool response = false;
        var trace = new List<string>();
        var directHits = new List<(int card, int atk, int remaining)>();
        var declared = new HashSet<int>();
        var stateField = typeof(EraDuelHost).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
        int attacker = -1;
        for (int i = 0; i < 120 && !host.Finished && !host.Status.StartsWith("Turn 3 · P1"); i++)
        {
            int before = host.Save.moves.Count;
            var state = (DuelState)stateField.GetValue(host);
            int lp = state.Life(0);
            var step = state.CurrentDamageStep;
            int? atk = attacker >= 0 ? state.VisibleAttack(1, attacker) : null;
            int? def = attacker >= 0 ? state.VisibleDefense(1, attacker) : null;
            if (!host.StepBot())
            {
                var rows = host.Options();
                CheckCanvas(host);
                Assert.IsFalse(rows.Any(x => x.label.StartsWith("P2 · ")), host.Status);
                var pass = rows.FirstOrDefault(x => x.label == "Pass");
                Assert.IsNotNull(pass.run,host.Status);
                Assert.IsTrue(rows.Any(x => x.run != null && x.label != "Pass"));
                if (!response)
                {
                    host = Reload(host);
                    pass = host.Options().Single(x => x.label == "Pass");
                    response = true;
                }
                pass.run();
                Assert.IsTrue(host.Save.log.Last().debug);
            }
            Assert.AreEqual(before + 1,host.Save.moves.Count);
            var command = host.Save.moves.Last();
            state = (DuelState)stateField.GetValue(host);
            if (command.kind == Kind.Attack)
            {
                attacker = command.slot;
                Assert.IsTrue(declared.Add(attacker), "Unexpected repeat attack.");
                Assert.AreEqual(-1, command.target, "Player passed on an empty field.");
                Assert.AreEqual(1, state.Controller(attacker));
                Assert.AreEqual(CardZone.Monster, state.Zone(attacker));
                Assert.AreEqual(Phase.Battle, state.CurrentPhase);
                Assert.AreEqual(host.Save.initialCards[attacker], state.VisibleId(1, attacker));
            }
            if (command.kind == Kind.Attack || command.kind == Kind.Normal || command.kind == Kind.Summon ||
                command.kind == Kind.Activate)
                trace.Add($"{before} {command.kind} #{command.slot} card {host.Save.initialCards[command.slot]} {command.ability}");
            if (lp != state.Life(0))
            {
                Assert.AreEqual(Kind.Damage, command.kind);
                Assert.AreEqual(DamageStep.Calculation, step);
                Assert.IsTrue(atk.HasValue);
                Assert.AreEqual(System.Math.Max(0, lp - atk.Value), state.Life(0));
                directHits.Add((host.Save.initialCards[attacker], atk.Value, state.Life(0)));
                trace.Add($"{before} {command.kind} {step} attacker #{attacker} ATK {atk} DEF {def} LP {lp} -> {state.Life(0)}");
            }
        }
        // Restore validates every move against the offers on its original
        // board, replays costs and choices, and reconstructs the result.
        Reload(host);
        UnityEngine.Debug.Log("Practice journal verified " + host.Status + "\n" + string.Join("\n", trace));
        Assert.IsTrue(response, "Expected the human's response window during the bot turn.");
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Normal && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Activate && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Attack && m.slot >= 55));
        CollectionAssert.AreEqual(new[] { (39901, 3900, 4100), (39907, 3500, 600), (39903, 2700, 0) }, directHits);
        Assert.IsTrue(host.Finished && host.Status.StartsWith("Turn 2 · P2"), host.Status);
        Assert.AreEqual(8000, ((DuelState)stateField.GetValue(host)).Life(1));
        Assert.IsFalse(host.History(false).Any(line => line.EndsWith(" · Pass")));
        CheckPracticeHandoff(first);
    }

    // Both Pawns allow Ambush and can attack together. With no Fusion
    // monsters or ATK boosts the two attacks cannot end the duel.
    static void CheckPracticeHandoff(CardsDB first)
    {
        var pawns = DuelCatalog.Current.FromYdk("#main\n39903\n39903\n39903\n39904\n39904\n39904");
        var save = new EraDuelHost(first, pawns, new EraDuelRoster(), "Custom/Goblins", "Custom/Pawns", true, false).Save;
        save.darkDuel = false;
        save.seed = 1;
        var host = EraDuelHost.Restore(save);
        host.Options().Single(x => x.label == "Proceed · End").run();
        host.Options().Single(x => x.label == "Next turn").run();
        Assert.IsTrue(host.Status.StartsWith("Turn 2 · P2"));
        host = Reload(host);
        bool resumed = false;
        for (int i = 0; i < 120 && !host.Finished && !host.Status.StartsWith("Turn 3 · P1"); i++)
        {
            int before = host.Save.moves.Count;
            if (!host.StepBot())
            {
                var rows = host.Options();
                Assert.IsFalse(rows.Any(x => x.label.StartsWith("P2 · ")), host.Status);
                Assert.IsTrue(rows.Any(x => x.run != null && x.label != "Pass"));
                if (!resumed) { host = Reload(host); resumed = true; }
                host.Options().Single(x => x.label == "Pass").run();
                Assert.IsTrue(host.Save.log.Last().debug);
            }
            Assert.AreEqual(before + 1, host.Save.moves.Count);
        }
        Assert.IsTrue(resumed, "Expected response before turn handoff.");
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Normal && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Activate && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Attack && m.slot >= 55));
        Assert.IsFalse(host.Finished);
        Assert.IsTrue(host.Status.StartsWith("Turn 3 · P1"),host.Status);
        Assert.IsFalse(host.History(false).Any(line => line.EndsWith(" · Pass")));
        Reload(host);
    }
}
