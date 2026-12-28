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
            internal bool EventIndependent;
            public int OperationLine;
            public uint Description, CountCode, TargetLine, CostLine, ConditionLine;
            internal List<(uint code, uint index, string[] operations)> Options;
            internal int OperationsBeforeChoice;
            internal List<List<uint>> OptionOrders;
        }

        // OcgLibrary owns immutable arrays and replaces them when reloading scripts.
        // Neither the cache nor a Summary keeps the source or the parse tree alive.
        static readonly ConditionalWeakTable<byte[], OcgScriptAnalysis> Cache = new ConditionalWeakTable<byte[], OcgScriptAnalysis>();
        static readonly OcgScriptAnalysis Empty = new OcgScriptAnalysis();
        readonly List<Summary> effects = new List<Summary>();
        public IReadOnlyList<Summary> Effects => effects;

        public static OcgScriptAnalysis Analyze(byte[] script) =>
            script == null || script.Length == 0 || script.Length > 1024 * 1024 ? Empty : Cache.GetValue(script, Parse);

        // Match the whole prompt to one declaration before numbering any row.
        // The string slot, Lua return value and printed position can all differ.
        public int[] OptionNumbers(uint code, List<uint> values, int operationLine = 0)
        {
            if (code == 0 || values.Count == 0 || values.Count > 16) return null;
            int[] result = null;
            foreach (var effect in effects)
            {
                if (effect.OptionOrders == null || operationLine > 0 && effect.OperationLine != operationLine) continue;
                foreach (var order in effect.OptionOrders)
                {
                    var candidate = new int[values.Count];
                    bool matches = true;
                    for (int i = 0; i < values.Count; i++)
                    {
                        uint value = values[i];
                        if (value >> 4 != code) return null;
                        candidate[i] = 1 + order.IndexOf(order[0] < 16 ? value & 15 : value);
                        if (candidate[i] <= (i == 0 ? 0 : candidate[i - 1])) { matches = false; break; }
                    }
                    if (!matches) continue;
                    if (result != null)
                        for (int i = 0; i < values.Count; i++)
                            if (result[i] != candidate[i]) return null;
                    result = candidate;
                }
            }
            return result;
        }

        // Resolve by the script's string ID. The displayed position changes when
        // disabled choices are omitted. A zero owner here means GetID()'s "id".
        public Summary FindOption(uint code, uint description, out string[] operations, int operationLine = 0)
        {
            operations = null;
            if (code == 0 || description >> 4 != code) return null;
            Summary match = null;
            foreach (var effect in effects)
            {
                if (effect.Options == null || operationLine > 0 && effect.OperationLine != operationLine) continue;
                foreach (var option in effect.Options)
                {
                    if ((option.code != 0 && option.code != code) || option.index != (description & 15)) continue;
                    if (match != null || option.operations == null || option.operations.Length == 0)
                    {
                        operations = null;
                        return null;
                    }
                    match = effect;
                    operations = option.operations;
                }
            }
            return match;
        }

        static OcgScriptAnalysis Parse(byte[] bytes)
        {
            var result = new OcgScriptAnalysis();
            var parser = new Parser();
            if (parser.Read(Encoding.UTF8.GetString(bytes))) parser.Collect(result.effects);
            return result;
        }

        // Unlike tooltip matching, grouping removes a choice. Require a unique registration
        // and exact callback lines from the live effect, including absent callbacks.
        public bool CanCombineTriggers(OcgEffectInfo info)
        {
            const uint triggerF = 0x200;
            if (info.Id == 0 || info.Script == 0 || info.Source != info.Script || info.Granted ||
                (info.Type & triggerF) == 0 || info.Maximum != 1 || info.Used != 0 || info.OperationLine == 0)
                return false;
            bool found = false;
            foreach (var effect in effects)
            {
                if (effect.OperationLine != info.OperationLine || effect.TargetLine != info.TargetLine ||
                    effect.CostLine != info.CostLine || effect.ConditionLine != info.ConditionLine ||
                    effect.Description != info.Description || effect.CountCode != info.CountCode) continue;
                if (found || !effect.EventIndependent) return false;
                found = true;
            }
            return found;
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
            public bool Mandatory;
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
                        case "SetType": binding.Mandatory = arg.Contains("EFFECT_TYPE_TRIGGER_F"); break;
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

            // Only recognize explicit, conventional callback signatures. The event player
            // equality is safe in a condition because every offered occurrence passed it.
            // Reject indirect event access and unknown calls, even in nested branches.
            static readonly string[] callbackArgs = { "e", "tp", "eg", "ep", "ev", "re", "r", "rp", "chk", "chkc" };
            int dependencyBudget = 100000;

            bool IndependentCallback(int function, bool condition = false)
            {
                if (function == 0) return true;
                if (function < 0 || At(function + 2) != "." || At(function + 4) != "(") return false;
                int open = function + 4, close = end[open];
                int count = (close - open) / 2;
                if (count < 8 || count > callbackArgs.Length || close != open + 2 * count) return false;
                for (int j = 0; j < count; j++)
                    if (At(open + 2 * j + 1) != callbackArgs[j] || (j > 0 && At(open + 2 * j) != ",")) return false;
                int first = close + 1;
                if (condition && end[function] == first + 4 && At(first) == "return" &&
                    At(first + 1) == "ep" && At(first + 2) == "==" && At(first + 3) == "tp") return true;
                return IndependentBody(first, end[function], true);
            }

            bool IndependentBody(int first, int stop, bool allowFilter)
            {
                for (int i = first; i < stop; i++)
                {
                    if (--dependencyBudget <= 0) return false;
                    string word = At(i);
                    if (word is "eg" or "ep" or "ev" or "re" or "r" or "rp" or "function" or "for" or
                        "GetChainEvent" or "CHAININFO_CHAIN_ID" or "CheckEvent" or "[" or "{" or "<string>") return false;
                    // Numeric selectors and aliases can expose an occurrence's unique chain ID.
                    if (word == "GetChainInfo")
                    {
                        if (At(i + 1) != "(" || At(i + 2) != "0" || At(i + 3) != ",") return false;
                        int close = end[i + 1];
                        for (int j = i + 3; j < close; j += 2)
                            if (At(j) != "," || At(j + 1) is not ("CHAININFO_TRIGGERING_PLAYER" or
                                "CHAININFO_TARGET_CARDS" or "CHAININFO_TARGET_PLAYER" or "CHAININFO_TARGET_PARAM"))
                                return false;
                    }
                    // Do not accept an opaque function value as a selection predicate.
                    if (word is "SelectTarget" or "SelectMatchingCard" or "GetMatchingGroupCount" or "Filter")
                    {
                        int predicate = i + (word is "SelectTarget" or "SelectMatchingCard" ? 4 : 2);
                        if (At(i + 1) != "(" || (At(predicate) != "nil" && At(predicate + 1) != ".")) return false;
                    }
                    if (word == ".")
                    {
                        string owner = At(i - 1), member = At(i + 1);
                        if (owner == "Duel" && member is "Hint" or "SelectTarget" or "SetOperationInfo" or
                            "GetFirstTarget" or "Destroy" or "GetMatchingGroupCount" or "SelectMatchingCard" or
                            "SendtoHand" or "ConfirmCards" or "NegateRelatedChain" or "GetChainInfo" or "Remove" or
                            "ChangePosition" or "SetTargetPlayer" or "SetTargetParam" or "Draw" or "Recover" or "Damage") continue;
                        if (owner == "Effect" && member == "CreateEffect" ||
                            owner == "Card" && member is "IsAbleToRemove" or "IsRelateToEffect" ||
                            owner == "aux" && member == "NegateAnyFilter") continue;
                        // A locally declared filter may itself consult the chain event.
                        if (!allowFilter || !functions.TryGetValue(owner + "." + member, out int filter) ||
                            filter <= 0 || At(filter + 4) != "(" || !IndependentBody(end[filter + 4] + 1, end[filter], false))
                            return false;
                    }
                    if (word == ":" && At(i + 1) is not ("IsLocation" or "IsControler" or "IsOnField" or
                        "IsFaceup" or "IsType" or "IsRace" or "IsSetCard" or "IsAbleToRemove" or "IsAbleToHand" or
                        "IsCanChangePosition" or "IsCanBeDisabledByEffect" or "IsRelateToEffect" or "GetHandler" or
                        "GetCount" or "Filter" or "SetType" or "SetProperty" or "SetCode" or "SetReset" or "SetValue" or
                        "RegisterEffect" or "Clone")) return false;
                    if (word == "(" && At(i - 1) == ")") return false;
                    if (word == "(" && At(i - 2) is not ("." or ":") && Ident(At(i - 1)[0]) &&
                        At(i - 1) is not ("if" or "and" or "or" or "not" or "return")) return false;
                }
                return true;
            }

            Summary Describe(Binding binding)
            {
                uint Line(int index) => index > 0 ? (uint)lines[index] : 0;
                var summary = new Summary
                {
                    Description = binding.Description, CountCode = binding.Count,
                    OperationLine = (int)Line(binding.Operation), TargetLine = Line(binding.Target),
                    CostLine = Line(binding.Cost), ConditionLine = Line(binding.Condition),
                    EventIndependent = binding.Mandatory && IndependentCallback(binding.Condition, true) && IndependentCallback(binding.Cost) &&
                        IndependentCallback(binding.Target) && IndependentCallback(binding.Operation)
                };
                var unknown = new List<string>();
                summary.Conditions = Extract(binding.Condition, Part.Condition, summary, unknown);
                summary.Costs = Extract(binding.Cost, Part.Cost, summary, unknown);
                summary.Targets = Extract(binding.Target, Part.Target, summary, unknown, operation: binding.Operation);
                summary.Operations = Extract(binding.Operation, Part.Operation, summary, unknown);
                summary.Unknown = unknown.ToArray();
                summary.Partial |= unknown.Count > 0 || summary.Operations.Length == 0 || budget <= 0;
                return summary;
            }

            enum Part { Condition, Cost, Target, Operation }

            bool StringId(int cursor, out uint code, out uint index)
            {
                code = index = 0;
                if (At(cursor) != "aux" || At(cursor + 1) != "." || At(cursor + 2) != "Stringid" ||
                    At(cursor + 3) != "(" || At(cursor + 5) != "," || At(cursor + 7) != ")") return false;
                string owner = At(cursor + 4);
                code = Number(owner);
                return (owner == "id" || code != 0) && uint.TryParse(At(cursor + 6), out index) && index < 16;
            }

            static void RecordOrder(Summary summary, List<uint> order)
            {
                if (order.Count < 2 || order.Count > 16) return;
                for (int i = 1; i < order.Count; i++)
                    if (order[i] >> 4 != order[0] >> 4 || order.IndexOf(order[i]) != i) return;
                (summary.OptionOrders ??= new List<List<uint>>()).Add(order);
            }

            // Pair each conditional append with its parallel return value. An
            // offset table can use zero-based keys, Lua array appends cannot.
            bool PackedChoices(int function, int call, string list, Summary summary,
                Dictionary<int, (uint code, uint index)> choices, out string map, out bool zeroBased)
            {
                map = null;
                zeroBased = false;
                var order = new List<uint>();
                string offset = null;
                bool declared = false, mapped = true, last = false;
                for (int i = function + 1; i < call && --budget > 0; i++)
                {
                    if (map != null && At(i) == map && i != call - 2) mapped = false;
                    if (At(i) != list || At(i - 1) == "#") continue;
                    if (!declared)
                    {
                        if (At(i - 1) != "local") return false;
                        int assignment = i + 1;
                        while (assignment < call && At(assignment) == ",") assignment += 2;
                        if (At(assignment) != "=" || At(assignment + 1) != "{" || At(assignment + 2) != "}") return false;
                        declared = true;
                        continue;
                    }
                    if (last || At(i + 1) != "[") return false;
                    int close = end[i + 1];
                    bool append = At(i + 2) == "#";
                    if (append && (At(i + 3) != list || At(i + 4) != "+" || At(i + 5) != "1" || close != i + 6)) return false;
                    if (!append && (close != i + 3 || !Ident(At(i + 2)[0]))) return false;
                    offset ??= At(i + 2);
                    if (offset != At(i + 2) || At(close + 1) != "=" ||
                        !StringId(close + 2, out uint code, out uint index)) return false;
                    order.Add((code << 4) | index);
                    int j = close + 10;
                    if (At(j) == ";") j++;
                    if (At(j + 1) == "[" && At(j) != list)
                    {
                        int keyEnd = end[j + 1];
                        bool zero = !append && keyEnd == j + 5 && At(j + 3) == "-" && At(j + 4) == "1";
                        if (map == null) { map = At(j); zeroBased = zero; }
                        if (map != At(j) || zero != zeroBased || At(j + 2) != offset ||
                            (append ? keyEnd != j + 6 || At(j + 3) != map || At(j + 4) != "+" || At(j + 5) != "1"
                                    : !zero && keyEnd != j + 3) ||
                            At(keyEnd + 1) != "=" || !int.TryParse(At(keyEnd + 2), out int value) ||
                            choices.ContainsKey(value)) return false;
                        choices.Add(value, (code, index));
                        j = keyEnd + 3;
                        if (At(j) == ";") j++;
                    }
                    else mapped = false;
                    if (!append)
                    {
                        if (At(j) == offset && At(j + 1) == "=" && At(j + 2) == offset &&
                            At(j + 3) == "+" && At(j + 4) == "1") j += 5;
                        else last = true;
                    }
                    if (At(j) != "end" && At(j) != "local" && At(j) != "if" && At(j) != ";") return false;
                    i = j - 1;
                }
                if (budget <= 0 || order.Count < 2) return false;
                RecordOrder(summary, order);
                return mapped && map != null && choices.Count == order.Count;
            }

            // Auxiliary.SelectFromOptions returns the original one-based table
            // position (or its explicit third field). Duel.SelectOption is zero-based.
            void ReadOptions(int call, bool helper, int function, int operation, Summary summary)
            {
                bool wrapped = At(call - 1) == "[";
                int assignment = call - (wrapped ? 3 : 1);
                string variable = At(assignment - 1);
                if (At(assignment) != "=" || variable.Length == 0 || !Ident(variable[0])) return;
                int open = call + 3, close = end[open];
                int cursor = open + 1;
                while (cursor < close && At(cursor) != ",") cursor = end[cursor] + 1;
                var choices = new Dictionary<int, (uint code, uint index)>();
                if (!helper && cursor + 7 == close && At(cursor + 1) == "table" && At(cursor + 2) == "." &&
                    At(cursor + 3) == "unpack" && At(cursor + 4) == "(" && At(cursor + 6) == ")")
                {
                    if (!PackedChoices(function, call, At(cursor + 5), summary, choices, out string map, out bool zero)) return;
                    cursor = close + 1;
                    bool shifted = At(cursor) == "+" && At(cursor + 1) == "1";
                    if (shifted) cursor += 2;
                    if (wrapped)
                    {
                        if (At(call - 2) != map || zero == shifted || At(cursor++) != "]") return;
                    }
                    else if (At(cursor) == "local" && At(cursor + 2) == "=" && At(cursor + 3) == map &&
                        At(cursor + 4) == "[" && At(cursor + 5) == variable)
                    {
                        variable = At(cursor + 1);
                        cursor += 6;
                        if (!shifted && At(cursor) == "+" && At(cursor + 1) == "1") { shifted = true; cursor += 2; }
                        if (zero == shifted || At(cursor++) != "]") return;
                    }
                    else
                    {
                        if (zero == shifted) return;
                        variable = map + "[" + variable + "]";
                    }
                    ReadBranches(function, operation, cursor, variable, choices, summary);
                    return;
                }
                if (wrapped) return;
                var order = new List<uint>();
                while (cursor < close && --budget > 0)
                {
                    if (At(cursor++) != ",") return;
                    int value = choices.Count;
                    int table = cursor;
                    if (helper)
                    {
                        if (At(cursor++) != "{") return;
                        while (cursor < end[table] && At(cursor) != ",") cursor = end[cursor] + 1;
                        if (At(cursor++) != ",") return;
                        value++;
                    }
                    if (!StringId(cursor, out uint code, out uint index)) return;
                    order.Add((code << 4) | index);
                    cursor += 8;
                    if (helper)
                    {
                        if (At(cursor) == ",")
                        {
                            cursor++;
                            if (cursor < end[table] && !int.TryParse(At(cursor++), out value)) return;
                        }
                        if (cursor++ != end[table]) return;
                    }
                    if (choices.ContainsKey(value)) return;
                    choices.Add(value, (code, index));
                }
                if (choices.Count < 2 || cursor != close) return;
                // A scaled return (e.g. [A,C] * 2 in a sibling elseif)
                // is a remapped subset, not an independent printed order.
                if (!helper && At(close + 1) == "*" && int.TryParse(At(close + 2), out int scale) && scale > 1)
                    return;
                RecordOrder(summary, order);
                cursor++;
                ReadBranches(function, operation, cursor, variable, choices, summary);
            }

            // Only skip alternate arms of the exact enclosing if. Their default
            // assignments are never executed on the path that opened the menu.
            int AfterSelection(int function, int cursor)
            {
                if (At(cursor) == ";") cursor++;
                if (At(cursor) != "elseif" && At(cursor) != "else" && At(cursor) != "end") return cursor;
                for (int i = cursor - 1; i > function && --budget > 0; i--)
                {
                    if (end[i] < cursor) continue;
                    if (At(i) != "if") return cursor;
                    return end[i] + 1;
                }
                return cursor;
            }

            bool ReadSelector(ref int cursor, string selector)
            {
                int size = selector == "e:GetLabel()" ? 5 : selector.Contains("[") ? 4 : 1;
                if (cursor + size > tokens.Count) return false;
                if (size == 1 ? At(cursor) != selector : string.Concat(tokens.GetRange(cursor, size)) != selector) return false;
                cursor += size;
                return true;
            }

            void ReadBranches(int function, int operation, int cursor, string variable,
                Dictionary<int, (uint code, uint index)> choices, Summary summary)
            {
                cursor = AfterSelection(function, cursor);
                if (operation != 0)
                {
                    if (operation < 0 || At(cursor) != "e" || At(cursor + 1) != ":" ||
                        At(cursor + 2) != "SetLabel" || At(cursor + 3) != "(") return;
                    cursor += 4;
                    if (!ReadSelector(ref cursor, variable) || At(cursor++) != ")") return;
                    for (int i = cursor; i < end[function] && --budget > 0; i++)
                        if (At(i) == "SetLabel" && At(i - 2) == "e") return;
                    function = operation;
                    cursor = function + 1;
                    while (cursor < end[function] && At(cursor) != "(") cursor++;
                    cursor = end[cursor] + 1;
                    variable = "e:GetLabel()";
                    // Allow setup locals before the label is read, including a
                    // direct comparison in the first if instead of a local copy.
                    while (cursor < end[function] && At(cursor) == "local" && --budget > 0)
                    {
                        if (At(cursor + 2) != "=") return;
                        int rhs = cursor + 3;
                        if (ReadSelector(ref rhs, variable))
                        {
                            variable = At(cursor + 1);
                            cursor = rhs;
                            break;
                        }
                        int line = lines[cursor];
                        while (cursor < end[function] && lines[cursor] == line && --budget > 0)
                        {
                            if (At(cursor) == "SetLabel" || At(cursor) == "function" || At(cursor) == "if") return;
                            cursor++;
                        }
                    }
                }
                if (At(cursor) != "if" && At(cursor) != "local" && At(cursor) != ";") return;
                while (cursor < end[function] && --budget > 0 && At(cursor) != "if")
                {
                    if (At(cursor) == variable || At(cursor) == "function" || At(cursor) == "SetLabel") return;
                    cursor++;
                }
                if (cursor >= end[function] || At(cursor) != "if") return;
                int stop = end[cursor];
                var branches = new List<(uint, uint, string[])>();
                var selected = new List<int>();
                while (cursor < stop && --budget > 0)
                {
                    selected.Clear();
                    if (At(cursor) == "else")
                    {
                        if (choices.Count != 1) return;
                        selected.AddRange(choices.Keys);
                        cursor++;
                    }
                    else
                    {
                        do
                        {
                            cursor++;
                            if (!ReadSelector(ref cursor, variable) || At(cursor++) != "==" ||
                                !int.TryParse(At(cursor++), out int value) || !choices.ContainsKey(value)) return;
                            selected.Add(value);
                        } while (At(cursor) == "or" && --budget > 0);
                        if (At(cursor++) != "then") return;
                    }
                    int first = cursor;
                    while (cursor < stop && --budget > 0 && At(cursor) != "else" && At(cursor) != "elseif")
                        cursor = end[cursor] + 1;
                    var operations = Extract(function, Part.Operation, new Summary(), new List<string>(),
                        first: first, limit: cursor, depth: 1);
                    if (budget <= 0) return;
                    foreach (int value in selected)
                    {
                        if (!choices.TryGetValue(value, out var choice)) return;
                        choices.Remove(value);
                        branches.Add((choice.code, choice.index, operations));
                    }
                }
                if (budget <= 0 || choices.Count != 0) return;
                if (summary.Options == null) summary.Options = branches;
                else summary.Options.AddRange(branches);
            }

            static void Add(List<string> list, string value)
            {
                if (!list.Contains(value)) list.Add(value);
            }

            static string SourceZone(string own, string other)
            {
                if (own != "0" && other != "0" && own != other) return null;
                switch (own == "0" ? other : own)
                {
                    case "LOCATION_MZONE": case "LOCATION_SZONE": case "LOCATION_ONFIELD": return "field";
                    case "LOCATION_HAND": return "hand";
                    case "LOCATION_GRAVE": return "gy";
                    case "LOCATION_EXTRA": return "extra";
                    case "LOCATION_DECK": return "deck";
                    case "LOCATION_PZONE": return "pendulum";
                    case "LOCATION_REMOVED": return "removed";
                    default: return null;
                }
            }

            static string ZoneAction(string action, string source)
            {
                if (source == null || source == "self" || uint.TryParse(source, out _)) return action;
                if (action == "banish" && source == "removed") return action;
                if (action == "summon" && source == "field") return action;
                return action + "_" + source;
            }

            string[] Extract(int function, Part part, Summary summary, List<string> unknown,
                int operation = 0, int first = 0, int limit = 0, int depth = 0)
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

                if (limit == 0) limit = end[function];
                for (int i = first == 0 ? body : first; i < limit && --budget > 0; i++)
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
                        if (At(i + 2) == "Duel" && (At(i + 4) == "SelectMatchingCard" || At(i + 4) == "GetMatchingGroup" ||
                            At(i + 4) == "GetFieldGroup") && At(i + 5) == "(")
                        {
                            var select = Args(i + 5);
                            int zone = At(i + 4) == "SelectMatchingCard" ? 3 : At(i + 4) == "GetFieldGroup" ? 1 : 2;
                            string source = SourceZone(Arg(select, zone), Arg(select, zone + 1));
                            if (depth > 0 && source != null) locals[name] = source;
                            else if (Arg(select, zone) == "LOCATION_DECK" && Arg(select, zone + 1) == "0") locals[name] = "deck";
                        }
                        if (depth > 0 && At(i + 2) == "Duel" && At(i + 4) == "GetDecktopGroup") locals[name] = "top";
                        if (At(i + 3) == ":" && locals.TryGetValue(At(i + 2), out string origin))
                        {
                            string methodName = At(i + 4);
                            if (methodName == "Select" && origin == "deck") locals[name] = origin;
                            else if (depth > 0 && (methodName == "GetFirst" || methodName == "Select" ||
                                methodName == "FilterSelect" || methodName == "SelectSubGroup" || methodName == "RandomSelect"))
                                locals[name] = methodName == "RandomSelect" && origin == "hand" ? "random_hand" : origin;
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
                    if (depth == 0 && (part == Part.Operation || part == Part.Target && operation > 0) &&
                        (call == "aux.SelectFromOptions" || call == "Duel.SelectOption"))
                    {
                        // The short menu title must not include only the first alternative.
                        summary.OperationsBeforeChoice = summary.Options == null && part == Part.Operation ? output.Count : 0;
                        ReadOptions(i, call == "aux.SelectFromOptions", function, operation, summary);
                    }
                    // Include direct script helpers such as s.apply1(e,tp), once
                    // only, without recursively following arbitrary Lua calls.
                    if (depth == 1 && functions.TryGetValue(call, out int helper) && helper > 0)
                        foreach (var token in Extract(helper, Part.Operation, summary, unknown, depth: 2)) Add(output, token);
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
                            case "Merge":
                                if (!locals.TryGetValue(arg, out var merged) || !locals.TryGetValue(name, out var current) ||
                                    current != merged) locals.Remove(name);
                                break;
                            case "SetCode":
                                if (arg == "EFFECT_UPDATE_ATTACK") updates[name] = "atk";
                                else if (arg == "EFFECT_UPDATE_DEFENSE") updates[name] = "def";
                                else if (depth > 0 && arg == "EFFECT_EXTRA_ATTACK") updates[name] = "extra_attack";
                                else if (depth > 0 && arg == "EFFECT_EXTRA_PENDULUM_SUMMON") updates[name] = "extra_pendulum";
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
                        case "Duel.Damage":
                            Add(output, Quantity(depth > 0 && arg == "tp" ? "damage_self" : "damage", Arg(args, 1), locals, summary));
                            break;
                        case "Duel.PayLPCost": Add(output, Quantity("pay_lp", Arg(args, 1), locals, summary)); break;
                        case "Duel.Destroy": Add(output, "destroy"); break;
                        case "Duel.Remove":
                            Add(output, depth > 0 && locals.TryGetValue(arg, out var removed) ? ZoneAction("banish", removed) : "banish");
                            break;
                        case "Duel.MoveToField":
                            Add(output, Arg(args, 3) switch
                            {
                                "LOCATION_PZONE" => "place_pendulum",
                                "LOCATION_SZONE" => "place_spell",
                                "LOCATION_MZONE" => "place_monster",
                                _ => "place_field"
                            });
                            break;
                        case "Duel.SendtoExtraP": Add(output, "faceup_extra"); break;
                        case "Duel.RegisterEffect":
                            if (updates.TryGetValue(arg, out var registered) && registered == "extra_pendulum") Add(output, registered);
                            else Add(unknown, call);
                            break;
                        case "Duel.SendtoGrave":
                            if (Arg(args, 1).Contains("REASON_DISCARD")) Add(output, "discard");
                            else if (depth > 0 && locals.TryGetValue(arg, out var sent) && (sent == "deck" || sent == "extra"))
                                Add(output, "grave_" + sent);
                            else Add(output, "grave");
                            break;
                        case "Duel.SendtoHand": Add(output, locals.TryGetValue(arg, out var from) && from == "deck" ? "search" : "hand"); break;
                        case "Duel.SendtoDeck":
                            Add(output, depth > 0 && arg.EndsWith(":Filter(Card.IsAbleToExtra,nil)", StringComparison.Ordinal)
                                ? "to_extra" : "deck");
                            break;
                        case "Duel.SpecialSummon": case "Duel.SpecialSummonStep":
                            locals.TryGetValue(arg, out var obj);
                            Add(output, arg == "e:GetHandler()" || obj == "self" ? "summon_self" :
                                depth > 0 ? ZoneAction("summon", obj) : "summon"); break;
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
