using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Automated tests for global Special Summon material events (eraOCG2 指定素材イベント + generic ERA NSFW fallback).
public class OcgMatEventChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int SummonKind;
        public int TargetCount;
        public int FirstTarget;
        public int[] Targets;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(root, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraBranded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraCrysisters.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        string ocgDir = Path.Combine(root, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Dogmatika.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static List<TriggerHit> RunMaterialSummon(string setupLua, params int[] stubScriptCodes)
    {
        Init();
        foreach (int code in stubScriptCodes)
        {
            if (!OcgLibrary.ScriptExists((uint)code))
                OcgLibrary.SetVirtualScript($"./script/c{code}.lua", $"function c{code}.initial_effect(c) end");
        }
        string name = "ocgmateventchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        using (var duel = OcgDuel.Create(5000 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua: " + string.Join("\n", scriptErrors));
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name + ": " + string.Join("\n", scriptErrors));
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            for (int step = 0; step < 30; step++)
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
                        int tc = vals.Count > 2 ? vals[2] : 0;
                        var tArr = new int[tc];
                        for (int ti = 0; ti < tc && 3 + ti * 2 + 1 < vals.Count; ti++)
                            tArr[ti] = vals[3 + ti * 2 + 1];
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            SummonKind = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = tc,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0,
                            Targets = tArr
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        if (prompt.Kind == OcgPromptKind.SelectChain) duel.Respond(prompt.Pass());
                        else if (prompt.Kind == OcgPromptKind.SelectPlace)
                        {
                            var places = new List<OcgPlace>();
                            prompt.AvailablePlaces(places);
                            duel.Respond(prompt.Place(new[] { places[0] }));
                        }
                        else if (prompt.Kind == OcgPromptKind.SelectPosition)
                        {
                            byte pos = 1;
                            for (byte bit = 1; bit <= 8; bit <<= 1) if ((prompt.Mask & bit) != 0) { pos = bit; break; }
                            duel.Respond(prompt.Position(pos));
                        }
                        else { stopped = true; break; }
                    }
                    o += len;
                }
                if (stopped || duel.Ended) break;
            }
        }
        OcgLibrary.RemoveVirtualScript(name);
        foreach (int code in stubScriptCodes) OcgLibrary.RemoveVirtualScript($"./script/c{code}.lua");
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return hits;
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    static string SummonScript(int summonedCode, int[] matCodes, string summonTypeExpr, string genderTableLua, string eraTableLua, bool checkMatFlag = false)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)");
        sb.AppendLine("Debug.SetPlayerInfo(0,8000,0,0)");
        sb.AppendLine("Debug.SetPlayerInfo(1,8000,0,0)");
        sb.AppendLine("EraGenderTable=" + genderTableLua);
        sb.AppendLine("EraCardTable=" + eraTableLua);
        sb.AppendLine($"local sc=Debug.AddCard({summonedCode},0,0,LOCATION_EXTRA,0,POS_FACEDOWN)");
        for (int i = 0; i < matCodes.Length; i++)
            sb.AppendLine($"Debug.AddCard({matCodes[i]},0,0,LOCATION_MZONE,{i},POS_FACEUP_ATTACK)");
        sb.AppendLine("Debug.ReloadFieldEnd()");
        sb.AppendLine("Era.InstallMaterialEvents()");
        sb.AppendLine("local e=Effect.GlobalEffect()");
        sb.AppendLine("e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)");
        sb.AppendLine("e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)");
        sb.AppendLine("e:SetCountLimit(1)");
        sb.AppendLine("e:SetOperation(function()");
        sb.AppendLine("  local mg=Duel.GetFieldGroup(0,LOCATION_MZONE,0)");
        sb.AppendLine("  local ex=Duel.GetFieldGroup(0,LOCATION_EXTRA,0):GetFirst()");
        sb.AppendLine("  ex:SetMaterial(mg)");
        sb.AppendLine("  Duel.SendtoGrave(mg,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)");
        sb.AppendLine($"  Duel.SpecialSummon(ex,{summonTypeExpr},0,0,true,false,POS_FACEUP)");
        if (checkMatFlag)
            sb.AppendLine("  Stage.Notify('check:mat_flag',0,Era.HasMatEvent(ex) and 1 or 0)");
        sb.AppendLine("end)");
        sb.AppendLine("Duel.RegisterEffect(e,0)");
        return sb.ToString();
    }

    [Test]
    public void AlbazPlusEcclesiaFiresSfwMaterialEvent()
    {
        var hits = RunMaterialSummon(SummonScript(
            87746184, new[] { 68468459, 60303688 }, "SUMMON_TYPE_FUSION",
            "{[68468459]=2,[60303688]=1}", "{}"));
        Assert.IsTrue(HasHit(hits, "duel:0:mat_albaz_ecclesia", out var h), "expected mat_albaz_ecclesia");
        Assert.AreEqual(68468459, h.Doer);
        Assert.AreEqual(60303688, h.FirstTarget);
        Assert.AreEqual(1, h.SummonKind);
    }

    [Test]
    public void AluberPlusPureEcclesiaFiresSfwOnly()
    {
        var hits = RunMaterialSummon(SummonScript(
            87746184, new[] { 62962630, 60303688 }, "SUMMON_TYPE_FUSION",
            "{[62962630]=2,[60303688]=1}", "{}"));
        Assert.IsTrue(HasHit(hits, "duel:0:mat_aluber_ecclesia", out var h), "expected mat_aluber_ecclesia");
        Assert.AreEqual(62962630, h.Doer);
        Assert.AreEqual(60303688, h.FirstTarget);
        Assert.IsFalse(HasHit(hits, "duel:0:mat_aluber_ecclesia_slave", out _));
        Assert.IsFalse(HasHit(hits, "duel:0:mat_generic_mf", out _));
    }

    [Test]
    public void AluberPlusSlaveEcclesiaFiresNsfwOnly()
    {
        var hits = RunMaterialSummon(SummonScript(
            87746184, new[] { 62962630, 39630 }, "SUMMON_TYPE_FUSION",
            "{[62962630]=2,[39630]=1}", "{[39630]=true}"));
        Assert.IsTrue(HasHit(hits, "duel:0:mat_aluber_ecclesia_slave", out var h), "expected mat_aluber_ecclesia_slave");
        Assert.AreEqual(62962630, h.Doer);
        Assert.AreEqual(39630, h.FirstTarget);
        Assert.IsFalse(HasHit(hits, "duel:0:mat_aluber_ecclesia", out _));
        Assert.IsFalse(HasHit(hits, "duel:0:mat_generic_mf", out _));
    }

    [Test]
    public void CatharsisterElistellaFiresAndSetsMatEventFlag()
    {
        var hits = RunMaterialSummon(SummonScript(
            59781, new[] { 39780, 39781 }, "SUMMON_TYPE_SYNCHRO",
            "{[39780]=1,[39781]=1,[59781]=1}", "{[39780]=true,[39781]=true,[59781]=true}", checkMatFlag: true),
            59781, 39780, 39781);
        Assert.IsTrue(HasHit(hits, "duel:0:mat_catharsister_elistella", out var h), "expected mat_catharsister_elistella");
        Assert.AreEqual(39780, h.Doer);
        Assert.AreEqual(39781, h.FirstTarget);
        Assert.AreEqual(2, h.SummonKind);
        Assert.IsTrue(HasHit(hits, "check:mat_flag", out var flagHit));
        Assert.AreEqual(1, flagHit.Doer);
    }

    [Test]
    public void GenericEraFallbackCoversMfFfMmAndSkipsNonEra()
    {
        // M + F with ERA participant
        var mf = RunMaterialSummon(SummonScript(
            87746184, new[] { 39650, 60303688 }, "SUMMON_TYPE_FUSION",
            "{[39650]=2,[60303688]=1}", "{[39650]=true}"));
        Assert.IsTrue(HasHit(mf, "duel:0:mat_generic_mf", out var hMf), "expected mat_generic_mf");
        Assert.AreEqual(39650, hMf.Doer);
        Assert.AreEqual(60303688, hMf.FirstTarget);

        // F + F with ERA participant
        var ff = RunMaterialSummon(SummonScript(
            87746184, new[] { 39780, 60303688 }, "SUMMON_TYPE_SYNCHRO",
            "{[39780]=1,[60303688]=1}", "{[39780]=true}"), 39780);
        Assert.IsTrue(HasHit(ff, "duel:0:mat_generic_ff", out var hFf), "expected mat_generic_ff");
        Assert.AreEqual(39780, hFf.Doer);
        Assert.AreEqual(60303688, hFf.FirstTarget);
        Assert.AreEqual(2, hFf.SummonKind);

        // M + M with ERA participant
        var mm = RunMaterialSummon(SummonScript(
            87746184, new[] { 39650, 39651 }, "SUMMON_TYPE_XYZ",
            "{[39650]=2,[39651]=2}", "{[39650]=true,[39651]=true}"));
        Assert.IsTrue(HasHit(mm, "duel:0:mat_generic_mm", out var hMm), "expected mat_generic_mm");
        Assert.AreEqual(39650, hMm.Doer);
        Assert.AreEqual(39651, hMm.FirstTarget);
        Assert.AreEqual(3, hMm.SummonKind);

        // Non-ERA summon with no specific rule -> must NOT fire generic ERA fallback
        var none = RunMaterialSummon(SummonScript(
            87746184, new[] { 62962630, 68468459 }, "SUMMON_TYPE_FUSION",
            "{[62962630]=2,[68468459]=2}", "{}"));
        foreach (var hit in none)
            Assert.IsFalse(hit.Id.StartsWith("duel:0:mat_", StringComparison.Ordinal), "unexpected trigger: " + hit.Id);
    }

    [Test]
    public void OcgLibraryTracksEraTag()
    {
        Init();
        Assert.IsTrue(OcgLibrary.IsEraCard(39630));
        Assert.IsTrue(OcgLibrary.IsEraCard(39650));
        Assert.IsFalse(OcgLibrary.IsEraCard(68468459));
        Assert.AreEqual("era_duel_1880", OcgLibrary.CharacterBaseId(60303688));
        Assert.AreEqual("era_duel_1880", OcgLibrary.CharacterBaseId(39630));
        Assert.AreEqual("era_duel_1884", OcgLibrary.CharacterBaseId(68468459));
        Assert.AreEqual("era_duel_1885", OcgLibrary.CharacterBaseId(62962630));
    }

    [Test]
    public void StoredEcclesiaOnRenamedHostStillTriggersAlbazPlusEcclesia()
    {
        // 1. Ecclesia (60303688, era_duel_1880) is stored as internal character on another card (999001)
        // 2. Using that host card + Albaz (68468459, era_duel_1884) as materials still triggers mat_albaz_ecclesia.
        string lua = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
EraGenderTable={[68468459]=2,[60303688]=1,[39650]=2}
EraCardTable={}
EraCharacterBaseTable={[68468459]='era_duel_1884',[60303688]='era_duel_1880'}
local sc=Debug.AddCard(87746184,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
local albaz=Debug.AddCard(68468459,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local host=Debug.AddCard(39650,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function()
  local mg=Duel.GetFieldGroup(0,LOCATION_MZONE,0)
  local hostCard=mg:Filter(function(c) return c:GetOriginalCode()==39650 end,nil):GetFirst()
  Era.SetStoredCharacter(hostCard,hostCard,60303688,0)
  local ex=Duel.GetFieldGroup(0,LOCATION_EXTRA,0):GetFirst()
  ex:SetMaterial(mg)
  Duel.SendtoGrave(mg,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
  Duel.SpecialSummon(ex,SUMMON_TYPE_FUSION,0,0,true,false,POS_FACEUP)
end)
Duel.RegisterEffect(e,0)
";
        var hits = RunMaterialSummon(lua, 39650);
        Assert.IsTrue(HasHit(hits, "duel:0:mat_albaz_ecclesia", out var h), "expected mat_albaz_ecclesia via stored baseID");
        Assert.AreEqual(68468459, h.Doer);
        Assert.AreEqual(60303688, h.FirstTarget);
    }

    [Test]
    public void EraTagDistinguishesCorruptedEcclesiaForAluber()
    {
        // Custom/other Female card (69680031) bound to era_duel_1880: E.R.A-tagged -> mat_aluber_ecclesia_slave; non-E.R.A -> mat_aluber_ecclesia.
        string eraScript = "EraCharacterBaseTable={[62962630]='era_duel_1885',[69680031]='era_duel_1880'}\n" +
            SummonScript(87746184, new[] { 62962630, 69680031 }, "SUMMON_TYPE_FUSION",
                "{[62962630]=2,[69680031]=1}", "{[69680031]=true}");
        var eraHits = RunMaterialSummon(eraScript, 69680031);
        Assert.IsTrue(HasHit(eraHits, "duel:0:mat_aluber_ecclesia_slave", out _), "E.R.A card with era_duel_1880 should trigger slave event");
        Assert.IsFalse(HasHit(eraHits, "duel:0:mat_aluber_ecclesia", out _));

        string pureScript = "EraCharacterBaseTable={[62962630]='era_duel_1885',[69680031]='era_duel_1880'}\n" +
            SummonScript(87746184, new[] { 62962630, 69680031 }, "SUMMON_TYPE_FUSION",
                "{[62962630]=2,[69680031]=1}", "{}");
        var pureHits = RunMaterialSummon(pureScript, 69680031);
        Assert.IsTrue(HasHit(pureHits, "duel:0:mat_aluber_ecclesia", out _), "non-E.R.A card with era_duel_1880 should trigger SFW event");
        Assert.IsFalse(HasHit(pureHits, "duel:0:mat_aluber_ecclesia_slave", out _));
    }

    [Test]
    public void CatharsisterMarfasEmitsAllFourSistersInSourceOrder()
    {
        var hits = RunMaterialSummon(SummonScript(
            59783, new[] { 59780, 59781, 59782 }, "SUMMON_TYPE_XYZ",
            "{[59780]=1,[59781]=1,[59782]=1,[59783]=1}", "{[59780]=true,[59781]=true,[59782]=true,[59783]=true}", checkMatFlag: true),
            59783, 59780, 59781, 59782);
        Assert.IsTrue(HasHit(hits, "duel:0:mat_catharsister_marfas", out var h), "expected mat_catharsister_marfas");
        Assert.AreEqual(59780, h.Doer);
        Assert.AreEqual(4, h.TargetCount);
        CollectionAssert.AreEqual(new[] { 39780, 39781, 39782, 39783 }, h.Targets);
        Assert.IsTrue(HasHit(hits, "check:mat_flag", out var flagHit));
        Assert.AreEqual(1, flagHit.Doer);
    }

    [Test]
    public void ExosisterMagnificaHoldsUpToTwoFemaleMaterials()
    {
        string lua = @"
EraGenderTable={[59242457]=1,[5530780]=1,[41524885]=1}
EraCharacterTable={[5530780]=true,[41524885]=true}
EraCharacterBaseTable={[5530780]=""era_duel_2102"",[41524885]=""era_duel_2103""}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local m1=Debug.AddCard(5530780,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local m2=Debug.AddCard(41524885,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local sc=Debug.AddCard(59242457,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function()
  local mg=Duel.GetFieldGroup(0,LOCATION_MZONE,0)
  local ex=Duel.GetFieldGroup(0,LOCATION_EXTRA,0):GetFirst()
  ex:SetMaterial(mg)
  Duel.Overlay(ex,mg)
  Duel.SpecialSummon(ex,SUMMON_TYPE_XYZ,0,0,true,true,POS_FACEUP)
  ex:CompleteProcedure()
  Stage.Notify(""check:magnifica"",0,Era.OriginCode(ex),Era.OriginCode2(ex),ex:GetCode())
end)
Duel.RegisterEffect(e,0)
";
        var hits = RunMaterialSummon(lua, 59242457, 5530780, 41524885);
        Assert.IsTrue(HasHit(hits, "check:magnifica", out var h), "expected check:magnifica");
        CollectionAssert.AreEquivalent(new[] { 5530780, 41524885 }, new[] { h.Doer, h.SummonKind },
            "Magnifica must hold both female material characters (Sophia + Irene)");
        Assert.AreEqual(59242457, h.TargetCount, "Magnifica must keep its printed card name/code");
    }

    [Test]
    public void EraMatEventsUseApPreviewsAndSuccessOnlyKojo()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string jsonPath = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraMatEvents_Events.json");
        string text = File.ReadAllText(jsonPath);
        Assert.IsFalse(text.Contains("\"ExecuteAPOnSingleChara\""), "EraMatEvents must use apPreviews instead of legacy ExecuteAPOnSingleChara");
        Assert.IsTrue(text.Contains("\"com_sex_eraduel_full_assault\""), "Elistella/Sophirene must use solo com_sex_eraduel_full_assault");
        Assert.IsTrue(text.Contains("\"com_sex_eraduel_paired_caress\""), "Marfas must use paired com_sex_eraduel_paired_caress");
    }
}
