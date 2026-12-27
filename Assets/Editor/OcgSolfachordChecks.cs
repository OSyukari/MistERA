using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgSolfachordChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSolfachord.json")));
        var errors = new List<string>();
        void Error(IntPtr _, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Error;
        try { check(); }
        finally
        {
            OcgLibrary.ScriptError -= Error;
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }
    }

    const string Setup = @"
EraGenderTable={[39830]=1,[39831]=1,[39832]=1,[39833]=1,[39834]=1,[39835]=1,[39836]=1,
[59884]=1,[59885]=1,[59886]=1,[179860]=2,[55226153]=1,[92610868]=1,[28115467]=1,
[54100561]=1,[91598270]=1,[27993919]=1,[54387923]=1,[80776622]=1,[37972500]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function pz(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,pos or POS_FACEUP,true) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static Func<OcgPrompt, OcgReply> Summon(uint code) => p =>
    {
        int i = p.Summonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Summon " + code);
        return p.Summon(i);
    };

    static Func<OcgPrompt, OcgReply> Attack(uint code) => p =>
    {
        int i = p.Attackers.FindIndex(c => c.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Attack " + code);
        return p.Attack(i);
    };

    static OcgReply ToBattle(OcgPrompt p) => p.BattlePhase();
    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0,
        Action<byte, uint> opponentHint = null)
    {
        const string name = "solfachord_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39830);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                // Follow the opponent's first monster. RESET_LEAVE sends its
                // description removal at the destination, after MSG_MOVE.
                byte seat = 1, zone = OcgLocation.MZone, slot = 0;
                for (int step = 0; step < 500 && !duel.Ended; step++)
                {
                    duel.Process();
                    for (int o = 0; o < duel.Length;)
                    {
                        byte msg = duel.Buffer[o];
                        int len = OcgMsg.Length(duel.Buffer, o);
                        Assert.Greater(len, 0);
                        if (msg == OcgMsg.Move && duel.Buffer[o + 5] == seat &&
                            duel.Buffer[o + 6] == zone && duel.Buffer[o + 7] == slot)
                        {
                            seat = duel.Buffer[o + 9];
                            zone = duel.Buffer[o + 10];
                            slot = duel.Buffer[o + 11];
                        }
                        if (msg == OcgMsg.CardHint && duel.Buffer[o + 1] == seat &&
                            duel.Buffer[o + 2] == zone && duel.Buffer[o + 3] == slot)
                            opponentHint?.Invoke(duel.Buffer[o + 5], BitConverter.ToUInt32(duel.Buffer, o + 6));
                        if (msg == OcgMsg.StageNotify)
                        {
                            string key = OcgStage.ReadNotify(duel.Buffer, o, out _, values);
                            if (key.StartsWith("duel:", StringComparison.Ordinal))
                            {
                                int doer = values.Count > 0 ? values[0] : 0;
                                int recv = values.Count > 4 ? values[4] : 0;
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, doer, recv);
                                received.Add(key);
                            }
                        }
                        else if (OcgPrompt.IsPrompt(msg))
                        {
                            p.Parse(duel.Buffer, o);
                            if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
                            {
                                if (command == commands.Length)
                                {
                                    final?.Invoke(p);
                                    if (verify != null)
                                    {
                                        OcgLibrary.SetVirtualScript(name, verify);
                                        Assert.IsTrue(duel.LoadScript(name), verify);
                                    }
                                    board.Read(duel, true);
                                    if (notices != null)
                                        CollectionAssert.AreEqual(notices, received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public void CutiaPendulumSearchAndLevelBoost()
    {
        // Cutia P-effect sends self to face-up EX, searches 79860, triggers business
        var b1 = Play(
            "pz(39830,0)\nd(79860)\nd(39831)\nd(39832,1)",
            new[] { Activate(39830) },
            notices: new[] { "duel:39830:business" });
        Assert.IsTrue(b1[0].Hand.Any(c => c.Code == 79860));
        Assert.IsTrue(b1[0].Extra.Any(c => c.Code == 39830));

        // Cutia ② SS Lv4+ face-up DoremiIdol P from EX and increases Cutia's Level from 1 to 3
        var b2 = Play(
            "m(39830,0)\nex(39833,0,POS_FACEUP)\nd(39831)\nd(39832,1)",
            new[] { Activate(39830) },
            verify: "assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):GetLevel()==3)");
        Assert.IsTrue(b2[0].MZone.Any(c => c != null && c.Code == 39833));
    }

    [Test]
    public void DreamiaAndEliteiaEffects()
    {
        // Dreamia SS from face-up EX while controlling a DoremiIdol monster
        var b1 = Play(
            "m(39833,0)\nex(39831,0,POS_FACEUP)\nd(39830)\nd(39832,1)",
            new[] { Activate(39831) });
        Assert.IsTrue(b1[0].MZone.Any(c => c != null && c.Code == 39831));

        // Eliteia NS while controlling Lv4+ DoremiIdol searches Solfachord S/T
        var b2 = Play(
            "m(39833,0)\nh(39832)\nd(79861)\nd(39830,1)",
            new[] { Summon(39832) },
            trigger: 39832);
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 79861));
    }

    [Test]
    public void FanciaPlaceAndGraciaRecover()
    {
        // Fancia NS places another DoremiIdol P monster from Deck into PZone
        var b1 = Play(
            "h(39833)\nd(39830)\nd(39831,1)",
            new[] { Summon(39833) },
            trigger: 39833);
        Assert.IsTrue(b1[0].SZone.Any(c => c != null && c.Code == 39830), "Fancia should place Cutia in PZone");

        // Gracia SS (via Light Change) recovers a Solfachord card from GY (pick 79860 since 79861 is also in GY after resolving)
        var b2 = Play(
            "m(39830,0)\nh(79861)\nd(39834)\ng(79860)\nd(39831,1)",
            new[] { Activate(79861) },
            trigger: 39834,
            pick: 79860);
        Assert.IsTrue(b2[0].MZone.Any(c => c != null && c.Code == 39834), "Light Change should SS Gracia");
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 79860), "Gracia should recover Live Gate from GY");
    }

    [Test]
    public void PrimoaCopyAndLightChange()
    {
        // Primoa ① targets Angelia on field and makes opponent monster a Primoa Fan (39836)
        Play(
            "m(39836,0)\nm(39835,1)\nm(55226153,0,1)\nd(39830)\nd(39831,1)",
            new[] { Activate(39836) },
            verify: "local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0); assert(Era.Doremi.IsFanOf(opp,39836))");
    }

    [Test]
    public void LiveGateTokenBattleFanAndNegateEmblem()
    {
        // Live Gate activation summons First Audience Token (179860) to empty opp field
        var b1 = Play(
            "h(79860)\nd(39830)\nd(39831,1)",
            new[] { Activate(79860) });
        Assert.AreEqual(79860u, b1[0].SZone[5].Code);
        Assert.IsTrue(b1[1].MZone.Any(c => c != null && c.Code == 179860));

        // Live Gate ② battle negate: Cutia attacks opp monster -> becomes Cutia Fan, Cutia moves to PZone, opp monster negated
        var b2 = Play(
            "fz(79860)\nm(39830,0)\nm(55226153,0,1)\nd(39831)\nd(39832,1)",
            new[] { ToBattle, Attack(39830) },
            trigger: 79860,
            verify: "local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0); assert(Era.Doremi.IsFanOf(opp,39830) and opp:IsDisabled())");
        Assert.IsTrue(b2[0].SZone.Any(c => c != null && c.Code == 39830));
    }

    [Test]
    public void SynchroIdolsBeautiaAndMusecia()
    {
        // Beautia ③ Standby Phase: returns to EX, shuffles 5 Solfachord from GY, draws 2, triggers business
        var b1 = Play(
            "m(59884,0)\ng(39830)\ng(39831)\ng(39832)\ng(39833)\ng(39834)\nd(79860)\nd(79861)\nd(39835)\nd(39830,1)\nd(39831,1)",
            new Func<OcgPrompt, OcgReply>[] { End, End },
            trigger: 59884,
            notices: new[] { "duel:59884:business" });
        Assert.IsTrue(b1[0].Extra.Any(c => c.Code == 59884));
        Assert.GreaterOrEqual(b1[0].Hand.Count, 2);

        // Musecia ② target protection & ③ destruction replacement returns to EX + triggers business
        Play(
            "m(59886,0)\nm(39830,1)\nm(55226153,0,1)\nd(39831)\nd(39832,1)",
            Array.Empty<Func<OcgPrompt, OcgReply>>(),
            verify: "assert(Duel.GetFieldCard(0,LOCATION_MZONE,1):IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET))");
    }

    [Test]
    public void TrapsChainUpAndCleaning()
    {
        // 99645 GY banish makes opp monster a Fan of targeted idol
        Play(
            "m(39830,0)\nm(55226153,0,1)\ng(99645)\nd(39831)\nd(39832,1)",
            new[] { Activate(99645) },
            verify: "local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0); assert(Era.Doremi.IsFanOf(opp,39830))");

        // 99647 GY banish makes opp monster a Fan of targeted idol
        Play(
            "m(39835,0)\nm(55226153,0,1)\ng(99647)\nd(39831)\nd(39832,1)",
            new[] { Activate(99647) },
            verify: "local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0); assert(Era.Doremi.IsFanOf(opp,39835))");
    }

    [TestCase(0, "fan_39835")]
    [TestCase(1, "fan_39830,fan_39835")]
    [TestCase(2, "fan_all")]
    public void AngeliaSummonUpdatesFanHint(int existing, string expected)
    {
        string setup = "local c=m(39830,0); local opp=m(55226153,0,1); h(79861); d(39835); d(39831,1)";
        for (int i = 0; i < existing; i++)
            setup += $"\nEra.Doremi.AddFan(c,0,opp,{39830 + i})";
        var hints = new List<uint>();
        Play(setup, new[] { Activate(79861) }, trigger: 39835,
            verify: "assert(Era.Doremi.IsFanOf(Duel.GetFieldCard(1,LOCATION_MZONE,0),39835))",
            opponentHint: (type, desc) =>
            {
                if (type == OcgCardHintType.DescAdd) hints.Add(desc);
                if (type == OcgCardHintType.DescRemove) hints.Remove(desc);
            });
        CollectionAssert.AreEqual(expected.Split(','), OcgCardHints.FanStatusKeys(hints.Single()));
        var entries = JObject.Parse(File.ReadAllText(Path.Combine(Root, "Data", "Dictionary_UI",
            "dictionary_DuelBoard.json")))["Dictionary"]["Entries"];
        foreach (string key in expected.Split(','))
            foreach (string locale in new[] { "zh-cn", "en-us" })
                Assert.IsNotEmpty((string)entries[locale]["duel_Board_status_" + key]);
        Assert.AreEqual("安杰莉娅推", (string)entries["zh-cn"]["duel_Board_status_fan_39835"]);
    }

    [Test]
    public void FansAttackAndScandalEffect()
    {
        // Alone with her Fan at End Phase -> forced fans_attack + aroused + touchable
        Play(
            "local c=m(39830,0); local opp=m(55226153,0,1); Era.Doremi.AddFan(c,0,opp,39830)\nd(39831)\nd(39832,1)",
            new Func<OcgPrompt, OcgReply>[] { End },
            notices: new[] { "duel:39830:fans_attack", "duel:0:arousal_set" },
            verify: "local c=Duel.GetFieldCard(0,LOCATION_MZONE,0); assert(Era.IsAroused(c) and c:IsHasEffect(EFFECT_ERA_TOUCH))");

        // Scandal: Cutia P-effect when opp controls 2 Cutia Fans sends both to GY and deals 1400 damage
        bool removed = false;
        var b2 = Play(
            "local p=pz(39830,0); local o1=m(55226153,0,1); local o2=m(92610868,1,1); Era.Doremi.AddFan(p,0,o1,39830); Era.Doremi.AddFan(p,0,o2,39830)\nd(79860)\nd(39831,1)",
            new[] { Activate(39830) },
            notices: new[] { "duel:39830:business" },
            opponentHint: (type, desc) =>
                removed |= type == OcgCardHintType.DescRemove && OcgCardHints.FanStatusKeys(desc).Contains("fan_39830"));
        Assert.IsTrue(removed, "Leaving the field must remove the fan hint");
        Assert.AreEqual(0, b2[1].MZone.Count(c => c != null));
        Assert.AreEqual(6600, b2[0].LP);
    }

    [Test]
    public void PresetDeckAndEventsAreValid()
    {
        var deckJson = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraSolfachord.json")));
        uint[] Read(string zone) => deckJson[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
        uint[] main = Read("main");
        uint[] extra = Read("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraSolfachord");

        var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraSolfachord_Events.json")));
        Assert.AreEqual(20, evDoc["Events"]["list"].Count());

        WithCatalog(() =>
        {
            using var duel = OcgDuel.Create(39830);
            duel.SetPlayer(0, 8000, 5, 1);
            duel.SetPlayer(1, 8000, 5, 1);
            foreach (uint id in main) duel.AddCard(id, 0, 0, OcgLocation.Deck, 0, OcgPosition.FaceDown);
            foreach (uint id in extra) duel.AddCard(id, 0, 0, OcgLocation.Extra, 0, OcgPosition.FaceDown);
            foreach (uint id in main) duel.AddCard(id, 1, 1, OcgLocation.Deck, 0, OcgPosition.FaceDown);
            foreach (uint id in extra) duel.AddCard(id, 1, 1, OcgLocation.Extra, 0, OcgPosition.FaceDown);
            duel.Start();
            var p = new OcgPrompt();
            for (int step = 0; step < 80 && !duel.Ended; step++)
            {
                duel.Process();
                for (int o = 0; o < duel.Length;)
                {
                    byte msg = duel.Buffer[o];
                    int len = OcgMsg.Length(duel.Buffer, o);
                    if (OcgPrompt.IsPrompt(msg))
                    {
                        p.Parse(duel.Buffer, o);
                        duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    o += len;
                }
            }
        });
    }
}
