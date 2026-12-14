using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class CardDefinitionTests
{
    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(Application.dataPath, "Scripts", file));

    [Test]
    public void CardFieldRegistryAndCustomEffects()
    {
        // The first card queries references made by later cards, including nested choices.
        const string json = @"{'data':[
          {'id':1,'name':'Reader','type':'Effect Monster','abilities':[
            {'id':'search','from':'Monster','steps':[
              {'$type':'Move','use':'Choose','to':'Hand','choice':{'zone':'Deck',
                'filter':{'referencesTag':'Moonlight','spellTrap':true}}}]}],
           'effects':[
            {'$type':'MoveCards','id':'mentions','from':'Deck','to':'Hand','filter':{'referencesCard':2,'spellTrap':true}},
            {'$type':'MoveCards','id':'related','from':'Deck','to':'Hand','filter':{'relatedTag':'Moonlight','spellTrap':true}},
            {'$type':'MoveCards','id':'members','from':'Deck','to':'Hand','filter':{'tag':'Moonlight'}},
            {'$type':'MoveCards','id':'internal','from':'Deck','to':'Hand','filter':{'tag':'Internal'}}]},
          {'id':2,'name':'Moon','type':'Spell Card','tags':['Moonlight','Internal','Unused'],'hiddenTags':['Internal']},
          {'id':3,'name':'Finder','type':'Spell Card','abilities':[
            {'id':'find','from':'Hand','play':true,'steps':[
              {'$type':'Move','use':'Choose','to':'Hand','choice':{'zone':'Deck',
                'filter':{'anyTag':['Moonlight','Absent'],'cardId':2}}}]}]},
          {'id':4,'name':'Exception','type':'Trap Card','effects':[
            {'$type':'MoveCards','id':'except','from':'Deck','to':'Hand','filter':{'withoutTag':'Moonlight'}}]},
          {'id':5,'name':'Declared','type':'Spell Card','references':{'tags':['Moonlight'],'cards':[2],'exclusions':['Absent']}},
          {'id':6,'name':'Flavor','type':'Spell Card','desc':'Moonlight and Moon'},
          {'id':7,'name':'Empty','type':'Effect Monster','abilities':[
            {'id':'draw','from':'Monster','absent':{'zone':'Monster','filter':{'tag':'Moonlight'}},
             'steps':[{'$type':'Draw','count':1}]}]}
        ]}";
        var original = CardsDB.LoadJson(json);
        foreach (var db in new[] { original, CardsDB.LoadJson(original.ToJson()) })
        {
            var fields = db.Fields;
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "#2", "Absent" }, fields.Keys);
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "#2" }, fields.Members(2));
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "Absent", "#2" }, fields.References(3));
            CollectionAssert.AreEqual(new[] { "Moonlight" }, fields.Exclusions(4));
            Assert.IsFalse(fields.Matches(4, "Moonlight", FieldMode.Reference));
            Assert.IsTrue(fields.Matches(7, "Moonlight", FieldMode.Exclusion));
            Assert.IsFalse(fields.Matches(7, "Moonlight", FieldMode.Reference));
            Assert.IsTrue(fields.Matches(5, "Absent", FieldMode.Exclusion));
            Assert.IsTrue(fields.Diagnostics.Any(message => message.Contains("Absent")));
            Assert.IsTrue(fields.Related(2, 3));
            Assert.IsFalse(fields.Related(2, 6));
            var reader = db.GetDefinition(1);
            CollectionAssert.AreEquivalent(new[] { 3, 5 }, ((ZoneAction)reader.abilities[0].steps[0]).choice.CandidateIds);
            CollectionAssert.AreEquivalent(new[] { 3, 5 }, reader.effects[0].CandidateIds);
            CollectionAssert.AreEquivalent(new[] { 2, 3, 4, 5 }, reader.effects[1].CandidateIds);
            CollectionAssert.AreEqual(new[] { 2 }, reader.effects[2].CandidateIds);
            CollectionAssert.AreEqual(new[] { 2 }, reader.effects[3].CandidateIds);
            var board = new CardPosition(db);
            int source = board.Add(1, CardZone.Monster);
            int member = board.Add(2, CardZone.Deck);
            int reference = board.Add(3, CardZone.Deck);
            Assert.IsFalse(reader.effects[0].TryApply(board, source, new[] { member }));
            Assert.IsTrue(reader.effects[0].TryApply(board, source, new[] { reference }));
            Assert.AreEqual(CardZone.Hand, board.Zone(reference));
            var duel = new DuelState(db);
            int searcher = duel.Add(1, 0, CardZone.Monster);
            int moon = duel.Add(2, 0, CardZone.Deck);
            int finder = duel.Add(3, 0, CardZone.Deck);
            duel.Add(4, 0, CardZone.Deck);
            Assert.IsTrue(duel.TryActivate(0, searcher, 0));
            Assert.IsFalse(duel.ResolveTop());
            var choices = new List<int>();
            duel.CollectChoices(0, choices);
            CollectionAssert.AreEqual(new[] { finder }, choices);
            Assert.IsFalse(duel.ResolveTop(moon));
            Assert.IsTrue(duel.ResolveTop(finder));
            Assert.AreEqual(CardZone.Hand, duel.Zone(finder));
        }
        foreach (string invalid in new[] {
            json.Replace("'referencesTag':'Moonlight'", "'referencesTag':''"),
            json.Replace("'relatedTag':'Moonlight'", "'relatedTag':' '"),
            json.Replace("'referencesCard':2", "'referencesCard':0"),
            json.Replace("'cards':[2]", "'cards':[0]"),
            json.Replace("'tags':['Moonlight']", "'tags':['']")
        })
        {
            Assert.AreNotEqual(json, invalid);
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid));
        }
    }

    [Test]
    public void CardFieldCatalogRelationships()
    {
        const int aluber = 62962630, fusion = 44362883;
        var catalog = DuelCatalog.Current;
        var fields = catalog.Fields;
        var deck = catalog.FromYdk(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "SkyStriker.ydk")));
        CollectionAssert.AreEquivalent(fields.References(64756282), CardsDB.LoadJson(deck.ToJson()).Fields.References(64756282));
        Assert.IsTrue(fields.Matches(aluber, "Despia", FieldMode.Member));
        Assert.IsTrue(fields.Matches(aluber, "Branded", FieldMode.Reference));
        Assert.IsFalse(fields.Matches(aluber, "Branded", FieldMode.Member));
        Assert.IsTrue(fields.Matches(fusion, "Branded", FieldMode.Member));
        Assert.IsTrue(fields.Matches(aluber, "Branded", FieldMode.Related));
        Assert.IsTrue(fields.Related(aluber, fusion));
    }

    [Test]
    public void CardCatalogRoundTripAndTargetSelection()
    {
        CardFieldRegistryAndCustomEffects();
        CardFieldCatalogRelationships();
        DuelResponseChecks.Run();
        DuelMaterialChecks.Run();
        DuelStateChecks.Run();
        OCGStapleChecks.Run();
        OCGSynchroChecks.Run();
        ElfnoteChecks.Run();
        ArchetypeDeckChecks.Run();
        EraCatalogChecks.Run();
        DuelNameChecks.Run();
        DuelDeckChecks.Run();
        EraPracticeChecks.Run();
        EraRosterChecks.Run();
        EraActorChecks.Run();
        EraSaveChecks.Run();
        EraDuelChecks.Run();
        EraDogmarraChecks.Run();
        EraMachineChecks.Run();
        var eraEvents = new EraEventChecks();
        eraEvents.UnboundInteractionDoesNotStartOrSignalCompletion();
        eraEvents.RemotePairIsScopedToActiveDuelRequest();
        eraEvents.EventHasOneValidatedRequestAndBothOutcomePaths();
        var tournament = DuelCatalog.Current;
        var ocg = tournament.FromYdk(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "SkyStriker.ydk")));
        OCGDeckChecks.Run(tournament, ocg);
        OCGSpellChecks.Run(ocg);
        OCGTacticsChecks.Run(ocg);
        SkyStrikerChecks.Run(ocg);
        DamageStepChecks.Run(ocg);
        WitchcrafterEffectChecks.Run(ocg);
        DracotailEffectChecks.Run(ocg);
        MalissEffectChecks.Run(ocg);
        ForestEffectChecks.Run(ocg);
        BrandedEffectChecks.Run(ocg);
        var live = CardsDB.LoadJson(Read("LiveTwin.json"));
        DuelEquipmentChecks.Run(live);
        DuelWatchChecks.Run(live);
        LiveTwinChecks.Run(CardsDB.LoadJson(live.ToJson()));
        DeckAnalysisChecks.Run(live);
        ComboDiscoveryChecks.Run(live);
        var legacy = CardsDB.LoadJson(Read("cardsData.json"));
        Assert.AreEqual(23, legacy.data.Count);
        Assert.AreEqual("Albion the Branded Dragon", legacy.GetDefinition(87746184).name);
        var copy = CardsDB.LoadJson(legacy.ToJson());
        foreach (var card in legacy.data)
        {
            var other = copy.GetDefinition(card.id);
            Assert.AreEqual(card.desc, other.desc);
            Assert.IsEmpty(other.effects);
            Assert.IsTrue(JToken.DeepEquals(card.card_sets, other.card_sets));
            if (card.type == "Spell Card") Assert.AreEqual(CardAttribute.None, other.attribute);
        }

        string example = Read("CardExamples.json");
        var first = CardsDB.LoadJson(example);
        string saved = first.ToJson();
        StringAssert.DoesNotContain("Assembly-CSharp", saved);
        StringAssert.DoesNotContain("CandidateIds", saved);
        var db = CardsDB.LoadJson(saved);
        var effects = db.GetDefinition(900001).effects;
        Assert.IsInstanceOf<MoveCards>(effects[0]);
        Assert.IsInstanceOf<MoveSelf>(effects[1]);
        CollectionAssert.AreEqual(new[] { 900002 }, effects[0].CandidateIds);
        CollectionAssert.AreEqual(new[] { 900001 }, effects[1].CandidateIds);
        var position = new CardPosition(db);
        int source = position.Add(900001, CardZone.Graveyard);
        int twin = position.Add(900001, CardZone.Graveyard);
        int target = position.Add(900002, CardZone.Deck);
        int otherCopy = position.Add(900002, CardZone.Hand);
        int unrelated = position.Add(900003, CardZone.Deck);
        Assert.IsFalse(first.GetDefinition(900001).effects[0].CanSelect(position, source, target));
        var slots = new List<int> { -1 };
        effects[0].CollectTargets(position, source, slots);
        CollectionAssert.AreEqual(new[] { target }, slots);
        Assert.IsFalse(effects[0].CanSelect(position, otherCopy, target));
        Assert.IsFalse(effects[0].TryApply(position, source, new[] { unrelated }));
        Assert.IsTrue(effects[0].TryApply(position, source, slots));
        Assert.AreEqual(CardZone.Hand, position.Zone(target));
        Assert.IsFalse(effects[0].TryApply(position, source, slots));
        Assert.IsFalse(effects[1].TryApply(position, source, new[] { twin }));
        Assert.IsTrue(effects[1].TryApply(position, source, new[] { source }));
        Assert.AreEqual(CardZone.Graveyard, position.Zone(twin));
        Assert.AreEqual(CardZone.Hand, position.Zone(source));

        var pairJson = JObject.Parse(example);
        pairJson["data"][0]["effects"][0]["count"] = 2;
        var pairs = CardsDB.LoadJson(pairJson.ToString());
        var pair = pairs.GetDefinition(900001).effects[0];
        var state = new CardPosition(pairs);
        int origin = state.Add(900001, CardZone.Monster);
        int a = state.Add(900002, CardZone.Deck);
        int b = state.Add(900002, CardZone.Deck);
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, -1 }));
        Assert.AreEqual(CardZone.Deck, state.Zone(a));
        Assert.IsTrue(pair.TryApply(state, origin, new[] { a, b }));
        Assert.AreEqual(CardZone.Hand, state.Zone(a));
        Assert.AreEqual(CardZone.Hand, state.Zone(b));

        foreach (string invalid in new[] {
            example.Replace("MoveSelf", "UnknownEffect"),
            example.Replace("MoveCards", "System.IO.FileInfo, mscorlib"),
            example.Replace("MoveSelf", "MoveSelf, Assembly-CSharp"),
            example.Replace("900003", "900002"),
            example.Replace("900003", "900003.25"),
            example.Replace("\"gather\"", "123"),
            example.Replace("\"filter\":", "\"count\": 1.5, \"filter\":"),
            example.Replace("\"filter\":", "\"count\": null, \"filter\":"),
            example.Replace("\"filter\":", "\"excludeSelf\": 1, \"filter\":"),
            example.Replace("\"maxLevel\": 3", "\"cardId\": 900002.1"),
            example.Replace("return", "gather"),
            example.Replace("maxLevel", "unknownField"),
            example.Replace("maxLevel", "cardId"),
            example.Replace("Graveyard", "NoZone"),
            example.Replace("Graveyard", "Attached"),
            example.Replace("Graveyard", "Deck, Hand"),
            example.Replace("WIND", "WATER, FIRE"),
            example.Replace("Graveyard", "Hand"),
            example.Replace("\"maxLevel\": 3", "\"minLevel\": 4, \"maxLevel\": 3"),
            example.Replace("\"filter\":", "\"count\": 0, \"filter\":")
        })
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid), invalid);
    }
}
