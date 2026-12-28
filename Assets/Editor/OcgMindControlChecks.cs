using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OcgMindControlChecks
{
    readonly List<string> errors = new List<string>();
    readonly List<(string id, int actor, int recipient, int seat, int count)> events = new List<(string, int, int, int, int)>();
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");

    [SetUp]
    public void Init()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.ScriptError += OnError;
    }

    void OnError(IntPtr duel, string error) => errors.Add(error);

    [TearDown]
    public void CheckErrors()
    {
        OcgLibrary.ScriptError -= OnError;
        Assert.IsEmpty(errors, string.Join("\n", errors));
        foreach (var hit in events)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(hit.id, hit.actor, hit.recipient);
    }

    static string Add(uint id, string zone, int player = 0, int slot = 0)
    {
        string pos = zone == "HAND" || zone == "DECK" || zone == "EXTRA" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({id},{player},{player},LOCATION_{zone},{slot},{pos})\n";
    }

    static string FaceUpExtra(uint id) => $"Debug.AddCard({id},0,0,LOCATION_EXTRA,0,POS_FACEUP_DEFENSE)\n";

    static string Scales(uint left, uint right) => Add(left, "PZONE") + Add(right, "PZONE", 0, 1);

    // Whether the last Run was offered the special summon it asked for.
    bool specialOffered;

    OcgBoard Run(string setup, uint activate = 0, bool endPhase = false, int choice = 0, int startSeat = 0,
        bool directAttack = false, uint special = 0)
    {
        specialOffered = false;
        const string name = "ocg_mc_setup.lua";
        string lua = @"EraMasterPlayer=0
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
" + setup + "Debug.ReloadFieldEnd()";
        OcgLibrary.SetVirtualScript(name, lua);
        try
        {
            using (var duel = OcgDuel.Create(39761))
            {
                Assert.IsTrue(duel.LoadScript("./script/era.lua"));
                Assert.IsTrue(duel.LoadScript(name));
                duel.Start();
                var prompt = new OcgPrompt();
                var values = new List<int>();
                for (int i = 0; i < 100 && !duel.Ended; ++i)
                {
                    duel.Process();
                    var b = duel.Buffer;
                    for (int off = 0; off < duel.Length;)
                    {
                        int len = OcgMsg.Length(b, off);
                        Assert.Greater(len, 0, "Unexpected message " + b[off]);
                        if (b[off] == OcgMsg.StageNotify)
                        {
                            string id = OcgStage.ReadNotify(b, off, out int seat, values);
                            if (id.StartsWith("duel:", StringComparison.Ordinal))
                                events.Add((id, values[0], values.Count > 4 ? values[4] : 0, seat, values[1]));
                        }
                        else if (OcgPrompt.IsPrompt(b[off]))
                        {
                            prompt.Parse(b, off);
                            if (prompt.Kind == OcgPromptKind.BattleCommand)
                            {
                                if (directAttack)
                                {
                                    Assert.AreEqual(1, prompt.Attackers.Count);
                                    duel.Respond(prompt.Attack(0));
                                    directAttack = false;
                                }
                                else duel.Respond(prompt.Main2());
                            }
                            else if (prompt.Kind == OcgPromptKind.IdleCommand)
                            {
                                if (startSeat == 1 && prompt.Player == 0)
                                {
                                    startSeat = 0;
                                    duel.Respond(prompt.EndPhase());
                                    off += len;
                                    continue;
                                }
                                if (directAttack)
                                {
                                    Assert.IsTrue(prompt.CanBattlePhase);
                                    duel.Respond(prompt.BattlePhase());
                                    off += len;
                                    continue;
                                }
                                if (special != 0)
                                {
                                    int summon = prompt.SpSummonable.FindIndex(x => x.Code == special);
                                    special = 0;
                                    if (summon >= 0)
                                    {
                                        specialOffered = true;
                                        duel.Respond(prompt.SpSummon(summon));
                                        off += len;
                                        continue;
                                    }
                                }
                                if (activate == 0 && endPhase)
                                {
                                    endPhase = false;
                                    duel.Respond(prompt.EndPhase());
                                    off += len;
                                    continue;
                                }
                                if (activate == 0)
                                {
                                    var board = new OcgBoard();
                                    board.Read(duel, true);
                                    return board;
                                }
                                int index = prompt.Activatable.FindIndex(x => x.Card.Code == activate);
                                Assert.GreaterOrEqual(index, 0, "Expected activation of " + activate);
                                duel.Respond(prompt.Activate(index));
                                activate = 0;
                            }
                            else if (activate != 0 && prompt.Kind == OcgPromptKind.SelectChain)
                                duel.Respond(prompt.Pass());
                            else duel.Respond(Answer(prompt, choice));
                        }
                        off += len;
                    }
                }
                throw new AssertionException("Did not reach the expected Main Phase prompt.");
            }
        }
        finally { OcgLibrary.RemoveVirtualScript(name); }
    }

    static OcgReply Answer(OcgPrompt p, int choice)
    {
        switch (p.Kind)
        {
            case OcgPromptKind.SelectPlace:
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                return p.Place(new[] { places.First() });
            case OcgPromptKind.SelectPosition:
                return p.Position(Enumerable.Range(0, 4).Select(i => 1 << i).First(i => (p.Mask & i) != 0));
            case OcgPromptKind.SelectCard:
                if (p.Cards.Count == 2 && p.Max >= 2 && p.Cards.All(x => x.Card.Code == 79840 || x.Card.Code == 79841))
                    return p.Select(new[] { 0, 1 });
                return p.Select(Enumerable.Range(0, Math.Max(1, p.Min)).ToArray());
            case OcgPromptKind.SelectTribute:
                return p.Select(Enumerable.Range(0, Math.Max(1, p.Min)).ToArray());
            case OcgPromptKind.SelectUnselect:
                return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
            case OcgPromptKind.EffectYesNo:
            case OcgPromptKind.YesNo: return p.Yes();
            case OcgPromptKind.SelectChain: return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            case OcgPromptKind.Option: return p.Choose(choice);
            default: throw new AssertionException("Unhandled MindControl prompt " + p.Kind);
        }
    }

    static string Deck(int player, int n) => string.Concat(Enumerable.Range(0, n).Select(i => Add(14558127, "DECK", player)));

    [TestCase(79840), TestCase(79841), TestCase(79842), TestCase(79843), TestCase(79844)]
    [TestCase(79845), TestCase(79846), TestCase(79847), TestCase(79848)]
    [TestCase(79853), TestCase(79854), TestCase(79855), TestCase(79857)]
    public void CommandsUseTheActivatingSeatAndShareOnePenalty(int code)
    {
        uint id = (uint)code;
        foreach (int seat in new[] { 0, 1 })
        {
            var decks = Deck(0, 3) + Deck(1, 3);
            var board = Run(Add(id, "HAND", seat) + Add(id, "GRAVE", seat) + Add(id, "GRAVE", seat)
                + Add(id, "GRAVE", 1 - seat) + decks, id, startSeat: seat);
            Assert.AreEqual(8000, board.Players[seat].LP);
            Assert.IsEmpty(board.Players[1 - seat].Hand);
            Assert.AreEqual(1, events.Count(h => h.id == $"duel:{id}:control" && h.seat == seat && h.actor == code && h.count == 2));
            var held = Run(Add(id, "HAND", seat) + Add(79840, "HAND", seat) + Add(79850, "HAND", seat)
                + decks, endPhase: true, startSeat: seat);
            Assert.AreEqual(7700, held.Players[seat].LP);
            Assert.AreEqual(8000, held.Players[1 - seat].LP);
        }
        Assert.AreEqual(2, events.Count(h => h.id == $"duel:{id}:control"));
    }

    [TestCase(0, 0), TestCase(1, 0), TestCase(13, 0), TestCase(1, 1), TestCase(13, 1)]
    public void ControllerGeneratesExactlyTenThenDrawsToForty(int choice, int seat)
    {
        var p = Run(Add(79849, "HAND", seat) + Deck(1 - seat, 38) + Deck(seat, 2),
            79849, choice: choice, startSeat: seat).Players[1 - seat];
        Assert.AreEqual(40, p.Deck.Count);
        Assert.AreEqual(8, p.Hand.Count);
        var generated = p.Hand.Concat(p.Deck).Where(c => c.Code != 14558127).ToArray();
        Assert.AreEqual(10, generated.Length);
        if (choice == 0) Assert.IsTrue(generated.All(c => c.Code >= 79840 && c.Code <= 79848));
        else Assert.IsTrue(generated.All(c => c.Code == (choice == 1 ? 79840u : 79857u)));
    }

    [TestCase(39870, 2), TestCase(39871, 4), TestCase(39872, 2)]
    public void ControllerScales(int code, int scale)
    {
        var p = Run(Add((uint)code, "HAND"), (uint)code).Players[0];
        var card = p.SZone.Single(c => c != null && c.Code == code);
        Assert.AreEqual(scale, card.LeftScale);
        Assert.AreEqual(scale, card.RightScale);
        Assert.AreEqual("Spell Card", OcgEraCards.CardTypeName(card.Type));
        Assert.AreEqual("Pendulum", OcgEraCards.SpellTrapSubType(card.Type));
    }

    [Test]
    public void PendulumSummonsFromHandAndFaceUpExtraTogether()
    {
        var p = Run(Scales(39870, 39871) + Add(39870, "HAND") + FaceUpExtra(39872), special: 39870).Players[0];
        Assert.IsTrue(specialOffered);
        Assert.IsTrue(p.MZone.Take(5).Any(c => c?.Code == 39870));
        Assert.IsTrue(p.MZone.Skip(5).Any(c => c?.Code == 39872), "No Link: the Extra Deck monster needs an Extra Monster Zone");
        Assert.IsEmpty(p.Hand);
        Assert.IsEmpty(p.Extra);
    }

    [TestCase(39872, 39870), TestCase(39871, 14558127)]
    public void PendulumSummonNeedsBracketingScalesAndLevelThreeMC(int right, int hand)
    {
        // 14558127 is a non-MC Level 3 monster.
        var p = Run(Scales(39870, (uint)right) + Add((uint)hand, "HAND"), special: 39870).Players[0];
        Assert.IsFalse(specialOffered);
        Assert.AreEqual(1, p.Hand.Count);
    }

    [Test]
    public void OneScaleCannotPendulumSummon()
    {
        Run(Add(39870, "PZONE") + Add(39870, "HAND"), special: 39870);
        Assert.IsFalse(specialOffered);
    }

    [TestCase(true), TestCase(false)]
    public void FaceUpExtraMonsterNeedsAnOpenLinkedZone(bool blocked)
    {
        // Re-Mind Controller in the left Extra Monster Zone points to the first three Main Monster Zones.
        var p = Run(Scales(39872, 39871) + FaceUpExtra(39870) + Add(59840, "MZONE", 0, 5)
            + (blocked ? Add(14558127, "MZONE") : "") + Add(14558127, "MZONE", 0, 1) + Add(14558127, "MZONE", 0, 2),
            special: 39872).Players[0];
        Assert.AreEqual(!blocked, specialOffered);
        Assert.AreEqual(blocked ? 14558127 : 39870, p.MZone[0].Code);
        Assert.AreEqual(blocked ? 1 : 0, p.Extra.Count);
    }

    [TestCase(39870, true, false), TestCase(39871, true, false), TestCase(39872, true, false)]
    [TestCase(39870, true, true), TestCase(39870, false, false), TestCase(39870, false, true)]
    public void ControllerLeavingTheMonsterZoneReachesAScaleOrStaysInExtra(int code, bool battle, bool full)
    {
        // Destroyed attacking Dark Magician, or used as the Link Material for MC Power Source.
        // When full=true, all 5 S/T Zones (both scales + middle 3 slots) are occupied so the controller stays in Extra.
        string setup = Add((uint)code, "MZONE")
            + (full ? Scales(39871, 39872) + Add(79840, "SZONE", 0, 1) + Add(79840, "SZONE", 0, 2) + Add(79840, "SZONE", 0, 3) : "")
            + (battle ? Add(46986414, "MZONE", 1) : Add(59842, "EXTRA"));
        var p = Run(setup, directAttack: battle, special: battle ? 0u : 59842u).Players[0];
        Assert.AreEqual(!battle, specialOffered);
        Assert.IsFalse(p.MZone.Any(c => c?.Code == code));
        Assert.IsEmpty(p.Grave);
        Assert.AreEqual(!full, p.SZone.Any(c => c?.Code == code));
        Assert.AreEqual(full, p.Extra.Any(c => c.Code == code && c.FaceUp));
    }

    [TestCase(59840, 3, 7), TestCase(59841, 6, 455), TestCase(59842, 1, 2)]
    public void LinksUseTheirAssignedArrows(int code, int rating, int markers)
    {
        var c = Run(Add((uint)code, "MZONE")).Players[0].MZone[0];
        Assert.AreEqual(rating, c.Link);
        Assert.AreEqual(markers, c.LinkMarker);
    }

    [Test]
    public void AdapterBuffsOnlyMC()
    {
        var board = Run(Add(79850, "SZONE", 0, 5) + Add(99734, "MZONE") + Add(14558127, "MZONE", 0, 1)
            + Add(14558127, "HAND", 1) + Add(14558127, "HAND", 1));
        Assert.AreEqual(400, board.Players[0].MZone[0].Attack);
        Assert.AreEqual(2200, board.Players[0].MZone[0].Defense);
        Assert.AreEqual(0, board.Players[0].MZone[1].Attack);
    }

    [Test]
    public void MultitapMaterialRestrictionsSurviveRevival()
    {
        var board = Run(Add(79851, "HAND") + @"
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function(e)
    e:Reset()
    local t=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,179851):GetFirst()
    assert(t and Duel.SendtoGrave(t,REASON_EFFECT)==1 and t:IsLocation(LOCATION_GRAVE))
    assert(Duel.SpecialSummon(t,0,0,0,false,false,POS_FACEUP_ATTACK)==1)
    for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
        EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,EFFECT_CANNOT_BE_RITUAL_MATERIAL}) do
        assert(t:IsHasEffect(code))
    end
