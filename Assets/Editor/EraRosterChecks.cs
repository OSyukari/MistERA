using System;
using System.Collections.Generic;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class EraRosterChecks
{
    [Test]
    public void SharedBindingsSurviveReload()
    {
        Run();
        SourceSlotsPreserveAuthoredBindingsAndRejectUnrelatedPrimaries();
        MissingSourceTemplateKeepsThePreviousGenderFallback();
        EraLinksInheritCharacterBaseWithoutRepeatingEraCharacter();
        OpponentUsesPrimaryMonsterOutsideTheDeck();
        var cards = new[]
        {
            new CardsDB.CardInfo { id = 4993187, eraSourceLinks = new[] { 1320, 1335 } },
            new CardsDB.CardInfo { id = 29301450, eraSourceLinks = new[] { 1320 } }
        };
        var roster = JsonConvert.DeserializeObject<EraDuelRoster>(
            @"{""bindings"":{""4993187"":0},""automatic"":{""4993187"":42}}");
        roster.Configure(cards);
        roster.Configure(cards);
        var saved = JObject.FromObject(roster);
        Assert.AreEqual(0, (int)saved["bindings"]["1320"]);
        Assert.AreEqual(42, (int)saved["automatic"]["1320"]);
        Assert.IsNull(saved["bindings"]["4993187"]);
        var conflict = JsonConvert.DeserializeObject<EraDuelRoster>(
            @"{""bindings"":{""4993187"":7,""29301450"":8},""automatic"":{""4993187"":42,""1320"":9}}");
        conflict.Configure(cards);
        saved = JObject.FromObject(conflict);
        Assert.IsNull(saved["bindings"]["1320"]);
        Assert.AreEqual(7, (int)saved["bindings"]["4993187"]);
        Assert.AreEqual(9, (int)saved["automatic"]["1320"]);
    }

    [Test]
    public void OpponentUsesPrimaryMonsterOutsideTheDeck()
    {
        var catalog = DuelCatalog.Current;
        OcgLibrary.InitializeDefault(System.IO.Path.Combine(Application.dataPath, "..", "Data"));
        const int raye = 26077387, roze = 37351133;
        var roster = new EraDuelRoster();
        roster.Configure(catalog.AllCards);
        int Opponent() => roster.OpponentMonster(17, 42, "era_duel_2000", "");
        Assert.AreEqual(raye, Opponent(), "No card assignments");
        Assert.AreEqual(roze, roster.OpponentMonster(17, 42, "era_duel_2001", ""));
        Assert.AreEqual(raye, roster.OpponentMonster(17, 42, "resident", "era_duel_2000"));
        Assert.AreEqual(OcgDuelHost.DuelistAvatarSeat1, roster.OpponentMonster(17, 42, "unknown", ""));
        roster.Bind(76072561, 17); // Zero shares Raye's identity key 2000.
        roster.Bind(roze, 42);
        Assert.AreEqual(raye, Opponent(), "Shared forms and practice copy bindings cannot replace Raye");
        Assert.AreEqual(roze, roster.OpponentMonster(17, 42, "unknown", ""));
        roster.Bind(raye, 17);
        Assert.AreEqual(raye, roster.OpponentMonster(17, 42, "unknown", ""),
            "A valid original binding precedes the practice copy even when inserted later");

        uint[] deck = { 89631139, 89631139, 89631139, 89631139, 89631139 };
        using var host = new OcgDuelHost(2000, new[] { deck, deck },
            new[] { Array.Empty<uint>(), Array.Empty<uint>() }, 1, false, false,
            duelistCodes: new[] { OcgDuelHost.DuelistAvatarSeat0, Opponent() });
        host.Advance();
        var card = host.DuelistSnapshot(1);
        Assert.IsNotNull(card, host.Error);
        Assert.AreEqual((uint)raye, card.Code);
        Assert.AreEqual(4u, card.Level);
        Assert.AreEqual(1500, card.Attack);
        Assert.AreEqual(1500, card.Defense);
        roster.RegisterDuelistCard(42, roze);
        Assert.AreEqual(roze, Opponent(), "Explicit practice override");
        roster.RegisterDuelistCard(17, 89631139);
        Assert.AreEqual(89631139, Opponent(), "Original duelist override takes precedence");
        using var restored = OcgDuelHost.Restore(host.CreateSave());
        Assert.IsFalse(restored.RestoreFailed, restored.Error);
        Assert.AreEqual((uint)raye, restored.DuelistSnapshot(1).Code);
    }

    [Test]
    public void SourceSlotsPreserveAuthoredBindingsAndRejectUnrelatedPrimaries()
    {
        var cards = new[]
        {
            new CardsDB.CardInfo { id = 4993187, eraocgId = 41335, eraSourceLinks = new[] { 1320, 1335 } },
            new CardsDB.CardInfo { id = 2, eraLinks = new[] { 1320, 1881 }, eraSourceLinks = new[] { 1320, 1335, 1881 } },
            new CardsDB.CardInfo { id = 3, eraLinks = new[] { 1881 }, eraSourceLinks = new[] { 1320, 1335 } },
            new CardsDB.CardInfo { id = 4, eraCharacter = "era_duel_1881", eraSourceLinks = new[] { 1320, 1335 } },
            new CardsDB.CardInfo { id = 5, eraCharacter = "era_duel_1335", eraSourceLinks = new[] { 1335 } }
        };
        var roster = new EraDuelRoster();
        roster.Configure(cards);
        Assert.AreEqual(1320, EraDuelActors.Identity(cards[0]));
        Assert.AreEqual(2, roster.Count(4993187));
        Assert.AreEqual(3, roster.Count(2));
        Assert.AreEqual(1, roster.Count(3));
        Assert.AreEqual(1881, EraDuelActors.Identity(cards[2]));
        Assert.AreEqual(1, roster.Count(4));
        Assert.AreEqual(4, EraDuelActors.Identity(cards[3]));
        roster.Bind(4993187, 42, 1);
        roster.Bind(2, 17, 1);
        var bindings = JObject.FromObject(roster)["bindings"];
        Assert.AreEqual(42, (int)bindings["1335"]);
        Assert.AreEqual(17, (int)bindings["1881"]);
        roster.Bind(2, 7, 2);
        Assert.AreEqual(7, (int)JObject.FromObject(roster)["bindings"]["1335"]);
    }

    [Test]
    public void MissingSourceTemplateKeepsThePreviousGenderFallback()
    {
        var card = new CardsDB.CardInfo
        {
            id = 555555, eraSourceLinks = new[] { 1447, 1448 }, type = "Effect Monster", race = "Spellcaster"
        };
        var roster = new EraDuelRoster();
        roster.Configure(new[] { card });
        Assert.AreEqual(2, roster.Count(card.id));
        roster.Prepare(new[] { card }, _ => null, (_, _) => throw new AssertionException("No anonymous gender was declared."));
        Assert.IsNull(roster.Resolve(card.id));
        Assert.IsNull(roster.Resolve(card.id, 1));
        card.eraGender = "Female";
        Assert.AreEqual("era_duel_magician_Female", EraDuelActors.TemplateId(1447, card));
    }

    [Test]
    public void IndecenturionEffects()
    {
        Run();
        var db = EraDuelHost.LoadDeck("EraGoblin");
        var dictionary = new Dictionary_Index();
        foreach (string file in new[] { "dictionary_DuelGoals.json", "dictionary_DuelBuilder.json" })
        {
            string path = System.IO.Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", file);
            dictionary.MergeWith(JsonConvert.DeserializeObject<MasterList>(System.IO.File.ReadAllText(path)).Dictionary);
        }
        foreach (string language in new[] { "zh-cn", "en-us" })
        {
            dictionary.cachedLang = language;
            var text = new DuelEffectText(dictionary);
            foreach (int id in new[] { 59790, 59791, 59792, 59793, 59794, 59795, 79693, 99693 })
            {
                var card = db.GetDefinition(id);
                for (int i = 0; i < card.abilities.Count; i++)
                    StringAssert.DoesNotContain("duel_effect_", text.EffectTooltip(card, i), $"{id} {language}");
            }
        }
        CheckIndecenturion(db);
        DuelMaterialChecks.CheckGeneratedMaterials(db);
        EraDuelChecks.CheckAtriizard(db);
        new EraEventChecks().EventHasOneValidatedRequestAndBothOutcomePaths();
    }

    public static void CheckIndecenturion(CardsDB db)
    {
        const CardZone field = CardZone.Monster;
        foreach (int id in new[] { 59793, 59794 })
        {
            string race = db.GetDefinition(id).race;
            Assert.AreEqual(CardFilter.ScaledBeast, race);
            Assert.IsTrue(CardFilter.MatchesRace(race, "Reptile"));
            Assert.IsTrue(CardFilter.MatchesRace(race, "Dinosaur"));
            Assert.IsFalse(CardFilter.MatchesRace(race, "Dragon"));
        }
        var roles = new EraDuelRoster();
        roles.Configure(db.data);
        var identity = typeof(EraDuelRoster).GetMethod("Identity", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var pair in new[] { (59791, 15005145), (59792, 42493140), (59794, 96030710), (59795, 81696879) })
            Assert.AreEqual(identity.Invoke(roles, new object[] { pair.Item2, 0 }),
                identity.Invoke(roles, new object[] { pair.Item1, 0 }));

        foreach (bool rabbit in new[] { true, false })
        {
            var route = new DuelState(db);
            int emperor = route.Add(rabbit ? 15982593 : 71858682, 0, field);
            int link = route.Add(rabbit ? 59792 : 59795, 0, CardZone.ExtraDeck);
            int shadow = route.Add(rabbit ? 59790 : 59793, 0, CardZone.ExtraDeck);
            int spell = route.Add(79693, 0, CardZone.Deck);
            int xyz = route.Add(rabbit ? 59791 : 59794, 0, CardZone.ExtraDeck);
            Assert.IsTrue(route.TrySummon(0, link, new[] { emperor }), "Link Summon");
            Assert.IsTrue(route.IsAroused(link));
            Assert.IsTrue(route.TryActivate(0, link, 0), "Link trigger");
            Assert.IsTrue(route.ResolveTop(rabbit ? spell : emperor));
            if (rabbit) Assert.AreEqual(CardZone.Hand, route.Zone(spell));
            Assert.IsTrue(route.TryActivate(0, link, 1), "Tribute Link");
            Assert.IsTrue(route.ResolveTop(shadow));
            Assert.AreEqual(field, route.Zone(shadow));
            if (rabbit)
            {
                Assert.IsTrue(route.TryActivate(0, shadow, 0), "Revive Legatia");
                Assert.IsTrue(route.ResolveTop(emperor));
            }
            Assert.IsTrue(route.IsAroused(emperor));
            Assert.IsTrue(route.TrySummon(0, xyz, new[] { emperor, shadow }), "Rebuild as Xyz");
            Assert.IsFalse(route.IsAroused(emperor));
            if (!rabbit)
            {
                var full = route.Fork();
                for (int k = 0; k < 5; k++) full.Add(159793, 1, field);
                Assert.IsFalse(full.TryActivate(0, shadow, 0));
                int token = route.Count;
                Assert.IsTrue(route.TryActivate(0, shadow, 0), "Wyvern as material");
                Assert.IsTrue(route.ResolveTop());
                Assert.AreEqual(159793, route.VisibleId(0, token));
                Assert.AreEqual(1, route.Controller(token));
                Assert.IsFalse(route.IsAroused(xyz), "A genderless token cannot enable Arousal");
            }
        }
        List<int> Materials(DuelState s, int host)
        {
            var result = new List<int>();
            for (int i = 0; i < s.Count; i++)
                if (s.Zone(i) == CardZone.Attached && s.AttachedTo(i) == host) result.Add(i);
            return result;
        }
        void Male(DuelState s, int id) => typeof(DuelState).GetMethod("BindEra",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(s,
                new object[] { new Dictionary<int,bool> { [id] = false }, null, null, null });
        var state = new DuelState(db);
        int prima = state.Add(59791, 0, field);
        int victim = state.Add(59792, 1, field);
        int zero = state.Add(159793, 1, field);
        Assert.IsFalse(state.IsAroused(prima));
        Assert.IsTrue(state.IsAroused(victim));
        Assert.IsTrue(state.AddMaterialTokens(prima, 2));
        var plain = state.Fork();
        Assert.IsTrue(plain.TryActivate(0, prima, 0, costs: Materials(plain, prima)));
        Assert.IsTrue(plain.ResolveTop(victim));
        Assert.AreEqual(8000, plain.Life(1));
        Assert.IsEmpty(Materials(plain, prima));
        Male(state, 59792);
        Assert.IsTrue(state.IsAroused(prima));
        var offers = new List<Activation>();
        state.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(a => a.source == prima && a.costs?.Length == 2));
        Assert.IsTrue(state.TryActivate(0, prima, 0, costs: Materials(state, prima)));
        Assert.IsTrue(state.ResolveTop(zero));
        Assert.AreEqual(2, Materials(state, prima).Count, "0 ATK still replenishes two materials");
        Assert.IsTrue(state.TryActivate(0, prima, 0, costs: Materials(state, prima)));
        Assert.IsTrue(state.ResolveTop(victim));
        Assert.AreEqual(8000 - db.GetDefinition(59792).atk, state.Life(1));
        Assert.AreEqual(2, Materials(state, prima).Count);
        Assert.IsFalse(state.IsAroused(prima), "The sole opposing male left the field");

        foreach (int shadow in new[] { 59790, 59793 })
        {
            state = new DuelState(db);
            int grave = state.Add(shadow, 0, CardZone.Graveyard);
            int partner = state.Add(shadow == 59790 ? 59791 : 59794, 0, field);
            Assert.IsTrue(state.TryActivate(0, grave, 1));
            Assert.IsTrue(state.ResolveTop(partner));
            Assert.AreEqual(CardZone.Banished, state.Zone(grave));
            Assert.IsTrue(state.IsAroused(partner));
            Assert.AreEqual(2, Materials(state, partner).Count);
            state.BeginPhase(Phase.Draw, true);
            Assert.IsFalse(state.IsAroused(partner));
            Assert.AreEqual(2, Materials(state, partner).Count);
        }
        foreach (int side in new[] { 0, 1 })
        {
            state = new DuelState(db);
            int brand = state.Add(79693, 0, CardZone.Hand);
            int chosen = state.Add(59791, side, field);
            int top = state.Add(79693, 0, CardZone.Deck);
            int second = state.Add(99693, 0, CardZone.Deck);
            Assert.IsTrue(state.TryActivate(0, brand, 0));
            Assert.IsTrue(state.ResolveTop(chosen));
            Assert.IsTrue(state.IsAroused(chosen));
            Assert.AreEqual(side == 1 ? CardZone.Hand : CardZone.Deck, state.Zone(top));
            Assert.AreEqual(state.Zone(top), state.Zone(second));
            Assert.AreEqual(CardZone.Graveyard, state.Zone(brand));
            int female = state.Add(59792, side, CardZone.BackRow);
            Assert.IsTrue(state.TryActivate(0, brand, 1));
            Assert.IsTrue(state.ResolveTop(female));
            Assert.AreEqual(CardZone.Banished, state.Zone(female));
            Assert.AreEqual(CardZone.Hand, state.Zone(brand));
            Assert.IsFalse(state.TryActivate(0, brand, 0), "Only the already aroused monster remains");
        }

        state = new DuelState(db);
        int attacker = state.Add(59794, 0, field);
        int other = state.Add(59791, 1, field);
        int trap = state.Add(99693, 1, CardZone.BackRow, false);
        int unopened = state.Add(99693, 1, CardZone.BackRow, false);
        Assert.IsTrue(state.TryActivate(1, trap, 0));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(8000, state.Life(1), "Opening the trap grants no LP");
        Assert.IsTrue(state.AddMaterialTokens(attacker, 1));
        int material = Materials(state, attacker)[0];
        Male(state, 59791);
        state.BeginPhase(Phase.Battle);
        Assert.IsTrue(state.TryActivate(0, attacker, 0));
        Assert.IsFalse(state.TryActivate(1, trap, 1, material), "The responding monster must be male");
        Male(state, 59794);
        Assert.IsFalse(state.TryActivate(1, unopened, 1, material), "A Set trap must be opened first");
        offers.Clear();
        state.CollectActivations(1, offers);
        Assert.AreEqual(1, offers.FindAll(a => a.source == trap && a.abilityIndex == 1).Count);
        Assert.IsTrue(state.TryActivate(1, trap, 1, material));
        Assert.AreEqual(CardZone.None, state.Zone(material));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, state.Zone(attacker));
        Assert.AreEqual(8000 + db.GetDefinition(59794).atk, state.Life(1));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(field, state.Zone(other));

        var recycle = new DuelState(db);
        int spent = recycle.Add(99693, 0, CardZone.Graveyard);
        recycle.Add(59791, 0, CardZone.Graveyard);
        Assert.IsFalse(recycle.TryActivate(0, spent, 2), "Cannot pay without a revival candidate");
        Assert.AreEqual(CardZone.Graveyard, recycle.Zone(spent));
        foreach (var location in new[] { CardZone.Graveyard, CardZone.BackRow })
        {
            var route = new DuelState(db);
            int lure = route.Add(99693, 0, location);
            int hidden = route.Add(99693, 0, CardZone.BackRow, false);
            int rabbit = route.Add(59790, 0, field);
            int xyz = route.Add(59791, 0, CardZone.ExtraDeck);
            int second = route.Add(59790, 0, field);
            int opponent = route.Add(159793, 1, field);
            Assert.IsTrue(route.TrySummon(0, xyz, new[] { rabbit, second }));
            Assert.IsTrue(route.TryActivate(0, xyz, 0, costs: new[] { rabbit, second }));
            Assert.IsTrue(route.ResolveTop(opponent));
            Assert.IsTrue(route.TryActivate(0, rabbit, 1));
            Assert.IsTrue(route.ResolveTop(xyz));
            int fallen = route.Add(59794, 0, CardZone.Graveyard);
            Assert.IsFalse(route.TryActivate(0, hidden, 2));
            Assert.IsTrue(route.TryActivate(0, lure, 2));
            Assert.AreEqual(CardZone.Banished, route.Zone(lure));
            Assert.IsFalse(route.ResolveTop(fallen));
            Assert.IsTrue(route.PendingChoice);
            Assert.IsTrue(route.ResolveTop(rabbit));
            Assert.AreEqual(CardZone.ExtraDeck, route.Zone(fallen));
            Assert.AreEqual(field, route.Zone(rabbit));
        }
    }

    private static void CheckArousal(EraDuelRoster roster, Character_Trainable identity, Character_Trainable actor, Character_Trainable other)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var sync = typeof(EraDuelRoster).GetMethod("SyncArousal", flags);
        var field = typeof(StatsManager).GetField("duelArousal", flags);
        var stats = actor.Stats;
        typeof(StatsManager).GetField("owner", flags).SetValue(stats, actor);
        var statuses = (Dictionary<string, StatusEx_Instance>)typeof(StatsManager)
            .GetField("_statusInstancesEx", flags).GetValue(stats);
        var lust = new StatusEx_Instance(new StatusEx_Base
        {
            statusID = MemoryManager.MemoryStat_Lust,
            constant = true, noDisplay = true, capModded = true,
            variationMode = new StatusEx_Base.Variations
            {
                variationType = StatusEx_Base.Status_Variation_Type.statModifiers
            }
        }, stats);
        statuses.Add(MemoryManager.MemoryStat_Lust, lust);
        Assert.AreEqual(0f, lust.UnclampedSeverity);
        var db = CardsDB.LoadJson(@"{""data"":[
            {""id"":39650,""name"":""Shared"",""type"":""Effect Monster""},
            {""id"":11,""name"":""Source"",""type"":""Effect Monster"",""abilities"":[
                {""id"":""apply"",""from"":""Monster"",""target"":{""zone"":""Monster"",""side"":""Either"",""faceUp"":true,""filter"":{""aroused"":false}},
                 ""steps"":[{""$type"":""Modify"",""use"":""Target"",""change"":""Arousal""}]},
                {""id"":""clear"",""from"":""Monster"",""target"":{""zone"":""Monster"",""side"":""Either"",""filter"":{""aroused"":true}},
                 ""steps"":[{""$type"":""Modify"",""use"":""Target"",""change"":""ClearArousal""}]},
                {""id"":""hide"",""from"":""Monster"",""steps"":[{""$type"":""Rule"",""kind"":""Silvera""}]},
                {""id"":""remove"",""from"":""Monster"",""target"":{""zone"":""Monster"",""side"":""Opponent""},
                 ""steps"":[{""$type"":""Move"",""use"":""Target"",""to"":""Graveyard""}]}]},
            {""id"":12,""name"":""Passive"",""type"":""Effect Monster"",""supportRules"":{""aroused"":true,
                ""condition"":{""zone"":""Monster"",""side"":""Opponent"",""faceUp"":true}}}
        ]}");
        var state = new DuelState(db);
        int source = state.Add(11, 0, CardZone.Monster);
        int a = state.Add(39650, 0, CardZone.Monster);
        int b = state.Add(39650, 1, CardZone.Monster);
        int passive = state.Add(12, 0, CardZone.Monster);
        actor.isTemporaryActor = other.isTemporaryActor = true;
        typeof(EraDuelRoster).GetField("bodies", flags).SetValue(roster,
            new Dictionary<int, int> { [a + 1] = actor.RefID, [b + 1] = other.RefID });
        typeof(EraDuelRoster).GetField("owned", flags).SetValue(roster, new HashSet<int> { actor.RefID, other.RefID });
        typeof(StatsManager).GetField("owner", flags).SetValue(other.Stats, other);
        var restored = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(roster));
        restored.Configure(new[] { new CardsDB.CardInfo { id = 39650 } });
        roster = restored;
        Stat_Modifier Sync()
        {
            sync.Invoke(roster, new object[] { state, true });
            return (Stat_Modifier)field.GetValue(actor.Stats);
        }
        void Resolve(int index, int target = -1)
        {
            Assert.IsTrue(state.TryActivate(0, source, index, target: target), "Activate " + index);
            Assert.IsTrue(state.ResolveTop());
        }
        Assert.IsTrue(state.IsAroused(passive), "An unbound card still has its own status");
        Assert.IsNull(Sync());
        Resolve(0, a);
        Assert.IsTrue(state.IsAroused(a));
        Assert.IsFalse(state.IsAroused(b));
        var bonus = Sync();
        Assert.IsNull(field.GetValue(identity.Stats));
        Assert.IsNull(field.GetValue(other.Stats));
        Assert.AreSame(identity.Skills, actor.Skills);
        Assert.AreEqual(MemoryManager.MemoryStat_Lust, bonus.statID);
        Assert.AreEqual(Stat_Modifier.StatMod_Type.addBase, bonus.type);
        Assert.AreEqual(3f, bonus.ValueFloat);
        Assert.AreEqual(3f, lust.UnclampedSeverity);
        Assert.IsFalse(state.TryActivate(0, source, 0, target: a));
        Assert.IsFalse(state.TryActivate(0, source, 1, target: b));
        Resolve(0, b);
        Assert.AreSame(bonus, Sync());
        var otherBonus = field.GetValue(other.Stats);
        Assert.IsNotNull(otherBonus);
        Assert.AreNotSame(bonus, otherBonus);
        Assert.AreEqual(3f, lust.UnclampedSeverity);
        Resolve(1, a);
        Assert.IsFalse(state.IsAroused(a));
        Assert.IsTrue(state.IsAroused(b));
        Assert.IsNull(Sync());
        Assert.AreSame(otherBonus, field.GetValue(other.Stats));
        var next = state.Fork();
        next.BeginPhase(Phase.Draw, true);
        Assert.IsFalse(next.IsAroused(b));
        Assert.IsTrue(next.IsAroused(passive));
        Assert.IsTrue(state.IsAroused(b));
        Assert.AreSame(otherBonus, field.GetValue(other.Stats));
        var beforeHide = state.Fork();
        Resolve(2);
        Assert.IsFalse(state.IsAroused(b));
        Assert.IsFalse(state.IsAroused(passive));
        Assert.IsNull(Sync());
        Assert.IsNull(field.GetValue(other.Stats));
        Assert.AreEqual(0f, lust.UnclampedSeverity);
        state = beforeHide;
        Assert.IsNull(Sync());
        Assert.IsNotNull(field.GetValue(other.Stats));
        Resolve(3, b);
        Assert.AreEqual(CardZone.Graveyard, state.Zone(b));
        Assert.IsFalse(state.IsAroused(b));
        Assert.IsNull(Sync());
        Assert.IsNull(field.GetValue(other.Stats));
        Resolve(0, a);
        Assert.IsNotNull(Sync());
        var retired = new HashSet<Character_Trainable>();
        var restarting = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(roster));
        restarting.Configure(new[] { new CardsDB.CardInfo { id = 39650 } });
        typeof(EraDuelRoster).GetMethod("ResetBodies", flags).Invoke(restarting,
            new object[] { new Action<Character_Trainable>(copy => retired.Add(copy)) });
        CollectionAssert.AreEquivalent(new[] { actor, other }, retired);
        Assert.AreSame(identity, restarting.Resolve(39650));
        Assert.IsFalse(restarting.Owns(actor.RefID));
        retired.Clear();
        roster.Release(copy => retired.Add(copy));
        CollectionAssert.AreEquivalent(new[] { actor, other }, retired);
        Assert.IsNull(field.GetValue(actor.Stats));
        Assert.AreEqual(0f, lust.UnclampedSeverity);
    }

    static void CheckDuelKojo(GameObject host, EraDuelRoster seats, Character_Trainable source,
        Character_Trainable opponent, Character_Trainable monster)
    {
        var priorUpdate = scr_UpdateHandler.current;
        var priorTime = scr_System_Time.current;
        var campaign = scr_System_CampaignManager.current;
        int start = campaign.Logs.Count;
        var received = new List<MessageLog>();
        void Observe(MessageLog log, bool animate) => received.Add(log);
        campaign.Observer_MessageLogs += Observe;
        try
        {
            var update = scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var portrait = typeof(Character_Trainable).GetField("Portrait", fields);
            portrait.SetValue(opponent, new PortraitManager(opponent));
            portrait.SetValue(monster, new PortraitManager(monster));
            var callbacks = (List<Action>)typeof(scr_UpdateHandler).GetField("eventCallbacks", fields).GetValue(update);
            var create = typeof(EraDuelEvents).GetMethod("CreateDuelEvent", BindingFlags.NonPublic | BindingFlags.Static);
            var flush = typeof(EventInstance).GetMethod("FlushCollectLogsWithExperience", fields);
            EventInstance Duel(EraDuelRoster roster) => (EventInstance)create.Invoke(null,
                new object[] { source, "EraDuel_79884_squat", roster });
            KojoCollector Line(Character_Trainable speaker) => new KojoCollector
            {
                selfRef = speaker.RefID, doerRef = speaker.RefID,
                collect = new MessageCollect_KojoEntry(speaker.RefID) { message = "Reaction", selfPortraitTag = { "eraduel" } }
            };
            void Check(EventInstance ev, bool automatic)
            {
                received.Clear();
                var messages = new MessageCollect();
                messages.AddKojo(Line(opponent));
                messages.AddKojoAfter(Line(monster));
                var milestone = Line(opponent);
                milestone.Visibility = VisibilityLevel.Global;
                messages.AddMessage_After(milestone);
                flush.Invoke(ev, new object[] { messages, source, null });
                foreach (var callback in callbacks) callback();
                callbacks.Clear();
                Assert.AreEqual(3, received.Count);
                int offset = 0;
                foreach (var speaker in new[] { opponent, monster, opponent })
                {
                    var log = received[offset++];
                    Assert.AreSame(speaker.PortraitManager, log.Display.PortraitRef);
                    Assert.IsTrue(log.DisplaPortrait && log.WaitForPortrait);
                    Assert.AreEqual(automatic, log.autoAnimate, "Unrelated lines suppress the portrait by default");
                }
            }

            Check(Duel(seats), false);
            var other = new EraDuelRoster();
            other.BindDuelist(0, source.RefID);
            other.BindDuelist(1, 0);
            Check(Duel(other), false);
            other.BindDuelist(1, opponent.RefID);
            Check(Duel(other), true);
            Check(new EventInstance(source, "", "", immediateInit: false) { displayOverride = true }, true);
        }
        finally
        {
            campaign.Observer_MessageLogs -= Observe;
            campaign.Logs.RemoveRange(start, campaign.Logs.Count - start);
            scr_UpdateHandler.current = priorUpdate;
            scr_System_Time.current = priorTime;
        }
    }

    public static void Run()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var previousCampaign = scr_System_CampaignManager.current;
        var previousControl = scr_System_CentralControl.current;
        var host = new GameObject("Duel roster checks");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
            Character_Trainable Create(int id, Humanoid_GenderAppearance appearance)
            {
                var actor = ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.Appearance = appearance;
                return actor;
            }

            var first = Create(0, Humanoid_GenderAppearance.Male);
            var second = Create(42, Humanoid_GenderAppearance.Female);
            var definitions = new[]
            {
                new CardsDB.CardInfo { id = 39774, eraLinks = new[] { 1880 } },
                new CardsDB.CardInfo { id = 39776, eraLinks = new[] { 1884 } },
                new CardsDB.CardInfo { id = 59775, eraLinks = new[] { 1880, 1884 } },
                new CardsDB.CardInfo { id = 159773, eraLinks = new[] { 1880, 1881, 1888 } },
                new CardsDB.CardInfo { id = 39650 }
            };
            var roster = new EraDuelRoster();
            roster.Configure(definitions);
            Assert.IsNull(roster.ResolveDuelist(0));
            Assert.IsNull(roster.Resolve(39650));
            Assert.IsTrue(roster.IsFemale(39650, true));
            Assert.IsFalse(roster.IsFemale(39650, false));
            Assert.AreEqual(3, roster.Count(159773));
            Assert.Throws<ArgumentOutOfRangeException>(() => roster.Bind(39650, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => roster.BindDuelist(2, 42));
            roster.Bind(39774, 0);
            roster.Bind(59775, 42, 1);
            roster.Bind(39650, 42);
            roster.BindDuelist(0, 0);
            roster.BindDuelist(1, 42);

            var saved = JsonConvert.SerializeObject(roster);
            // Resume two seat bodies and a separate physical card representing the player.
            var seats = JsonConvert.DeserializeObject<EraDuelRoster>(saved);
            var playerBody = Create(503, first.Appearance);
            var opponentBody = Create(504, second.Appearance);
            var playerCard = Create(505, first.Appearance);
            playerBody.isTemporaryActor = opponentBody.isTemporaryActor = playerCard.isTemporaryActor = true;
            typeof(EraDuelRoster).GetField("bodies", fields).SetValue(seats,
                new Dictionary<int, int> { [-1] = 503, [-2] = 504, [1] = 505 });
            typeof(EraDuelRoster).GetField("owned", fields).SetValue(seats, new HashSet<int> { 503, 504, 505 });
            seats = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(seats));
            seats.Configure(definitions);
            var seatBody = typeof(EraDuelRoster).GetMethod("DuelistBody", fields);
            var identity = typeof(Character_Trainable).GetField("DuelIdentity", fields);
            Assert.AreSame(playerBody, seatBody.Invoke(seats, new object[] { 0 }));
            Assert.AreSame(opponentBody, seatBody.Invoke(seats, new object[] { 1 }));
            CheckDuelKojo(host, seats, second, opponentBody, playerCard);
            Assert.AreSame(playerCard, typeof(EraDuelRoster).GetMethod("PhysicalActor", fields)
                .Invoke(seats, new object[] { 1, first }));
            Assert.AreSame(first, identity.GetValue(playerBody));
            Assert.AreSame(first, identity.GetValue(playerCard));
            Assert.AreSame(second, identity.GetValue(opponentBody));
            var skills = typeof(Character_Trainable).GetField("_Skills", fields);
            skills.SetValue(first, new SkillManager());
            skills.SetValue(second, new SkillManager());
            Assert.AreSame(first.Skills, playerBody.Skills);
            Assert.AreSame(second.Skills, opponentBody.Skills);
            Assert.AreSame(playerBody, typeof(EraDuelRoster).GetMethod("UnnumberedActor", fields)
                .Invoke(seats, new object[] { -1, first }));
            foreach (var participant in new[] { first, second, opponentBody, playerBody })
            {
                participant.Relationships = new RelationshipManager();
                participant.Relationships.ReEstablishParent(participant);
            }
            var relation = new Character_Relationship { Manager = second.Relationships };
            typeof(Character_Relationship).GetField("targetRefID", fields).SetValue(relation, 0);
            typeof(RelationshipManager).GetField("relationships", fields).SetValue(second.Relationships,
                new Dictionary<int, Character_Relationship> { [0] = relation });
            typeof(RelationshipManager).GetField("_currentAttitude", fields).SetValue(opponentBody.Relationships, new Character_Attitude());
            var log = new ExperienceLog();
            opponentBody.Relationships.IncreaseRelationshipWith(playerBody.RefID, RelationshipScoreType.Goodwill,
                1f, log, ignoreOwnerStatus: true, towardActivator: true);
            Assert.AreEqual(0.5f, relation.Goodwill_Base);
            var scores = (SortedDictionary<int, SortedDictionary<int, Dictionary<RelationshipScoreType, double>>>)
                typeof(ExperienceLog).GetField("RelationLog", fields).GetValue(log);
            Assert.AreEqual(0.5d, scores[42][0][RelationshipScoreType.Goodwill]);
            var self = new Character_Relationship { Manager = first.Relationships };
            typeof(Character_Relationship).GetField("targetRefID", fields).SetValue(self, 0);
            typeof(RelationshipManager).GetField("relationships", fields).SetValue(first.Relationships,
                new Dictionary<int, Character_Relationship> { [0] = self });
            playerBody.Relationships.IncreaseRelationshipWith(playerCard.RefID, RelationshipScoreType.Goodwill,
                1f, log, ignoreOwnerStatus: true);
            Assert.AreEqual(0f, self.Goodwill_Base, "Two bodies for one player must not award self goodwill");
            Assert.IsFalse(PermissionConsequences.Apply(playerBody, playerCard,
                new[] { "experience" }, 1f, null, log));
            Assert.AreEqual(1, scores.Count);
            var retired = new List<int>();
            seats.Release(body => retired.Add(body.RefID));
            CollectionAssert.AreEquivalent(new[] { 503, 504, 505 }, retired);
            Assert.AreEqual(0.5f, second.Relationships.FindRelationshipWith(first).Goodwill_Base);
            var priorSerializer = scr_System_Serializer.current;
            try
            {
                scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
                scr_System_Serializer.current.MasterList = new MasterList();
                CheckArousal(roster, second, Create(501, Humanoid_GenderAppearance.Female),
                    Create(502, Humanoid_GenderAppearance.Female));
            }
            finally { scr_System_Serializer.current = priorSerializer; }
            var loaded = JsonConvert.DeserializeObject<EraDuelRoster>(saved);
            loaded.Configure(definitions);
            Assert.AreSame(first, loaded.ResolveDuelist(0));
            Assert.AreSame(second, loaded.ResolveDuelist(1));
            Assert.AreSame(first, loaded.Resolve(59775));
            Assert.AreSame(first, loaded.Resolve(159773));
            Assert.AreSame(second, loaded.Resolve(39776));
            Assert.AreSame(second, loaded.Resolve(39650));
            Assert.IsTrue(loaded.IsFemale(59775, false, 1));
            var snapshot = loaded.SnapshotGenders();
            Assert.IsFalse(snapshot[59775]);
            loaded.Bind(39774, -1);
            Assert.IsNull(loaded.Resolve(59775));
            Assert.IsTrue(loaded.SnapshotGenders()[59775]);
            Assert.IsFalse(snapshot[59775]);
            loaded.Bind(39776, 999);
            Assert.IsNull(loaded.Resolve(59775, 1));
            Assert.IsFalse(loaded.SnapshotGenders().ContainsKey(59775));
            Assert.AreSame(second, loaded.Resolve(39650));

            var temporary = Create(43, Humanoid_GenderAppearance.Female);
            temporary.isTemporaryActor = true;
            var deck = new[] {
                new CardsDB.CardInfo { id = 39774, type = "Effect Monster", eraLinks = new[] { 1880 } },
                new CardsDB.CardInfo { id = 59775, type = "Fusion Monster", eraLinks = new[] { 1880, 1884 } },
                new CardsDB.CardInfo { id = 39650, type = "Effect Monster", eraGender = "Male" },
                new CardsDB.CardInfo { id = 39771, type = "Ritual Monster" }
            };
            loaded.Configure(deck);
            int generated = 0;
            loaded.Prepare(deck, key => key == 1884 ? first : null, (key, card) => {
                Assert.AreEqual(1880, key);
                generated++;
                return temporary;
            });
            Assert.AreEqual(1, generated);
            var campaignSave = new scr_System_CampaignManager_Serializable {
                ActiveDuel = new EraDuelSave { roster = loaded }
            };
            var restored = JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(
                JsonConvert.SerializeObject(campaignSave)).ActiveDuel.roster;
            restored.Configure(deck);
            Assert.IsTrue(restored.Owns(43));
            Assert.IsFalse(restored.Owns(0));
            Assert.IsFalse(restored.Owns(42));
            Assert.AreSame(temporary, restored.Resolve(39774));
            Assert.AreSame(temporary, restored.Resolve(59775));
            Assert.AreSame(first, restored.Resolve(59775, 1));
            Assert.AreSame(second, restored.Resolve(39650));
            Assert.IsNull(restored.Resolve(39771));
            var activeRoster = typeof(scr_System_CampaignManager).GetProperty("ActiveOcgRoster", fields);
            var canQuery = typeof(RelationshipManager).GetMethod("CanQueryKojo", BindingFlags.Static | BindingFlags.NonPublic);
            bool Speaks(Character_Trainable actor, bool allowPlayer = false) =>
                (bool)canQuery.Invoke(null, new object[] { actor, allowPlayer });
            activeRoster.SetValue(campaign, restored);
            Assert.IsFalse(Speaks(temporary));
            Assert.IsFalse(Speaks(temporary, true));
            Assert.IsTrue(Speaks(second));
            Assert.IsFalse(Speaks(first));
            Assert.IsTrue(Speaks(first, true));

            // No command, personality or body definition is installed. A lookup would touch missing data.
            temporary.Relationships = new RelationshipManager();
            temporary.Relationships.ReEstablishParent(temporary);
            Assert.IsNull(temporary.Relationships.GetKOJOMessage(true, null, null));
            Assert.IsNull(temporary.Relationships.GetKOJOMessage("DisruptSleep", null));
            Assert.IsNull(temporary.Relationships.GetKOJOMessage_Suffix("_Begin", null, second));
            Assert.IsNull(temporary.Relationships.GetKOJOMessage_Suffix(new KojoCollector()));
            var part = new BodyInternal_Instance();
            typeof(BodyInternal_Instance).GetField("owner", fields).SetValue(part, temporary);
            var loss = new EvaluationPackage.DelayedExpLogging(part, second.RefID, "", "", "", null, null);
            Assert.IsNull(EvaluationPackage.GetFirstExperienceKojo(loss, null, false, default, null));
            activeRoster.SetValue(campaign, seats);
            Assert.IsTrue(Speaks(opponentBody));
            Assert.IsTrue(Speaks(temporary), "Temporary actors outside the roster keep their dialogue");
            activeRoster.SetValue(campaign, null);
            var removed = new List<Character_Trainable>();
            loaded.Forget(43);
            loaded.Forget(42);
            Assert.IsFalse(loaded.Owns(43));
            Assert.IsNull(loaded.Resolve(39774));
            Assert.IsNull(loaded.Resolve(39650));
            Assert.IsNull(loaded.ResolveDuelist(1));
            restored.Release(actor => { restored.Forget(actor.RefID); removed.Add(actor); });
            restored.Release(removed.Add);
            CollectionAssert.AreEqual(new[] { temporary }, removed);
            Assert.IsNull(restored.Resolve(39774));
            Assert.AreSame(second, restored.Resolve(39650));
            Assert.AreSame(first, restored.ResolveDuelist(0));

            var tokens = new[] {
                new CardsDB.CardInfo { id = 179776, name = "Kama", type = "Token", eraGender = "Female" },
                new CardsDB.CardInfo { id = 159773, name = "Kama", type = "Token", eraLinks = new[] {1880,1881,1888} }
            };
            var practice = new EraDuelRoster();
            practice.Configure(tokens);
            practice.Bind(179776,42);
            practice.BindDuelist(0,42);
            Assert.AreSame(second,practice.Resolve(159773));
            Assert.AreEqual(3,practice.Count(159773));
            practice.IsolatePractice(source => {
                Assert.AreSame(second,source);
                return temporary;
            });
            var copy = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(practice));
            copy.Configure(tokens);
            Assert.AreSame(temporary,copy.ResolveDuelist(0));
            activeRoster.SetValue(campaign, copy);
            Assert.IsTrue(Speaks(temporary), "Legacy practice copy of a defined character");
            activeRoster.SetValue(campaign, null);
            Assert.AreSame(temporary,copy.Resolve(179776));
            Assert.AreSame(temporary,copy.Resolve(159773));
            Assert.IsFalse(copy.Owns(42));
            var load = typeof(scr_System_CampaignManager).GetMethod("LoadDuelState", fields);
            var release = typeof(scr_System_CampaignManager).GetMethod("ReleaseLegacyDuel", fields);
            var capture = typeof(scr_System_CampaignManager).GetMethod("SaveDuelState", fields);
            void LoadLegacy(scr_System_CampaignManager_Serializable input)
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,
                    "Discarded paused legacy duel during campaign load. OCG cannot resume legacy matches.");
                load.Invoke(campaign, new object[] { input });
            }
            void ReleaseLegacy() => release.Invoke(campaign, new object[] { (Action<Character_Trainable>)removed.Add });
            var legacy = new scr_System_CampaignManager_Serializable {
                ActiveDuel = new EraDuelSave { roster = copy, practice = true },
                LastPlayerDeckKey = "Custom/Keep"
            };
            removed.Clear();
            LoadLegacy(legacy);
            second.BaseID = temporary.BaseID = "practice_source";
            CollectionAssert.AreEqual(new[] {42},campaign.FindRefIDByBaseID("practice_source"));
            ReleaseLegacy();
            ReleaseLegacy();
            CollectionAssert.AreEqual(new[] { temporary }, removed);
            Assert.AreSame(second,copy.Resolve(159773));
            capture.Invoke(campaign, new object[] { legacy });
            Assert.IsNull(legacy.ActiveDuel);
            Assert.AreEqual("Custom/Keep", legacy.LastPlayerDeckKey);
            Assert.IsNull(JObject.FromObject(legacy)["ActiveDuel"]);

            // Even a damaged move journal is ignored. Only its roster owns the temporary.
            var unrelated = Create(44, Humanoid_GenderAppearance.Male);
            unrelated.isTemporaryActor = true;
            removed.Clear();
            legacy.ActiveDuel = new EraDuelSave { roster = practice,
                moves = new List<EraDuelSave.Move> { new EraDuelSave.Move(EraDuelSave.Kind.Invalid) } };
            LoadLegacy(JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(
                JsonConvert.SerializeObject(legacy)));
            ReleaseLegacy();
            CollectionAssert.AreEqual(new[] { temporary }, removed);
            Assert.IsTrue(practice.Owns(temporary.RefID));
            Assert.AreSame(second, actors[42]);
            Assert.AreSame(unrelated, actors[44]);

            // Two owners can awaken the same template. The restored roster must
            // resolve by original seat even after either card changes controller.
            var dedicated = typeof(EraDuelActors).GetField("dedicated", BindingFlags.Static | BindingFlags.NonPublic);
            var prior = dedicated.GetValue(null);
            try
            {
                const string template = "era_duel_1880";
                dedicated.SetValue(null, new Dictionary<int, string> { [1880] = template });
                var home = Create(811, Humanoid_GenderAppearance.Female);
                var away = Create(812, Humanoid_GenderAppearance.Male);
                home.BaseID = away.BaseID = template;
                void Awaken(Character_Trainable owner, Character_Trainable spirit)
                {
                    typeof(Character_Trainable).GetField("SpiritOwnerRef", fields).SetValue(spirit, owner.RefID);
                    var data = new JObject {
                        ["spirits"] = new JArray(template),
                        ["spiritActors"] = new JObject { [template] = spirit.RefID }
                    };
                    JsonConvert.PopulateObject(data.ToString(), owner.CardCollection);
                    var roundTrip = JsonConvert.DeserializeObject<CardCollection>(JsonConvert.SerializeObject(owner.CardCollection));
                    typeof(Character_Trainable).GetField("cardCollection", fields).SetValue(owner, roundTrip);
                }
                Awaken(first, home);
                Awaken(second, away);
                var forms = new[] {
                    new CardsDB.CardInfo { id = 39774, type = "Effect Monster", eraLinks = new[] { 1880 } },
                    new CardsDB.CardInfo { id = 39775, type = "Effect Monster", eraLinks = new[] { 1880 } }
                };
                var mirrored = new EraDuelRoster();
                mirrored.Configure(forms);
                mirrored.BindDuelist(0, first.RefID);
                mirrored.BindDuelist(1, second.RefID);
                var prepare = typeof(EraDuelRoster).GetMethod("PrepareDeck", fields);
                foreach (int seat in new[] { 0, 1 })
                    CollectionAssert.AreEqual(new[] { 1880 },
                        (IEnumerable<int>)prepare.Invoke(mirrored, new object[] { forms, seat, false }));
                Assert.AreSame(home, mirrored.Resolve(39774, ownerSeat: 0));
                Assert.AreSame(away, mirrored.Resolve(39774, ownerSeat: 1));
                var resumed = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(mirrored));
                resumed.Configure(forms);
                Assert.AreSame(home, resumed.Resolve(39775, ownerSeat: 0));
                Assert.AreSame(away, resumed.Resolve(39775, ownerSeat: 1));
                CollectionAssert.AreEquivalent(new[] { home, away }, resumed.CardActors());
                resumed.Forget(away.RefID);
                Assert.IsNull(resumed.Resolve(39774, ownerSeat: 1));
                Assert.AreSame(home, resumed.Resolve(39774, ownerSeat: 0));
                resumed.Bind(39775, first.RefID);
                Assert.AreSame(first, resumed.Resolve(39774, ownerSeat: 1));
                mirrored.Release(actor => Assert.Fail("A spirit was released as a temporary actor"));
                Assert.IsNull(mirrored.Resolve(39774, ownerSeat: 0));
                Assert.IsNull(mirrored.Resolve(39774, ownerSeat: 1));
            }
            finally { dedicated.SetValue(null, prior); }
        }
        finally
        {
            scr_System_CampaignManager.current = previousCampaign;
            scr_System_CentralControl.current = previousControl;
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    [Test]
    public void EraLinksInheritCharacterBaseWithoutRepeatingEraCharacter()
    {
        var cards = new[]
        {
            new CardsDB.CardInfo { id = 9205573, eraCharacter = "era_duel_2075", eraGender = "Female" },
            new CardsDB.CardInfo { id = 9205574, eraCharacter = "era_duel_2076", eraGender = "Female" },
            new CardsDB.CardInfo { id = 62098216, eraLinks = new[] { 2075, 2076 }, eraGender = "Female" },
            new CardsDB.CardInfo { id = 26077387, eraCharacter = "era_duel_2000", eraGender = "Female" },
            new CardsDB.CardInfo { id = 37351133, eraCharacter = "era_duel_2001", eraGender = "Female" },
            new CardsDB.CardInfo { id = 76072561, eraLinks = new[] { 2000, 2001 }, eraGender = "Female" },
            new CardsDB.CardInfo { id = 69680031, eraCharacter = "era_duel_1881", eraGender = "Female" },
            new CardsDB.CardInfo { id = 62849088, eraSourceLinks = new[] { 1881 }, eraGender = "Female" },
            new CardsDB.CardInfo { id = 72270339, eraCharacter = "era_duel_1920", eraGender = "Female" },
            new CardsDB.CardInfo { id = 59655, eraLinks = new[] { 1920 }, eraGender = "Female" }
        };
        EraDuelActors.Configure(cards);
        var roster = new EraDuelRoster();
        roster.Configure(cards);

        Assert.AreEqual(2, roster.Count(62098216));
        Assert.AreEqual("era_duel_2075", EraDuelActors.Character(2075));
        Assert.AreEqual("era_duel_2076", EraDuelActors.Character(2076));
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_2075"), 62098216);
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_2076"), 62098216);

        Assert.AreEqual(2, roster.Count(76072561));
        Assert.AreEqual("era_duel_2000", EraDuelActors.Character(2000));
        Assert.AreEqual("era_duel_2001", EraDuelActors.Character(2001));
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_2000"), 76072561);
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_2001"), 76072561);

        Assert.AreEqual("era_duel_1881", EraDuelActors.Character(EraDuelActors.Identity(cards[7])));
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_1881"), 62849088);

        Assert.AreEqual("era_duel_1920", EraDuelActors.Character(EraDuelActors.Identity(cards[9])));
        CollectionAssert.Contains(EraDuelActors.CardsOf("era_duel_1920"), 59655);

        string root = System.IO.Directory.GetParent(Application.dataPath).FullName;
        MistEra.Duels.Ocg.OcgLibrary.InitializeDefault(System.IO.Path.Combine(root, "Data"));
        string ocgDir = System.IO.Path.Combine(root, "Mods", "OcgScripts", "Cards", "OCG");
        string eraDir = System.IO.Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(ocgDir, "Dogmatika.json")));
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(ocgDir, "Swordsoul.json")));
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(ocgDir, "EvilTwin.json")));
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(ocgDir, "SkyStriker.json")));
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(ocgDir, "WhiteForestAzamina.json")));
        MistEra.Duels.Ocg.OcgLibrary.AddCatalogCards(MistEra.Duels.Ocg.OcgEraCards.ReadCatalogJson(System.IO.Path.Combine(eraDir, "EraGoblin.json")));
        var baseIds = MistEra.Duels.Ocg.OcgLibrary.AllCharacterBaseIds();
        Assert.AreEqual("era_duel_1881", baseIds[62849088], "Iris Swordsoul inherits Fleurdelis baseID from eraSourceLinks");
        Assert.AreEqual("era_duel_2075", baseIds[62098216], "Evil★Twins Ki-sikil & Lil-la inherits Ki-sikil baseID from eraLinks");
        Assert.AreEqual("era_duel_2000", baseIds[76072561], "Sky Striker Ace = Zero inherits Raye baseID from eraLinks");
        Assert.AreEqual("era_duel_1920", baseIds[59655], "Diabell's Goblin Bikers defaults to Diabellstar baseID from eraLinks");
    }
}
