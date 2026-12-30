using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;
using System.Reflection;

public sealed class DuelSetupTests
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void FatalReportIncludesMessageAndStack()
    {
        var host = new GameObject("Fatal report", typeof(RectTransform));
        host.SetActive(false);
        try
        {
            var catcher = host.AddComponent<scr_errorCatcher>();
            catcher.selfGroup = host.AddComponent<CanvasGroup>();
            catcher.errorText = host.AddComponent<TMPro.TextMeshProUGUI>();
            var receive = typeof(scr_errorCatcher).GetMethod("MessageReceive", Instance);
            var clipboardSource = typeof(scr_errorCatcher).GetField("text", Instance);
            void Check(string message, string stack, string expected)
            {
                receive.Invoke(catcher, new object[] { message, stack, LogType.Exception });
                Assert.AreEqual(expected, catcher.errorText.text);
                Assert.AreEqual(expected, clipboardSource.GetValue(catcher));
                Assert.IsFalse(catcher.errorText.richText);
            }
            Check("InvalidOperationException: <b>actor</b>", "<PrepareDeck>.MoveNext",
                "InvalidOperationException: <b>actor</b>\n<PrepareDeck>.MoveNext");
            Check("message", "", "message");
            Check(null, "stack", "stack");
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test]
    public void ExplicitCharacterReferencesResolve()
    {
        EraDuelEventAuditHarness.EnsureBooted();
        var bases = scr_System_Serializer.current.MasterList.Character_Bases;
        var references = DuelCatalog.Current.AllCards.Where(c => !string.IsNullOrEmpty(c.eraCharacter))
            .GroupBy(c => c.eraCharacter).ToList();
        Assert.IsNotEmpty(references);
        var missing = references.Where(g => bases.GetByID(g.Key) == null && bases.GetGeneratorByID(g.Key) == null)
            .Select(g => g.Key + " referenced by " + string.Join(", ", g.Select(c => $"{c.id} {c.name}"))).ToArray();
        Assert.IsEmpty(missing, $"Checked {references.Count} character IDs.\n" + string.Join("\n", missing));
    }

    static IEnumerable<int> Prepare(EraDuelRoster roster, IEnumerable<CardsDB.CardInfo> cards, int seat) =>
        (IEnumerable<int>)typeof(EraDuelRoster).GetMethod("PrepareDeck", Instance)
            .Invoke(roster, new object[] { cards, seat, true });

    static System.Action<Character_Trainable> RemoveActor() =>
        (System.Action<Character_Trainable>)typeof(scr_System_CampaignManager)
            .GetMethod("RemoveDuelActor", Instance).CreateDelegate(typeof(System.Action<Character_Trainable>),
                scr_System_CampaignManager.current);

    [Test]
    public void MissingCharacterLogsAndContinues()
    {
        EraDuelEventAuditHarness.EnsureBooted();
        var catalog = DuelCatalog.Current;
        var roster = new EraDuelRoster();
        var cards = new[]
        {
            new CardsDB.CardInfo { id = 555551, name = "Missing template", type = "Effect Monster",
                eraGender = "Female", race = "Psychic", eraCharacter = "missing_test_character" },
            new CardsDB.CardInfo { id = 555553, name = "No gender", type = "Effect Monster",
                eraLinks = new[] { 555553 }, eraCharacter = "missing_genderless_character" },
            new CardsDB.CardInfo { id = 555552, name = "Next card", type = "Effect Monster", eraGender = "Male" }
        };
        try
        {
            EraDuelActors.Configure(cards);
            roster.Configure(cards);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error,
                "Missing duel character missing_test_character for card 555551 (Missing template), identity 555551. Temporary placeholder: era_duel_human_Female.");
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error,
                "Missing duel character missing_genderless_character for card 555553 (No gender), identity 555553. Temporary placeholder: unavailable.");
            CollectionAssert.AreEqual(new[] { 555551, 555552 }, Prepare(roster, cards, 0).ToArray());
            var actor = roster.Resolve(555551);
            Assert.IsNotNull(actor);
            Assert.IsTrue(actor.isTemporaryActor && roster.Owns(actor.RefID));
            Assert.AreEqual("era_duel_human_Female", actor.BaseID);
            Assert.IsNull(roster.Resolve(555553));
            Assert.IsNotNull(roster.Resolve(555552));
            int id = actor.RefID;
            roster.Release(RemoveActor());
            Assert.IsNull(scr_System_CampaignManager.current.FindInstanceByID(id));
        }
        finally
        {
            EraDuelActors.Configure(catalog.AllCards);
            roster.Release(RemoveActor());
        }
    }

    [Test]
    public void ShippedPresetsCreateDuelActors()
    {
        EraDuelEventAuditHarness.EnsureBooted();
        var catalog = DuelCatalog.Current;
        var errors = new List<string>();
        var logged = new Dictionary<string, HashSet<string>>();
        var files = DeckCatalog.PresetFiles(DuelCatalog.PresetRoot, false,
            (dir, ex) => errors.Add($"{dir}: {ex.Message}")).ToArray();
        Assert.IsTrue(files.Any(f => Path.GetFileName(f) == "EraGroomRitualBeast.json"), "ERA presets missing");
        Assert.IsTrue(files.Any(f => Path.GetFileName(f) == "SkyStriker.json"), "OCG presets missing");
        var remove = RemoveActor();
        int actors = 0;
        int completed = 0;
        foreach (string file in files)
        {
            void Capture(string message, string stack, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (!logged.TryGetValue(message, out var decks))
                    logged.Add(message, decks = new HashSet<string>());
                decks.Add(Path.GetFileName(file));
            }
            var roster = new EraDuelRoster();
            Application.logMessageReceived += Capture;
            try
            {
                var source = File.ReadAllText(file);
                var draft = file.EndsWith(".ydk", System.StringComparison.OrdinalIgnoreCase)
                    ? catalog.PreviewYdk(source) : catalog.Preview(source);
                var active = catalog.AllCards.Where(c => draft.Count(c.id) > 0).ToList();
                Assert.IsNotEmpty(active, "No main or extra deck cards");
                var cards = new List<CardsDB.CardInfo>();
                scr_Menu_DuelCanvas.CollectRosterCards(catalog, active.Select(c => c.id).ToHashSet(),
                    active.Select(c => c.archetype).ToHashSet(), cards);
                roster.Configure(catalog.AllCards);
                // Practice forces temporary creation even for unlocked characters.
                var assignments = new int[2];
                for (int seat = 0; seat < 2; seat++)
                {
                    assignments[seat] = Prepare(roster, cards, seat).Count();
                    foreach (var card in active)
                    {
                        if (card.id == DeckCatalog.PlayerCardId || string.IsNullOrEmpty(card.eraGender)) continue;
                        Assert.IsNotNull(roster.Resolve(card.id, 0, seat), $"Seat {seat} missing {card.id} {card.name}");
                    }
                }
                Assert.AreEqual(assignments[0], assignments[1], "The same deck must populate both seats");
                var created = roster.CardActors().ToList();
                Assert.AreEqual(assignments.Sum(), created.Select(a => a.RefID).Distinct().Count());
                Assert.IsTrue(created.All(a => a.isTemporaryActor && a.RefID > 0));
                actors += created.Count;
                completed++;
            }
            catch (System.Exception ex) { errors.Add($"{Path.GetFileName(file)}: {ex}"); }
            finally
            {
                Application.logMessageReceived -= Capture;
                roster.Release(remove);
            }
        }
        Debug.Log($"Checked {files.Length} shipped presets, {completed} completed setup, {actors} temporary actors.");
        foreach (var pair in logged)
            errors.Add($"{pair.Key} Presets: {string.Join(", ", pair.Value.OrderBy(name => name))}");
        if (errors.Count != 0) Assert.Fail(string.Join("\n", errors));
        Assert.Greater(actors, 0);
    }
}

