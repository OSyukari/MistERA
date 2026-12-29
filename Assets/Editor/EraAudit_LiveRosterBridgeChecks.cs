using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end live-roster integration tests bridging:
///   OcgDuel (Lua Stage.Notify) -> EraDuelRoster.PrepareDeck (Player duel copy + Bot deck) ->
///   EraDuelRoster.BodyActor / HasDefinedActor -> EraDuelEvents.TryStartTrigger -> real EventUtility / COM execution.
/// Catches integration gaps that unit tests with synthetic non-temporary actors and roster=null cannot see.
/// </summary>
public sealed class EraAudit_LiveRosterBridgeChecks
{
    const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    static readonly MethodInfo PrepareDeckMethod = typeof(EraDuelRoster).GetMethod("PrepareDeck", NonPublicInstance);
    static readonly MethodInfo DuelistBodyMethod = typeof(EraDuelRoster).GetMethod("DuelistBody", NonPublicInstance);
    static readonly MethodInfo BodyActorMethod = typeof(EraDuelRoster).GetMethod("BodyActor", NonPublicInstance);
    static readonly MethodInfo HasDefinedActorMethod = typeof(EraDuelRoster).GetMethod("HasDefinedActor", NonPublicInstance);
    static readonly MethodInfo RemoveDuelActorMethod = typeof(scr_System_CampaignManager).GetMethod("RemoveDuelActor", NonPublicInstance);

    [TearDown]
    public void TearDown() => EraDuelEventAuditHarness.CleanupActors();

    static List<CardsDB.CardInfo> LookupCards(params int[] ids)
    {
        var all = scr_System_Serializer.current.MasterList.Cards.Catalog.AllCards;
        var byId = new Dictionary<int, CardsDB.CardInfo>();
        foreach (var c in all) if (c != null && !byId.ContainsKey(c.id)) byId[c.id] = c;
        var result = new List<CardsDB.CardInfo>(ids.Length);
        foreach (int id in ids)
        {
            Assert.IsTrue(byId.TryGetValue(id, out var card), $"Card {id} must exist in MasterList.Cards");
            result.Add(card);
        }
        return result;
    }

    static EraDuelRoster CreateLiveRoster(Character_Trainable botOpponent, int[] playerDeckIds, int[] botDeckIds, bool practice = false)
    {
        var all = scr_System_Serializer.current.MasterList.Cards.Catalog.AllCards;
        var roster = new EraDuelRoster();
        roster.Configure(all);
        roster.BindDuelist(0, 0); // persistent Player (RefID 0)
        roster.BindDuelist(1, botOpponent.RefID);

        var playerDeck = LookupCards(playerDeckIds);
        var botDeck = LookupCards(botDeckIds);
        foreach (var _ in (IEnumerable<int>)PrepareDeckMethod.Invoke(roster, new object[] { playerDeck, 0, practice })) { }
        foreach (var _ in (IEnumerable<int>)PrepareDeckMethod.Invoke(roster, new object[] { botDeck, 1, practice })) { }
        return roster;
    }

    static void ReleaseRoster(EraDuelRoster roster)
    {
        if (roster == null) return;
        var campaign = scr_System_CampaignManager.current;
        roster.Release(a =>
        {
            if (a != null) RemoveDuelActorMethod?.Invoke(campaign, new object[] { a });
        });
    }

    static Character_Trainable DuelistBody(EraDuelRoster roster, int seat)
    {
        var body = (Character_Trainable)DuelistBodyMethod.Invoke(roster, new object[] { seat });
        if (body != null) body.Stats.DebugForceConscious = true;
        return body;
    }

    static Character_Trainable MakeCardBody(EraDuelRoster roster, int physicalId, Character_Trainable identity, string gender, int printedCode)
    {
        var card = LookupCards(printedCode)[0];
        var body = (Character_Trainable)BodyActorMethod.Invoke(roster, new object[] { physicalId, identity, gender, 0, card, null });
        if (body != null) body.Stats.DebugForceConscious = true;
        return body;
    }

    static bool HasDefined(EraDuelRoster roster, Character_Trainable actor) =>
        (bool)HasDefinedActorMethod.Invoke(roster, new object[] { actor });

