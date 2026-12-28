using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgNegustarChecks
{
    const string Setup = @"
EraGenderTable={[54455435]=1,[91449144]=1,[46986414]=1,[59554]=1,[59555]=1,[59556]=1,
                [59557]=1,[59558]=1,[89631139]=2}
EraDuelistCode={[0]=89631139,[1]=54455435}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,16000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function h(id) return Debug.AddCard(id,0,0,LOCATION_HAND,0,POS_FACEUP) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function st(id) return Debug.AddCard(id,0,0,LOCATION_SZONE,0,POS_FACEUP,true) end
";

    // Negative actions are Extra Deck summons. Zero enters battle and attacks once.
    static void Play(string setup, int[] actions, string verify, string notifications = "", bool win = false,
        uint blockedSummon = 0, uint blockedEffect = 0, bool defined = false, uint target = 0)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string path = Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        foreach (string module in new[] { "EraAnusphere", "EraCrossSupport", "EraGeneric" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(path, module + ".json")));
        const string script = "check_negustar.lua";
        var errors = new List<string>();
        var notices = new List<string>();
        var args = new List<int>();
        void Capture(IntPtr _, string error) => errors.Add(error);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(59554);
            duel.EraSource = (key, owner, code) =>
                (key == "defined_actor" || (key == "pilica_stage8:0" && owner == 1)) && defined && code == 46986414 ? 1 : 0;
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            int action = 0;
            bool attack = false;
            for (int step = 0; step < 400 && !duel.Ended; step++)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.Win)
                    {
                        Assert.IsTrue(win);
                        Assert.AreEqual(0, duel.Buffer[i + 1]);
                        Assert.AreEqual(0x7a, duel.Buffer[i + 2]);
                        Assert.AreEqual(notifications, string.Join(",", notices));
                        return;
                    }
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, args);
                        if (key.StartsWith("duel:", StringComparison.Ordinal))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, args[0], args.Count > 4 ? args[4] : 0,
                                code => code == 46986414 ? 1 : OcgLibrary.CatalogGender(code));
                            if (!key.StartsWith("duel:0:", StringComparison.Ordinal))
                                notices.Add(key.Substring(5) + "/" + args[0] + "/" + (args.Count > 4 ? args[4] : 0));
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand && action < actions.Length)
                        {
                            int code = actions[action++];
                            if (code == 0)
                            {
                                attack = true;
                                duel.Respond(p.BattlePhase());
                            }
                            else
                            {
                                int k = code < 0 ? p.SpSummonable.FindIndex(a => a.Code == -code)
                                    : p.Activatable.FindIndex(a => a.Card.Code == code ||
                                        (code == 59559 && a.Card.Code == 72439556));
                                Assert.GreaterOrEqual(k, 0, $"Unavailable action {code} after {setup}");
                                duel.Respond(code < 0 ? p.SpSummon(k) : p.Activate(k));
                            }
                        }
                        else if (p.Kind == OcgPromptKind.BattleCommand && attack)
                        {
                            attack = false;
                            Assert.IsNotEmpty(p.Attackers);
                            duel.Respond(p.Attack(0));
                        }
                        else if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
                        {
                            Assert.IsFalse(win);
                            Assert.AreEqual(actions.Length, action);
                            Assert.AreEqual(notifications, string.Join(",", notices));
                            if (blockedSummon != 0) Assert.IsFalse(p.SpSummonable.Any(a => a.Code == blockedSummon));
                            if (blockedEffect != 0) Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == blockedEffect));
                            if (verify != null)
                            {
                                OcgLibrary.SetVirtualScript(script, verify);
                                Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                            }
                            return;
                        }
                        else if (p.Kind == OcgPromptKind.SelectCard && target != 0 && p.Min == 1 &&
                            p.Cards.Exists(a => a.Card.Code == target))
                            duel.Respond(p.Select(new[] {p.Cards.FindIndex(a => a.Card.Code == target)}));
                        else if (p.Kind == OcgPromptKind.EffectYesNo) duel.Respond(p.No());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("Duel did not settle for " + setup);
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    [Test] public static void ReversalSummonsGustoAndFindsContact()
    {
        Play("h(79550) d(54455435) d(79551)", new[] {79550}, @"
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,1,nil,54455435))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_HAND,0,1,nil,79551))");
    }

    [Test] public static void ContactSearchesOnlyAfterDestruction()
    {
        Play("st(79551) m(46986414) d(39550)", new[] {79551}, @"
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_GRAVE,0,1,nil,46986414))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_HAND,0,1,nil,39550))");
    }

    [Test] public static void KamuiUsesGustoTunerAndPaysBothCosts()
    {
        Play("m(91662792) x(59559)", new[] {-59559}, @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,72439556)
assert(c and c:IsSetCard(SET_GUSTO) and c:IsSetCard(SET_ANUSPHERE) and c:IsSetCard(SET_NEGUSTAR))
assert(Era.IsAroused(c) and Era.OriginCode(c)==59559 and not Era.IsGendered(c))");
        Play("m(91662792) x(59559) d(1187243) d(54455435)", new[] {-59559,59559}, @"
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_GRAVE,0,1,nil,1187243))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_GRAVE,0,1,nil,59559))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,1,nil,54455435))");
    }

    [Test] public static void ContactConvertsDirectBattleDamageAndBurnsOnce()
    {
        Play("m(54455435) m(54455435,1) x(59555) st(79551)", new[] {-59555,0}, @"
assert(Duel.GetLP(0)==8400 and Duel.GetLP(1)==14000)", "79551:battle_opponent/79551/0");
    }

    [Test] public static void ContactProtectsBothCombatantsAndConvertsIncomingDamage()
    {
        Play("m(54455435) m(54455435,1) x(59555) st(79551) m(46986414,0,1)", new[] {-59555,0}, @"
assert(Duel.GetLP(0)==10100 and Duel.GetLP(1)==16000)
assert(Duel.GetFieldGroupCount(0,LOCATION_MZONE,LOCATION_MZONE)==2)", "79551:battle/46986414/46986414");
    }

    [Test] public static void NpNpSynchroRequiresTenThousandLifePoints()
    {
        const string field = "m(36331074) m(39553,1) x(59554)";
        Play(field, Array.Empty<int>(), null, blockedSummon:59554);
        Play("Debug.SetPlayerInfo(0,10000,0,0) " + field, new[] {-59554}, @"
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,1,nil,59554))");
    }

    [Test] public static void WindaAutoEquipsThenSetsUpdraft()
    {
        Play("m(54455435) m(54455435,1) x(59555) d(39551) d(79604)", new[] {-59555,59555}, @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59555)
assert(c:GetOverlayCount()==1 and c:GetEquipGroup():IsExists(Card.IsCode,1,nil,39551))
assert(Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,79604):IsFacedown())");
    }

    [Test] public static void GemKnightCaamPaysBothCostsEvenIfDrawIsNegated()
    {
        const string setup = "m(91449144) m(91449144,1) g(46986414) g(89631139) x(41816) d(89631139)";
        const string paid = @"
assert(Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,41816):GetOverlayCount()==1)
assert(Duel.GetFieldGroupCount(0,LOCATION_GRAVE,0)==1)
";
        Play(setup, new[] {-41816,41816}, paid + @"
assert(Duel.GetFieldGroupCount(0,LOCATION_DECK,0)==2 and Duel.GetFieldGroupCount(0,LOCATION_HAND,0)==1)");
        Play(setup + @"
local blocker=m(89631139,0,1)
local stop=Effect.CreateEffect(blocker)
stop:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
stop:SetRange(LOCATION_MZONE)
stop:SetCode(EVENT_CHAIN_SOLVING)
stop:SetOperation(function(e,tp,eg,ep,ev,re)
    if re:GetHandler():IsCode(41816) then
        assert(Duel.GetFieldGroupCount(0,LOCATION_DECK,0)==3)
        Duel.NegateEffect(ev)
    end
end)
blocker:RegisterEffect(stop)", new[] {-41816,41816}, paid + @"
assert(Duel.GetFieldGroupCount(0,LOCATION_DECK,0)==3 and Duel.GetFieldGroupCount(0,LOCATION_HAND,0)==0)");
    }

    [Test] public static void CaamRevivesThenSupportsAlternateXyz()
    {
        // The detached Level 4 Gusto is also a legal target. Select Winda explicitly.
        Play("m(91449144) m(91449144,1) g(54455435) x(41816) x(59556) h(39553)",
            new[] {-41816,41816,-59556}, @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59556)
assert(c:GetEquipGroup():IsExists(Card.IsCode,1,nil,39553))
assert(c:GetOverlayGroup():IsExists(Card.IsCode,1,nil,41816))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,1,nil,54455435))", target:54455435);
    }

    [Test] public static void CaamTemporarilyBanishesFemaleAndDraws()
    {
        Play("m(91449144) m(91449144,1) x(59556) m(46986414,0,1) d(89631139)",
            new[] {-59556,59556}, @"
assert(Duel.IsExistingMatchingCard(Card.IsCode,1,LOCATION_REMOVED,0,1,nil,46986414))
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_HAND,0,1,nil,89631139))");
    }

    [Test] public static void CaamCanBanishTwiceAndThenSpendTheTail()
    {
        Play("m(91449144) m(91449144,1) x(59556) d(39553) for i=0,2 do m(89631139,i,1) end",
            new[] {-59556,59556,59556,59556}, @"
assert(Duel.GetFieldGroupCount(1,LOCATION_REMOVED,0)==3)
assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_GRAVE,0,1,nil,39553))
assert(Duel.GetFieldGroupCount(0,LOCATION_HAND,0)==0)", blockedEffect:59556);
    }

    [Test] public static void SphreezSummonsAsXyzAndTriggersWinda()
    {
        Play("m(36331074) m(36331074,1) x(59557) x(59555) g(39550) d(39551)", new[] {-59557,59557}, @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59555)
assert(c:IsSummonType(SUMMON_TYPE_XYZ) and c:GetEquipGroup():IsExists(Card.IsCode,1,nil,39551))
assert(Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39550):GetEquipTarget():IsCode(59557))",
            blockedEffect:59557);
    }

    [Test] public static void PilicaSummonsFromBothPlayersPools()
    {
        Play("m(65277087) m(65277087,1) x(59558) d(39552) g(54455435) d(46986414,1)",
            new[] {-59558,59558}, @"
assert(Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,54455435):IsAttackPos())
assert(Duel.GetFirstMatchingCard(Card.IsCode,1,LOCATION_MZONE,0,nil,46986414):IsAttackPos())
assert(Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39552):GetEquipTarget():IsCode(59558))",
            blockedEffect:59558);
    }

    [Test] public static void NpNpTenStagesWinBeforeLethalDamage()
    {
        var notices = new List<string>();
        for (int count = 1; count <= 10; count++)
        {
            int doer = count == 2 || count == 6 || count == 8 || count == 9 ? 59554 : 46986414;
            notices.Add($"59554:stage{count}_opponent/59554/0");
            notices.Add($"59554:stage{count}/{doer}/46986414");
        }
        Play("m(59554) m(46986414,0,1) for i=1,10 do g(39550) end", Enumerable.Repeat(59554,10).ToArray(),
            null, string.Join(",", notices), win:true);
        foreach (bool defined in new[] {false,true})
            Play("m(59554) m(46986414,0,1) for i=1,8 do g(39550) end", Enumerable.Repeat(59554,8).ToArray(), @"
local target=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(Duel.GetLP(1)==9600)
assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):GetCounter(0x1e3c)==8)
local expected=" + (defined ? "true" : "false") + @"
assert((target:GetFlagEffect(ERA_FLAG_NAKED)>0)==expected)
assert((not not target:IsHasEffect(EFFECT_ERA_TOUCH))==expected)
assert((not not Era.IsAroused(target))==expected)", string.Join(",", notices.Take(16)), defined:defined);
    }
}