public static class EraCatalogChecks
{
    internal static void CheckPresetSize(int main, int extra, string preset)
    {
        Assert.GreaterOrEqual(main, 30, preset + " ERAOCG Main Deck");
        Assert.LessOrEqual(extra, 15, preset + " ERAOCG Extra Deck");
    }

    // Same 12-bit family and 4-bit subtype test as ocgcore's check_setcode.
    // A parent is searchable even when the official data only stores the child.
    static void CheckOfficialFields(DeckCatalog catalog)
    {
        string root = Path.Combine(Application.dataPath, "..", "Data", "OcgCards");
        var definitions = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "era_archetypes.json")));
        var keys = definitions["setcodes"].ToObject<Dictionary<string, string>>()
            .ToDictionary(p => p.Key, p => System.Convert.ToUInt16(p.Value, 16));
        var installed = new HashSet<int>(catalog.AllCards.Select(c => c.id));
        var data = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "cards.json")));
        foreach (var row in data["cards"])
        {
            int id = (int)row[0];
            if (!installed.Contains(id)) continue;
            for (ulong bits = unchecked((ulong)(long)row[2]); bits != 0; bits >>= 16)
            {
                int code = (int)(bits & 0xffff);
                foreach (var pair in keys)
                    if ((code & 0xfff) == (pair.Value & 0xfff) && (code & pair.Value) == pair.Value)
                        CollectionAssert.Contains(catalog.Fields.Members(id), pair.Key, id + " missing " + pair.Key);
            }
        }
    }

    public static void Run()
    {
        var catalog = DuelCatalog.Current;
        CheckOfficialFields(catalog);
        void RequireField(string field, params int[] ids)
        {
            foreach (int id in ids)
                CollectionAssert.Contains(catalog.Fields.Members(id), field, id + " missing " + field);
        }
        RequireField("Winda", 39960, 59565, 11830, 94977269, 32467459);
        RequireField("Orc", 39920, 39921, 39922, 39923, 79895, 79896);
        RequireField("ERANSOM", 79715, 79716, 79717, 79718, 99715, 179716, 179717, 179718);
        RequireField("Maliss", 79715, 99715);
        RequireField("Possession", 79790, 79791, 99790, 99791, 99792);
        RequireField("Mikanko", 79501, 79503, 79504, 99500);
        RequireField("SecretHoney", 39721, 39722, 39723, 39724, 39725, 59720, 79755, 79756);
        RequireField("SecretBee", 39721, 39722, 39723, 39724, 39725, 59720);
        RequireField("CorruptedMercenary", 39620, 39621, 39622, 39623, 39624, 79870, 79871);
        RequireField("GropingMagician", 39690, 39691, 39692, 39693, 79660, 79661, 99660);
        RequireField("BestialLust", 39940, 39941, 39942, 39943, 39944, 59940, 79950, 79951, 79952, 79953);
        RequireField("Harpie", 39730, 39731, 39732, 39733, 39734, 39735, 59732, 59733, 79730);
        RequireField("HarpieLady", 39733);
        RequireField("EraAbyssActor", 39873, 39874, 59830, 59831, 79805, 179805);
        RequireField("EraAbyssScript", 79806, 79807, 79808, 79809);
        RequireField("Sabbatrice", 39850, 39851, 39852, 39853, 39854, 39855, 59820, 59821, 59822, 59823, 79820, 179820, 79821, 79822);
        RequireField("Crysisters", 39855);
        RequireField("TripAroma", 39800, 39801, 39802, 39803, 39804, 39807, 59800, 59801, 59802, 59803, 79800, 79801, 99800);
        RequireField("Vaalmonica", 39643, 59643, 79625, 79626, 79627, 79628, 79632, 99640, 99641, 99642);
        RequireField("Conjuring", 1669, 39590, 59591, 59592, 59593, 79580, 79581, 79582, 79583, 79585, 79586, 99580, 99581);
        RequireField("MagicianGirl", 1669, 59591, 59592, 59593);
        RequireField("RUM", 79586);
        RequireField("Traptrix", 39570, 39571, 39572, 39573, 39574, 59810, 59811, 59812, 59813, 99820, 99821, 99823);
        RequireField("TrapHole", 39570, 39571, 39572, 39573, 39574, 59810, 59811, 59812, 59813, 99820, 99821);
        RequireField("SlavePredictionPrincess", 59520, 59521, 59522, 59523, 59524, 59525, 59526, 79526);
        RequireField("PredictionPrincess", 59520, 59521, 59522, 59523, 59524, 59525, 59526, 79526);
        RequireField("SuccubusGirl", 59850, 59851, 59852, 59853, 59854, 79900, 79901, 79902, 79903, 79904, 79905, 99625, 99626);
        RequireField("DoremiIdol", 39830, 39831, 39832, 39833, 39834, 39835, 39836, 59884, 59885, 59886, 79860, 79861, 99645, 99647);
        RequireField("Solfachord", 39830, 39831, 39832, 39833, 39834, 39835, 39836, 59884, 59885, 59886, 79860, 79861, 99645, 99647);
        RequireField("SuckingStatue", 39840, 39841, 39842, 59660, 59661, 59662, 79595, 79596, 79597, 99675, 99676, 99677, 99678);
        RequireField("Phallicism", 59900, 59901, 59902, 59903, 59904, 159904, 59909, 59910, 59911, 79910, 79911, 99320, 99321);
        RequireField("Wakuranma", 40070, 40071, 40072, 40073, 40074, 40075, 40076, 40077, 40078, 40079, 40080, 40081, 40083, 40084, 77510, 77511, 77512, 99073);
        RequireField("HoneyHole", 99070, 99071, 99072, 99074);
        RequireField("DotZin", 39820, 39821, 39822, 39823, 39824, 79830, 79831);
        RequireField("EraPainting", 39880, 59710, 59711, 79700, 79701, 79702, 79703, 79704, 79705, 79710, 79711, 99710, 99711);
        RequireField("DotAlc", 59870, 59871, 59872, 59873, 79920, 79921, 79922, 79923, 79924, 79925, 79926, 79927);
        RequireField("ClimaxMagic", 39860, 39861, 39862, 39863, 59832, 59833, 59834, 59835, 59836, 59837, 79810, 79811, 79812, 79813, 79814, 99630, 99631);
        RequireField("GrayLoveDoll", 8006, 8007, 31056, 55551, 55552);
        RequireField("Graydle", 8006, 8007, 31056, 55551, 55552);
        RequireField("Parasite", 39601, 39602, 39603, 39604, 39605, 59540);
        RequireField("You", 79880, 79881, 79882, 79883, 79884);
        RequireField("Yougan", 39547, 139547, 139548, 139549);
        RequireField("WombPrison", 59450, 59451, 59452, 59453, 59454, 59455, 59456, 79450, 79451, 99450, 99451, 99452, 159450, 159451, 159452, 179450);
        RequireField("Hornytrick", 59570, 59571, 59572, 59573, 59574, 79765, 99670, 99671, 99672);
        RequireField("Ghostrick", 59570, 59571, 59572, 59573, 59574, 79765, 99670, 99671, 99672);
        RequireField("FallenNekroz", 39950, 39951, 39952, 39953, 39954, 39955, 39956, 79795, 79796, 79797, 79798, 79799);
        RequireField("Nekroz", 39950, 39951, 39952, 39953, 39954, 39955, 39956, 79795, 79796, 79797, 79798, 79799);
        RequireField("GroomRitualBeast", 59670, 59671, 59672, 59673, 59674, 59675, 59676, 59677, 59678, 79732, 79733, 79734, 79735, 79736, 79737);
        RequireField("RitualBeast", 59670, 59671, 59672, 59673, 59674, 59675, 59676, 59677, 59678, 79732, 79733, 79734, 79735, 79736, 79737);
        RequireField("Anusphere", 39550, 39551, 39552, 39553, 59554, 59559, 59560, 79550, 99551, 199551);
        RequireField("Negustar", 59555, 59556, 59557, 59558, 59559, 79550, 79551);
        RequireField("Gusto", 41816, 59555, 59556, 59557, 59558, 59559, 79550, 79551);
        CollectionAssert.DoesNotContain(catalog.Fields.Members(99550), "Gusto");
        CollectionAssert.Contains(catalog.Fields.References(99550), "Gusto");
        RequireField("Ariel", 39962, 59567, 97518132, 50907446);
        RequireField("Emilia", 39963, 59568);
        RequireField("Ritual", 59567, 59568);
        RequireField("Live", 99674);
        RequireField("EvilWin", 99674);
        CollectionAssert.DoesNotContain(catalog.Fields.Members(99674), "Evil");
        RequireField("Rabbit", 59791, 59438930, 69272449);
        RequireField("SpellCounter", 79858, 38943357, 45819647);
        RequireField("Horus", 79555, 79556, 79557, 79558, 79559, 179556, 179557, 179558, 179559);
        foreach (var card in catalog.AllCards.Where(c => c.tags?.Contains("Steelswarm") == true))
            RequireField("Lswarm", card.id);
        CollectionAssert.DoesNotContain(catalog.Fields.Members(59530), "Winda");
        CollectionAssert.Contains(catalog.Fields.References(22283204), "DarkMagicianGirl");
        CollectionAssert.DoesNotContain(catalog.Fields.Members(22283204), "DarkMagicianGirl");
        var translations = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(
            Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_Duel.json")))["Dictionary"]["Entries"];
        foreach (var card in catalog.AllCards.Where(c => c.tags?.Contains("E.R.A") == true))
            foreach (var effect in card.abilities)
                Assert.IsNotEmpty((string)translations["zh-cn"]["duel_" + effect.id.Replace(' ','_')],
                    card.name + " · " + effect.id);
        CardsDB Load(string deck) => catalog.FromJson(
            File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, deck + ".json")));

        foreach (var (module, count) in new[] { ("EraGoblin", 13), ("EraDogmarra", 15), ("EraMachines", 19), ("EraASkyStriker", 12), ("EraIndecenturion", 8), ("EraSexPatron", 14), ("EraShadDOLL", 6), ("EraDragonmaid", 11), ("EraArgostars", 5), ("EraWaterKin", 12), ("EraPinzhen", 12), ("EraEcM", 14),
            ("EraSealedToys", 8), ("EraMIA", 11), ("EraSlime", 18), ("EraTentacle", 28), ("EraSugarRush", 12), ("EraAnusphere", 15),
            ("EraHolstein", 9), ("EraKaikanju", 15), ("EraSlavelswarm", 9), ("EraIllusionEyes", 11), ("EraRogue", 12), ("EraOrc", 6),
            ("EraERANSOM", 5), ("EraPossession", 5), ("EraMikanko", 5),
            ("EraSecretBee", 8), ("EraCorruptedMercenary", 7), ("EraGropingMagician", 7),
            ("EraBestialLust", 10), ("EraHarpie", 9), ("EraAbyssActor", 9),
            ("EraSabbatrice", 13), ("EraTripAroma", 13), ("EraVaalmonica", 10),
            ("EraConjuring", 14), ("EraTraptrix", 12), ("EraPredictionPrincess", 8),
            ("EraSuccubusGirl", 13), ("EraSolfachord", 14), ("EraSuckingStatue", 13),
            ("EraPhallicism", 12), ("EraWakuranma", 22), ("EraDotZin", 6),
            ("EraPainting", 11), ("EraDotAlc", 11), ("EraClimaxMagic", 16),
            ("EraGrayLoveDoll", 4), ("EraParasite", 5), ("EraYou", 4),
            ("EraWombPrison", 12), ("EraHornytrick", 9), ("EraFallenNekroz", 12),
            ("EraGroomRitualBeast", 15) })
        {
            var deck = Load(module);
            int mainCount = deck.data.Where(c => c.recipe == null).Sum(c => c.copies);
            int extraCount = deck.data.Where(c => c.recipe != null).Sum(c => c.copies);
            CheckPresetSize(mainCount, extraCount, module);
            var members = deck.data.Where(c => catalog.Module(c.id) == module && c.type != "Token").ToArray();
            Assert.AreEqual(count, members.Length, module);
            foreach (var card in members)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
                CollectionAssert.Contains(card.tags, "E.R.A");
            }
        }

        foreach (var deckName in new[] { "EraAlive", "EraCrysisters" })
        {
            var deck = Load(deckName);
            CheckPresetSize(
                deck.data.Where(c => c.recipe == null).Sum(c => c.copies),
                deck.data.Where(c => c.recipe != null).Sum(c => c.copies), deckName);
        }

        var legacy = Load("EvilTwin");
        var era = legacy.data.Where(c => c.tags?.Contains("E.R.A") == true).ToArray();
        Assert.AreEqual(833, era.Length);
        var playerMonster = era.Single(c => c.id == DeckCatalog.PlayerCardId);
        Assert.AreEqual("Normal Monster", playerMonster.type);
        Assert.IsEmpty(playerMonster.abilities);
        CollectionAssert.Contains(playerMonster.tags, "Duelist");
        Assert.IsTrue(era.All(c => c.copies == 0));
        CollectionAssert.AreEquivalent(new[] { 159773, 179776, 139907, 139911, 159647, 666, 159793, 179530, 139614, 199700, 179680, 139714,
                128162, 179556, 179557, 179558, 179559, 179813, 179851, 188005, 188009, 199615, 199551, 199631,
                159560, 39760, 100050, 100051, 100052, 100053, 100054, 100055, 100056, 100057, 100058, 100059, 100060, 100061, 100062, 100063, 100064, 100065, 100067,
                179716, 179717, 179718, 179805, 179820, 159850, 179860, 159904, 199711, 1079924, 159837, 139547, 139548, 139549, 159450, 159451, 159452, 179450 },
            era.Where(c => c.type == "Token").Select(c => c.id));
        CollectionAssert.AreEquivalent(Enumerable.Range(79840, 20).Concat(new[] { 39870, 39871, 39872, 59840, 59841, 59842,
                79884, 79885, 99631, 99730, 99731, 99734, 99735, 99736, 99737, 179813, 179851, 199631 }),
            era.Where(c => catalog.Module(c.id) == "EraMindControl").Select(c => c.id));
        var mc = era.Where(c => catalog.Module(c.id) == "EraMindControl" && c.tags.Contains("MC")).ToArray();
        Assert.AreEqual(37, mc.Length);
        foreach (var card in mc) Assert.AreEqual(card.id, card.eraocgId, card.name);

        // The two Kama tokens share a display name but only one has linked identities.
        var db = CardsDB.LoadJson(legacy.ToJson());
        CardsDB.CardInfo Card(int id) => db.GetDefinition(id);
        Assert.AreEqual(Card(159773).name, Card(179776).name);
        CollectionAssert.AreEqual(new[] { 1880, 1881, 1888 }, Card(159773).eraLinks);
        Assert.IsNull(Card(179776).eraLinks);
        CollectionAssert.AreEqual(new[] { 1880, 1884 }, Card(59775).eraLinks);
        foreach (int id in new[] { 39773, 59773, 59774 })
            CollectionAssert.AreEqual(new[] { 1883 }, Card(id).eraLinks);
        foreach (int id in new[] { 39770, 39771, 39772 })
            Assert.IsTrue(Card(id).specialOnly && Card(id).recipe == null, Card(id).name);
        Assert.IsNull(Card(39771).eraGender);
        Assert.IsTrue(Card(39773).tuner);
        Assert.AreEqual(3, Card(59651).linkRating);
        Assert.IsTrue(Card(59651).recipe.Matches(new[] { Card(59650), Card(39650), Card(39651) }));
        Assert.IsFalse(Card(59651).recipe.Matches(new[] { Card(39652), Card(39650), Card(39651) }));
        Assert.IsTrue(Card(59775).recipe.Matches(new[] { Card(39776), Card(39774) }));
        Assert.IsTrue(Card(59773).recipe.Matches(new[] { Card(39773), Card(39774) }));
        Assert.IsFalse(Card(59773).recipe.Matches(new[] { Card(39773), Card(39770) }));
        Assert.IsTrue(Card(39907).recipe.Matches(new[] { Card(39901), Card(39903), Card(39904) }));
        Assert.IsFalse(Card(39907).recipe.Matches(new[] { Card(39906), Card(39903), Card(39904) }));
        // EraBranded + Branded/Despia/Dogmatika/Tri-Brigade recipes & metadata
        Assert.IsTrue(Card(59740).recipe.Matches(new[] { Card(62962630), Card(39630) }));
        Assert.IsTrue(Card(59740).recipe.Matches(new[] { Card(45005708), Card(60303688), Card(69680031) }));
        Assert.IsFalse(Card(59740).recipe.Matches(new[] { Card(62962630), Card(95679145) }));
        Assert.IsTrue(Card(6855503).recipe.Matches(new[] { Card(62962630), Card(60303688) }));
        Assert.IsTrue(Card(18666161).recipe.Matches(new[] { Card(99456344), Card(60303688), Card(68468459) }));
        Assert.IsTrue(Card(26847978).recipe.Matches(new[] { Card(56196385), Card(39633) }));
        CollectionAssert.Contains(Card(79778).generatedCards, 68468459);
        // Story OCG cards: eraLinks keeps the identity number, eraCharacter names the duelist character.
        var ocgLinks = new Dictionary<int, int[]>
        {
            [60303688] = new[] { 1880 }, [69680031] = new[] { 1881 }, [45883110] = new[] { 1883 },
            [68468459] = new[] { 1884 }, [62962630] = new[] { 1885 }, [48654323] = new[] { 1888 },
            [26847978] = new[] { 1890 }, [56196385] = new[] { 1891 }, [25592142] = new[] { 1930 }
        };
        foreach (var pair in ocgLinks)
        {
            CollectionAssert.AreEqual(pair.Value, Card(pair.Key).eraLinks, Card(pair.Key).name);
            Assert.AreEqual("era_duel_" + pair.Value[0], Card(pair.Key).eraCharacter, Card(pair.Key).name);
        }
        CardsDB.CardInfo Find(int id) => catalog.AllCards.First(c => c.id == id);
        foreach (int id in new[] { 6000, 6001, 6002, 6003, 6004, 6005, 6006, 6008, 6010, 6011, 6012, 6013, 6014,
            6015, 6016, 6017, 6018, 6019, 6020, 6021, 6022, 6025, 6026, 6027, 6028, 6029, 6030, 6031, 6032, 6034 })
            Assert.AreEqual("era_duel_" + id, Find(id).eraCharacter, Find(id).name);
        Assert.AreEqual("Campaign1_Char_Ako", Find(6033).eraCharacter);
        Assert.AreEqual("Campaign1_Char_Yuuka", Find(6007).eraCharacter);
        Assert.IsNull(Find(6033).eraLinks);
    }
}
