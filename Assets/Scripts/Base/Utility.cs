using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
using System.Threading;

public static class Utility
{
    public static int GetOrderDependentHash(List<string> list)
    {
        if (list == null) return 0;

        int hash = 17; // A starting prime seed
        for (int i = 0; i < list.Count; i++)
        {
            unchecked
            {
                // Multiplying the current hash by a prime (31) before adding 
                // the next item ensures that order drastically changes the outcome.
                hash = hash * 31 + (list[i]?.GetHashCode() ?? 0);
            }
        }
        return hash;
    }
    public static double getRandwithVariation(double average, double variationPercentile, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;

        double min = average * (1.0 - variationPercentile);
        double max = average * (1.0 + variationPercentile);

        // Equivalent to Random.Range(min, max) for doubles
        return min + (random.NextDouble() * (max - min));
    }
    public static float getRandwithVariation(float average, float variationPercentile, System.Random rand = null)
    {
        // Fallback to a thread-safe static random instance if none is provided
        var random = rand == null ? Random : rand;

        float min = average * (1.0f - variationPercentile);
        float max = average * (1.0f + variationPercentile);

        // Equivalent to Random.Range(min, max) using NextDouble() cast to float
        return min + ((float)random.NextDouble() * (max - min));
    }
    public static int getRandwithVariation(int average, int variationInt, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;

        int min = average - variationInt;
        int max = average + variationInt;

        // System.Random.Next is exclusive of the upper bound.
        // We add 1 to 'max' to make it inclusive, matching Unity's Random.Range(int, int).
        return random.Next(min, max + 1);
    }

    public static string WrapTextColor(string text, Color32 c)
    {
        return $"<color={HexCOLOR(c)}>{text}</color>";
    }
    public static string HexCOLOR(Color32 c)
    {
        return $"#{c.r:X2}{c.g:X2}{c.b:X2}{c.a:X2}"; ;
    }