    static Dictionary<string, List<Character_Trainable>> MakeScopes(
        Character_Trainable owner, Character_Trainable opp,
        Character_Trainable source, Character_Trainable target)
    {
        var all = new List<Character_Trainable>();
        void Add(Character_Trainable c) { if (c != null && !all.Contains(c)) all.Add(c); }
        Add(owner); Add(opp); Add(source); Add(target);
        return new Dictionary<string, List<Character_Trainable>>
        {
            ["duelOwner"] = owner != null ? new List<Character_Trainable> { owner } : new List<Character_Trainable>(),
            ["duelOpponent"] = opp != null ? new List<Character_Trainable> { opp } : new List<Character_Trainable>(),
            ["duelSource"] = source != null ? new List<Character_Trainable> { source } : new List<Character_Trainable>(),
            ["duelTargets"] = target != null ? new List<Character_Trainable> { target } : new List<Character_Trainable>(),
            ["duelAll"] = all
        };
    }

    [Test]
    public void LiveRosterBridge_BotDefinedCharactersTriggerKaikanjuAndMikanko_GenericTemporaryStaysSkipped()
    {
        EraDuelEventAuditHarness.EnsureBooted();
        scr_System_CampaignManager.current.Player.SetName("John", "", "", "");
        var rayeBot = EraDuelEventAuditHarness.CreateActor("RayeBot", isMale: false);

        // Seat 0: Player with Kaikanju + Mikanko + Argostars; Seat 1: Raye Bot with Ecclesia (60303688),
        // Fleurdelis (69680031), and a generic temporary male monster (39891 Jaoak).
        var roster = CreateLiveRoster(
            rayeBot,
            playerDeckIds: new[] { 39890, 39891, 59770, 79500, 79545, 99578 },
            botDeckIds: new[] { 60303688, 69680031, 39891 },
            practice: false);
        try
        {
            var playerBody = DuelistBody(roster, 0);
            var botBody = DuelistBody(roster, 1);
            Assert.IsNotNull(playerBody, "Player DuelistBody(0) must resolve");
            Assert.AreNotEqual(0, playerBody.RefID, "Live duel Player body must be a duel copy (RefID != 0)");
            var socialId = (Character_Trainable)typeof(Character_Trainable).GetProperty("SocialIdentity", NonPublicInstance).GetValue(playerBody);
            Assert.AreEqual(0, socialId.RefID, "Player duel copy must keep SocialIdentity.RefID == 0");

            // Bot's Ecclesia & Fleurdelis are temporary actors with dedicated templates -> HasDefinedActor must be true
            var ecclesiaId = roster.Resolve(60303688, ownerSeat: 1);
            var fleurId = roster.Resolve(69680031, ownerSeat: 1);
            var genericBeastId = roster.Resolve(39891, ownerSeat: 1);
            Assert.IsNotNull(ecclesiaId, "Bot's Dogmatika Ecclesia (60303688) must be prepared");
            Assert.IsNotNull(fleurId, "Bot's Dogmatika Fleurdelis (69680031) must be prepared");
            Assert.IsNotNull(genericBeastId, "Bot's generic 39891 must be prepared");

            Assert.IsTrue(ecclesiaId.isTemporaryActor, "Bot Ecclesia is a temporary actor (bot has no persistent spirits)");
            Assert.IsTrue(HasDefined(roster, ecclesiaId), "Dedicated-template Ecclesia must pass HasDefinedActor");
            Assert.IsTrue(HasDefined(roster, fleurId), "Dedicated-template Fleurdelis must pass HasDefinedActor");
            Assert.IsTrue(genericBeastId.isTemporaryActor, "Generic 39891 is temporary");
            Assert.IsFalse(HasDefined(roster, genericBeastId), "Generic unnamed monster must remain ineligible (HasDefinedActor == false)");

            // 1. Live Lua -> Roster -> EraDuelEvents bridge for 59770:transform on Bot's Dogmatika Ecclesia (60303688)
            string lua59770 = @"
EraGenderTable={[60303688]=1,[39891]=2,[59770]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39890,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59770,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
            bool did59770 = false;
            var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua59770, (p, _) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand && !did59770)
                {
                    int sp = EraDuelEventAuditHarness.FindSpSummon(p, 59770);
                    if (sp >= 0) { did59770 = true; return p.SpSummon(sp); }
                    return null;
                }
                if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
                return EraDuelEventAuditHarness.DefaultSelect(p);
            });
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59770:transform", out var tfHit), "Lua must emit duel:59770:transform");
            Assert.AreEqual(60303688, tfHit.FirstTarget, "59770:transform must carry Ecclesia (60303688)");

