using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 15 EraDogmarra, 6 EraBranded, and 1 EraOriginalBranded Lua scripts,
// plus OCG <-> ERA setcode interoperability (Dogmatika/Dogmarra, Branded, Despia, Bystial, Ecclesia, Quem, Fleurdelis)
// and ownership-rewrite ("duel:0:obtain_card") narration events.
public class OcgDogmatikaBrandedChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string nsfwDir = Path.Combine(data, "Cards", "ERAOCG_nsfw");
        string origDir = Path.Combine(data, "Cards", "ERAOCG_original");
        string ocgDir = Path.Combine(data, "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(nsfwDir, "EraDogmarra.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(nsfwDir, "EraBranded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(nsfwDir, "EraSealedToys.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(origDir, "EraOriginalBranded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Dogmatika.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "DogmaSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "AlbazSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "OCGSynchro.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide,
        int maxSteps = 80, Action<TriggerHit> onHit = null, Action<byte> onConfirmedZone = null)
    {
        Init();
        string name = "ocgdogmabranded_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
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
                    if (b[o] == OcgMsg.ConfirmCards && onConfirmedZone != null && b[o + 1] == 0)
                    {
                        // Each confirmed record contains code, controller, location and sequence.
                        for (int i = 0; i < b[o + 3]; i++)
                            onConfirmedZone(b[o + 4 + i * 7 + 5]);
                    }
                    else if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out int player, vals);
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            Counters = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = vals.Count > 2 ? vals[2] : 0,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
                        });
                        onHit?.Invoke(hits[hits.Count - 1]);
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
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits);
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    static int FindCard(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Cards.Count; i++) if (p.Cards[i].Card.Code == code) return i;
        return -1;
    }

    static int CountMZone(OcgPlayerBoard pb, uint code)
    {
        int n = 0;
        foreach (var c in pb.MZone) if (c != null && c.Code == code) n++;
        return n;
    }

    static int CountZone(List<OcgCardInfo> list, uint code)
    {
        int n = 0;
        foreach (var c in list) if (c != null && c.Code == code) n++;
        return n;
    }

    static OcgReply DefaultSelect(OcgPrompt p)
    {
        if (p.Kind == OcgPromptKind.SelectPosition)
        {
            byte pos = 1;
            for (byte bit = 1; bit <= 8; bit <<= 1) if ((p.Mask & bit) != 0) { pos = bit; break; }
            return p.Position(pos);
        }
        if (p.Kind == OcgPromptKind.SelectPlace)
        {
            var places = new List<OcgPlace>();
            p.AvailablePlaces(places);
            return p.Place(new[] { places[0] });
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable && p.Cards.Count == 0) return p.Finish();
            return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public void GeneratedKamaTokensHonorOwnerGenderAndRitualRestrictions()
    {
        Init();
        var ids = new uint[] { 79775, 39770 };
        var table = OcgDuelHost.GenderTable(ids, null);
        Assert.AreEqual(OcgEraCards.GenderFemale, table[159773]);
        Assert.AreEqual(OcgEraCards.GenderFemale, table[179776]);
        var linked = OcgDuelHost.GenderTable(ids, new Dictionary<int, string> { [159773] = "Male" });
        Assert.AreEqual(OcgEraCards.GenderMale, linked[159773]);
        string lua = @"
EraGenderTable={[159773]=" + linked[159773] + @",[179776]=" + table[179776] + @"}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79775,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39770,0,0,LOCATION_HAND,1,POS_FACEUP)
Debug.AddCard(159773,0,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local t=Debug.AddCard(179776,0,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local lock=Effect.CreateEffect(t)
lock:SetType(EFFECT_TYPE_SINGLE)
lock:SetCode(EFFECT_CANNOT_BE_RITUAL_MATERIAL)
lock:SetValue(1)
t:RegisterEffect(lock)";
        bool checkedIdle = false;
        RunScenario(lua, (p, i) =>
        {
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            checkedIdle = true;
            Assert.Less(FindAct(p, 79775), 0);
            return null;
        });
        Assert.IsTrue(checkedIdle);
    }

    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(false, true)]
    public void BrandTokenOnOpponentFieldSupportsQuemAndSabbat(bool fusion, bool recover)
    {
        Init();
        uint[] opening = fusion ? new uint[] { 79776 } : new uint[] { 79776, 79775 };
        uint[] main = fusion ? new uint[] { 79776, 39773, 79776 } : new uint[] { 79776, 79775, 39770, 79776 };
        uint[] extra = fusion ? new uint[] { 59773 } : Array.Empty<uint>();
        using var host = new OcgDuelHost(79776, new[] { main, main }, new[] { extra, extra }, 0, false, false,
            startHand: opening.Length, topCards: new[] { opening, opening },
            genders: OcgDuelHost.GenderTable(main, null));
        host.Advance();
        int action = 0;
        uint summoned = fusion ? 59773u : 39770u;
        bool offered = false;
        for (int i = 0; i < 80 && host.AwaitingHuman; i++)
        {
            var p = host.Prompt;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (action == (fusion ? 3 : 2)) break;
                if (action == 1) Assert.AreEqual(1, CountMZone(host.Board.Players[1], 179776));
                if (fusion && action == 1)
                {
                    int summon = p.Summonable.FindIndex(card => card.Code == 39773);
                    Assert.GreaterOrEqual(summon, 0);
                    host.Reply(p.Summon(summon));
                }
                else
                {
                    uint code = action == 0 ? 79776u : fusion ? 39773u : 79775u;
                    int act = FindAct(p, code);
                    Assert.GreaterOrEqual(act, 0, "Cannot activate " + code);
                    host.Reply(p.Activate(act));
                }
                action++;
            }
            else if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == summoned)
            {
                // Makara can add this material to hand and Papiyas can revive it.
                Assert.AreEqual(1, CountZone(host.Board.Players[0].Grave, 179776), "Material reaches its owner's GY");
                offered = true;
                host.Reply(recover ? p.Yes() : p.No());
            }
            else if (p.Kind == OcgPromptKind.SelectChain) host.Reply(p.Pass());
            else if (offered && recover && p.Kind == OcgPromptKind.SelectCard && FindCard(p, 179776) >= 0)
                host.Reply(p.Select(new[] { FindCard(p, 179776) }));
            else host.Reply(DefaultSelect(p));
        }
        Assert.AreEqual(1, CountMZone(host.Board.Players[0], summoned));
        Assert.IsTrue(offered, "Expected the on-summon recovery effect");
        Assert.AreEqual(0, CountMZone(host.Board.Players[1], 179776));
        Assert.AreEqual(recover ? 0 : 1, CountZone(host.Board.Players[0].Grave, 179776));
        Assert.AreEqual(recover && fusion ? 1 : 0, CountZone(host.Board.Players[0].Hand, 179776));
        Assert.AreEqual(recover && !fusion ? 1 : 0, CountMZone(host.Board.Players[0], 179776));
        Assert.AreEqual(0, CountZone(host.Board.Players[1].Grave, 179776));
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    [Test]
    public void AllEraAndOcgDogmatikaBrandedDespiaCardsSupported()
    {
        Init();
        uint[] eraIds =
        {
            39770, 39771, 39772, 39773, 39774, 39775, 39776,
            59773, 59774, 59775, 79775, 79776, 79777, 99770, 99771,
            39630, 39633, 39634, 59740, 79778, 79779, 50617
        };
        foreach (uint id in eraIds)
            Assert.IsTrue(OcgDuelHost.Supports(id), "ERA card unsupported: " + id);

        Assert.IsTrue(OcgLibrary.TryGetCard(79775, out var sabbat));
        Assert.AreNotEqual(0u, sabbat.type & OcgEraCards.TypeRitual, "79775 should have TypeRitual");
        foreach (uint tid in new uint[] { 39773, 39630, 39633, 39634 })
        {
            Assert.IsTrue(OcgLibrary.TryGetCard(tid, out var row));
            Assert.AreNotEqual(0u, row.type & OcgEraCards.TypeTuner, "Tuner missing on " + tid);
        }

        string ocgDir = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data", "Cards", "OCG");
        foreach (string fn in new[] { "Dogmatika.json", "DogmaSupport.json", "Branded.json", "BrandedSupport.json", "AlbazSupport.json" })
        {
            foreach (var c in OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, fn)))
            {
                if (string.Equals(c.type, "Token", StringComparison.OrdinalIgnoreCase)) continue;
                Assert.IsTrue(OcgDuelHost.Supports((uint)c.id), $"OCG card {c.id} in {fn} unsupported");
            }
        }
    }

    [Test]
    public void Era39770_Papiyas_StealOwnershipAndDiscardSearch()
    {
        string lua = @"
EraGenderTable={[39770]=2,[60303688]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79775,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39770,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 79775);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 39770);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 39770), "Papiyas Ritual Summoned via 79775");
        Assert.AreEqual(1, CountMZone(board.Players[0], 60303688), "Opponent GY Ecclesia stolen & summoned to P0 field");
        Assert.GreaterOrEqual(CountZone(board.Players[1].Removed, 60303688), 1, "Opponent's original card banished face-down");
        Assert.IsTrue(HasHit(hits, "duel:79775:ritual", out _), "79775 ritual trigger fired");
        Assert.IsTrue(HasHit(hits, "duel:0:obtain_card", out var obs), "obtain_card fired on ownership steal");
        Assert.AreEqual(60303688, obs.Doer, "obtain_card reports obtained card code");
        Assert.IsTrue(HasHit(hits, "duel:39770:reclaim", out _), "39770 reclaim trigger fired");
    }

    [Test]
    public void Era39771_Ananda_PlaceInSZoneBoostsFemales()
    {
        string lua = @"
EraGenderTable={[60303688]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39771,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool placed = false;
        var (board, _) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!placed)
                {
                    int act = FindAct(p, 39771);
                    if (act >= 0) { placed = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        int eccAtk = 0;
        foreach (var m in board.Players[0].MZone) if (m != null && m.Code == 60303688) eccAtk = m.Attack;
        Assert.AreEqual(2500, eccAtk, "Ecclesia boosted 1500 -> 2500 while Ananda is in S/T Zone");
    }

    [Test]
    public void Era39772_Killer_DonateAndPurge()
    {
        string lua = @"
EraGenderTable={[39772]=2,[60303688]=1,[59773]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39772,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39772,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79776,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(59773,1,1,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stepAct = 0;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stepAct < 2)
                {
                    int act = FindAct(p, 39772);
                    if (act >= 0) { stepAct++; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[1], 60303688), "Donated Ecclesia to opponent field");
        Assert.AreEqual(1, CountZone(board.Players[1].Grave, 59773), "Purged female from opponent Extra Deck");
        Assert.IsFalse(HasHit(hits, "duel:39772:donate", out _), "Donation has no source action");
        Assert.IsTrue(HasHit(hits, "duel:39772:purge", out _));
    }

    [Test]
    public void Era39773_59773_QuemFusesMakaraAndSpawnsTokens()
    {
        string lua = @"
EraGenderTable={[39773]=1,[60303688]=1,[59773]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39773,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59773,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79776,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool fused = false, tokenized = false;
        var (board, _) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!fused)
                {
                    int act = FindAct(p, 39773);
                    if (act >= 0) { fused = true; return p.Activate(act); }
                }
                if (!tokenized)
                {
                    int act = FindAct(p, 59773);
                    if (act >= 0) { tokenized = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 59773);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountZone(board.Players[0].Hand, 79776) + CountZone(board.Players[0].Hand, 39773), "Makara ① recovered Dogmarra card from GY");
        Assert.AreEqual(3, CountMZone(board.Players[1], 159773), "Makara ② spawned 3 Kama Tokens on opponent field");
    }

    [Test]
    public void Era39774_39776_59775_ParvatiCallsAlbazAndFusesWarden()
    {
        string lua = @"
EraGenderTable={[39774]=1,[39776]=2,[60303688]=1,[59775]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39774,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39776,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59775,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59773,1,1,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool ssParvati = false, fused = false;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ssParvati)
                {
                    int act = FindAct(p, 39774);
                    if (act >= 0) { ssParvati = true; return p.Activate(act); }
                }
                if (!fused)
                {
                    int act = FindAct(p, 39776);
                    if (act >= 0) { fused = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 39774);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 59775), "Vahana Albaz fused into The Warden & The Pet using OCG/ERA Ecclesia");
        Assert.IsTrue(HasHit(hits, "duel:39774:callPet", out _), "Parvati called Vahana Albaz");
    }

    [Test]
    public void Era39775_Durga_QuickSummonNegatesAndRecoversOcgEcclesia()
    {
        string lua = @"
EraGenderTable={[39775]=1,[60303688]=1,[68468459]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39775,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(68468459,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 39775);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(1); // SS from GY
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 39775), "Durga summoned");
        Assert.AreEqual(1, CountMZone(board.Players[0], 60303688), "Recovered official OCG Ecclesia (Virtuous Maiden)");
        Assert.IsTrue(HasHit(hits, "duel:39775:knight", out _));
    }

    [Test]
    public void Era59774_Sarasvati_DebuffsOpponentMale()
    {
        string lua = @"
EraGenderTable={[59774]=1,[60303688]=1,[68468459]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59774,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(60303688,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(68468459,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        var (board, _) = RunScenario(lua, (p, idx) => null);
        int albazAtk = 0;
        foreach (var m in board.Players[1].MZone) if (m != null && m.Code == 68468459) albazAtk = m.Attack;
        Assert.AreEqual(1200, albazAtk, "Opponent Male Albaz lost 600 ATK (2 GY females * 300)");
    }

    [Test]
    public void LegacyInterrogationReportsBothMatchingCards()
    {
        EraDogmarraChecks.Inspection(MistEra.Duels.EraDuelHost.LoadDeck("EraDogmarra"));
    }

    [TestCase(1, false)]
    [TestCase(2, true)]
    [TestCase(3, true)]
    public void InterrogationReportMatchesRevealedZones(int copies, bool deck)
    {
        string lua = @"
EraGenderTable={[60303688]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99771,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(68468459,1,1,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39773,1,1,LOCATION_DECK,0,POS_FACEDOWN)
";
        if (copies >= 2) lua += "Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)\n";
        if (copies >= 3) lua += "Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)\n";
        var zones = new List<byte>();
        bool activated = false;
        var (_, hits) = RunScenario(lua + "Debug.ReloadFieldEnd()", (p, _) =>
        {
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            if (activated) return null;
            activated = true;
            int index = FindAct(p, 99771);
            Assert.GreaterOrEqual(index, 0);
            return p.Activate(index);
        }, onConfirmedZone: zones.Add);
        Assert.IsTrue(HasHit(hits, "duel:99771:inspect", out var hit));
        Assert.AreEqual(copies, hit.Counters);
        Assert.IsTrue(zones.Contains(OcgLocation.Hand));
        Assert.AreEqual(deck, zones.Contains(OcgLocation.Deck));
        var values = new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { hit.Counters.ToString() } };
        typeof(EraDuelEvents).GetMethod("DogmarraBranch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Invoke(null, new object[] { 99771, "inspect", null, values });
        Assert.AreEqual(deck ? "all" : "hand", values["dogmarraBranch"][0]);
    }

    [Test]
    public void Era79776_79777_99770_99771_SpellTrapSuite()
    {
        string lua = @"
EraGenderTable={[39773]=1,[60303688]=1,[68468459]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79776,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79777,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(99771,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(68468459,0,0,LOCATION_HAND,1,POS_FACEUP)
Debug.AddCard(39773,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        int acts = 0;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (acts == 0) { int a = FindAct(p, 79776); if (a >= 0) { acts++; return p.Activate(a); } }
                if (acts == 1) { int a = FindAct(p, 79777); if (a >= 0) { acts++; return p.Activate(a); } }
                if (acts == 2) { int a = FindAct(p, 99771); if (a >= 0) { acts++; return p.Activate(a); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
            {
                int iAlbaz = FindCard(p, 68468459);
                if (iAlbaz >= 0) return p.Select(new[] { iAlbaz });
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[1], 179776), "79776 summoned Kama Token to opponent field");
        Assert.AreEqual(1, CountZone(board.Players[0].Hand, 39773), "79776 searched Dogmarra monster");
        Assert.AreEqual(1, CountMZone(board.Players[0], 60303688), "79777 stole opponent's Ecclesia onto P0 field");
        Assert.AreEqual(1, CountZone(board.Players[0].Grave, 60303688), "99771 stole opponent's GY Ecclesia into P0 GY");
        Assert.IsTrue(HasHit(hits, "duel:79777:transfer", out _));
        Assert.IsTrue(HasHit(hits, "duel:99771:inspect", out var inspection));
        Assert.AreEqual(1, inspection.Counters, "same-name copies after transfer");
        Assert.IsTrue(HasHit(hits, "duel:0:obtain_card", out _));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LubellionReactsOnBothFieldsOncePerEnteredPhase(bool directEnd)
    {
        const string lua = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59740,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(59740,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()
";
        var phases = new[] { new List<string>(), new List<string>() };
        string entering = "Main1";
        RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (entering == "End") return null;
                entering = directEnd || entering == "Main2" ? "End" : "Battle";
                return entering == "End" ? p.EndPhase() : p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                entering = "Main2";
                return p.Main2();
            }
            return p.Kind == OcgPromptKind.SelectChain ? p.Pass() : DefaultSelect(p);
        }, onHit: hit =>
        {
            if (hit.Id != "duel:59740:reaction") return;
            Assert.AreEqual(59740, hit.Doer);
            Assert.AreEqual(0, hit.TargetCount, "Saints come from the controller's deck, not the field");
            phases[hit.Seat].Add(entering);
        });
        foreach (var actual in phases)
            CollectionAssert.AreEqual(directEnd ? new[] { "End" } : new[] { "Battle", "Main2", "End" }, actual);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LubellionRevivalIsSeparateFromTheSealedToyReaction(bool negate)
    {
        const string toy = @"
Debug.AddCard(59740,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39609,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(79643,1,1,LOCATION_SZONE,0,POS_FACEUP,true)
";
        string lua = @"
EraGenderTable={[60303688]=1,[95515789]=1,[24915933]=1,[59740]=2}
EraDuelistCode={[0]=62962630,[1]=60303688}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59740,0,0,LOCATION_GRAVE,0,POS_FACEUP,true)
Debug.AddCard(60303688,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(95515789,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(24915933,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
" + (negate ? toy : "") + "Debug.ReloadFieldEnd()";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (activated) return null;
                int index = FindAct(p, 59740);
                Assert.GreaterOrEqual(index, 0);
                activated = true;
                return p.Activate(index);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int index = FindAct(p, 79643);
                return index < 0 ? p.Pass() : p.Chain(index);
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(activated);
        Assert.AreEqual(negate ? 0 : 1, CountMZone(board.Players[0], 59740));
        foreach (uint material in new uint[] { 60303688, 95515789, 24915933 })
            Assert.AreEqual(negate ? 0 : 1, CountZone(board.Players[0].Grave, material));
        Assert.IsFalse(HasHit(hits, "duel:59740:revive", out _));
        var reactions = hits.FindAll(h => h.Id == "duel:59740:reaction");
        Assert.AreEqual(negate ? 1 : 0, reactions.Count);
        if (negate) Assert.AreEqual(1, reactions[0].Seat);
    }

    [Test]
    public void Era39630_79778_59740_CrimsonBrandedCombo()
    {
        string lua = @"
EraGenderTable={[39630]=1,[60303688]=1,[62962630]=2,[68468459]=2,[59740]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79778,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39630,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(62962630,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_DECK,2,POS_FACEDOWN)
Debug.AddCard(59740,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stage = 0;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0) { int a = FindAct(p, 79778); if (a >= 0) { stage++; return p.Activate(a); } }
                if (stage == 1) { int a = FindAct(p, 39630); if (a >= 0) { stage++; return p.Activate(a); } }
                if (stage == 2) { int a = FindAct(p, 39630); if (a >= 0) { stage++; return p.Activate(a); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int a = FindAct(p, 39630);
                return a >= 0 ? p.Chain(a) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int i39630 = FindCard(p, 39630);
                if (i39630 >= 0) return p.Select(new[] { i39630 });
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 59740), "79778 -> 39630 -> Aluber equip -> Quick Fusion into 59740 Lubellion");
        Assert.IsTrue(HasHit(hits, "duel:39630:equip", out var eq));
        Assert.AreEqual(39630, eq.Doer, "39630 Ecclesia is doer on 39630 equip (oral/paizuri service)");
        Assert.AreEqual(62962630, eq.FirstTarget, "Aluber is receiver on 39630 equip");
    }

    [Test]
    public void Era39630_FiresOnEquipAndSubsequentPhaseReactions()
    {
        const string lua = @"
EraGenderTable={[39630]=1,[62962630]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39630,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(62962630,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        var phases = new List<string>();
        string stage = "Equip";
        bool summoned = false;
        RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    summoned = true;
                    return p.Summon(0);
                }
                if (stage == "End") return null;
                stage = stage == "Main2" ? "End" : "Battle";
                return stage == "End" ? p.EndPhase() : p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                stage = "Main2";
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int a = FindAct(p, 39630);
                return a >= 0 ? p.Chain(a) : p.Pass();
            }
            return DefaultSelect(p);
        }, onHit: hit =>
        {
            if (hit.Id != "duel:39630:equip") return;
            Assert.AreEqual(39630, hit.Doer);
            Assert.AreEqual(62962630, hit.FirstTarget);
            phases.Add(stage);
        });
        CollectionAssert.AreEqual(new[] { "Equip", "Battle", "Main2", "End" }, phases);
    }

    [Test]
    public void Era39633_39634_79779_SeedbagAndBystialSummon()
    {
        string lua = @"
EraGenderTable={[39633]=1,[39634]=1,[62962630]=2,[33854624]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(62962630,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79779,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39633,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39634,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(33854624,0,0,LOCATION_DECK,2,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stage = 0;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0) { int a = FindAct(p, 79779); if (a >= 0) { stage++; return p.Activate(a); } }
                if (stage == 1) { int a = FindAct(p, 79779); if (a >= 0) { stage++; return p.Activate(a); } }
                if (stage == 2) { int a = FindAct(p, 39634); if (a >= 0) { stage++; return p.Activate(a); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int a = FindAct(p, 39634);
                return a >= 0 ? p.Chain(a) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int iMag = FindCard(p, 33854624);
                if (iMag >= 0) return p.Select(new[] { iMag });
                int i39633 = FindCard(p, 39633);
                if (i39633 >= 0) return p.Select(new[] { i39633 });
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 33854624),
            $"Seedbag Kitt summoned Bystial Magnamhut from Deck (stage={stage}, szone={board.Players[0].SZone[0]?.Code}/{board.Players[0].SZone[1]?.Code}, hand={board.Players[0].Hand.Count}, grave={board.Players[0].Grave.Count})");
        Assert.IsTrue(HasHit(hits, "duel:39634:seed", out _));
        int magAtk = 0;
        foreach (var m in board.Players[0].MZone) if (m != null && m.Code == 33854624) magAtk = m.Attack;
        Assert.Greater(magAtk, 2500, "79779 boosted Dragon Magnamhut ATK by 200 per Seed Counter");
    }

    [Test]
    public void Era39633_MultiMalePlaceBatchesOnceAndBirthReportsPreRemovalCounters()
    {
        string lua = @"
EraGenderTable={[39633]=1,[62962630]=2,[33854624]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(62962630,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(33854624,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39633,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(33854624,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stage = 0;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0) { int a = FindAct(p, 39633); if (a >= 0) { stage++; return p.Activate(a); } }
                if (stage == 1) { int a = FindAct(p, 39633); if (a >= 0) { stage++; return p.Activate(a); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var places = hits.FindAll(h => h.Id == "duel:39633:place");
        Assert.AreEqual(1, places.Count, "39633 placement with two field males emits one batched notification");
        Assert.AreEqual(2, places[0].TargetCount, "Batched placement notification carries both field males");
        Assert.IsTrue(HasHit(hits, "duel:39633:birth", out var birth));
        Assert.AreEqual(2, birth.Counters, "39633 birth reports pre-removal Seed Counter count (2 > 0)");
    }

    [Test]
    public void Era50617_OriginalAlbaLos_ContactFusionAndNegate()
    {
        string lua = @"
EraGenderTable={[50617]=2,[33854624]=2,[68468459]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(33854624,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(50617,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(87746184,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, _) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSp(p, 50617);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 50617), "50617 Contact Fusion Summoned by sending Bystial + Albaz");
    }

    [Test]
    public void Era39775_Durga_KnightTriggerFiresWithFemaleOnlyOpponent()
    {
        string lua = @"
EraGenderTable={[39775]=1,[60303688]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39775,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 39775);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(1);
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 39775), "Durga summoned against female-only board");
        Assert.IsTrue(HasHit(hits, "duel:39775:knight", out _), "JP 39775 L185-197 fires unconditionally after Special Summon");
    }

    [Test]
    public void Era39776_VahanaAlbaz_ConvertTriggerFiresOnLightFusion()
    {
        string lua = @"
EraGenderTable={[39774]=1,[39776]=2,[59775]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39774,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39776,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59775,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool fused = false;
        var (board, hits) = RunScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!fused)
                {
                    int act = FindAct(p, 39776);
                    if (act >= 0) { fused = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 59775), "LIGHT Fusion Monster 59775 summoned");
        Assert.IsTrue(HasHit(hits, "duel:39776:convert", out _), "JP 39776 L197-212 fires on any successful Fusion Summon, including LIGHT");
    }

    [Test]
    public void EraDogmarra_NarrationAndClosureInvariants()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string evPath = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraDogmarra_Events.json");
        string locPath = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraDogmarra_Events_loc.json");
        var evRoot = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(evPath));
        var locRoot = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(locPath));

        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            var entries = (Newtonsoft.Json.Linq.JObject)locRoot["Dictionary"]["Entries"][lang];
            string knight195 = (string)entries["ed_39775_knight_L195"];
            var masterLines = new HashSet<string>();
            for (int i = 0; i < 3; i++)
            {
                string line = (string)entries[$"ed_59775_endPhase_master_L195_v{i}"];
                Assert.IsFalse(string.IsNullOrWhiteSpace(line), $"{lang} L195_v{i} missing");
                Assert.AreNotEqual(knight195, line, $"{lang} 59775 L195_v{i} must not duplicate 39775 L195");
                StringAssert.Contains("$doer.firstname$", line, $"{lang} L195_v{i} missing doer placeholder");
                StringAssert.Contains("$master.firstname$", line, $"{lang} L195_v{i} missing master placeholder");
                Assert.IsTrue(masterLines.Add(line), $"{lang} L195_v{i} must be distinct");
            }
            for (int i = 0; i < 20; i++)
            {
                string line = (string)entries[$"ed_59775_endPhase_pet_L194_v{i}"];
                Assert.IsFalse(line.Contains("$$"), $"{lang} ed_59775_endPhase_pet_L194_v{i} contains stray double dollar");
            }
        }

        Newtonsoft.Json.Linq.JToken inspectEv = null;
        foreach (var ev in evRoot["Events"]["list"])
        {
            if ((string)ev["ID"] == "EraDuel_99771_inspect") { inspectEv = ev; break; }
        }
        Assert.IsNotNull(inspectEv, "EraDuel_99771_inspect missing");
        Newtonsoft.Json.Linq.JToken resolveNode = null;
        foreach (var node in inspectEv["events"])
        {
            if ((string)node["label"] == "resolve") { resolveNode = node; break; }
        }
        Assert.IsNotNull(resolveNode, "resolve node missing on EraDuel_99771_inspect");
        Assert.AreEqual("report", (string)resolveNode["options"][0]["apSuccessLabel"]);
        Assert.AreEqual("report", (string)resolveNode["options"][0]["apFailureLabel"]);
        Assert.AreEqual("report", (string)resolveNode["options"][1]["Results"][0]["arguments"][1]);

        // D1: 99770_negate routes paired oral/vaginal and solo oral/vaginal, all advancing to post-AP L148.
        Newtonsoft.Json.Linq.JToken negateEv = null;
        foreach (var ev in evRoot["Events"]["list"])
            if ((string)ev["ID"] == "EraDuel_99770_negate") { negateEv = ev; break; }
        Assert.IsNotNull(negateEv, "EraDuel_99770_negate missing");
        var negNodes = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var n in negateEv["events"]) negNodes[(string)n["label"]] = n;
        Assert.AreEqual("ed_99770_negate_L148", (string)negNodes["L148"]["line"]);
        Assert.AreEqual("completed", (string)negNodes["L148"]["nextEntryLabel"]);
        foreach (string branch in new[] { "oral", "vaginal", "solo_oral", "solo_vaginal" })
        {
            Assert.IsTrue(negNodes.ContainsKey(branch), "Missing 99770 branch " + branch);
            Assert.AreEqual("L148", (string)negNodes[branch]["options"][0]["apSuccessLabel"], branch);
            Assert.AreEqual("L148", (string)negNodes[branch]["options"][0]["apFailureLabel"], branch);
            Assert.AreEqual("L148", (string)negNodes[branch]["options"][1]["Results"][0]["arguments"][1], branch);
        }
    }
}