    /// <summary>
    /// Draws c's status name/tooltip for faction into text - shared by initScript_Jobs (character detail
    /// panel) and initScript_ManageChara (management canvas), which used to each keep their own near-
    /// identical copy. A work standing (c's MemberType carries a workModule) longer than WorkStandingMaxLength
    /// prints the faction name alone, with the membertype name as the first tooltip line. Always appends,
    /// whenever applicable: the shift description (BuildMemberTypeDescription; only for a workModule MemberType,
    /// so a plain home-faction membership with no schedule doesn't get a meaningless "every day" line),
    /// then "assigned by X" whenever faction's tracked (or defaulted-to-home) source differs from faction
    /// itself - see Character_Factions.GetWorkFactionSourceOrDefault/AddWorkFaction's sourceFaction param,
    /// so an untracked work faction still reports its implicit home-faction source, not just explicit
    /// overrides. Also flags an on-strike member (ShouldWorkFor false - faction owes them unpaid salary):
    /// name wrapped in TextColor_conflict red (only when not dimmed - dim takes precedence) and the
    /// localized strike reason appended to extraTooltip.
    /// <br/>highlightFaction: when non-null, dims the name if faction isn't it (management canvas's
    /// "faction currently being viewed" highlight) - omit for callers with no such concept.
    /// </summary>
    public static void FillFactionRect(scr_HoverableText text, Manageable faction, Character_Trainable c, string extraTooltip, Manageable highlightFaction = null)
    {
        if (faction == null || c == null)
        {
            text.SetText(WrapTextColor(" - ", scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color));
            return;
        }

        bool dim = highlightFaction != null && faction != highlightFaction && !faction.isPlayerFaction;
        bool shouldWork = c.ShouldWorkFor(faction, out string strikeReason);

        bool canWork = c.CanWorkFor(faction, out string haltReason);

        var member = faction.GetMemberType(c);
        bool isWork = member != null && member.workModule != null;

        string name = faction.GetCharaSocialStandingName(c);
        // a work standing too long for one line prints only the faction name; the membertype moves to the tooltip
        bool collapsed = isWork && name.Length > 0
            && WeightedTextLength(faction.FactionDisplayName) + WeightedTextLength(member.SocialStandingLabel) > WorkStandingMaxLength;
        if (collapsed) name = faction.FactionDisplayName;
        if (!shouldWork || !canWork) name = WrapTextColor(name, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
        else if (dim) name = WrapTextColor(name, scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color);

        text.SetText(name, false, extraTooltip);

        string tooltip = faction.GetCharaSocialStandingTooltip(c);
        if (collapsed) tooltip = string.IsNullOrWhiteSpace(tooltip) ? member.SocialStandingLabel : $"{member.SocialStandingLabel}\n{tooltip}";

        // shift detail (work content, hours, days, pay) comes from the workModule, not the membertype name
        if (isWork) tooltip += $"\n\n{BuildMemberTypeDescription(member).TrimEnd()}";

        var source = c.FactionManager.GetWorkFactionSourceOrDefault(faction.ID);
        if (source != null && source != faction)
        {
            tooltip += "\n\n" + LocalizeDictionary.QueryThenParse("management_faction_work_assignedBy_tooltip").Replace("$factionname$", source.FactionDisplayName);
        }
        if (!shouldWork) tooltip += "\n" + WrapTextColor(strikeReason, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
        if (!canWork) tooltip += "\n" + WrapTextColor(haltReason, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
        text.SetExternalTooltip(tooltip);
    }

    /// <summary>
    /// Weighted length of faction name + membertype name above which FillFactionRect prints a work standing as the
    /// faction name alone (see WeightedTextLength).
    /// </summary>
    const float WorkStandingMaxLength = 12f;

    /// <summary>Display length estimate: full-width characters count 1, ASCII 0.5.</summary>
    static float WeightedTextLength(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        float len = 0f;
        for (int i = 0; i < s.Length; i++) len += s[i] < 128 ? 0.5f : 1f;
        return len;
    }

    /// <summary>
    /// A MemberType's shift as job post description text (commands, hours, payout, days); a type without a workModule
    /// (e.g. a household role like family doctor) shows its tooltip and what it provides (providedActivities) instead.
    /// </summary>
    public static string BuildMemberTypeDescription(MemberType memberType)
    {
        if (memberType == null) return "error";
        if (memberType.workModule == null)
        {
            string desc = LocalizeDictionary.QueryThenParse(memberType.ID + "_tooltip", "");
            if (memberType.providedActivities != null && memberType.providedActivities.Count > 0)
            {
                var names = new List<string>();
                foreach (var a in memberType.providedActivities)
                    if (a != null) names.Add(LocalizeDictionary.QueryThenParse(a.workModule?.jobPostID ?? a.ID));
                string provides = LocalizeDictionary.QueryThenParse("ui_assignMemberType_provides").Replace("$list$", String.Join(", ", names));
                desc = string.IsNullOrEmpty(desc) ? provides : $"{desc}\n{provides}";
            }
            return desc;
        }

        var strs = new List<string>();
        // reuse JobPostPreset's display formatting (workCommands/activeHours/PrintPayout)
        var display = new Manageable.JobPostPreset(memberType.workModule);
        foreach (var cid in display.workCommands)
        {
            var c_com = scr_System_Serializer.current.GetByNameOrID_COM(cid);
            if (c_com != null) strs.Add(c_com.DisplayName());
            else Debug.LogError($"CANNOT FIND WORK PRESET COMMAND {cid}");
        }
        return LocalizeDictionary.QueryThenParse("management_jobpost_description_desc")
            .Replace("$description$", String.Join(",", strs))
            .Replace("$hourCount$", display.activeHours.Count.ToString())
            .Replace("$hourRange$", display.PrintHourRanges)
            .Replace("$payout$", display.PrintPayout)
            .Replace("$paymentCadence$", PaymentCadenceUtility.DisplayName(display.paymentCadence))
            .Replace("$days$", display.PrintActiveDays)
            .Replace("$dayCount$", display.ActiveDayCountText)
            .Replace("$additionalDescription$", "");
    }

    /// <summary>
    /// Fills text with c's standing in a recreation faction (Character_Factions.RecreationFactions); the tooltip lists
    /// every sibling of c's MemberType there (the other options of the same membership).
    /// </summary>
    public static void FillRecreationFactionRect(scr_HoverableText text, Manageable faction, Character_Trainable c, string extraTooltip, Manageable highlightFaction = null)
    {
        if (faction == null || c == null)
        {
            text.SetText(WrapTextColor(" - ", scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color));
            return;
        }

        bool dim = highlightFaction != null && faction != highlightFaction && !faction.isPlayerFaction;
        string name = faction.GetCharaSocialStandingName(c);
        if (dim) name = WrapTextColor(name, scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color);
        text.SetText(name, false, extraTooltip);

        string tooltip = faction.GetCharaSocialStandingTooltip(c);

        var member = faction.GetMemberType(c);
        var siblings = member == null ? null : member.GetSiblings();
        if (siblings != null && siblings.Count > 0)
        {
            tooltip += "\n\n" + LocalizeDictionary.QueryThenParse("management_faction_recreation_siblings_tooltip");
            foreach (var sibling in siblings) tooltip += "\n- " + sibling.DisplayName;
        }
        text.SetExternalTooltip(tooltip);
    }

    public static string GetFactionDetail(Manageable faction, Character_Trainable c)
    {
        bool shouldWork = c.ShouldWorkFor(faction, out string strikeReason);
        bool canWork = c.CanWorkFor(faction, out string haltReason);

        string tooltip = $"{faction.GetCharaSocialStandingName(c)}\n{faction.GetCharaSocialStandingTooltip(c)}";
        var member = faction.GetMemberType(c);
        if (member != null && member.workModule != null) tooltip += $"\nwork days per week: {faction.GetWorkDaysPerWeekString(c, false)}";
        var source = c.FactionManager.GetWorkFactionSourceOrDefault(faction.ID);
        if (source != null && source != faction) tooltip += $"\n{LocalizeDictionary.QueryThenParse("management_faction_work_assignedBy_tooltip").Replace("$factionname$", source.FactionDisplayName)}";
        if (!shouldWork) tooltip += $"\n{strikeReason}";
        if (!canWork) tooltip += $"\n{haltReason}";

        return tooltip;
    }

    public static string GetEnumString(System.Type type, object value)
    {
        return System.Enum.GetName(type, value);
    }

    public static string GetRelativeDayString(DateTime current, DateTime target)
    {
        // calendar-day difference, not elapsed time
        int dayDiff = (current.Date - target.Date).Days;
        if (dayDiff >= 365)
        {
            return LocalizeDictionary.QueryThenParse("ui_entry_memory_daystring_years")
                .Replace("$count$", $"{Math.Max(1, current.Year - target.Year)}");
        }
        else if (dayDiff >= 30)
        {
            int monthDiff = (current.Year - target.Year) * 12 + current.Month - target.Month;
            return LocalizeDictionary.QueryThenParse("ui_entry_memory_daystring_months")
                .Replace("$count$", $"{Math.Max(1, monthDiff)}");
        }
        else if (dayDiff > 0)
        {
            return LocalizeDictionary.QueryThenParse("ui_entry_memory_daystring_days")
                .Replace("$count$", $"{dayDiff}");
        }
        else return LocalizeDictionary.QueryThenParse("ui_entry_memory_daystring_today");
    }

    /// <summary>
    /// Provides a thread-safe, thread-static System.Random instance for each thread.
    /// Lazily initializes a new instance with a thread-specific seed if null.
    /// </summary>
    public static System.Random Random
    {
        get
        {
            if (_random == null)
                _random = new System.Random(Environment.TickCount ^ Thread.CurrentThread.ManagedThreadId);
            return _random;
        }
    }

    // Thread-static backing field for Random
    [ThreadStatic]
    private static System.Random _random;

    public static void Shuffle<T>(List<T> list, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>
    /// Only accept Dictionary with object key and int:weight value
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="dict"></param>
    /// <param name="rand"></param>
    /// <returns></returns>
    public static T WeightedRandInDict<T>(Dictionary<T, int> dict, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        var total = dict.Values.Sum();
        var randW = random.Next(0, total);

        var current = default(T);
        foreach(var kvp in dict)
        {
            current = kvp.Key;
            // randW is in [0, total) - strict < gives each key exactly its own weight
            if (randW < kvp.Value) return kvp.Key;
            else randW -= kvp.Value;
        }
        return current;
    }

    public static T WeightedRandInDict<T>(Dictionary<T, double> dict, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        var total = dict.Values.Sum();
        var randW = random.NextDouble() * total;

        var current = default(T);
        foreach (var kvp in dict)
        {
            current = kvp.Key;
            if (randW <= kvp.Value) return kvp.Key;
            else randW -= kvp.Value;
        }
        return current;
    }

    public static T WeightedRandInDict<T>(Dictionary<T, float> dict, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        var total = dict.Values.Sum();
        var randW = (float)(random.NextDouble() * total);

        var current = default(T);
        foreach (var kvp in dict)
        {
            current = kvp.Key;
            if (randW <= kvp.Value) return kvp.Key;
            else randW -= kvp.Value;
        }
        return current;
    }




    public static bool CompareValue(float value1, LogicalOperand operand, float value2)
    {

        switch (operand)
        {
            case LogicalOperand.alwaysTrue:
                return true;
            case LogicalOperand.eq:
                return value1 == value2;
            case LogicalOperand.neq:
                return value1 != value2;
            case LogicalOperand.gte:
                return value1 >= value2;
            case LogicalOperand.lte:
                return value1 <= value2;
            case LogicalOperand.gt:
                return value1 > value2;
            case LogicalOperand.lt:
                return value1 < value2;
            default:
                Debug.LogError("CompareValue (int) Error: invalid operand");
                return false;
        }
    }

    public static bool CompareValue(int value1, LogicalOperand operand, int value2)
    {

        switch (operand)
        {
            case LogicalOperand.alwaysTrue:
                return true;
            case LogicalOperand.eq:
                return value1 == value2;
            case LogicalOperand.neq:
                return value1 != value2;
            case LogicalOperand.gte:
                return value1 >= value2;
            case LogicalOperand.lte:
                return value1 <= value2;
            case LogicalOperand.gt:
                return value1 > value2;
            case LogicalOperand.lt:
                return value1 < value2;
            default:
                Debug.LogError("CompareValue (int) Error: invalid operand");
                return false;
        }
    }
    public static bool CompareValue(bool value1, LogicalOperand operand, string value2)
    {
        //Debug.LogError("Comparevalue climaxed ["+value1+"] ["+operand+"] ["+value2+"]");
        bool value;
        if (!bool.TryParse(value2, out value))
        {
            Debug.LogError("CompareValue (bool) Error: cannot parse value into boolean");
            return false;
        }

        // modify invalid operands into valid ones
        if (operand == LogicalOperand.gte || operand == LogicalOperand.lte) operand = LogicalOperand.eq;
        else if (operand == LogicalOperand.gt || operand == LogicalOperand.lt) operand = LogicalOperand.neq;

        switch (operand)
        {
            case LogicalOperand.alwaysTrue:
                return true;
            case LogicalOperand.eq:
                return value1 == value;
            case LogicalOperand.neq:
                return value1 != value;
            default:
                Debug.LogError("CompareValue (boolean) Error: invalid operand");
                return false;
        }
    }
    public static bool CompareValue(bool value1, LogicalOperand operand, bool value)
    {
        //Debug.LogError("Comparevalue climaxed ["+value1+"] ["+operand+"] ["+value2+"]");
        // modify invalid operands into valid ones
        //if (operand == LogicalOperand.gte || operand == LogicalOperand.lte) operand = LogicalOperand.eq;
        //else if (operand == LogicalOperand.gt || operand == LogicalOperand.lt) operand = LogicalOperand.neq;

        switch (operand)
        {
            case LogicalOperand.alwaysTrue:
                return true;
            case LogicalOperand.eq:
            case LogicalOperand.gte:
            case LogicalOperand.lte:
                return value1 == value;
            case LogicalOperand.neq:
            case LogicalOperand.gt:
            case LogicalOperand.lt:
                return value1 != value;
            default:
                Debug.LogError("CompareValue (boolean) Error: invalid operand");
                return false;
        }
    }

    public static T GetMaxWeightInDict<T>(Dictionary<T, int> dict)
    {
        T maxKey = default(T);
        int maxValue = int.MinValue;

        foreach (var kvp in dict)
        {
            if (kvp.Value > maxValue)
            {
                maxValue = kvp.Value;
                maxKey = kvp.Key;
            }
        }

        return maxKey;
    }

    /// <summary>
    /// return the loop count it takes to get desired result with dice
    /// </summary>
    /// <param name="diceMax">dice will be thrown in range 0 - diceMax</param>
    /// <param name="maxIteration">max loop count allowed, this is also the return value if all fails</param>
    /// <param name="successThreshold">return current iteration when dice <= threshold</param>
    /// <param name="rand"></param>
    /// <returns></returns>
    public static int DiceUntil(int diceMax, int maxIteration, int successThreshold, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        for (int i = 0; i < maxIteration; i++)
        {
            var randW = random.Next(0, diceMax);
            if (randW <= successThreshold) return i;
        }
        return maxIteration;
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="chance">range from 0.0 to 1.0</param>
    /// <param name="rand">randomizer object</param>
    /// <returns></returns>
    public static bool RandomChance(double chance, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        return random.NextDouble() < chance;
    }
    public static double RandVariation(double baseNumber, double maxMult, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        double min = baseNumber / maxMult;
        double max = baseNumber * maxMult;
        return min + random.NextDouble() * (max - min);
    }

    public static float RandVariation(float baseNumber, float maxVariation, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        float min = baseNumber - maxVariation;
        float max = baseNumber + maxVariation;
        return min + (float)(random.NextDouble() * (max - min));
    }

    /// <summary>
    /// Return [count, count*face]
    /// </summary>
    /// <param name="count"></param>
    /// <param name="face"></param>
    /// <param name="rand"></param>
    /// <returns></returns>
    public static int Dice(int count, int face, System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        int total = 0;
        for (int i = 0; i < count; i++)
        {
            total += random.Next(1, face + 1); // inclusive min, exclusive max
        }
        return total;
    }

    public static float NextFloat(System.Random rand = null)
    {
        var random = rand == null ? Random : rand;
        return (float)random.NextDouble();
    }

    public static List<T> Distinct<T>(List<T> input, IEqualityComparer<T> comparer = null)
    {
        if (input == null)
            return new List<T>();

        comparer = comparer ?? EqualityComparer<T>.Default;
        HashSet<T> seen = new(comparer);
        List<T> result = new(Math.Min(input.Count, 16)); // Conservative pre-allocation

        foreach (var item in input)
        {
            if (seen.Add(item))
                result.Add(item);
        }

        return result;
    }

    public static void DistinctInPlace<T>(List<T> input, IEqualityComparer<T> comparer = null)
    {
        if (input == null || input.Count <= 1) return;
        comparer = comparer ?? EqualityComparer<T>.Default;
        for (int i = input.Count - 1; i > 0; i--)
        {
            for (int j = 0; j < i; j++)
            {
                if (comparer.Equals(input[i], input[j]))
                {
                    input.RemoveAt(i);
                    break;
                }
            }
        }
    }

    public static T GetRandomElement<T>(List<T> list)
    {
        if (list == null || list.Count == 0)
            return default;

        int index = Random.Next(0, list.Count); // range: [0, Count - 1]
        return list[index];
    }

    public static KeyValuePair<TKey, TValue> GetRandomElement<TKey, TValue>(Dictionary<TKey, TValue> dict)
    {
        if (dict == null || dict.Count == 0)
            return default;

        int index = Random.Next(0, dict.Count);
        int i = 0;
        foreach (var kvp in dict)
        {
            if (i == index) return kvp;
            i++;
        }
        return default;
    }

    public static int GetRandIndexFromListCount<T>(List<T> list)
    {
        if (list == null) return 0;
        return Random.Next(0, list.Count);
    }

    public static void ShuffleList<T>(List<T> list)
    {
        FilterRandXInList(list, list.Count);
    }

    public static void FilterRandXInList<T>(List<T> list, int count, System.Random rand = null)
    {
        if (list == null) return;
        if (count < 0) return;
        var random = rand == null ? Random : rand;
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(0, i + 1);
            // Swap elements at i and j
            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
        // Remove excess elements from the end until list.Count <= count
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }
    }

    /// <summary>
    /// Check if L2 contain at least 1 element of L1. Also return true if L2 is empty
    /// </summary>
    /// <returns></returns>
    public static bool ListContainsLoose<T>(List<T> L1, List<T> L2, IEqualityComparer<T> comparer = null)
    {
        if (L2 == null || L2.Count == 0) return true;
        if (L1 == null) return false;

        foreach (var item in L2)
        {
            if (L1.Contains(item)) return true;
        }
        return false;
        //return !distinctL2.Except(distinctL1, comparer).Any();
        //return distinctL2.Any(item => distinctL1.Contains(item, comparer));
    }

    public static string LogicOperandToString(LogicalOperand op)
    {
        switch (op)
        {
            case LogicalOperand.gte: return ">=";
            case LogicalOperand.lte: return "<=";
            case LogicalOperand.eq: return "==";
            case LogicalOperand.neq: return "!=";
            case LogicalOperand.gt: return ">";
            case LogicalOperand.lt: return "<";
            default: return "??";
        }
    }

    /// <summary>
    /// Check if L2 is contained in L1. Also return true if L2 is empty
    /// </summary>
    /// <returns></returns>
    public static bool ListContainsStrict<T>(List<T> L1, List<T> L2, IEqualityComparer<T> comparer = null)
    {
        if (L2 == null || L2.Count == 0) return true;
        if (L1 == null) return false;

        foreach (var item in L2)
        {
            if (!L1.Contains(item))
                return false;
        }
        return true;
    }
    // Stores the mapping from the human-readable string key to the unique integer ID.
    private static readonly Dictionary<string, int> _idLookup = new Dictionary<string, int>();
    private static readonly Dictionary<int, string > _stringLookup = new Dictionary<int, string>();

    // The counter used to assign the next available unique integer ID.
    private static int _nextID = 1; // Start at 1 to avoid conflicts with 0 (default/null value)

    // Used to ensure thread safety when allocating a new ID.
    private static readonly object _lock = new object();

    /// <summary>
    /// Retrieves the unique integer ID for a given string key. 
    /// If the key does not exist, a new unique ID is allocated and cached. <br/><br/>
    /// NOTE: THIS FUNCTION DOES NOT STORE ID
    /// </summary>
    /// <param name="key">The string identifier (e.g., "AttackPower", "Speed").</param>
    /// <returns>The guaranteed unique integer ID for that key.</returns>
    public static int GetUniqueID(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            Debug.LogError("Attempted to get ID for null or empty key.");
            return 0; // Return a safe default/invalid ID
        }

        // 1. Attempt non-locking read first for maximum read-speed
        if (_idLookup.TryGetValue(key, out int existingID))
        {
            return existingID;
        }

        // 2. If the key is new, we must allocate a new ID safely
        lock (_lock)
        {
            // Re-check after acquiring the lock in case another thread allocated it
            // while this thread was waiting for the lock.
            if (_idLookup.TryGetValue(key, out existingID))
            {
                return existingID;
            }

            // Allocate new ID
            int newID = _nextID;
            _idLookup.Add(key, newID);
            _stringLookup.Add(newID, key);
            _nextID++;

            return newID;
        }
    }
    public static string GetStringByUniqueID(int UniqueID)
    {
        // 1. Attempt non-locking read first for maximum read-speed
        if (_stringLookup.TryGetValue(UniqueID, out string existingID))
        {
            return existingID;
        }
        return "";
    }



    /// <summary>
    /// Set equality: order and duplicates ignored. Elements compare through comparer (default: value equality for
    /// strings/value types, reference equality for classes without an Equals override).<br/>
    /// Small lists (the common case: refID / tag lists) are compared in place without allocating.
    /// </summary>
    /// <param name="L1"></param>
    /// <param name="L2"></param>
    /// <returns></returns>
    public static bool ListEquals<T>(List<T> L1, List<T> L2, IEqualityComparer<T> comparer = null)
    {
        if (L1 == null || L1.Count == 0)
            return L2 == null || L2.Count == 0;
        if (L2 == null || L2.Count == 0)
            return false;
        if (ReferenceEquals(L1, L2)) return true;

        comparer = comparer ?? EqualityComparer<T>.Default;

        // every element of each list must exist in the other - quadratic, but allocation-free for small lists
        if (L1.Count <= ListEqualsInPlaceLimit && L2.Count <= ListEqualsInPlaceLimit)
        {
            for (int i = 0; i < L1.Count; i++) if (!ListContainsWith(L2, L1[i], comparer)) return false;
            for (int i = 0; i < L2.Count; i++) if (!ListContainsWith(L1, L2[i], comparer)) return false;
            return true;
        }

        HashSet<T> setL1 = new(L1, comparer);
        HashSet<T> setL2 = new(L2, comparer);

        return setL1.SetEquals(setL2);
    }

    const int ListEqualsInPlaceLimit = 16;
    static bool ListContainsWith<T>(List<T> list, T item, IEqualityComparer<T> comparer)
    {
        for (int i = 0; i < list.Count; i++) if (comparer.Equals(list[i], item)) return true;
        return false;
    }

    public static void DestroyAllChildrenFrom(RectTransform rect, int startFromIndex = 0, bool useDestroyImmediate = false)
    {
        if (rect == null)
            return;

        if (startFromIndex < 0)
            startFromIndex = 0;

        for (int i = rect.transform.childCount - 1; i >= startFromIndex; i--)
        {
            var child = rect.transform.GetChild(i);
            if (useDestroyImmediate)
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            else
                UnityEngine.Object.Destroy(child.gameObject);
        }
    }
}

/// <summary>
/// Grok<br/>
/// Custom Types: If T is a Unity type (e.g., GameObject), ensure the comparer handles object lifetime (e.g., checks for null or destroyed objects). Example:
/// </summary>
public class GameObjectComparer : IEqualityComparer<GameObject>
{
    public bool Equals(GameObject x, GameObject y)
    {
        if (ReferenceEquals(x, null) || ReferenceEquals(y, null))
            return false;
        if (ReferenceEquals(x, y))
            return true;
        return x.name == y.name;
    }

    public int GetHashCode(GameObject obj)
    {
        return obj != null ? obj.name.GetHashCode() : 0;
    }
}