end)
Duel.RegisterEffect(e,0)
", 79851);
        Assert.IsTrue(board.Players[0].MZone.Single(c => c?.Code == 179851).Attacking);
    }

    [Test]
    public void MultitapCreatesDefendingTokenAndCopiesSpellTwice()
    {
        var board = Run(Add(79851, "HAND") + Add(79843, "GRAVE", 1) + Deck(1, 2), 79851);
        var token = board.Players[0].MZone.Single(c => c != null && c.Code == 179851);
        Assert.IsFalse(token.Attacking);
        Assert.AreEqual(100, token.Defense);
        Assert.AreEqual(2, board.Players[1].Hand.Concat(board.Players[1].Deck).Count(c => c.Code == 79843));
        Assert.AreEqual(1, board.Players[1].Hand.Count);
    }

    [Test]
    public void AnnouncementCountsItselfUnderBothSets()
    {
        var p = Run(Add(79852, "HAND"), 79852).Players[1];
        Assert.AreEqual(2, p.Hand.Count);
    }

    [Test]
    public void ServiceBuffScalesWithOpposingMC()
    {
        var p = Run(Add(79856, "GRAVE") + Add(79840, "GRAVE", 1) + Add(99734, "MZONE")).Players[0];
        Assert.AreEqual(100, p.MZone[0].Attack);
        Assert.AreEqual(1900, p.MZone[0].Defense);
    }

    [Test]
    public void LibraryGainsSpellCounter()
    {
        var p = Run(Add(79858, "SZONE") + Add(79840, "HAND") + Add(99734, "MZONE") + Deck(1, 2), 79840).Players[0];
        Assert.AreEqual(100, p.MZone[0].Attack);
        Assert.AreEqual(1, p.SZone[0].Counters.Count);
    }

    [Test]
    public void CandleCreatesOneSpellInOpposingGrave()
    {
        var p = Run(Add(79859, "SZONE") + Deck(1, 3), endPhase: true).Players[1];
        Assert.IsTrue(p.Grave.Any(c => c.Code >= 79840 && c.Code <= 79848));
    }

    [Test]
    public void MassageRequiresTenCounters()
    {
        var state = "Duel.RegisterFlagEffect(1,79859,0,0,1,10)\n";
        Run(state + Add(79885, "HAND"), 79885);
        Assert.AreEqual(1, events.Count(h => h.id == "duel:79885:massage" && h.seat == 0 && h.count == 10));
        Assert.IsFalse(events.Any(h => h.id == "duel:79885:contaminate"));
    }

    [Test]
    public void GraveyardMassageAffectsTheActivatorAfterSummoning()
    {
        var state = "Duel.RegisterFlagEffect(1,79859,0,0,1,12)\n";
        var p = Run(state + Add(79885, "GRAVE") + Add(14708569, "GRAVE"), 79885).Players[0];
        Assert.AreEqual(8600, p.LP);
        Assert.IsTrue(p.MZone.Any(c => c != null && c.Code == 14708569));
        Assert.IsTrue(p.Removed.Any(c => c.Code == 79885));
        Assert.AreEqual(1, events.Count(h => h.id == "duel:79885:contaminate" && h.seat == 0));
        Assert.IsFalse(events.Any(h => h.id == "duel:79885:massage"));
    }

    [TestCase(1, true), TestCase(2, false), TestCase(3, true)]
    public void EnemyControllerFlipsEvenWhenTheTargetCannotPerformTheAction(int gender, bool eligible)
    {
        var p = Run("EraGenderTable={[99734]=" + gender + "}\n" + Add(79850, "SZONE", 0, 5)
            + Add(99730, "HAND") + Add(99734, "MZONE", 1), 99730).Players[1];
        Assert.IsFalse(p.MZone[0].FaceUp);
        Assert.AreEqual(eligible ? 1 : 0, events.Count(h => h.id == "duel:99730:flip" && h.recipient == 99734));
    }

    [TestCase(1, true), TestCase(2, false), TestCase(3, true)]
    public void EnemyControllerTakesControlIndependentlyOfEventEligibility(int gender, bool eligible)
    {
        var p = Run("EraGenderTable={[99734]=" + gender + "}\n" + Add(79850, "SZONE", 0, 5)
            + Add(99730, "HAND") + Add(14558127, "MZONE") + Add(99734, "MZONE", 1), 99730).Players[0];
        Assert.IsTrue(p.MZone.Any(c => c != null && c.Code == 99734));
        Assert.AreEqual(eligible ? 1 : 0, events.Count(h => h.id.StartsWith("duel:99730:take_", StringComparison.Ordinal)
            && h.recipient == 99734 && h.seat == 0));
    }

    [Test]
    public void ExerciseSearchesOnlyEraNormalSpells()
    {
        var p = Run("EraCardTable={[79840]=true,[79858]=true}\n" + Add(79884, "HAND")
            + Add(79858, "DECK") + Add(79840, "DECK"), 79884).Players[0];
        Assert.AreEqual(79840, p.Hand.Single().Code);
        Assert.AreEqual(79858, p.Deck.Single().Code);
        Assert.IsFalse(events.Any(h => h.id == "duel:79884:squat"));
    }

    [TestCase(0), TestCase(1)]
    public void ExerciseUsesItsControllerForEitherPlayersNormalSpell(int controller)
    {
        var board = Run("EraDuelistCode={[0]=100068,[1]=100069}\nEraDuelistMaxStamina={[0]=20000,[1]=20000}\n"
            + Add(79884, "SZONE", controller) + Add(79840, "HAND"), 79840);
        Assert.AreEqual(1, events.Count(h => h.id == "duel:79884:squat" && h.seat == controller && h.count == 1000));
        Assert.AreEqual(7500, board.Players[1 - controller].LP);
        Assert.AreEqual(8000, board.Players[controller].LP);
    }

    [TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5), TestCase(10), TestCase(11)]
    public void HypnosisDeviceAppliesCumulativeThresholds(int spells)
    {
        var grave = string.Concat(Enumerable.Repeat(Add(79840, "GRAVE", 1), spells));
        var setup = "EraDuelistCode={[0]=100068,[1]=100069}\nEraGenderTable={[100068]=2,[100069]=1,[99734]=1}\n"
            + Add(99631, "HAND") + Add(79850, "SZONE", 0, 5) + Add(99734, "MZONE", 1)
            + grave + Deck(0, 2) + Deck(1, 2);
        var board = Run(setup, 99631);
        var p = board.Players[1];
        int draws = spells >= 3 ? 1 : 0;
        Assert.AreEqual(draws, board.Players[0].Hand.Count);
        Assert.AreEqual(draws, p.Hand.Count);
        Assert.AreEqual(Math.Min(10, spells), p.Deck.Concat(p.Hand).Count(c => c.Code >= 79840 && c.Code <= 79848));
        Assert.AreEqual(spells >= 5 ? 1 : 0, p.Grave.Count(c => c.Code == 199631));
        Assert.AreEqual(spells >= 10, p.SZone.Any(c => c != null && c.Code == 99734 && c.CurrentCode == 179813));
        Assert.AreEqual(spells >= 10 ? 1 : 0, events.Count(h => h.id == "duel:99631:convert" && h.recipient == 99734));
    }

    [Test]
    public void HypnosisDeviceCountsOpposingMonstersAndTrapsAlongsideSpells()
    {
        var setup = Add(99631, "HAND") + Add(79850, "SZONE", 0, 5)
            + Add(99734, "GRAVE", 1) + Add(99730, "GRAVE", 1) + Add(79840, "GRAVE", 1)
            + Add(79841, "GRAVE") + Add(14558127, "GRAVE", 1) + Deck(0, 2) + Deck(1, 2);
        var board = Run(setup, 99631);
        Assert.AreEqual(1, board.Players[0].Hand.Count);
        var p = board.Players[1];
        Assert.AreEqual(1, p.Hand.Count);
        Assert.AreEqual(3, p.Deck.Concat(p.Hand).Count(c => c.Code >= 79840 && c.Code <= 79848));
    }

    [Test]
    public void HypnosisDeviceCombinesCountersWithOpposingGraveyardSpells()
    {
        var setup = "local library=Debug.AddCard(79858,0,0,LOCATION_SZONE,0,POS_FACEUP)\n"
            + "Debug.PreAddCounter(library,0x1,2)\n" + Add(99631, "HAND") + Add(79850, "SZONE", 0, 5)
            + Add(79840, "GRAVE", 1) + Deck(0, 2) + Deck(1, 2);
        var board = Run(setup, 99631);
        Assert.IsEmpty(board.Players[0].SZone[0].Counters);
        Assert.AreEqual(1, board.Players[0].Hand.Count);
        var p = board.Players[1];
        Assert.AreEqual(1, p.Hand.Count);
        Assert.AreEqual(3, p.Deck.Concat(p.Hand).Count(c => c.Code >= 79840 && c.Code <= 79848));
    }

    [Test]
    public void MagicSourceGainsTwoCountersFromAnEraSpellActivatedFromHand()
    {
        var p = Run("EraCardTable={[79840]=true}\n" + Add(179813, "SZONE", 1) + Add(79840, "HAND"), 79840).Players[1];
        Assert.AreEqual(2, p.SZone[0].Counters.Single() >> 16);
        Assert.AreEqual(1, events.Count(h => h.id == "duel:179813:pulse" && h.seat == 1 && h.count == 2));
    }

    [TestCase(0), TestCase(1)]
    public void CommonSenseHypnosisBelongsToTheAffectedGraveyard(int seat)
    {
        var setup = $"Duel.RegisterFlagEffect({seat},99631,0,0,1,1)\n" + Add(199631, "GRAVE", seat)
            + Deck(0, 2) + Deck(1, 2);
        var board = Run(setup, endPhase: true);
        Assert.AreEqual(seat == 0 ? 1 : 0, events.Count(h => h.id == "duel:199631:endPhase"));
        Assert.AreEqual(seat == 0 ? 8500 : 8000, board.Players[0].LP);
        Assert.AreEqual(seat == 0 ? 8500 : 8000, board.Players[1].LP);
    }

    [TestCase(1), TestCase(2), TestCase(3)]
    public void CommonSenseHypnosisAddsBattleAndDirectAttackEffectsAtTheirOwnStages(int stage)
    {
        var setup = $"Duel.RegisterFlagEffect(1,99631,0,0,1,{stage})\n"
            + "EraDuelistTechnique={[1]=2}\nEraDuelistShapeDamage={[0]=700}\n"
            + Add(199631, "GRAVE", 1) + Add(89631139, "MZONE");
        var board = Run(setup, directAttack: true);
        Assert.AreEqual(stage >= 2 ? 1 : 0, events.Count(h => h.id == "duel:199631:battle" && h.seat == 1 && h.count == stage));
        var direct = events.Where(h => h.id.StartsWith("duel:199631:direct", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(stage >= 3 ? 2 : 0, direct.Length);
        if (stage == 3)
        {
            Assert.AreEqual("duel:199631:direct", direct[0].id);
            Assert.AreEqual(700, direct[0].count);
            CollectionAssert.Contains(new[] { "duel:199631:directRide", "duel:199631:directSolo" }, direct[1].id);
            Assert.IsTrue(direct.All(h => h.seat == 1));
        }
        Assert.AreEqual(stage >= 3 ? 7300 : 8000, board.Players[0].LP);
        Assert.AreEqual(stage >= 3 ? 7000 : 5000, board.Players[1].LP);
    }

    [Test]
    public void ApplicationGainsOverlayForOpposingMCSpell()
    {
        var p = Run(Add(99731, "MZONE", 1) + Add(79840, "HAND") + Deck(1, 2), 79840).Players[1];
        Assert.AreEqual(1, p.MZone[0].Overlay.Count);
    }

    [TestCase(99734), TestCase(99735)]
    public void MainDeckTunersUseTheLocalizedEffectFrame(int code)
    {
        var card = OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMindControl.json"))
            .Single(c => c.id == code);
        Assert.AreEqual("Effect Monster", card.type);
        Assert.IsTrue(card.tuner);
        CollectionAssert.Contains(card.typeline, "Tuner");
        var row = OcgEraCards.ToRow(card);
        Assert.AreEqual(OcgEraCards.TypeMonster | OcgEraCards.TypeEffect | OcgEraCards.TypeTuner, row.type);
        Assert.AreEqual(card.type, OcgEraCards.CardTypeName(row.type));

        var assembly = typeof(DuelCardView).Assembly;
        var frame = assembly.GetType("MistEra.Duels.DuelArtwork", true).GetMethod("FrameName",
            BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(string), typeof(bool) }, null);
        Assert.AreEqual("Effect", frame.Invoke(null, new object[] { card.type, false }));
        var label = assembly.GetType("MistEra.Duels.DuelFaceLabels", true).GetMethod("TypeName", new[] { typeof(string) });
        var instance = typeof(LocalizeDictionary).GetProperty("Instance");
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previous = instance.GetValue(null);
        var previousCache = cache.GetValue(null);
        var go = new UnityEngine.GameObject("MC face labels");
        go.SetActive(false);
        try
        {
            var language = go.AddComponent<LocalizeDictionary>();
            var path = Path.Combine(Root, "Data", "Dictionary_UI", "dictionary_DuelFace.json");
            language.Index = JObject.Parse(File.ReadAllText(path))["Dictionary"].ToObject<Dictionary_Index>();
            instance.SetValue(null, language);
            cache.SetValue(null, new Dictionary<string, string>());
            Assert.AreEqual("效果", label.Invoke(null, new object[] { card.type }));
            language.Index.cachedLang = "en-us";
            LocalizeDictionary.ClearCache();
            Assert.AreEqual("Effect Monster", label.Invoke(null, new object[] { card.type }));
        }
        finally
        {
            instance.SetValue(null, previous);
            cache.SetValue(null, previousCache);
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void ReceiverGeneratesTwoAndBothPlayersDraw()
    {
        var board = Run(Add(99734, "HAND") + Deck(0, 2) + Deck(1, 2), 99734);
        Assert.AreEqual(1, board.Players[0].Hand.Count);
        Assert.AreEqual(1, board.Players[1].Hand.Count);
        Assert.AreEqual(3, board.Players[1].Deck.Count);
    }

    [Test]
    public void TransmitterBouncesOneSpell()
    {
        var p = Run(Add(99735, "HAND") + Add(79858, "SZONE"), 99735).Players[0];
        Assert.AreEqual(79858, p.Hand.Single().Code);
        Assert.IsTrue(p.MZone.Any(c => c != null && c.Code == 99735));
    }

    [Test]
    public void SparkPlugCountsDistinctSpells()
    {
        var p = Run(Add(99736, "MZONE") + Add(79840, "GRAVE", 1) + Add(79840, "GRAVE", 1)
            + Add(79841, "GRAVE", 1) + Add(99734, "MZONE", 1)).Players[1];
        Assert.AreEqual(1200, p.MZone[0].Defense);
    }

    [TestCase(0), TestCase(1)]
    public void FanaticPackRecyclesPairsAndAppliesOverflow(int seat)
    {
        var p = Run(Add(99737, "PZONE", seat) + Add(79840, "GRAVE", 1 - seat) + Add(79841, "GRAVE", 1 - seat)
            + Deck(1 - seat, 40) + Deck(seat, 2), 99737, startSeat: seat).Players[1 - seat];
        Assert.AreEqual(1, events.Count(h => h.id == "duel:99737:expose" && h.seat == seat && h.count == 2));
        Assert.IsEmpty(p.Removed, "Erased costs must not be banished.");
        Assert.IsEmpty(p.Grave);
        Assert.AreEqual(1, p.Hand.Count);
        Assert.AreEqual(40, p.Deck.Count);
    }

    [Test]
    public void PresetPlaysToCompletion()
    {
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraMindControl.json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraMindControl");
        CollectionAssert.DoesNotContain(main, 179851u);
        var all = main.Concat(extra).Append(179851u).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using (var host = new OcgDuelHost(79849, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
            0, true, true, genders: OcgDuelHost.GenderTable(all, null)))
        {
            host.StageNotified += (id, seat, values) =>
            {
                if (id.StartsWith("duel:", StringComparison.Ordinal))
                    events.Add((id, values[0], values.Length > 4 ? values[4] : 0, seat, values[1]));
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 4000 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.Finished, "MindControl mirror failed to finish within 4000 steps.");
        }
    }

    [Test]
    public void MasturbationOathSeparatesRankFourAndRankFiveContinuations()
    {
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        var cont = typeof(EraDuelEvents).GetMethod("MindControlContinuation", flags);
        var payout = typeof(EraDuelEvents).GetMethod("MindControlPayout", flags);
        Assert.IsNull(cont.Invoke(null, new object[] { 79842, 0, false, false }));
        for (int rank = 1; rank <= 5; rank++)
            Assert.AreEqual("mcSelf", cont.Invoke(null, new object[] { 79842, rank, false, false }));
        Assert.AreEqual(5000, (int)payout.Invoke(null, new object[] { 79842, 100, 4 }));
        Assert.AreEqual(6000, (int)payout.Invoke(null, new object[] { 79842, 100, 5 }));

        var evDir = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw");
        var eventsJson = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events.json")))["Events"]["list"];
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events_loc.json")))["Dictionary"]["Entries"];
        var nodes = eventsJson.Single(e => (string)e["ID"] == "EraDuel_79842_control")["events"].ToDictionary(n => (string)n["label"]);

        Assert.AreEqual("ed_79842_control_L134", (string)nodes["zero"]["line"]);
        Assert.AreEqual("ed_79842_control_L136", (string)nodes["more"]["line"]);
        Assert.AreEqual("completed", (string)nodes["which"]["options"][0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("afterExtra", (string)nodes["which"]["options"][1]["Results"][0]["arguments"][1]);

        Assert.AreEqual("wet", (string)nodes["afterExtra"]["options"][0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("ed_79842_control_L142", (string)nodes["wet"]["line"]);
        Assert.AreEqual("drip", (string)nodes["wet"]["nextEntryLabel"]);
        Assert.AreEqual("ed_79842_control_L143", (string)nodes["drip"]["line"]);
        Assert.AreEqual("completed", (string)nodes["drip"]["nextEntryLabel"]);

        Assert.AreEqual("wait", (string)nodes["afterExtra"]["options"][1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("ed_79842_control_L145", (string)nodes["wait"]["line"]);
        Assert.AreEqual("watch", (string)nodes["wait"]["nextEntryLabel"]);
        Assert.AreEqual("ed_79842_control_L146", (string)nodes["watch"]["line"]);
        Assert.AreEqual("completed", (string)nodes["watch"]["nextEntryLabel"]);

        Assert.AreEqual("blush", (string)nodes["afterExtra"]["options"][2]["Results"][0]["arguments"][1]);
        Assert.AreEqual("ed_79842_control_L140", (string)nodes["blush"]["line"]);

        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            foreach (string key in new[] { "ed_79842_control_L118", "ed_79842_control_L140", "ed_79842_control_L142", "ed_79842_control_L146" })
            {
                string text = (string)loc[lang][key];
                StringAssert.Contains("$receiver.firstname$", text);
                StringAssert.Contains("$doer.firstname$", text);
            }
            string expanded = LocalizeDictionary.ExpandChoices((string)loc[lang]["ed_79842_channel"], _ => 0);
            StringAssert.Contains("●AliVe♡Twin", expanded);
            StringAssert.DoesNotContain("{", expanded);
            StringAssert.DoesNotContain("}", expanded);
        }
    }

    [Test]
    public void MindControlRewrittenUnblockedRoutesHaveValidPlaceholdersAndClosings()
    {
        var evDir = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw");
        var mcEvents = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var mcLoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events_loc.json")))["Dictionary"]["Entries"];
        var supEvents = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControlSupport_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var supLoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControlSupport_Events_loc.json")))["Dictionary"]["Entries"];

        var malformed = new System.Text.RegularExpressions.Regex(@"\$(doer|receiver)\.(?!firstname\$)");
        foreach (var dict in new[] { mcLoc, supLoc })
            foreach (string lang in new[] { "zh-cn", "en-us" })
                foreach (var prop in ((JObject)dict[lang]).Properties())
                    Assert.IsFalse(malformed.IsMatch((string)prop.Value), $"{lang}[{prop.Name}] has malformed placeholder");

        int[] cmdIds = { 79840, 79841, 79842, 79843, 79844, 79845, 79846, 79847, 79848, 79853, 79854, 79855, 79857 };
        foreach (int cid in cmdIds)
        {
            var resolve = mcEvents[$"EraDuel_{cid}_control"]["events"].Single(n => (string)n["label"] == "resolve");
            var channelOpts = resolve["options"].Where(o => (string)o["apSegmentCountKey"] == "mcChannel").ToArray();
            Assert.AreEqual(cid == 79847 ? 2 : 1, channelOpts.Length, $"card {cid} mcChannel options");
            var channelOpt = channelOpts.Last();
            string key = $"ed_{cid}_channel";
            Assert.AreEqual(key, (string)channelOpt["apSegmentLines"][0]);
            foreach (string lang in new[] { "zh-cn", "en-us" })
            {
                string raw = (string)mcLoc[lang][key];
                string expanded = LocalizeDictionary.ExpandChoices(raw, n => n - 1);
                StringAssert.Contains("●AliVe♡Twin", expanded);
                StringAssert.DoesNotContain("{", expanded);
                StringAssert.DoesNotContain("}", expanded);
            }
        }

        Assert.AreEqual("ed_59840_expose_L190", (string)mcEvents["EraDuel_59840_expose"]["events"].Single(n => (string)n["label"] == "start")["line"]);
        Assert.AreEqual("ed_99737_expose_L339", (string)mcEvents["EraDuel_99737_expose"]["events"].Single(n => (string)n["label"] == "start")["line"]);

        var contNodes = mcEvents["EraDuel_79885_contaminate"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.IsTrue((bool?)contNodes["resolve"]["options"][0]["apSilent"] == true);
        Assert.AreEqual("desc", (string)contNodes["resolve"]["options"][0]["apSuccessLabel"]);
        Assert.AreEqual("desc", (string)contNodes["resolve"]["options"][0]["apFailureLabel"]);
        Assert.AreEqual("desc", (string)contNodes["resolve"]["options"][1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("resolve", (string)contNodes["desc"]["UISpec"]?["portraitFromAP"]);
        Assert.AreEqual("flush", (string)contNodes["desc"]["nextEntryLabel"]);
        Assert.IsTrue(contNodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"));
        Assert.AreEqual("closing", (string)contNodes["flush"]["nextEntryLabel"]);
        Assert.AreEqual("ed_79885_contaminate_L350", (string)contNodes["closing"]["line"]);

        foreach (string takeId in new[] { "EraDuel_99730_take_oral", "EraDuel_99730_take_breast", "EraDuel_99730_take_ride" })
        {
            var nodes = mcEvents[takeId]["events"].ToDictionary(n => (string)n["label"]);
            string afterResolve = takeId == "EraDuel_99730_take_breast" ? "bust" : "L146";
            Assert.IsTrue((bool?)nodes["resolve"]["options"][0]["apSilent"] == true, takeId);
            Assert.AreEqual(afterResolve, (string)nodes["resolve"]["options"][0]["apSuccessLabel"], takeId);
            Assert.AreEqual(afterResolve, (string)nodes["resolve"]["options"][0]["apFailureLabel"], takeId);
            Assert.AreEqual(afterResolve, (string)nodes["resolve"]["options"][1]["Results"][0]["arguments"][1], takeId);
            Assert.AreEqual("resolve", (string)nodes["L146"]["UISpec"]?["portraitFromAP"], takeId);
            Assert.AreEqual("flush", (string)nodes["L146"]["nextEntryLabel"], takeId);
            Assert.IsFalse(nodes.ContainsKey("L148"), takeId);
            Assert.IsTrue(nodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"), takeId);
            Assert.AreEqual("completed", (string)nodes["flush"]["nextEntryLabel"], takeId);
        }
        var flipNodes = mcEvents["EraDuel_99730_flip"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.IsTrue((bool?)flipNodes["resolve"]["options"][0]["apSilent"] == true);
        Assert.AreEqual("desc", (string)flipNodes["resolve"]["options"][0]["apSuccessLabel"]);
        Assert.AreEqual("desc", (string)flipNodes["resolve"]["options"][0]["apFailureLabel"]);
        Assert.AreEqual("desc", (string)flipNodes["resolve"]["options"][1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("resolve", (string)flipNodes["desc"]["UISpec"]?["portraitFromAP"]);
        Assert.AreEqual("flush", (string)flipNodes["desc"]["nextEntryLabel"]);
        Assert.IsTrue(flipNodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"));
        Assert.AreEqual("completed", (string)flipNodes["flush"]["nextEntryLabel"]);

        foreach (string key in new[]
        {
            "ed_199631_endPhase_L473", "ed_199631_endPhase_L476", "ed_199631_endPhase_L478", "ed_199631_endPhase_L479",
            "ed_199631_battle_L500", "ed_199631_battle_L502", "ed_199631_battle_L503"
        })
        {
            foreach (string lang in new[] { "zh-cn", "en-us" })
            {
                string raw = (string)supLoc[lang][key];
                StringAssert.Contains("{", raw);
                string first = LocalizeDictionary.ExpandChoices(raw, _ => 0);
                string last = LocalizeDictionary.ExpandChoices(raw, n => n - 1);
                Assert.AreNotEqual(first, last, $"{lang}[{key}] should have distinct choice alternatives");
                StringAssert.DoesNotContain("{", first);
                StringAssert.DoesNotContain("}", last);
            }
        }
    }

    [Test]
    public void MindControlOptionABlockedItemsAndPolishMatchApprovedStructure()
    {
        var evDir = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw");
        var mcEvents = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var mcLoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControl_Events_loc.json")))["Dictionary"]["Entries"];
        var supEvents = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControlSupport_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var supLoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraMindControlSupport_Events_loc.json")))["Dictionary"]["Entries"];

        // #1: 179813_pulse uses real com_sex_eraduel_lust_mark_pulse (2 segs / repeat 6, solo)
        var pulseNodes = supEvents["EraDuel_179813_pulse"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.IsFalse(pulseNodes.ContainsKey("resolve_fallback"));
        var pulseAp = pulseNodes["resolve"]["options"][0]["apPreviews"][0];
        Assert.AreEqual("com_sex_eraduel_lust_mark_pulse", (string)pulseAp["com"]);
        Assert.AreEqual(6, (int)pulseAp["repeat"]);
        Assert.AreEqual("none", (string)pulseAp["receiver"]);
        Assert.AreEqual(2, pulseNodes["resolve"]["options"][0]["apSegmentLines"].Count());

        // #2: 79885_massage uses paired hypnotised caress + card-specific broadcast title
        var msgNodes = mcEvents["EraDuel_79885_massage"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.IsFalse(msgNodes.ContainsKey("resolve_fallback"));
        Assert.AreEqual("com_sex_eraduel_paired_hypnosis_massage", (string)msgNodes["resolve"]["options"][0]["apPreviews"][0]["com"]);
        Assert.AreEqual("ed_79885_channel", (string)msgNodes["broadcast"]["options"][0]["apSegmentLines"][0]);
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            string expanded = LocalizeDictionary.ExpandChoices((string)mcLoc[lang]["ed_79885_channel"], _ => 0);
            StringAssert.Contains("●AliVe♡Twin", expanded);
            StringAssert.DoesNotContain("{", expanded);
        }

        // #3: 79850_overload has 2 opening waits, kneeling/begging, RAND:3 pos, sadist, small, 6 bust bands
        var ovNodes = mcEvents["EraDuel_79850_overload"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual("ed_79850_overload_L114", (string)ovNodes["start"]["line"]);
        Assert.AreEqual("ed_79850_overload_L115", (string)ovNodes["L115"]["line"]);
        Assert.AreEqual("ed_79850_overload_L117", (string)ovNodes["L117"]["line"]);
        Assert.AreEqual("ed_79850_overload_L119", (string)ovNodes["L119"]["line"]);
        Assert.IsTrue(ovNodes.ContainsKey("pos_doggy"));
        Assert.IsTrue(ovNodes.ContainsKey("sadist"));
        Assert.IsTrue(ovNodes.ContainsKey("pos_cowgirl"));
        Assert.IsTrue(ovNodes.ContainsKey("pos_miss"));
        Assert.AreEqual(8, ovNodes["miss_bust"]["options"].Count());

        // #4: 79884_squat & 79884_room restore gender/bust/broadcast/L197 damage closing
        foreach (string id in new[] { "EraDuel_79884_squat", "EraDuel_79884_room" })
        {
            var nodes = supEvents[id]["events"].ToDictionary(n => (string)n["label"]);
            Assert.AreEqual("ed_79884_L147", (string)nodes["start"]["line"]);
            Assert.AreEqual("resolve", (string)nodes["start"]["nextEntryLabel"]);
            Assert.IsTrue((bool?)nodes["resolve"]["options"][0]["apSilent"] == true, id);
            Assert.AreEqual("resolve_ok", (string)nodes["resolve"]["options"][0]["apSuccessLabel"], id);
            Assert.AreEqual("L148", (string)nodes["resolve"]["options"][0]["apFailureLabel"], id);
            Assert.AreEqual("L148", (string)nodes["resolve"]["options"][1]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("L148", (string)nodes["resolve_ok"]["nextEntryLabel"], id);
            Assert.AreEqual("resolve", (string)nodes["L148"]["UISpec"]?["portraitFromAP"], id);
            Assert.IsTrue(nodes.ContainsKey("body"));
            Assert.IsTrue(nodes.ContainsKey("bust_futa"));
            Assert.IsTrue(nodes.ContainsKey("bust_female"));
            Assert.IsTrue(nodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"), id);
            Assert.AreEqual("check_payout", (string)nodes["flush"]["nextEntryLabel"], id);
            Assert.AreEqual("payout", (string)nodes["check_payout"]["options"][0]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("damage", (string)nodes["check_payout"]["options"][1]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("ed_79884_channel", (string)nodes["broadcast"]["line"]);
            Assert.AreEqual("ed_mc_support_payout", (string)nodes["pending"]["line"]);
            Assert.AreEqual("ed_79884_L197", (string)nodes["damage"]["line"]);
        }

        // #5: 99631_convert & 99631_convert_solo have skipOpening, single/multi opening, 2-stage AP
        foreach (string id in new[] { "EraDuel_99631_convert", "EraDuel_99631_convert_solo" })
        {
            var nodes = supEvents[id]["events"].ToDictionary(n => (string)n["label"]);
            Assert.AreEqual("skipOpening", (string)nodes["start"]["options"][0]["option"]);
            Assert.AreEqual("multi", (string)nodes["start"]["options"][1]["option"]);
            Assert.IsTrue(nodes.ContainsKey("m311"));
            Assert.IsTrue(nodes.ContainsKey("s320"));
            Assert.IsTrue(nodes.ContainsKey("stage1"));
            Assert.IsTrue(nodes.ContainsKey("stage2"));
        }

        // #6: 199631_direct, directRide, directSolo restore attacker-side & post-damage closing
        var dirNodes = supEvents["EraDuel_199631_direct"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual("ed_199631_direct_L517", (string)dirNodes["start"]["line"]);
        Assert.IsTrue(dirNodes.ContainsKey("side"));
        Assert.IsTrue(dirNodes.ContainsKey("owner_524"));
        Assert.IsTrue(dirNodes.ContainsKey("target_527"));
        foreach (string id in new[] { "EraDuel_199631_directRide", "EraDuel_199631_directSolo" })
        {
            var nodes = supEvents[id]["events"].ToDictionary(n => (string)n["label"]);
            Assert.IsTrue(nodes.ContainsKey("outcome"));
            Assert.IsTrue(nodes.ContainsKey("defeat_736"));
            Assert.IsTrue(nodes.ContainsKey("low_743"));
            Assert.IsTrue(nodes.ContainsKey("hold_746"));
            Assert.IsTrue(nodes.ContainsKey("master_751"));
        }

        // Polish 7a: 99730_take_breast has 7 bust bands + fallback L146
        var tbNodes = mcEvents["EraDuel_99730_take_breast"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual(8, tbNodes["bust"]["options"].Count());
        foreach (string lbl in new[] { "bust_m2", "bust_m1", "bust_0", "bust_1", "bust_2", "bust_3", "bust_4", "L146" })
        {
            Assert.AreEqual("resolve", (string)tbNodes[lbl]["UISpec"]?["portraitFromAP"], lbl);
            Assert.AreEqual("flush", (string)tbNodes[lbl]["nextEntryLabel"], lbl);
        }
        Assert.IsTrue(tbNodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"));
        Assert.AreEqual("completed", (string)tbNodes["flush"]["nextEntryLabel"]);

        // Polish 7b: 79847_control has optional climax broadcast title suffix
        var c79847 = mcEvents["EraDuel_79847_control"]["events"].Single(n => (string)n["label"] == "resolve");
        var climaxOpt = c79847["options"].Single(o => (string)o["option"] == "execute com_sex_eraduel_expose climax");
        Assert.AreEqual("ed_79847_channel_climax", (string)climaxOpt["apSegmentLines"][0]);
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            string first = LocalizeDictionary.ExpandChoices((string)mcLoc[lang]["ed_79847_channel_climax"], _ => 0);
            string last = LocalizeDictionary.ExpandChoices((string)mcLoc[lang]["ed_79847_channel_climax"], n => n - 1);
            Assert.AreNotEqual(first, last);
            StringAssert.DoesNotContain("{", first);
            StringAssert.DoesNotContain("}", last);
        }
    }
}
