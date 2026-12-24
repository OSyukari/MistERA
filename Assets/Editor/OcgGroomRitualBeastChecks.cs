using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgGroomRitualBeastChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGStaples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGLink.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGSpells.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGroomRitualBeast.json")));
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
EraGenderTable={[59670]=1,[59671]=1,[59672]=1,[59673]=1,[59674]=1,[59675]=1,[59676]=1,[59677]=1,[59678]=1,[23623653]=1,[65193366]=1,[87118301]=1}
EraCardTable={[59670]=true,[59671]=true,[59672]=true,[59673]=true,[59674]=true,[59675]=true,[59676]=true,[59677]=true,[59678]=true,[79732]=true,[79733]=true,[79734]=true,[79735]=true,[79736]=true,[79737]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static Func<OcgPrompt, OcgReply> SetSpell(uint code) => p =>
    {
        int i = p.SSettable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "SSet " + code);
        return p.SetSpellTrap(i);
    };

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null,
        List<string> receivedOut = null, string verify = null, Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "groom_ritual_beast_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59670);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                int pickIndex = 0;
                for (int step = 0; step < 500 && !duel.Ended; step++)
                {
                    duel.Process();
                    for (int o = 0; o < duel.Length;)
                    {
                        byte msg = duel.Buffer[o];
                        int len = OcgMsg.Length(duel.Buffer, o);
                        Assert.Greater(len, 0);
                        if (msg == OcgMsg.StageNotify)
                        {
                            string key = OcgStage.ReadNotify(duel.Buffer, o, out int seat, values);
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
                                    receivedOut?.AddRange(received);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else if (command > 0 && triggers != null && p.Activatable.Exists(a => Array.IndexOf(triggers, a.Card.Code) >= 0))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => Array.IndexOf(triggers, a.Card.Code) >= 0)));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond((trigger != 0 || triggers != null) ? p.Yes() : (yes ? p.Yes() : p.No()));
                            else if (p.Kind == OcgPromptKind.YesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
                            else if (p.Kind == OcgPromptKind.SelectCard && picks != null && pickIndex < picks.Length)
                            {
                                int need = Math.Max(1, p.Min);
                                var chosen = new List<int>();
                                int scan = pickIndex;
                                while (chosen.Count < need && scan < picks.Length)
                                {
                                    uint want = picks[scan];
                                    int idx = -1;
                                    for (int ci = 0; ci < p.Cards.Count; ci++)
                                    {
                                        if (p.Cards[ci].Card.Code == want && !chosen.Contains(ci)) { idx = ci; break; }
                                    }
                                    if (idx >= 0) { chosen.Add(idx); scan++; }
                                    else break;
                                }
                                if (chosen.Count == need) { pickIndex = scan; duel.Respond(p.Select(chosen.ToArray())); }
                                else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, new List<uint>()));
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Min <= 1 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, new List<uint>()));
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
    public void LaraBanishesToSetAndFlipBanishesWithLoveNestOverlay()
    {
        // 59670 ① banishes self from hand to Set 59671 face-down; 79733 ② flips face-down 59670 -> ③ banishes opp card + overlays into 59674 with 2 materials.
        var b = Play("h(59670) d(59671) f(79733) m(59670,0,0,POS_FACEDOWN_DEFENSE) ex(59674) m(87118301,0,1)",
            new[] { Activate(59670), Activate(79733) },
            trigger: 59670,
            picks: new uint[] { 59671, 59670, 87118301, 59674 },
            notices: new[] { "duel:59670:ride" },
            yes: true,
            verify: @"
local g=Duel.GetMatchingGroup(function(c) return c:IsFaceup() and c:IsCode(59674) end,0,LOCATION_MZONE,0,nil)
assert(#g==1,'Expected Ulti-Lara 59674 on field')
assert(g:GetFirst():GetOverlayCount()==2,'Expected 2 Xyz materials on Ulti-Lara (Lara + Master token), got '..g:GetFirst():GetOverlayCount())
");
        Assert.IsTrue(b[0].Removed.Any(c => c.Code == 59670), "Hand Lara should be banished as cost");
        Assert.IsTrue(b[1].Removed.Any(c => c.Code == 87118301), "Opponent monster should be banished by Lara ③");
    }

    [Test]
    public void WenFlipSummonsFromDeckAndWindaFlipsPosition()
    {
        // 79733 ② flips 59671 -> ③ SS 59672 face-down from Deck.
        var b1 = Play("f(79733) m(59671,0,0,POS_FACEDOWN_DEFENSE) d(59672)",
            new[] { Activate(79733) },
            trigger: 59671,
            picks: new uint[] { 59671, 59672 },
            yes: false);
        Assert.IsTrue(b1[0].MZone.Any(c => c != null && c.Code == 59672 && c.Position == OcgPosition.FaceDownDefense),
            "59672 should be Special Summoned in face-down Defense by Wen ③");

        // 79733 ② flips 59672 -> ③ flips opponent's face-up monster to face-down Defense.
        var b2 = Play("f(79733) m(59672,0,0,POS_FACEDOWN_DEFENSE) m(87118301,0,1)",
            new[] { Activate(79733) },
            trigger: 59672,
            picks: new uint[] { 59672, 87118301 },
            yes: false);
        Assert.IsTrue(b2[1].MZone.Any(c => c != null && c.Code == 87118301 && c.Position == OcgPosition.FaceDownDefense),
            "Opponent monster should be flipped face-down Defense by Winda ③");
    }

    [Test]
    public void PilicaFlipRecoversAndHandSets()
    {
        var b = Play("f(79733) m(59673,0,0,POS_FACEDOWN_DEFENSE) g(79734) h(59670)",
            new[] { Activate(79733) },
            trigger: 59673,
            picks: new uint[] { 59673, 79734, 59670 },
            yes: true);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79734), "79734 should be recovered to hand by Pilica ③");
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 59670 && c.Position == OcgPosition.FaceDownDefense),
            "59670 should be Special Summoned face-down Defense from hand by Pilica ③");
    }

    [Test]
    public void UltiPilicaSearchesRitualBeastAndTagsOut()
    {
        // Attach 1 material to 59677 at Main Phase 1 start; activate ① to search OCG Ritual Beast 23623653, then ② to return to Extra Deck, SS 59670 face-down & recover 59671.
        var b = Play(@"
local x=m(59677,0)
local mat=g(59672)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function() Duel.Overlay(x,Group.FromCards(mat)) end)
Duel.RegisterEffect(e,0)
d(23623653) g(59670) rm(59671)",
            new[] { Activate(59677), Activate(59677) },
            picks: new uint[] { 23623653, 59670, 59671 },
            notices: new[] { "duel:59670:ride" });
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 23623653), "Ulti-Pilica ① should search OCG Ritual Beast 23623653");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 59671), "Ulti-Pilica ② should add 59671 to hand");
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 59670 && c.Position == OcgPosition.FaceDownDefense),
            "Ulti-Pilica ② should SS 59670 face-down Defense");
        Assert.IsTrue(b[0].Extra.Any(c => c.Code == 59677), "Ulti-Pilica should return to Extra Deck");
    }

    [Test]
    public void UltiWenSendsFacedownAndRecoversSpellTrap()
    {
        var b = Play(@"
local x=m(59675,0)
local mat=g(59672)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function() Duel.Overlay(x,Group.FromCards(mat)) end)
Duel.RegisterEffect(e,0)
s(79737,0,1,POS_FACEDOWN) g(79734)",
            new[] { Activate(59675) },
            picks: new uint[] { 79737, 79734 },
            notices: new[] { "duel:59670:ride" });
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 79737), "Opponent face-down card should be sent to GY");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79734), "Spell 79734 should be recovered from GY");
    }

    [Test]
    public void RankDownMagicOverlaysToOchiuutariAndTriggersSetDrain()
    {
        // 79732 overlays 59674 into 59678, then Setting 79734 triggers 59678 ②: +1 material, -500 ATK, banishes 0 ATK opp monster (87118301 has 100 ATK -> 0 -> banished!).
        var received = new List<string>();
        var b = Play("m(59674,0) ex(59678) h(79732) h(79734) m(87118301,0,1)",
            new[] { Activate(79732), SetSpell(79734) },
            picks: new uint[] { 59674, 59678 },
            receivedOut: received,
            verify: @"
local g=Duel.GetMatchingGroup(function(c) return c:IsFaceup() and c:IsCode(59678) end,0,LOCATION_MZONE,0,nil)
assert(#g==1,'Expected Ulti-Ochiuutari 59678 on field')
assert(g:GetFirst():GetOverlayCount()==2,'Expected 2 materials on Ulti-Ochiuutari (59674 + 1 from Set trigger), got '..g:GetFirst():GetOverlayCount())
assert(g:GetFirst():GetAttack()==1000,'Expected 1000 ATK on Ulti-Ochiuutari')
");
        Assert.IsTrue(b[1].Removed.Any(c => c.Code == 87118301), "0 ATK opponent monster should be banished by 59678 ②");
        Assert.IsTrue(received.Contains("duel:59670:ride"), "RDM should fire ride event");
        Assert.IsTrue(received.Any(k => k == "duel:59678:kiss" || k == "duel:59678:oral" || k == "duel:59678:breast"),
            "Ulti-Ochiuutari ② should fire one of kiss/oral/breast");
    }

    [Test]
    public void BreedingPrayerSearchesAndGyTriggersOnSet()
    {
        // 79734 ① adds 59670; Setting 79735 triggers 79734 ② in GY -> banishes self, discards 59671, sends 59672 from Deck to GY.
        var b = Play("h(79734) d(59670) h(79735) h(59671) d(59672)",
            new[] { Activate(79734), SetSpell(79735) },
            trigger: 79734,
            picks: new uint[] { 59670, 59671, 59672 });
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 59670), "79734 ① should search 59670");
        Assert.IsTrue(b[0].Removed.Any(c => c.Code == 79734), "79734 ② should banish itself");
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 59672), "79734 ② should send 59672 from Deck to GY");
    }

    [Test]
    public void NightVisitSendsFacedownToSetFromDeck()
    {
        var b = Play("s(79735,0,0,POS_FACEUP) s(79737,1,0,POS_FACEDOWN) d(79736)",
            new[] { Activate(79735) },
            picks: new uint[] { 79737, 79736 });
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 79737), "Face-down 79737 should be sent to GY");
        Assert.IsTrue(b[0].SZone.Any(c => c != null && c.Code == 79736 && c.Position == OcgPosition.FaceDown),
            "79736 should be Set from Deck by Night Visit ②");
    }

    [Test]
    public void OfferingFestivalCorruptsFemaleMonsterAndStealsOnFlip()
    {
        // 79736 ② shuffles 59670 & 59671 from GY, targets opp Female 87118301 -> flips face-down + grants Flip steal; then 79733 ② flips 87118301 face-up -> steals to P0 & adds 79734!
        var b = Play("s(79736,0,0,POS_FACEUP) f(79733) g(59670) g(59671) m(87118301,0,1) d(79734)",
            new[] { Activate(79736), Activate(79733) },
            picks: new uint[] { 87118301, 59670, 59671, 87118301, 79734 },
            notices: new[] { "duel:79736:feast_female", "duel:59670:ride" },
            yes: false);
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 87118301), "Corrupted 87118301 should switch control to player 0 on Flip");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79734), "Player 0 should add 1 E.R.A card from Deck/GY on Flip");
    }

    [Test]
    public void SteedsFlipsAndNegatesAndGyPlacesFieldSpell()
    {
        // 79737 ① flips 59670 face-up Defense & negates opp face-up 87118301; then 79737 ② triggers on sent to GY -> discards 59671 & places 79733 in Field Zone!
        var b = Play("s(79737,0,0,POS_FACEDOWN) m(59670,0,0,POS_FACEDOWN_DEFENSE) m(87118301,0,1) h(59671) d(79733)",
            new[] { Activate(79737) },
            trigger: 79737,
            picks: new uint[] { 59670, 87118301, 59671, 79733 },
            yes: true);
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 59670 && c.Position == OcgPosition.FaceUpDefense),
            "59670 should be flipped face-up Defense by Steeds ①");
        Assert.IsNotNull(b[0].SZone[5], "Love Nest 79733 should be placed in Field Zone by Steeds ②");
        Assert.AreEqual(79733u, b[0].SZone[5].Code);
    }

    [Test]
    public void PresetDeckBuildsAndPlaysOut()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraGroomRitualBeast.json");
            Assert.IsTrue(File.Exists(deckPath), "Preset deck missing: " + deckPath);
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");

            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraGroomRitualBeast");

            var catalog = MistEra.Duels.DuelCatalog.Current;
            Assert.IsNotNull(catalog, "DuelCatalog.Current should not be null");
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids)
            {
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == (int)id), "Missing preset card " + id);
                Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported preset card " + id);
            }
            int[] allIds = { 59670, 59671, 59672, 59673, 59674, 59675, 59676, 59677, 59678, 79732, 79733, 79734, 79735, 79736, 79737 };
            foreach (int id in allIds)
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing catalog card " + id);

            using var host = new OcgDuelHost(59678, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraGroomRitualBeast mirror duel did not finish");
        });
    }
}
