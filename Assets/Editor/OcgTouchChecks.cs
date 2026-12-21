using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgTouchChecks
{
    const string Setup = @"
EraGenderTable={[46986414]=1,[89631139]=2,[59791]=1,[59792]=1,[59794]=1,[59795]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function st(id,i) return Debug.AddCard(id,0,0,LOCATION_SZONE,i or 0,POS_FACEUP,true) end
local function trap(id) return Debug.AddCard(id,0,0,LOCATION_SZONE,0,POS_FACEDOWN) end
local function hand(id) return Debug.AddCard(id,0,0,LOCATION_HAND,0,POS_FACEDOWN) end
local function deck() return Debug.AddCard(89631139,1,1,LOCATION_DECK,0,POS_FACEDOWN) end
";

    // Snapshot at each idle prompt. A zero action advances to the next turn.
    static List<int[][]> Play(string setup, string query, params uint[] actions)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        foreach (string module in new[] { "EraGeneric", "EraIndecenturion", "EraArgostars", "EraShadDOLL", "EraASkyStriker" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
                "Cards", "ERAOCG_nsfw", module + ".json")));
        const string name = "era_touch_check.lua";
        const string prefix = "era_touch:";
        var errors = new List<string>();
        var snapshots = new List<int[][]>();
        var records = new List<int[]>();
        var values = new List<int>();
        using var duel = OcgDuel.Create(59554);
        void Error(IntPtr handle, string message) { if (handle == duel.Handle) errors.Add(message); }
        void Record(IntPtr handle, string message)
        {
            if (handle == duel.Handle && message.StartsWith(prefix, StringComparison.Ordinal))
                records.Add(message.Substring(prefix.Length).Split(',').Select(int.Parse).ToArray());
        }
        OcgLibrary.ScriptError += Error;
        OcgLibrary.Notify += Record;
        try
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            int index = 0;
            for (int step = 0; step < 250 && !duel.Ended; ++step)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, values);
                        if (key.StartsWith("duel:", StringComparison.Ordinal))
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, values[0],
                                values.Count > 4 ? values[4] : 0, code => code == 46986414 ? 1 : OcgLibrary.CatalogGender(code));
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            records.Clear();
                            OcgLibrary.SetVirtualScript(name, query);
                            int reads = duel.EraLog.Count;
                            Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
                            Assert.IsEmpty(errors, string.Join("\n", errors));
                            Assert.AreEqual(reads, duel.EraLog.Count, "Inspection must not add replay reads");
                            snapshots.Add(records.ToArray());
                            if (index == actions.Length) return snapshots;
                            uint action = actions[index++];
                            if (action == 0) duel.Respond(p.EndPhase());
                            else
                            {
                                int k = p.Activatable.FindIndex(a => a.Card.Code == action);
                                Assert.GreaterOrEqual(k, 0, "Expected activation of " + action);
                                duel.Respond(p.Activate(k));
                            }
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && !p.Activatable.Any(a => a.Forced))
                            duel.Respond(p.Pass());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            throw new AssertionException("No final prompt in " + setup);
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(name);
            OcgLibrary.ScriptError -= Error;
            OcgLibrary.Notify -= Record;
        }
    }

    const string First = "Era.TouchSnapshot(Duel.GetFieldCard(0,LOCATION_MZONE,0))";

    [TestCase(59791, true), TestCase(59792, false), TestCase(59794, true), TestCase(59795, false)]
    public static void IndecenturionRequiresItsOwnContinuousCondition(int id, bool requiresMale)
    {
        Assert.AreEqual(requiresMale ? 0 : 1, Play($"m({id})", First)[0].Length);
        var row = Play($"m({id}) m(89631139,0,1)", First)[0].Single();
        Assert.AreEqual(id, row[1]);
        Assert.Greater(row[2], 0);
    }

    [TestCase(79530, 5), TestCase(79655, 0)]
    public static void FemaleAuraDoesNotGrantToMale(int code, int zone)
    {
        var row = Play($"m(46986414) m(89631139,1) st({code},{zone})",
            First + " Era.TouchSnapshot(Duel.GetFieldCard(0,LOCATION_MZONE,1))")[0].Single();
        Assert.AreEqual(46986414, row[1]);
    }

    [TestCase(4, 0), TestCase(5, 1)]
    public static void ArgostarsVoltageGrantsOnlyInSpellZone(int voltage, int expected)
    {
        var snapshots = Play(@"local tc=st(79655)
EraGenderTable[79655]=1
local e=Effect.CreateEffect(tc)
e:SetType(EFFECT_TYPE_SINGLE)
e:SetCode(EFFECT_ADD_SETCODE)
e:SetValue(SET_ARGOSTARS)
tc:RegisterEffect(e)
Debug.PreAddCounter(st(79545,5),COUNTER_VOLTAGE," + voltage + ")",
            "Era.TouchSnapshot(Duel.GetFieldCard(0,LOCATION_SZONE,0))");
        Assert.AreEqual(expected, snapshots[0].Length);
    }

    [TestCase(79601), TestCase(99813)]
    public static void EquipmentSnapshotIncludesProviderAndStableIdentity(int id)
    {
        var records = Play("local ec=st(" + id + @")
local tc=m(46986414)
local limit=Effect.CreateEffect(ec)
limit:SetType(EFFECT_TYPE_SINGLE)
limit:SetCode(EFFECT_EQUIP_LIMIT)
limit:SetValue(function() return true end)
ec:RegisterEffect(limit)
Debug.PreEquip(ec,tc)", First + " " + First)[0];
        Assert.AreEqual(4, records.Length);
        CollectionAssert.AreEqual(records[0], records[2]);
        CollectionAssert.AreEqual(records[1], records[3]);
        CollectionAssert.AreEqual(new[] {-3,id,records[0][2],0,46986414}, records[1]);
    }

    [Test] public static void FreezeClearDoesNotRemoveOtherGrants()
    {
        foreach (bool previous in new[] {false,true})
        {
            var rows = Play("local tc=m(46986414) trap(99602) hand(89631139)" +
                (previous ? " Era.GrantTouch(tc)" : ""), First, 99602,199602);
            Assert.AreEqual(previous ? 1 : 0, rows[0].Length);
            Assert.AreEqual(1, rows[1].Single()[3] >> 8 & 1);
            Assert.AreEqual(previous ? 1 : 0, rows[2].Length);
            if (previous) Assert.AreEqual(rows[0][0][2], rows[2][0][2]);
        }
    }

    [Test] public static void TemporaryBrandExpiresAndPersistentStripSurvivesTurnChange()
    {
        var brand = Play("m(46986414) hand(79693) deck()", First, 79693,0);
        CollectionAssert.AreEqual(new[] {0,1,0}, brand.Select(r => r.Length));
        var strip = Play("m(46986414) trap(99600) deck()", First, 99600,0);
        CollectionAssert.AreEqual(new[] {0,1,1}, strip.Select(r => r.Length));
        CollectionAssert.AreEqual(strip[1][0], strip[2][0]);
    }

    [Test] public static void PersistentGrantUsesStoredIdentityAndPrintedCode()
    {
        var row = Play(@"local tc=m(46986414)
Era.SetStoredCharacter(tc,tc,89631139,1)
Era.GrantTouch(tc)", First)[0].Single();
        Assert.AreEqual(89631139, row[1]);
        Assert.AreEqual(46986414, row[4]);
        Assert.AreEqual(2, row[3] & 255);
    }
}
