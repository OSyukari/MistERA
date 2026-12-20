using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace MistEra.Duels.Ocg
{
    // Purely descriptive. Never load or execute a Lua chunk to answer a UI question.
    public sealed class OcgScriptAnalysis
    {
        public sealed class Summary
        {
            public string[] Conditions, Costs, Targets, Operations, Unknown;
            public bool Partial;
            public int OperationLine;
            public uint Description, CountCode, TargetLine, CostLine, ConditionLine;
        }

        // OcgLibrary owns immutable arrays and replaces them when reloading scripts.
        // Neither the cache nor a Summary keeps the source or the parse tree alive.
        static readonly ConditionalWeakTable<byte[], OcgScriptAnalysis> Cache = new ConditionalWeakTable<byte[], OcgScriptAnalysis>();
        static readonly OcgScriptAnalysis Empty = new OcgScriptAnalysis();
        readonly List<Summary> effects = new List<Summary>();
        public IReadOnlyList<Summary> Effects => effects;

        public static OcgScriptAnalysis Analyze(byte[] script) =>
            script == null || script.Length == 0 || script.Length > 1024 * 1024 ? Empty : Cache.GetValue(script, Parse);

        static OcgScriptAnalysis Parse(byte[] bytes)
        {
            var result = new OcgScriptAnalysis();
            var parser = new Parser();
            if (parser.Read(Encoding.UTF8.GetString(bytes))) parser.Collect(result.effects);
            return result;
        }

        // A string index or a shared limit alone need not identify an operation. Never
        // break a tie by registration order. Equivalent trigger clones are harmless.
        public Summary Find(int operationLine, uint description, uint countCode, uint targetLine = 0,
            uint costLine = 0, uint conditionLine = 0)
        {
            if (operationLine <= 0 && description == 0 && countCode == 0) return null;
            Summary match = null;
            foreach (var effect in effects)
            {
                if (operationLine > 0 && operationLine != effect.OperationLine) continue;
                if (targetLine != 0 && effect.TargetLine != 0 && targetLine != effect.TargetLine) continue;
                if (costLine != 0 && effect.CostLine != 0 && costLine != effect.CostLine) continue;
                if (conditionLine != 0 && effect.ConditionLine != 0 && conditionLine != effect.ConditionLine) continue;
                if (description != 0 && effect.Description != 0 && description != effect.Description) continue;
                if (countCode != 0 && effect.CountCode != 0 && countCode != effect.CountCode) continue;
                if (operationLine <= 0 && !(description != 0 && description == effect.Description)
                    && !(countCode != 0 && countCode == effect.CountCode)) continue;
                if (match != null && (match.OperationLine != effect.OperationLine ||
                    !Same(match.Conditions, effect.Conditions) || !Same(match.Costs, effect.Costs) ||
                    !Same(match.Targets, effect.Targets) || !Same(match.Operations, effect.Operations) ||
                    match.Partial != effect.Partial)) return null;
                match = effect;
            }
            return match;
        }

        static bool Same(string[] a, string[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Split(string token, out string key, out string value)
        {
            int separator = token.IndexOf(':');
            key = separator < 0 ? token : token.Substring(0, separator);
            value = separator < 0 ? null : token.Substring(separator + 1);
        }

        sealed class Binding
        {
            public int Condition, Cost, Target, Operation;
            public uint Description, Count;
            public Binding Copy() => (Binding)MemberwiseClone();
        }

        sealed class Parser
        {
            // Token zero represents an absent callback. Pair each delimiter and Lua
            // block with its end, so nested closures are never part of the outer body.
            readonly List<string> tokens = new List<string> { "" };
            readonly List<int> lines = new List<int> { 0 };
            readonly List<int> end = new List<int> { 0 };
            readonly Dictionary<string, int> functions = new Dictionary<string, int>();
            int init;
            uint card;
            int budget = 200000;
            string At(int i) => i > 0 && i < tokens.Count ? tokens[i] : "";
            static bool Ident(char c) => c == '_' || char.IsLetter(c);

            public bool Read(string s)
            {
                int line = 1;
                var stack = new Stack<int>();
                for (int i = 0; i < s.Length;)
                {
                    char c = s[i];
                    if (char.IsWhiteSpace(c) || c == '\ufeff')
                    {
                        if (c == '\n' || (c == '\r' && (i + 1 >= s.Length || s[i + 1] != '\n'))) line++;
                        i++;
                        continue;
                    }
                    bool comment = c == '-' && i + 1 < s.Length && s[i + 1] == '-';
                    if (comment) i += 2;
                    string word;
                    int startLine = line;
                    if (i < s.Length && s[i] == '[' && LongBracket(s, i, out int n))
                    {
                        int close = s.IndexOf("]" + new string('=', n) + "]", i + n + 2, StringComparison.Ordinal);
                        if (close < 0) return false;
                        while (i < close + n + 2) if (s[i++] == '\n') line++;
                        if (comment) continue;
                        word = "<string>";
                    }
                    else if (comment)
                    {
                        while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++;
                        continue;
                    }
                    else if (c == '\'' || c == '"')
                    {
                        i++;
                        while (i < s.Length && s[i] != c)
                        {
                            if (s[i] == '\\' && i + 1 < s.Length) i++;
                            if (s[i++] == '\n') line++;
                        }
                        if (i == s.Length) return false;
                        i++;
                        word = "<string>";
                    }
                    else
                    {
                        int first = i++;
                        if (Ident(c) || char.IsDigit(c))
                        {
                            while (i < s.Length && (Ident(s[i]) || char.IsDigit(s[i]))) i++;
                        }
                        else if (i < s.Length && s[i] == '=' && "=~<>".IndexOf(c) >= 0) i++;
                        word = s.Substring(first, i - first);
                    }
                    int t = tokens.Count;
                    if (t > 100000) return false;
                    tokens.Add(word);
                    lines.Add(startLine);
                    end.Add(t);
                    switch (word)
                    {
                        case "function": case "if": case "do": case "repeat":
                        case "(": case "{": case "[":
                            stack.Push(t);
                            break;
                        case ")": case "}": case "]": case "end": case "until":
                            if (stack.Count == 0) return false;
                            int open = stack.Pop();
                            string expected = tokens[open] switch
                            {
                                "(" => ")", "{" => "}", "[" => "]", "repeat" => "until", _ => "end"
                            };
                            if (word != expected) return false;
                            end[open] = t;
                            break;
                    }
                }
                if (stack.Count != 0) return false;
                for (int i = 1; i < tokens.Count; i++)
                {
                    if (At(i) != "function") continue;
                    int name = i + 1;
                    if (At(name) == "(" && At(i - 1) == "=") name = At(i - 3) == "." ? i - 4 : i - 2;
                    if (At(name) != "(")
                    {
                        string key = At(name + 1) == "." ? At(name) + "." + At(name + 2) : At(name);
                        functions[key] = functions.ContainsKey(key) ? 0 : i;
                        if (key.EndsWith(".initial_effect", StringComparison.Ordinal))
                        {
                            init = i;
                            if (At(name).StartsWith("c", StringComparison.Ordinal))
                                uint.TryParse(At(name).Substring(1), out card);
                        }
                    }
                    i = end[i];
                }
                return init != 0;
            }

            static bool LongBracket(string s, int i, out int n)
            {
                int j = i + 1;
                while (j < s.Length && s[j] == '=') j++;
                n = j - i - 1;
                return j < s.Length && s[j] == '[';
            }

            // Ranges exclude the closing comma or ')'. Skip nested calls and closures.
            List<string> Args(int open)
            {
                var result = new List<string>();
                int first = open + 1;
                for (int j = first; j <= end[open] && --budget > 0; j = end[j] + 1)
                {
                    if (j != end[open] && At(j) != ",") continue;
                    if (j > first)
                    {
                        budget -= j - first;
                        if (budget <= 0) break;
                        result.Add(string.Concat(tokens.GetRange(first, j - first)));
                    }
                    first = j + 1;
                }
                return result;
            }

            static string Arg(List<string> args, int index) => index < args.Count ? args[index] : "";
            uint Number(string s)
            {
                if (s == "id") return card;
                if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    return uint.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex) ? hex : 0;
                return uint.TryParse(s, out uint n) ? n : 0;
            }

            int Resolve(int first, string name) => At(first) == "function" ? first :
                functions.TryGetValue(name, out int at) && at > 0 ? at : -1;

            public void Collect(List<Summary> result)
            {
                var vars = new Dictionary<string, Binding>();
                for (int i = init + 1; i < end[init] && budget > 0; i++)
                {
                    if (At(i) == "function") { i = end[i]; continue; }
                    if (At(i + 1) == "=")
                    {
                        string name = At(i);
                        if (At(i + 2) == "Effect" && At(i + 3) == "." && At(i + 4) == "CreateEffect")
                            vars[name] = new Binding();
                        else if (At(i + 3) == ":" && At(i + 4) == "Clone" && vars.TryGetValue(At(i + 2), out var original))
                            vars[name] = original.Copy();
                        else vars.Remove(name);
                    }
                    if (At(i + 1) != ":" || At(i + 3) != "(") continue;
                    string method = At(i + 2);
                    var args = Args(i + 3);
                    string arg = Arg(args, 0);
                    if (method == "RegisterEffect" && vars.TryGetValue(arg, out var registration))
                    {
                        if (registration.Operation != 0) result.Add(Describe(registration));
                        continue;
                    }
                    if (!vars.TryGetValue(At(i), out var binding)) continue;
                    switch (method)
                    {
                        case "SetOperation": binding.Operation = Resolve(i + 4, arg); break;
                        case "SetTarget": binding.Target = Resolve(i + 4, arg); break;
                        case "SetCost": binding.Cost = Resolve(i + 4, arg); break;
                        case "SetCondition": binding.Condition = Resolve(i + 4, arg); break;
                        case "SetCountLimit":
                            string[] code = Arg(args, 1).Split('+');
                            binding.Count = Number(code[0]);
                            if (code.Length > 1 && binding.Count > 0)
                                binding.Count = code.Length == 2 && Number(code[1]) > 0 ? unchecked(binding.Count + Number(code[1])) : 0;
                            break;
                        case "SetDescription":
                            binding.Description = Number(arg);
                            if (arg.StartsWith("aux.Stringid(", StringComparison.Ordinal) && At(i + 7) == "(")
                            {
                                var parts = Args(i + 7);
                                uint id = Number(Arg(parts, 0));
                                if (id > 0 && uint.TryParse(Arg(parts, 1), out uint idx) && idx < 16)
                                    binding.Description = (id << 4) | idx;
                            }
                            break;
                    }
                }
            }

            Summary Describe(Binding binding)
            {
                uint Line(int index) => index > 0 ? (uint)lines[index] : 0;
                var summary = new Summary
                {
                    Description = binding.Description, CountCode = binding.Count,
                    OperationLine = (int)Line(binding.Operation), TargetLine = Line(binding.Target),
                    CostLine = Line(binding.Cost), ConditionLine = Line(binding.Condition)
                };
                var unknown = new List<string>();
                summary.Conditions = Extract(binding.Condition, Part.Condition, summary, unknown);
                summary.Costs = Extract(binding.Cost, Part.Cost, summary, unknown);
                summary.Targets = Extract(binding.Target, Part.Target, summary, unknown);
                summary.Operations = Extract(binding.Operation, Part.Operation, summary, unknown);
                summary.Unknown = unknown.ToArray();
                summary.Partial |= unknown.Count > 0 || summary.Operations.Length == 0 || budget <= 0;
                return summary;
            }

            enum Part { Condition, Cost, Target, Operation }

            static void Add(List<string> list, string value)
            {
                if (!list.Contains(value)) list.Add(value);
            }

            string[] Extract(int function, Part part, Summary summary, List<string> unknown)
            {
                if (function <= 0)
                {
                    if (function < 0) Add(unknown, part.ToString());
                    return Array.Empty<string>();
                }
                var output = new List<string>();
                var locals = new Dictionary<string, string>();
                var updates = new Dictionary<string, string>();
                var values = new Dictionary<string, string>();
                int parameter = function + 1;
                while (parameter < end[function] && At(parameter) != "(") parameter++;
                if (parameter >= end[function]) { summary.Partial = true; return Array.Empty<string>(); }
                int body = end[parameter] + 1;
                if (part == Part.Condition)
                {
                    // Require the whole expression. A mention of PHASE_MAIN1 alone
                    // could just as well be a negated or unrelated condition.
                    string variable = At(body + 1);
                    if (end[function] - body == 16 && string.Concat(tokens.GetRange(body, 16)) ==
                        "local" + variable + "=Duel.GetCurrentPhase()return" + variable + "==PHASE_MAIN1or" + variable + "==PHASE_MAIN2")
                        return new[] { "main_phase" };
                    summary.Partial = true;
                    return Array.Empty<string>();
                }

                for (int i = body; i < end[function] && --budget > 0; i++)
                {
                    string name = At(i);
                    if (name == "function") { summary.Partial = true; i = end[i]; continue; }
                    if (name == "if" || name == "and" || name == "or" || name == "for" || name == "while" || name == "repeat")
                        summary.Partial = true;
                    if (At(i + 1) == "=")
                    {
                        locals.Remove(name);
                        updates.Remove(name);
                        values.Remove(name);
                        if (At(i - 1) == "local" && (lines[i + 2] < lines[i + 3] || At(i + 3) == ";") &&
                            uint.TryParse(At(i + 2), out _)) locals[name] = At(i + 2);
                        if (At(i + 2) == "e" && At(i + 3) == ":" && At(i + 4) == "GetHandler" &&
                            At(i + 5) == "(" && At(i + 6) == ")" && (lines[i + 6] < lines[i + 7] || At(i + 7) == ";"))
                            locals[name] = "self";
                        if (At(i + 3) == ":" && At(i + 4) == "Clone")
                        {
                            if (updates.TryGetValue(At(i + 2), out var u)) updates[name] = u;
                            if (values.TryGetValue(At(i + 2), out var v)) values[name] = v;
                        }
                        if (At(i + 2) == "Duel" && At(i + 4) == "SelectMatchingCard" && At(i + 5) == "(")
                        {
                            var select = Args(i + 5);
                            if (Arg(select, 3) == "LOCATION_DECK" && Arg(select, 4) == "0") locals[name] = "deck";
                        }
                    }
                    if ((At(i + 1) != "." && At(i + 1) != ":") || At(i + 3) != "(")
                    {
                        if (At(i + 1) == "(" && name.Length > 0 && Ident(name[0]) && At(i - 1) != "." && At(i - 1) != ":" &&
                            name != "and" && name != "or" && name != "if" && name != "not" && name != "return" && name != "elseif")
                            Add(unknown, name);
                        continue;
                    }
                    string method = At(i + 2);
                    var args = Args(i + 3);
                    string arg = Arg(args, 0);
                    string call = name + At(i + 1) + method;
                    if (part == Part.Target)
                    {
                        if (call == "Duel.SelectTarget")
                        {
                            bool own = Arg(args, 2) == "tp" && Arg(args, 3) == "LOCATION_MZONE" && Arg(args, 4) == "0";
                            bool opp = Arg(args, 2) == "tp" && Arg(args, 3) == "0" && Arg(args, 4) == "LOCATION_MZONE";
                            string target = own ? "own_monster" : opp ? (Arg(args, 1) == "Card.IsFaceup" ?
                                "opponent_faceup_monster" : "opponent_monster") : "target";
                            Add(output, Quantity(target, Arg(args, 5) == Arg(args, 6) ? Arg(args, 5) : "", locals, summary));
                        }
                        else if (call == "Duel.SetTargetCard") Add(output, "target");
                        continue;
                    }
                    if (At(i + 1) == ":")
                    {
                        switch (method)
                        {
                            case "SetCode":
                                if (arg == "EFFECT_UPDATE_ATTACK") updates[name] = "atk";
                                else if (arg == "EFFECT_UPDATE_DEFENSE") updates[name] = "def";
                                else { updates.Remove(name); Add(unknown, method); }
                                break;
                            case "SetValue": values[name] = arg; break;
                            case "RegisterEffect":
                                if (updates.TryGetValue(arg, out string stat))
                                {
                                    values.TryGetValue(arg, out string value);
                                    if (value != null && value.StartsWith("-", StringComparison.Ordinal) &&
                                        value.IndexOfAny(new[] { '+', '-', '*', '/', '%', '^', '|' }, 1) < 0)
                                    {
                                        stat = "lower_" + stat;
                                        value = value.Substring(1);
                                    }
                                    Add(output, Quantity(stat, value ?? "", locals, summary));
                                }
                                else Add(unknown, method);
                                break;
                            case "AddCounter": Add(output, Quantity(arg == "COUNTER_APHRODISIAC" ? "aphrodisiac" : "add_counter",
                                Arg(args, 1), locals, summary)); break;
                            case "RemoveOverlayCard": Add(output, "detach"); break;
                            default: summary.Partial = true; break;
                        }
                        continue;
                    }
                    switch (call)
                    {
                        case "Duel.Draw": Add(output, Quantity("draw", Arg(args, 1), locals, summary)); break;
                        case "Duel.Recover": Add(output, Quantity("recover", Arg(args, 1), locals, summary)); break;
                        case "Duel.Damage": Add(output, Quantity("damage", Arg(args, 1), locals, summary)); break;
                        case "Duel.PayLPCost": Add(output, Quantity("pay_lp", Arg(args, 1), locals, summary)); break;
                        case "Duel.Destroy": Add(output, "destroy"); break;
                        case "Duel.Remove": Add(output, "banish"); break;
                        case "Duel.SendtoGrave": Add(output, Arg(args, 1).Contains("REASON_DISCARD") ? "discard" : "grave"); break;
                        case "Duel.SendtoHand": Add(output, locals.TryGetValue(arg, out var from) && from == "deck" ? "search" : "hand"); break;
                        case "Duel.SendtoDeck": Add(output, "deck"); break;
                        case "Duel.SpecialSummon": case "Duel.SpecialSummonStep":
                            Add(output, arg == "e:GetHandler()" || (locals.TryGetValue(arg, out var obj) && obj == "self")
                                ? "summon_self" : "summon"); break;
                        case "Duel.SSet": case "Duel.MSet": Add(output, "set"); break;
                        case "Duel.Summon": Add(output, "normal"); break;
                        case "Duel.ChangePosition": Add(output, "position"); break;
                        case "Duel.GetControl": case "Duel.SwapControl": Add(output, "control"); break;
                        case "Duel.Equip": Add(output, "equip"); break;
                        case "Duel.CreateToken": Add(output, "token"); break;
                        case "Duel.NegateSummon": Add(output, "negate_summon"); break;
                        case "Duel.NegateActivation": Add(output, "negate_activation"); break;
                        case "Duel.NegateEffect": Add(output, "negate_effect"); break;
                        case "Duel.RemoveOverlayCard": Add(output, "detach"); break;
                        case "Duel.Release": Add(output, "release"); break;
                        case "Duel.DiscardHand": Add(output, "discard"); break;
                        case "Era.SetAroused": Add(output, "arouse"); break;
                        case "Era.AddAphrodisiacCounter": Add(output, Quantity("aphrodisiac", Arg(args, 2), locals, summary)); break;
                        case "Era.CannotBeMaterial": Add(output, "no_material"); break;
                        case "Duel.Hint": case "Duel.BreakEffect": case "Effect.CreateEffect": break;
                        default: Add(unknown, call); break;
                    }
                }
                if (output.Count == 0 && part != Part.Target) summary.Partial = true;
                return output.ToArray();
            }

            static string Quantity(string key, string expr, Dictionary<string, string> locals, Summary summary)
            {
                if (locals.TryGetValue(expr, out string value)) expr = value;
                if (uint.TryParse(expr, NumberStyles.None, CultureInfo.InvariantCulture, out uint n))
                    return key + ":" + n.ToString(CultureInfo.InvariantCulture);
                summary.Partial = true;
                return key;
            }
        }
    }
}
