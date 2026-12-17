using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEngine;

// Automated tests for the MistERA Original rework of 99655 (Welcome Labrynth Hole) + generated Normal Trap 199655
// (Labrynth Onahole) on ygopro-core, plus the MistEraOriginal tag in FieldRegistry / DuelDecks.
public static class OcgLabrynthHoleChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int TargetCount;
        public int FirstTarget;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string data = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(data, "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGeneric.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 80)
    {
        Init();
        string name = "ocglabrynthholechecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(2000 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name);
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            int promptIndex = 0;
            for (int step = 0; step < maxSteps; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                bool stopped = false;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out int player, vals);
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            TargetCount = vals.Count > 2 ? vals[2] : 0,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        var reply = decide(prompt, promptIndex++);
                        if (!reply.HasValue) { stopped = true; break; }
                        duel.Respond(reply.Value);
                    }
                    o += len;
                }
                if (stopped || duel.Ended) break;
            }
            board.Read(duel, true);
        }
        OcgLibrary.RemoveVirtualScript(name);
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        return (board, hits);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++)
            if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindChain(OcgPrompt p, uint code) => FindAct(p, code);

    static int FindCard(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Cards.Count; i++)
            if (p.Cards[i].Card.Code == code) return i;
        return -1;
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    [Test]
    public static void WelcomeHole_SetsGeneratedTrap_DrainsDestroysBurns_TriggersLabrynthAndSexEvents()
    {
        // Setup:
        // P0 controls Lovely Labrynth (2347656, Fiend, Female) + Set 99655 (Welcome Labrynth Hole).
        // P0 Deck has Lady Labrynth (81497285, 2900 DEF, Female).
        // P1 controls Dark Magician (46986414, 2500 ATK) + 1 card in hand (for Lovely's pop trigger).
        const string lua = @"
EraGenderTable = { [2347656] = 1, [81497285] = 1, [46986414] = 2 }
Debug.SetAIName('LabrynthHoleTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(2347656,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99655,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(81497285,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_HAND,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";

        bool activated99655 = false, activatedHole = false, lovelyTriggered = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated99655)
                {
                    int i = FindAct(p, 99655);
                    Assert.GreaterOrEqual(i, 0, "99655 should be activatable");
                    activated99655 = true;
                    return p.Activate(i);
                }
                if (!activatedHole)
                {
                    // Generated 199655 stores Lady Labrynth's code (81497285) via EFFECT_CHANGE_CODE,
                    // so match either 199655 or 81497285 in SZone.
                    int i = FindAct(p, 199655);
                    if (i < 0) i = FindAct(p, 81497285);
                    Assert.GreaterOrEqual(i, 0, "Generated 199655 should be activatable the same turn while controlling Fiend Lovely");
                    activatedHole = true;
                    return p.Activate(i);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int lovely = FindChain(p, 2347656);
                if (lovely >= 0)
                {
                    lovelyTriggered = true;
                    return p.Chain(lovely);
                }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int lady = FindCard(p, 81497285);
                return p.Select(new[] { lady >= 0 ? lady : 0 });
            }
            if (p.Kind == OcgPromptKind.SelectPlace)
            {
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                return p.Place(new[] { places[0] });
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(0);
            if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
            {
                if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 2347656) lovelyTriggered = true;
                return p.Yes();
            }
            return p.Pass();
        });

        Assert.IsTrue(activated99655, "99655 activated");
        Assert.IsTrue(activatedHole, "Generated 199655 activated same turn");
        Assert.IsTrue(lovelyTriggered, "Lovely Labrynth triggered natively off generated Normal Trap 199655 destroying opp monster");

        // Opponent took 2500 burn damage from Dark Magician (2500 ATK - 2900 DEF = 0 -> destroy & burn 2500)
        Assert.AreEqual(5500, board.Players[1].LP, "Opponent should take 2500 burn damage");
        // Dark Magician destroyed and Lovely popped opponent's hand card -> opp has 0 monsters, 0 hand
        Assert.IsNull(board.Players[1].MZone[0], "Dark Magician destroyed");
        Assert.AreEqual(0, board.Players[1].Hand.Count, "Lovely popped opponent's hand card");
        // Lady Labrynth sent to GY by 99655, and generated 199655 vanished cleanly (not in GY/Removed/SZone)
        bool ladyInGy = false, holeFoundAnywhere = false;
        foreach (var c in board.Players[0].Grave)
        {
            if (c.Code == 81497285) ladyInGy = true;
            if (c.Code == 199655) holeFoundAnywhere = true;
        }
        foreach (var c in board.Players[0].Removed)
            if (c.Code == 199655) holeFoundAnywhere = true;
        foreach (var c in board.Players[0].SZone)
            if (c != null && c.Code == 199655) holeFoundAnywhere = true;
        Assert.IsTrue(ladyInGy, "Lady Labrynth sent to GY");
        Assert.IsFalse(holeFoundAnywhere, "Generated 199655 vanished cleanly after resolving");

        // Both sex event StageNotify hits fired with correct actors
        Assert.IsTrue(HasHit(hits, "duel:99655:place_hole", out var placeHit), "place_hole StageNotify fired");
        Assert.AreEqual(81497285, placeHit.FirstTarget, "place_hole receiver is Lady Labrynth");
        Assert.IsTrue(HasHit(hits, "duel:99655:drain", out var drainHit), "drain StageNotify fired");
        Assert.AreEqual(46986414, drainHit.Doer, "drain doer is targeted opponent monster");
        Assert.AreEqual(81497285, drainHit.FirstTarget, "drain receiver is stored Lady Labrynth");
    }

    [Test]
    public static void WelcomeHole_MistEraOriginalTag_And_NonDeckable199655()
    {
        var catalog = DuelCatalog.Current;
        var card99655 = catalog.AllCards.FirstOrDefault(c => c.id == 99655);
        var card199655 = catalog.AllCards.FirstOrDefault(c => c.id == 199655);
        Assert.IsNotNull(card99655, "99655 exists in catalog");
        Assert.IsNotNull(card199655, "199655 exists in catalog");
        Assert.AreEqual("Normal", card99655.race, "99655 is a Normal Trap");
        Assert.AreEqual("Normal", card199655.race, "199655 is a Normal Trap");
        CollectionAssert.Contains(card99655.tags, "Labrynth");
        CollectionAssert.Contains(card99655.tags, "Welcome Labrynth");
        CollectionAssert.Contains(card99655.tags, "E.R.A");
        CollectionAssert.Contains(card99655.tags, "MistEraOriginal");
        CollectionAssert.Contains(card199655.tags, "MistEraOriginal");
        CollectionAssert.Contains(card99655.generatedCards, 199655);

        Assert.IsTrue(DuelDecks.Deckable(card99655), "99655 is deckable");
        Assert.IsFalse(DuelDecks.Deckable(card199655), "199655 generated Trap is non-deckable");

        // FieldRegistry exposes MistEraOriginal as a filterable tag
        Assert.IsTrue(catalog.Fields.Matches(99655, "MistEraOriginal", FieldMode.Member), "99655 matches MistEraOriginal");
        Assert.IsTrue(catalog.Fields.Matches(199655, "MistEraOriginal", FieldMode.Member), "199655 matches MistEraOriginal");
    }
}
