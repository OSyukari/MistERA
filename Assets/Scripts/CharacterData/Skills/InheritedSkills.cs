using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

/// <summary>Reads only persisted skill progress. Never reconstructs an old SkillManager or its owner.</summary>
public static class InheritedSkills
{
    private sealed class Progress
    {
        internal readonly Dictionary<string, float> Experience = new Dictionary<string, float>();
        internal readonly Dictionary<string, int> Levels = new Dictionary<string, int>();
    }

    private static bool Selected(List<string> tags, bool general, bool sexual)
        => tags != null && (tags.Contains("nsfw") ? sexual : general);

    private static bool ReadAmount(JToken token, out double amount)
    {
        amount = 0;
        // Keep malformed or overflowing numbers out of GetExperienceLevel's int conversion.
        return token is JValue value && (value.Type == JTokenType.Float || value.Type == JTokenType.Integer)
            && double.TryParse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out amount) && amount >= 0 && (float)amount < 2147483648f;
    }

    private static Progress Read(JObject source, bool general, bool sexual)
    {
        var result = new Progress();
        if ((!general && !sexual) || !(source?["_Skills"] is JObject manager)) return result;
        var data = scr_System_Serializer.current;
        if (manager["experienceLogs"] is JObject logs)
        {
            foreach (var entry in logs.Properties())
            {
                var definition = data.index_Experiences.GetByID(entry.Name);
                if (Selected(definition?.tags, general, sexual) && ReadAmount(entry.Value, out double xp))
                    result.Experience[entry.Name] = (float)xp;
            }
        }
        if (manager["skills"] is JObject skills)
        {
            foreach (var entry in skills.Properties())
            {
                var definition = data.index_Skills.GetByID(entry.Name);
                if (!Selected(definition?.tags, general, sexual) || definition.Levels == null
                    || definition.Levels.Count < 2 || !(entry.Value is JObject skill)
                    || !ReadAmount(skill["currentLevel"], out double level) || level < 1 || level != (int)level) continue;
                result.Levels[entry.Name] = Math.Min((int)level, definition.Levels.Count - 1);
            }
        }
        return result;
    }

    // Persist only the enabled, recognized counters and earned levels.
    internal static JObject Project(JObject source, bool general, bool sexual)
    {
        var progress = Read(source, general, sexual);
        var logs = new JObject();
        var skills = new JObject();
        bool hasProgress = progress.Levels.Count > 0;
        foreach (var item in progress.Experience)
        {
            hasProgress |= item.Value > 0;
            logs[item.Key] = item.Value;
        }
        foreach (var item in progress.Levels)
            skills[item.Key] = new JObject { ["currentLevel"] = item.Value };
        return !hasProgress ? null :
            new JObject { ["experienceLogs"] = logs, ["skills"] = skills };
    }

    // Counts refer to source records. Body and stat eligibility is checked against the actual spawned actor.
    public static string Preview(JObject sourceCharacter, bool general, bool sexual, List<string> lines = null)
    {
        var progress = Read(sourceCharacter, general, sexual);
        int xp = 0;
        foreach (var entry in progress.Experience)
        {
            if (entry.Value <= 0) continue;
            xp++;
            if (lines == null) continue;
            string name = LocalizeDictionary.QueryThenParse(entry.Key);
            lines.Add(CampaignInheritance.Text($"{name} · {entry.Value} XP", $"{name} · {entry.Value} 点经验"));
        }
        if (lines != null)
            foreach (var entry in progress.Levels)
            {
                string name = LocalizeDictionary.QueryThenParse(entry.Key);
                lines.Add(CampaignInheritance.Text($"{name} · Lv. {entry.Value}", $"{name} · {entry.Value} 级"));
            }
        return xp == 0 && progress.Levels.Count == 0 ? "" :
            LocalizeDictionary.QueryThenParse("ui_inheritance_skills",
                CampaignInheritance.Text("$xp$ experience types, $skills$ skills", "$xp$ 种经验、$skills$ 项技能"))
                .Replace("$xp$", xp.ToString()).Replace("$skills$", progress.Levels.Count.ToString());
    }

    public static void Apply(JObject sourceCharacter, Character_Trainable target, bool general, bool sexual)
    {
        if (target == null) return;
        var progress = Read(sourceCharacter, general, sexual);
        if (progress.Levels.Count == 0 && progress.Experience.Count == 0) return;
        var manager = target.Skills;
        manager.FinalizeExperience();

        // Counters consumed on upgrade describe progress WITHIN a level. Keep the remainder of
        // the higher level (max on ties), so starting XP cannot be spent again at a higher level.
        foreach (var skill in manager.Skills)
        {
            var definition = skill.BaseRef;
            if (!Selected(definition?.tags, general, sexual) || !definition.ValidateChara(target)) continue;
            progress.Levels.TryGetValue(skill.ID, out int level);
            int starting = skill.GetSkillLevel;
            if (level == starting) continue;
            MergeRemainders(definition.requirements, level > starting);
            foreach (var step in definition.Levels) MergeRemainders(step.requirements, level > starting);
        }

        void MergeRemainders(CharaSkill.Require requirements, bool takeSource)
        {
            if (requirements?.entries == null) return;
            foreach (var entry in requirements.entries)
            {
                if (entry?.requireExperiences == null) continue;
                foreach (var cost in entry.requireExperiences)
                {
                    if (cost == null || !cost.isValid || (!cost.WipeExperienceOnLevelUp && !cost.DeduceExperienceOnLevelUp)
                        || !progress.Experience.TryGetValue(cost.experienceID, out float remainder)) continue;
                    if (takeSource) manager.ImportExperience(cost.experienceID, remainder, true);
                    progress.Experience.Remove(cost.experienceID);
                }
            }
        }

        foreach (var xp in progress.Experience)
            if (xp.Value > 0) manager.ImportExperience(xp.Key, xp.Value, false);
        manager.RefreshInheritedSkills();
        var messages = new List<string>();
        foreach (var skill in manager.Skills)
        {
            var definition = skill.BaseRef;
            if (!Selected(definition?.tags, general, sexual) || !definition.ValidateChara(target)) continue;
            if (progress.Levels.TryGetValue(skill.ID, out int level))
            {
                int earned = skill.GetSkillLevel;
                while (earned < level && Compatible(definition.Levels[earned + 1].requirements, target)) earned++;
                skill.ForceLevel(earned);
            }
            // Re-evaluate using today's requirements, without upgrading any disabled category.
            messages.Clear();
            while (skill.Upgrade(messages)) { }
        }
        manager.RefreshInheritedSkills();
    }

    // Earned levels do not need to repay XP. A changed player may still fail a body, gender or stat gate.
    private static bool Compatible(CharaSkill.Require requirement, Character_Trainable target)
    {
        if (requirement?.entries == null || requirement.entries.Count == 0) return true;
        bool any = requirement is CharaSkill.RequireOne;
        foreach (var entry in requirement.entries)
        {
            bool matches = (entry.requireGender == InteractionGenderType.none
                    || scr_System_CentralControl.current.GetGender(target).Contains(entry.requireGender))
                && (entry.requireBodyTag == null || entry.requireBodyTag.TrueForAll(tag => target.Body != null && target.Body.HasBodyTag(tag)))
                && (entry.requireStatKeyword == null || entry.requireStatKeyword.TrueForAll(tag => target.hasStatKeyword(tag)));
            if (matches == any) return any;
        }
        return !any;
    }
}
