using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgScriptAnalysisChecks
{
    static string Scripts(string mod) => Path.Combine("Mods", mod, mod);
    static OcgScriptAnalysis Analyze(string lua) => OcgScriptAnalysis.Analyze(Encoding.UTF8.GetBytes(lua));

    public static readonly uint[] RecoveryTriggers =
        { 14169843, 21200905, 22174866, 38148100, 40663548, 58569561, 79656239, 85967160, 96789758 };

    // Called from DuelPrompts alongside the live two-recovery scenario.
    public static void VerifyTriggerEquivalence()
    {
        OcgEffectInfo Inspect(uint id, uint code, OcgScriptAnalysis.Summary effect) => new OcgEffectInfo
        {
            Id = 17, Source = id, Script = id, Type = 0x20a, Code = code, Maximum = 1,
            Description = effect.Description, CountCode = effect.CountCode,
            ConditionLine = effect.ConditionLine, CostLine = effect.CostLine,
            TargetLine = effect.TargetLine, OperationLine = (uint)effect.OperationLine
        };

        foreach (uint id in RecoveryTriggers)
        {
            var path = Path.Combine(Scripts("OcgScripts"), $"c{id}.lua");
            var lines = File.ReadAllLines(path);
            int recovery = System.Array.FindIndex(lines, line => line.Contains("SetCode(EVENT_RECOVER)"));
            Assert.GreaterOrEqual(recovery, 0, path);
            int setter = System.Array.FindIndex(lines, recovery, line => line.Contains(":SetOperation("));
            Assert.Greater(setter, recovery, path);
            string callback = lines[setter].Split('(', ')')[1];
            int lineNumber = System.Array.FindIndex(lines, line => line.StartsWith($"function {callback}(")) + 1;
            Assert.Greater(lineNumber, 0, path);
            var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(path));
            var effect = card.Effects.Single(s => s.OperationLine == lineNumber);
            Assert.IsTrue(card.CanCombineTriggers(Inspect(id, 1112, effect)), path);
        }

        const string script = @"function c42.initial_effect(c)
 local e=Effect.CreateEffect(c)
 e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
 e:SetCode(EVENT_SUMMON_SUCCESS)
 e:SetRange(LOCATION_MZONE)
 e:SetCountLimit(1)
 e:SetOperation(c42.op)
 c:RegisterEffect(e)
end
function c42.op(e,tp,eg,ep,ev,re,r,rp)
 Duel.Draw(tp,1,REASON_EFFECT)
end";
        var draw = Analyze(script);
        var info = Inspect(42, 1100, draw.Effects.Single());
        Assert.IsTrue(draw.CanCombineTriggers(info), "A mandatory summon trigger can also be equivalent");
        Assert.IsFalse(OcgScriptAnalysis.Analyze(null).CanCombineTriggers(info));
        Assert.IsFalse(Analyze(script + "\nfunction c42.op(e,tp) end").CanCombineTriggers(info),
            "Ambiguous operation binding");
        var changed = info;
        changed.Maximum = 2;
        Assert.IsFalse(draw.CanCombineTriggers(changed), "Multiple uses");
        changed.Maximum = 0;
        Assert.IsFalse(draw.CanCombineTriggers(changed), "Unlimited uses");
        changed = info;
        changed.OperationLine++;
        Assert.IsFalse(draw.CanCombineTriggers(changed), "Stale operation location");
        changed = info;
        changed.Type = 0x8a;
        Assert.IsFalse(draw.CanCombineTriggers(changed), "Optional trigger");

        // Keep the same script id and callback lines across overrides. Event-dependent
        // behavior must remain visible even when the effect description is unchanged.
        foreach (string body in new[]
        {
            "Duel.SendtoHand(eg,nil,REASON_EFFECT)", "Duel.Draw(ep,1,REASON_EFFECT)",
            "Duel.Draw(tp,ev,REASON_EFFECT)", "Duel.Destroy(re:GetHandler(),REASON_EFFECT)",
            "Duel.Draw(tp,1,r)", "Duel.Draw(rp,1,REASON_EFFECT)",
            "local g=Duel.GetChainEvent(0) Duel.Destroy(g,REASON_EFFECT)", "UnknownHelper(e,tp)",
            "Unknown:UseEvent(e,tp)", "Duel.SelectTarget(tp,UnknownFilter,tp,LOCATION_MZONE,0,1,1,nil)",
            "(UnknownHelper)(e,tp)", "for v in UnknownHelper do Duel.Draw(tp,v,REASON_EFFECT) end",
            "Duel.Draw(tp,Duel.GetChainInfo(0,0x800)%2+1,REASON_EFFECT)",
            "Duel.Draw(tp,Duel.GetChainInfo(0,CHAININFO_TRIGGERING_ATTACK),REASON_EFFECT)"
        })
            Assert.IsFalse(Analyze(script.Replace("Duel.Draw(tp,1,REASON_EFFECT)", body)).CanCombineTriggers(info), body);

        foreach (string setter in new[] { "SetCost", "SetTarget" })
        {
            var dependent = Analyze(script.Replace("e:SetOperation", $"e:{setter}(c42.check) e:SetOperation") +
                @"
function c42.check(e,tp,eg,ep,ev,re,r,rp,chk)
 if chk==0 then return true end
 e:SetLabel(ev)
end");
            Assert.IsFalse(dependent.CanCombineTriggers(Inspect(42, 1100, dependent.Effects.Single())), setter);
        }
    }

    [TestCase(79626, "recover:500 atk", "damage_self:500")]
    [TestCase(79627, "recover:500 deck", "damage_self:500")]
    [TestCase(79628, "recover:500 banish_field", "damage_self:500 search")]
    public static void ResolutionOptionsExcludeSharedCounterAndSiblingBranch(int id, string first, string second)
    {
        uint code = (uint)id;
        var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts("OcgScriptsEra"), $"c{id}.lua")));
        var effect = card.Effects.Single();
        CollectionAssert.Contains(effect.Operations, "add_counter:1");
        Assert.AreSame(effect, card.FindOption(code, code * 16 + 1, out var a));
        Assert.AreSame(effect, card.FindOption(code, code * 16 + 2, out var b));
        CollectionAssert.AreEqual(first.Split(' '), a);
        CollectionAssert.AreEqual(second.Split(' '), b);
        Assert.IsNull(card.FindOption(code, code * 16 + 3, out _), "Follow-up yes/no");
    }

    [Test]
    public static void TargetOptionsUseMatchingOperationAndLabel()
    {
        const uint code = 4731783;
        var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts("OcgScripts"), "c4731783.lua")));
        var effect = card.Effects.First();
        Assert.AreSame(effect, card.FindOption(code, code * 16 + 2, out var destroy));
        Assert.AreSame(effect, card.FindOption(code, code * 16 + 3, out var summon));
        CollectionAssert.AreEqual(new[] { "destroy" }, destroy);
        CollectionAssert.AreEqual(new[] { "banish", "summon_gy" }, summon);
        Assert.IsNull(card.FindOption(code, code * 16 + 2, out _, card.Effects.Last().OperationLine));
    }

    [Test]
    public static void ConditionalCombinedChoiceIncludesBothHelpers()
    {
        const uint code = 99640;
        var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts("OcgScriptsEra"), "c99640.lua")));
        Assert.NotNull(card.FindOption(code, code * 16 + 3, out var combined));
        CollectionAssert.AreEqual(new[] { "recover:500", "damage_self:500", "summon" }, combined);
    }

    [TestCase("OcgScripts", 93481594, 1, "discard search summon_hand|extra_pendulum|summon_pendulum")]
    [TestCase("OcgScripts", 27870337, 0, "place_pendulum|faceup_extra place_pendulum|faceup_extra draw")]
    [TestCase("OcgScripts", 56058749, 0, "summon_extra|summon_extra|destroy")]
    [TestCase("OcgScripts", 95113856, 1, "banish_field|banish_random_hand|banish_gy|banish_top")]
    [TestCase("OcgScripts", 81560239, 1, "summon_deck|summon_hand")]
    [TestCase("OcgScripts", 49202162, 1, "atk:1500|extra_attack:1|banish_field")]
    [TestCase("OcgScripts", 51522296, 1, "grave|to_extra")]
    [TestCase("OcgScriptsEra", 59834, 0, "grave_deck|grave_extra|recover:1500")]
    [TestCase("OcgScriptsEra", 39940, 3, "summon_deck|search")]
    [TestCase("OcgScriptsEra", 79637, 1, "draw:3 discard|summon|discard")]
    [TestCase("OcgScriptsEra", 99630, 0, "grave destroy|damage")]
    public static void OptionActionsFollowOriginalBranches(string mod, int id, int slot, string expected)
    {
        var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts(mod), $"c{id}.lua")));
        foreach (string branch in expected.Split('|'))
        {
            Assert.NotNull(card.FindOption((uint)id, (uint)id * 16 + (uint)slot, out var actions), $"slot {slot}");
            CollectionAssert.AreEqual(branch.Split(' '), actions, $"slot {slot}");
            slot++;
        }
    }

    [Test]
    public static void DoNotGuessReassignedLabelsOrMismatchedOptionTables()
    {
        string packed = File.ReadAllText(Path.Combine(Scripts("OcgScripts"), "c27870337.lua"));
        const uint id = 27870337;
        Assert.IsNull(Analyze(packed.Replace("opval[off]=2", "opval[off]=1")).FindOption(id, id * 16, out _));
        Assert.IsNull(Analyze(packed.Replace("opval[off]=2", "opval[off-1]=2")).FindOption(id, id * 16, out _));
        Assert.IsNull(Analyze(packed.Replace("e:SetLabel(sel)", "e:SetLabel(sel) e:SetLabel(1)")).FindOption(id, id * 16, out _));
        Assert.IsNull(Analyze(packed.Replace("local sel=e:GetLabel()", "local sel=e:GetLabel()+1")).FindOption(id, id * 16, out _));
    }

    [TestCase(93481594, 1)]
    [TestCase(49202162, 1)]
    [TestCase(27870337, 0)]
    [TestCase(56058749, 0)]
    public static void PrintedOptionNumbersSurviveFiltering(int id, int firstSlot)
    {
        var card = OcgScriptAnalysis.Analyze(File.ReadAllBytes(Path.Combine(Scripts("OcgScripts"), $"c{id}.lua")));
        uint first = (uint)id * 16 + (uint)firstSlot;
        int[] Numbers(params uint[] values) => card.OptionNumbers((uint)id, values.ToList());
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, Numbers(first, first + 1, first + 2));
        CollectionAssert.AreEqual(new[] { 1, 3 }, Numbers(first, first + 2));
        CollectionAssert.AreEqual(new[] { 2, 3 }, Numbers(first + 1, first + 2));
        CollectionAssert.AreEqual(new[] { 3 }, Numbers(first + 2));
        Assert.IsNull(Numbers(first, first + 3));
        Assert.IsNull(Numbers(first + 2, first));
    }

    [Test]
    public static void MapDescriptionInsteadOfButtonPositionAndRejectAmbiguity()
    {
        const string script = @"function c42.initial_effect(c)
 local e=Effect.CreateEffect(c)
 e:SetOperation(c42.op)
 c:RegisterEffect(e)
end
function c42.op(e,tp)
 local v=Duel.SelectOption(tp,aux.Stringid(42,7),aux.Stringid(42,4),aux.Stringid(42,8))
 if v==0 then Duel.Draw(tp,1,REASON_EFFECT)
 elseif v==1 then Duel.Destroy(g,REASON_EFFECT)
 else Duel.Recover(tp,500,REASON_EFFECT) end
end";
        var card = Analyze(script);
        var subset = new List<uint> { 42 * 16 + 7, 42 * 16 + 8 };
        CollectionAssert.AreEqual(new[] { 1, 3 }, card.OptionNumbers(42, subset));
        Assert.IsNull(Analyze(script.Replace("42,4", "42,7")).OptionNumbers(42, subset));
        var ambiguous = Analyze(script.Replace("if v==0", "local w=Duel.SelectOption(tp,aux.Stringid(42,7),aux.Stringid(42,8)) if v==0"));
        Assert.IsNull(ambiguous.OptionNumbers(42, subset));
        Assert.NotNull(card.FindOption(42, 42 * 16 + 4, out var destroy));
        CollectionAssert.AreEqual(new[] { "destroy" }, destroy);
        Assert.NotNull(card.FindOption(42, 42 * 16 + 8, out var recover));
        CollectionAssert.AreEqual(new[] { "recover:500" }, recover);
        Assert.IsNull(card.FindOption(43, 42 * 16 + 4, out _));
        Assert.IsNull(Analyze(script.Replace("42,7", "42,4")).FindOption(42, 42 * 16 + 4, out _));
        Assert.IsNull(Analyze(script.Replace("if v==0", "v=1 if v==0")).FindOption(42, 42 * 16 + 4, out _));
        Assert.IsNull(Analyze(script.Replace("if v==0", "+1 if v==0")).FindOption(42, 42 * 16 + 4, out _));
        Assert.IsNull(Analyze(script.Replace("elseif v==1", "elseif other==1")).FindOption(42, 42 * 16 + 7, out _));
        var conditional = Analyze(script.Replace("Duel.SelectOption(tp,aux.Stringid(42,7),aux.Stringid(42,4),aux.Stringid(42,8))",
            "aux.SelectFromOptions(tp,{b1,aux.Stringid(42,7),0},{b2,aux.Stringid(42,4),1},{true,aux.Stringid(42,8),2})"));
        Assert.NotNull(conditional.FindOption(42, 42 * 16 + 4, out var filtered));
        CollectionAssert.AreEqual(destroy, filtered);
    }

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

    // Inventory declarations independently of the analyzer so an unsupported
    // syntax still contributes to the denominator. Count each call site once,
    // including alternatives that might be disabled in a particular duel.
    static IEnumerable<(string pattern, int[] slots)> OptionMenus(string lua, uint code,
        System.Action<uint, uint[]> verify = null)
    {
        lua = Regex.Replace(lua, @"--\[(=*)\[[\s\S]*?\]\1\]|--[^\n]*|'(?:\\.|[^'\\])*'|""(?:\\.|[^""\\])*""", " ");
        const string calls = @"\b(?:Duel\.SelectOption|(?:aux|Auxiliary)\.SelectFromOptions)\s*\(";
        const string description = @"aux\.Stringid\(\s*(id|\d+)\s*,\s*(\d+)\s*\)";
        foreach (Match call in Regex.Matches(lua, calls))
        {
            int start = call.Index + call.Length, stop = start, depth = 1, choices = 0;
            for (; stop < lua.Length; stop++)
            {
                char token = lua[stop];
                if (token == '(' || token == '{' || token == '[') depth++;
                if ((token == ')' || token == '}' || token == ']') && --depth == 0) break;
                if (token == ',' && depth == 1) choices++;
            }
            Assert.AreEqual(0, depth, "Unclosed option list on " + code);
            string args = lua.Substring(start, stop - start);
            string pattern = call.Value.StartsWith("Duel.") ? "direct" : "helper";
            MatchCollection ids = Regex.Matches(args, description);
            var unpack = Regex.Match(args, @",\s*table\.unpack\(\s*(\w+)\s*\)\s*$");
            if (unpack.Success)
            {
                pattern = "packed";
                string list = unpack.Groups[1].Value;
                int scope = lua.LastIndexOf("function", call.Index, System.StringComparison.Ordinal);
                Assert.GreaterOrEqual(scope, 0, "Missing packed option scope on " + code);
                string prefix = lua.Substring(scope, call.Index - scope);
                string assignment = @"\b" + list + @"\s*\[[^\]]+\]\s*=\s*";
                choices = Regex.Matches(prefix, assignment).Count;
                ids = Regex.Matches(prefix, assignment + description);
            }
            // The tooltip report below intentionally excludes some menus. The
            // player-facing check must also render those, including singletons.
            if (verify != null)
            {
                uint[] values;
                if (code == 79849 && unpack.Success)
                {
                    var commands = new List<uint> { code * 16 };
                    string era = File.ReadAllText(Path.Combine(Scripts("OcgScriptsEra"), "era.lua"));
                    foreach (string group in new[] { "standard", "service" })
                    {
                        string pool = Regex.Match(era, @"M\." + group + @"\s*=\s*\{([^}]+)\}").Groups[1].Value;
                        foreach (string id in pool.Split(',')) commands.Add(uint.Parse(id) * 16);
                    }
                    values = commands.ToArray();
                }
                else if (code == 83326048 && unpack.Success)
                    values = Regex.Match(lua, @"local types=\{([^}]+)\}").Groups[1].Value.Split(',').Select(uint.Parse).ToArray();
                else if (unpack.Success)
                {
                    var list = unpack.Groups[1].Value;
                    int scope = lua.LastIndexOf("function", call.Index, System.StringComparison.Ordinal);
                    string prefix = lua.Substring(scope, call.Index - scope);
                    values = Regex.Matches(prefix, @"\b" + list + @"\s*\[[^\]]+\]\s*=\s*(?:" + description + @"|(\d+))")
                        .Cast<Match>().Select(m => m.Groups[3].Success ? uint.Parse(m.Groups[3].Value)
                            : code * 16 + uint.Parse(m.Groups[2].Value)).ToArray();
                    Assert.AreEqual(choices, values.Length, "Unsupported packed options on " + code);
                }
                else if (pattern == "helper" && ids.Count == 0)
                {
                    values = Regex.Matches(args, @",\s*(\d+)\s*\}").Cast<Match>()
                        .Select(m => uint.Parse(m.Groups[1].Value)).ToArray();
                    Assert.AreEqual(choices, values.Length, "Unsupported numeric helper on " + code);
                }
                else
                {
                    string expanded = Regex.Replace(args, description, m =>
                        ((m.Groups[1].Value == "id" ? code : uint.Parse(m.Groups[1].Value)) * 16 +
                         uint.Parse(m.Groups[2].Value)).ToString());
                    values = pattern == "helper"
                        ? ids.Cast<Match>().Select(m => code * 16 + uint.Parse(m.Groups[2].Value)).ToArray()
                        : expanded.Split(',').Skip(1).Select(uint.Parse).ToArray();
                    Assert.AreEqual(choices, values.Length, "Unsupported option syntax on " + code);
                }
                Assert.IsNotEmpty(values, "Empty menu on " + code);
                verify(code, values);
            }
            // Exclude single choices, system strings, mixed sources and lists
            // whose card or string slot is determined only at runtime.
            if (choices < 2 || ids.Count != choices) continue;
            var slots = new List<int>();
            foreach (Match id in ids)
            {
                string owner = id.Groups[1].Value;
                if (owner != "id" && owner != code.ToString()) break;
                if (!int.TryParse(id.Groups[2].Value, out int slot) || slot >= 16) break;
                slots.Add(slot);
            }
            if (slots.Count == choices) yield return (pattern, slots.ToArray());
        }
    }

    public static void VerifyOptionInventory(System.Action<uint, uint[]> verify)
    {
        var seen = new HashSet<uint>();
        var cards = new HashSet<uint>();
        int calls = 0;
        foreach (string mod in new[] { "OcgScriptsEra", "OcgScripts" })
        foreach (string file in Directory.EnumerateFiles(Scripts(mod), "c*.lua"))
        {
            if (!uint.TryParse(Path.GetFileNameWithoutExtension(file).Substring(1), out uint code) || !seen.Add(code)) continue;
            string lua = File.ReadAllText(file);
            if (lua.Contains("Era.Sugar") && lua.Contains("S.init(c,"))
                verify(code, new[] { code * 16, code * 16 + 1 });
            if (!lua.Contains("SelectOption") && !lua.Contains("SelectFromOptions")) continue;
            OptionMenus(lua, code, (id, values) =>
            {
                ++calls;
                cards.Add(id);
                verify(id, values);
            }).Count();
        }
        Assert.GreaterOrEqual(cards.Count, 188);
        Assert.GreaterOrEqual(calls, 239);
        UnityEngine.Debug.Log($"Verified option labels for {calls} calls on {cards.Count} card scripts");
    }

    [Test]
    public static void CountLimitsAreScopedToOneCardName()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        var codes = new SortedSet<uint>();
        foreach (string mod in new[] { "OcgScriptsEra", "OcgScripts" })
        {
            string folder = Path.Combine(root, "Mods", mod);
            foreach (string pack in Directory.GetDirectories(Path.Combine(folder, "Cards")))
            foreach (string path in Directory.EnumerateFiles(pack, "*.json"))
                OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(path));
            foreach (string file in Directory.EnumerateFiles(Path.Combine(folder, mod), "c*.lua"))
                if (uint.TryParse(Path.GetFileNameWithoutExtension(file).Substring(1), out uint code))
                    codes.Add(code);
        }

        // Observe the numeric argument the core actually receives, including calls through era.lua.
        // Debug.AddCard runs initial_effect without starting a turn or resolving any effects.
        const string name = "check_count_limits.lua";
        const string audit = @"
