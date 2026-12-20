using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgScriptAnalysisChecks
{
    static string Scripts(string mod) => Path.Combine("Mods", mod, mod);
    static OcgScriptAnalysis Analyze(string lua) => OcgScriptAnalysis.Analyze(Encoding.UTF8.GetBytes(lua));

    [Test]
    public static void SharedCountAndDescriptionAreNotEffectOrdinals()
    {
        var card = Analyze(@"function c42.initial_effect(c)
 local e=Effect.CreateEffect(c)
 e:SetDescription(aux.Stringid(42,7))
 e:SetCountLimit(1,42)
 e:SetOperation(c42.draw)
 c:RegisterEffect(e)
 local copy=e:Clone()
 copy:SetOperation(c42.recover)
 c:RegisterEffect(copy)
end
function c42.draw(e,tp) Duel.Draw(tp,2,REASON_EFFECT) end
function c42.recover(e,tp) Duel.Recover(tp,1000,REASON_EFFECT) end");
        Assert.AreEqual(2, card.Effects.Count);
        const uint desc = 42 * 16 + 7;
        Assert.IsNull(card.Find(0, desc, 42));
        Assert.IsNull(card.Find(0, 0, 0));
        Assert.IsNull(card.Find(22, desc, 42));
        CollectionAssert.AreEqual(new[] { "draw:2" }, card.Find(11, desc, 42).Operations);
        CollectionAssert.AreEqual(new[] { "recover:1000" }, card.Find(12, desc, 42).Operations);
        Assert.IsFalse(card.Find(11, desc, 42).Partial);
    }

    [Test]
    public static void SameOperationDifferentCosts()
    {
        var card = Analyze(@"function c1.initial_effect(c)
 local e=Effect.CreateEffect(c)
 e:SetOperation(c1.op)
 e:SetCost(c1.lp)
 c:RegisterEffect(e)
 local b=e:Clone()
 b:SetCost(c1.release)
 c:RegisterEffect(b)
end
function c1.lp(e,tp) Duel.PayLPCost(tp,800) end
function c1.release(e,tp) Duel.Release(e:GetHandler(),REASON_COST) end
function c1.op(e,tp) Duel.Draw(tp,1,REASON_EFFECT) end");
        Assert.IsNull(card.Find(12, 0, 0));
        CollectionAssert.AreEqual(new[] { "pay_lp:800" }, card.Find(12, 0, 0, costLine: 10).Costs);
        CollectionAssert.AreEqual(new[] { "release" }, card.Find(12, 0, 0, costLine: 11).Costs);
    }

    [Test]
    public static void IgnoreStringsCommentsAndDeferredEffects()
    {
        var card = Analyze(@"function c1.initial_effect(c)
 local e=Effect.CreateEffect(c)
 e:SetOperation(function(e,tp)
   local n=2
   --[=[ Duel.Destroy(g) end ]=]
   local text='Duel.Remove(g)'
   local text2=[[Duel.NegateEffect(ev)]]
   if Duel.SelectYesNo(tp,1) then Duel.Draw(tp,n,REASON_EFFECT)
   else Duel.Damage(1-tp,e:GetLabel(),REASON_EFFECT) end
   local g=Effect.CreateEffect(e:GetHandler())
   g:SetOperation(function(e,tp) Duel.Recover(tp,50,REASON_EFFECT) end)
   Custom.Grant(g)
 end)
 c:RegisterEffect(e)
end");
        var result = card.Find(3, 0, 0);
        Assert.IsTrue(result.Partial);
        CollectionAssert.AreEqual(new[] { "draw:2", "damage" }, result.Operations);
        CollectionAssert.Contains(result.Unknown, "Custom.Grant");
    }

    [Test]
    public static void ImmutableSourceCacheTracksReloads()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("function c1.initial_effect(c) end");
        Assert.AreSame(OcgScriptAnalysis.Analyze(bytes), OcgScriptAnalysis.Analyze(bytes));
        Assert.AreNotSame(OcgScriptAnalysis.Analyze(bytes), OcgScriptAnalysis.Analyze((byte[])bytes.Clone()));
        Assert.IsNull(OcgScriptAnalysis.Analyze(null).Find(1, 0, 0));
        Assert.IsNull(Analyze("function c1.initial_effect(c) if ( then end").Find(1, 0, 0));
    }

    [Test]
    public static void RealScriptsSeparateCostOperationClonesAndEraStatuses()
    {
        OcgScriptAnalysis Read(string mod, string file) =>
            OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts(mod), file)));

        var goblin = Read("OcgScripts", "c24079759.lua");
        CollectionAssert.AreEqual(new[] { "detach", "summon_self" }, goblin.Find(0, 0, 24079759).Operations);
        CollectionAssert.AreEqual(new[] { "search" }, goblin.Find(0, 0, 24079760).Operations);

        var negate = Read("OcgScripts", "c14558127.lua").Find(0, 0, 14558127);
        CollectionAssert.AreEqual(new[] { "discard" }, negate.Costs);
        CollectionAssert.AreEqual(new[] { "negate_effect" }, negate.Operations);

        var laser = Read("OcgScriptsEra", "c39904.lua").Find(0, 0, 39904 + 200);
        CollectionAssert.AreEqual(new[] { "main_phase" }, laser.Conditions);
        CollectionAssert.AreEqual(new[] { "opponent_faceup_monster:1" }, laser.Targets);
        CollectionAssert.AreEqual(new[] { "lower_atk", "lower_def", "arouse", "aphrodisiac:1" }, laser.Operations);
        Assert.IsTrue(laser.Partial);
    }

    // Run separately to identify reusable helper mappings worth implementing.
    // Counts are callback bindings, including clones, not numbered printed effects.
    [Test]
    public static void ReportScriptCoverage()
    {
        int cards = 0, noBindings = 0, detailed = 0, partial = 0, basic = 0;
        var unknown = new Dictionary<string, int>();
        foreach (string mod in new[] { "OcgScripts", "OcgScriptsEra" })
        foreach (string file in Directory.EnumerateFiles(Scripts(mod), "c*.lua"))
        {
            if (!uint.TryParse(Path.GetFileNameWithoutExtension(file).Substring(1), out _)) continue;
            cards++;
            var bindings = OcgScriptAnalysis.Analyze(File.ReadAllBytes(file)).Effects;
            if (bindings.Count == 0) noBindings++;
            foreach (var binding in bindings)
            {
                if (binding.Operations.Length == 0) basic++;
                else if (binding.Partial) partial++;
                else detailed++;
                foreach (string name in binding.Unknown)
                    unknown[name] = unknown.TryGetValue(name, out int n) ? n + 1 : 1;
            }
        }
        Assert.Greater(cards, 0);
        Assert.Greater(detailed + partial, 0);
        System.Console.WriteLine($"Scripts {cards}, without operation bindings {noBindings}. " +
            $"Bindings {detailed + partial + basic}, detailed {detailed}, partial {partial}, metadata only {basic}.");
        foreach (var entry in unknown.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).Take(25))
            System.Console.WriteLine($"{entry.Key} {entry.Value}");
    }
}