            var preceliaBody = MakeCardBody(roster, 501, roster.Resolve(tfHit.FirstTarget, ownerSeat: 1), "Female", 59770);
            EraDuelEventAuditHarness.RunDuelEvent(59770, "transform", preceliaBody,
                MakeScopes(playerBody, botBody, preceliaBody, preceliaBody), roster: roster)
                .AssertSucceeded("End-to-end 59770:transform through live EraDuelRoster on Bot's Ecclesia");

            // 2. Generic unnamed monster (39891) used as 59770 model must stay skipped through live roster
            var genericModelBody = MakeCardBody(roster, 502, genericBeastId, "Female", 59770);
            Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59770, "transform", genericModelBody,
                MakeScopes(playerBody, botBody, genericModelBody, genericModelBody), roster: roster).Started,
                "59770:transform on generic unnamed monster must stay skipped");

            // 3. Mikanko 79500:activate with live Player duel copy (John) + live Bot Fleurdelis:
            //    no SoftEvent unprotected-sex permission abort and no Player Kojo bleed.
            var fleurBody = MakeCardBody(roster, 503, fleurId, "Female", 69680031);
            var mikankoRes = EraDuelEventAuditHarness.RunDuelEvent(79500, "activate", playerBody,
                MakeScopes(playerBody, botBody, playerBody, fleurBody), roster: roster);
            mikankoRes.AssertSucceeded("End-to-end Mikanko 79500:activate with live Player duel copy + Bot Fleurdelis");
            foreach (var line in mikankoRes.Lines)
                Assert.IsFalse(line != null && line.Contains("John软着声音"),
                    "Player duel copy must not emit NPC kojo when narrative subject is Fleurdelis: " + line);

            // 4. Argostars Continuous Trap (99578) must be prepared in live roster and pass HasDefinedActor
            var trapActor = roster.Resolve(99578, ownerSeat: 0);
            Assert.IsNotNull(trapActor, "Argostars Continuous Trap 99578 must be prepared in live roster");
            Assert.IsTrue(HasDefined(roster, trapActor), "Argostars Continuous Trap 99578 must pass HasDefinedActor");
        }
        finally
        {
            ReleaseRoster(roster);
        }
    }

    [Test]
    public void ExactGender_UsesPenisAndVaginaOrgans_AndAllowsWombPrisonForUndeterminedAndFutanari()
    {
        EraDuelEventAuditHarness.EnsureBooted();

        var femaleUndet = EraDuelEventAuditHarness.CreateActor("UndetVagina", isMale: false);
        femaleUndet.Appearance = Humanoid_GenderAppearance.Ambiguous;
        Assert.AreEqual("Female", EraDuelRoster.ExactGender(femaleUndet), "Vagina only with Ambiguous appearance -> Female");

        var futaUndet = EraDuelEventAuditHarness.CreateActor("UndetFuta", isMale: false, futanari: true);
        futaUndet.Appearance = Humanoid_GenderAppearance.Ambiguous;
        Assert.AreEqual("Futanari", EraDuelRoster.ExactGender(futaUndet), "Penis + Vagina with Ambiguous appearance -> Futanari");

        var maleActor = EraDuelEventAuditHarness.CreateActor("MalePenis", isMale: true);
        Assert.AreEqual("Male", EraDuelRoster.ExactGender(maleActor), "Penis only -> Male");

        var femaleAppPenisOnly = EraDuelEventAuditHarness.CreateActor("FemAppPenisOnly", isMale: true);
        femaleAppPenisOnly.Appearance = Humanoid_GenderAppearance.Female;
        Assert.AreEqual("Male", EraDuelRoster.ExactGender(femaleAppPenisOnly), "Penis only without vagina -> Male");

        // Verify 79450 (胎狱) allows player-target start in Lua for both Undetermined+Vagina and Undetermined+Futanari
        foreach (var actor in new[] { femaleUndet, futaUndet })
        {
            int gCode = OcgEraCards.GenderCode(EraDuelRoster.ExactGender(actor));
            string lua = $@"
EraDuelistCode={{[0]=100068,[1]=100069}}
EraGenderTable={{[100068]={gCode},[100069]=2}}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79450,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59451,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59451,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59451,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
            bool act = false;
            var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand && !act)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79450);
                    if (idx >= 0) { act = true; return p.Activate(idx); }
                    return null;
                }
                if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
                return EraDuelEventAuditHarness.DefaultSelect(p);
            });
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179450:player_start", out _),
                $"79450 must trigger duel:179450:player_start for {actor.FirstName} (gender={EraDuelRoster.ExactGender(actor)})");
        }
    }
}