local owner, conflicts, current = {}, {}, nil
-- All 13 Mind Control commands share exactly one End Phase hand penalty.
local penalties={}
for _,id in ipairs({79840,79841,79842,79843,79844,79845,79846,79847,79848,79853,79854,79855,79857}) do
    penalties[id]=true
end
local original = Effect.SetCountLimit
function Effect.SetCountLimit(e,n,key,...)
    if key==79840 then
        assert(penalties[current] and n==1 and e:GetCode()==EVENT_PHASE+PHASE_END and e:GetRange()==LOCATION_HAND,
            'Unexpected use of the Mind Control penalty by '..current)
        penalties[current]=nil
    elseif key and key~=0 and key~=EFFECT_COUNT_CODE_CHAIN and key & 0xfffffff ~= EFFECT_COUNT_CODE_SINGLE then
        local previous=owner[key]
        if previous and previous~=current then
            conflicts[#conflicts+1]=key..' shared by '..previous..' and '..current
        end
        owner[key]=current
    end
    return original(e,n,key,...)
end
for _,id in ipairs(cards) do
    current=id
    assert(Debug.AddCard(id,0,0,LOCATION_DECK,0,POS_FACEDOWN),'Failed to initialize '..id)
end
Effect.SetCountLimit=original
assert(next(penalties)==nil,'Missing Mind Control penalty for '..tostring(next(penalties)))
assert(#conflicts==0,table.concat(conflicts,'; '))
for _,id in ipairs({39547,39570,39630,39633,39634,39651,39652,39730,39771,39773,39774,
                     59732,59773,59810,59811,79632,79775,79776,99578}) do
    assert(owner[id+200000000]==id,'Missing independent limit for '..id)
end
for _,id in ipairs({39630,39634,39651,59669,59740}) do
    assert(owner[id+201000000]==id,'Missing independent limit for '..id)
end
for _,id in ipairs({39751,39752,39871,59869,79875,79876,139547}) do
    assert(owner[id]==id,'Missing helper or generated card limit for '..id)
end";
        var errors = new List<string>();
        void Error(System.IntPtr _, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Error;
        try
        {
            // A standalone script without a card row cannot be instantiated by the core.
            var playable = codes.Where(code => OcgLibrary.TryGetCard(code, out _)).ToArray();
            Assert.Greater(playable.Length, 2500, "Expected both ERA and standard OCG catalogs");
            OcgLibrary.SetVirtualScript(name, "local cards={" + string.Join(",", playable) + "}\n" + audit);
            using var duel = OcgDuel.Create(39570);
            bool loaded = duel.LoadScript(name);
            Assert.IsEmpty(errors, string.Join("\n", errors));
            Assert.IsTrue(loaded, name);
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(name);
            OcgLibrary.ScriptError -= Error;
        }
    }

    [Test]
    public static void ReportOptionTooltipCoverage()
    {
        var menus = new List<(string mod, string pattern, uint code, int choices, int covered, string result, string missing)>();
        var seen = new HashSet<uint>();
        // Same precedence as ResolveOcgScriptDirectories. A shadowed file is not a second card.
        foreach (string mod in new[] { "OcgScriptsEra", "OcgScripts" })
        foreach (string file in Directory.EnumerateFiles(Scripts(mod), "c*.lua").OrderBy(path => path))
        {
            if (!uint.TryParse(Path.GetFileNameWithoutExtension(file).Substring(1), out uint code) || !seen.Add(code)) continue;
            string lua = File.ReadAllText(file);
            if (!lua.Contains("SelectOption") && !lua.Contains("SelectFromOptions")) continue;
            var analysis = Analyze(lua);
            foreach (var (pattern, slots) in OptionMenus(lua, code))
            {
                var missing = new List<int>();
                var summaries = new HashSet<string>();
                foreach (int slot in slots)
                {
                    // No live chain context. Ambiguous descriptions stay uncovered.
                    if (analysis.FindOption(code, code * 16 + (uint)slot, out var operations) == null) missing.Add(slot);
                    else summaries.Add(string.Join(" / ", operations.Distinct()));
                }
                int covered = slots.Length - missing.Count;
                string result = covered == 0 ? "none" : missing.Count > 0 ? "partial" :
                    summaries.Count == slots.Length ? "distinct" : "duplicate";
                menus.Add((mod, pattern, code, slots.Length, covered, result, string.Join(",", missing)));
            }
        }

        var report = new StringBuilder("Generated option tooltips (card IDs with missing string slots in brackets)\n");
        foreach (var group in menus.GroupBy(m => m.mod + " " + m.pattern).OrderBy(g => g.Key))
        {
            report.AppendLine($"{group.Key}  {group.Sum(m => m.covered)}/{group.Sum(m => m.choices)} choices across {group.Count()} menus");
            foreach (var quality in group.GroupBy(m => m.result))
                report.AppendLine($"  {quality.Key} {quality.Count()}  " + string.Join(" ", quality.Select(m =>
                    m.missing.Length == 0 ? m.code.ToString() : $"{m.code}[{m.missing}]")));
        }
        int total = menus.Sum(m => m.covered), distinct = menus.Count(m => m.result == "distinct");
        report.AppendLine($"Total {total}/{menus.Sum(m => m.choices)} choices across {menus.Count} menus. " +
            string.Join(", ", menus.GroupBy(m => m.result).Select(g => $"{g.Count()} {g.Key}")));
        UnityEngine.Debug.Log(report.ToString());
        // Broad floors below the expanded coverage allow for card revisions.
        // Also catch a lost pattern even if the other two gain new cards.
        Assert.GreaterOrEqual(total, 120);
        Assert.GreaterOrEqual(distinct, 40);
        foreach (string pattern in new[] { "direct", "helper", "packed" })
            Assert.IsTrue(menus.Any(m => m.pattern == pattern && m.result == "distinct"), pattern);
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
