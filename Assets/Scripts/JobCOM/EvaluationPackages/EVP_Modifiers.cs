using System;
using System.Collections.Generic;
using System.Text;
using static EvaluationPackage;


public partial class EvaluationPackage
{
    public class Modifiers
    {
        public Modifiers parent = null;
        public COM targetCOM = null;
        public bool isDoer = false;
        public bool isThreat = false;
        int rateValue = 0;
        public int RateValue
        {
            get
            {
                if (rateValue == 100 || rateValue == 0) return rateValue;
                else if (parent != null)
                {
                    return Math.Max(minRate, (int)Math.Clamp((20 + parent.bonus + bonus - (baseValue + DCMod + parent.DCMod)) * 5, 5, 95));
                }
                else
                {
                    return Math.Max(minRate, (int)Math.Clamp((20 + bonus - baseValue) * 5, 5, 95));
                    // _responseRate = (int)Math.Clamp((20 + bonus - baseValue) * 5, 5, 95);
                }
            }
            set
            {
                rateValue = value;
            }
        }
        public Dictionary<int, Dictionary<string, int>> modifiers = new Dictionary<int, Dictionary<string, int>>();
        public Dictionary<int, Dictionary<string, int>> modifiers_parent = new Dictionary<int, Dictionary<string, int>>();
        public bool initialized = false;
        public bool hasPermission = true;
        public bool hasCoercedPermission = false;
        public int bonus = 0;
        /// <summary> acceptance rate floor (%) from a held COM.PermissionBonus.minRate - roll outcomes 0/100 are not affected </summary>
        public int minRate = 0;
        //public int bonusMod = 0;
        public int DCMod = 0;
        public int baseValue = 0;
        public List<string> extraCOMTags = new List<string>();
        public int RecentRefusalPenalty = 0;
        public int attitudeRate_pos = 0;
        public int attitudeRate_neg = 0;
        bool injectedCOMTags = false;
        /// <summary>
        /// Collect the modifier labels (check-result / LLM text). Off for validation-only evaluations
        /// (EvaluationPackage.collectModifierLabels) - only the bonus and rate are needed there; build label strings behind it.
        /// </summary>
        [Newtonsoft.Json.JsonIgnore] public bool labels = true;

        public void Reset(List<string> extraCOMTags = null, bool clearParent = true)
        {
            initialized = false;
            injectedCOMTags = extraCOMTags != null;
            if (injectedCOMTags)
            {
                this.extraCOMTags = extraCOMTags;
            }
            this.modifiers.Clear();
            this.modifiers_parent.Clear();
            if (this.parent != null && clearParent) this.parent.Reset();
        }

        public Modifiers Copy()
        {
            var newmod = new Modifiers();
            newmod.parent = parent;
            newmod.targetCOM = targetCOM;
            newmod.isDoer = isDoer;
            newmod.isThreat = isThreat;
            newmod.rateValue = rateValue;
            foreach (var entry in modifiers)
                newmod.modifiers.Add(entry.Key, new Dictionary<string, int>(entry.Value));
            foreach (var entry in modifiers_parent)
                newmod.modifiers_parent.Add(entry.Key, new Dictionary<string, int>(entry.Value));
            newmod.initialized = initialized;
            newmod.hasPermission = hasPermission;
            newmod.hasCoercedPermission = hasCoercedPermission;
            newmod.bonus = bonus;
            newmod.minRate = minRate;
            newmod.DCMod = DCMod;
            newmod.baseValue = baseValue;
            newmod.extraCOMTags = new List<string>(extraCOMTags);
            newmod.injectedCOMTags = injectedCOMTags;
            newmod.RecentRefusalPenalty = RecentRefusalPenalty;
            newmod.attitudeRate_neg = attitudeRate_neg;
            newmod.attitudeRate_pos = attitudeRate_pos;
            newmod.labels = labels;
            return newmod;
        }
        public void MergeModifiers(Modifiers m)
        {
            if (!labels) return;
            foreach (var kvp_i in m.modifiers)
            {
                foreach (var j in kvp_i.Value) AddModifier(kvp_i.Key, j.Key, j.Value);
            }
            if (m.parent != null)
            {
                foreach (var kvp_i in m.parent.modifiers)
                {
                    foreach (var j in kvp_i.Value) AddModifierParent(kvp_i.Key, j.Key, j.Value);
                }
            }
        }


        public Modifiers()
        {
        }
        public Modifiers(COM com, bool isDoer, bool isthreat)
        {
            this.targetCOM = com;
            this.isDoer = isDoer;
            this.isThreat = isthreat;
        }

        void AddModifierParent(int charaRef, string key, int count)
        {
            if (!labels) return;
            if (!modifiers_parent.ContainsKey(charaRef)) modifiers_parent.Add(charaRef, new Dictionary<string, int>());

            if (modifiers_parent[charaRef].ContainsKey(key)) modifiers_parent[charaRef][key] += count;
            else modifiers_parent[charaRef].Add(key, count);
        }

        public void AddModifier(int charaRef, string key, int count)
        {
            if (!labels) return;
            if (!modifiers.ContainsKey(charaRef)) modifiers.Add(charaRef, new Dictionary<string, int>());

            if (modifiers[charaRef].ContainsKey(key)) modifiers[charaRef][key] += count;
            else modifiers[charaRef].Add(key, count);
        }

        public List<string> GetModifiersByRefID(int refID, bool includeParent = true, bool trued20falsed100 = true)
        {
            List<string> list = new List<string>();
            if (includeParent && modifiers_parent.TryGetValue(refID, out var mods1))
            {
                foreach (var mod in mods1) list.Add(mod.Key + (mod.Value == 0 ? "" : trued20falsed100 ? mod.Value.ToString("+0;-#") : $"{(mod.Value*5).ToString("+0;-#")}%"));
            }
            if (modifiers.TryGetValue(refID, out var mods2))
            {
                foreach (var mod in mods2) list.Add(mod.Key + (mod.Value == 0 ? "" : trued20falsed100 ? mod.Value.ToString("+0;-#") : $"{(mod.Value * 5).ToString("+0;-#")}%"));
            }
            return list;
        }

        public List<string> GetAllModifiers(bool includeParent = true)
        {
            List<string> list = new List<string>();
            if (includeParent)
            {
                foreach (var modlist in modifiers_parent)
                {
                    var name = scr_System_CampaignManager.current.FindInstanceByID(modlist.Key);
                    List<string> list2 = new List<string>();
                    if (modlist.Value.Count < 1) continue;
                    foreach (var mod in modlist.Value)
                    {
                        list2.Add($"{mod.Key}{(mod.Value == 0 ? "" : mod.Value.ToString("+0;-#"))}");
                    }
                    list.Add($"{name.FirstName}: {String.Join(" ", list2)}");
                }
            }
            foreach (var modlist in modifiers)
            {
                var name = scr_System_CampaignManager.current.FindInstanceByID(modlist.Key);
                List<string> list2 = new List<string>();
                if (modlist.Value.Count < 1) continue;
                foreach (var mod in modlist.Value)
                {
                    list2.Add($"{mod.Key}{(mod.Value == 0 ? "" : mod.Value.ToString("+0;-#"))}");
                }
                list.Add($"{name.FirstName}: {String.Join(" ", list2)}");
            }
            return list;
        }

        public void Calculate(Character_Relationship rel)
        {
            if (initialized) return;
            initialized = true;
            if (targetCOM == null) return;

            baseValue = (int)(targetCOM.baseAcceptanceValue * rel.Owner.Relationships.CurrentPrideMod);

            if (this.parent != null)
            {
                this.parent.Calculate(rel);
                hasPermission = parent.hasPermission;
                minRate = parent.minRate;
                bonus = 0;
                rateValue = parent.rateValue;
                RecentRefusalPenalty = parent.RecentRefusalPenalty;
                attitudeRate_neg = parent.attitudeRate_neg;
                attitudeRate_pos = parent.attitudeRate_pos;
                return;
            }

            int _responseRate = 100;

            var self = rel.Owner;
            var target = rel.Target;

            bonus = 0;
            minRate = 0;
            hasPermission = true;


            if (self == target)
            {
                rateValue = 100;
                RecentRefusalPenalty = 0;
                attitudeRate_neg = 0;
                attitudeRate_pos = 0;
                return;
            }

            if (!injectedCOMTags) UtilityEX.GetCOMTags(rel.Owner, rel.Target, targetCOM, ref extraCOMTags);

            if (labels) switch (self.Relationships.CurrentPride)
            {
                case PrideLevel.Medium:
                    AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_rel_tooltip_pride_medium")}]", 0);
                    break;
                case PrideLevel.Low:
                    AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_rel_tooltip_pride_low")}]", 0);
                    break;
                case PrideLevel.None:
                    AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_rel_tooltip_pride_none")}]", 0);
                    break;
            }

            /*
             
             
        if (Doer.Stats.isConsciousnessUnconscious || Doer.Stats.isConsciousnessReduced)
        {
            //Debug.LogError("doer uncons or reduced");
            foreach (var str in Doer.Stats.Consciousness.Tags)
            {
                AddModifier(Doer.RefID, str, 0);
            }
        }

        if (Doer.Stats.isConsciousnessUnconscious || Doer.Stats.isConsciousnessReduced) foreach (var str in Doer.Stats.Consciousness.Tags) AddModifier(Doer.RefID, str, 0);
             */


            if (self.Stats.isConsciousnessReduced)
            {
                if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_reduced_consciousness")}]", +1);
                bonus += 1;
                hasPermission = true;
            }
            else if (!self.Stats.isConsciousnessUnconscious)
            {
                // Missing-permission penalties (follow / intimacy tiers and the detailed sex_* ones) are matched on the
                // leaf command and actual pair by PermissionDefinition.rules - EvaluationPackage.ApplyPermissionRules.

                // command-defined permission bonuses (COM.Acceptance.permissionBonus)
                if (targetCOM.AcceptanceCheck != null)
                {
                    foreach (var pb in targetCOM.AcceptanceCheck.permissionBonus)
                    {
                        if (pb == null || pb.permissions.Count < 1) continue;
                        var held = pb.GetHeldPermission(rel);
                        if (held != "")
                        {
                            if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse($"com_rel_tooltip_permission_{COM.PermissionBonus.TooltipSuffix(held)}")}]", pb.bonus);
                            bonus += pb.bonus;
                            minRate = Math.Max(minRate, pb.minRate);
                        }
                        else
                        {
                            // named after the last listed permission (eg. "contact not allowed" for [Follow, Intimacy_Low])
                            if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse($"com_rel_tooltip_nopermission_{COM.PermissionBonus.TooltipSuffix(pb.permissions[pb.permissions.Count - 1])}")}]", 0);
                            hasPermission = false;
                        }
                    }
                }
            }


            /*
            foreach (var i in (isDoer ? targetCOM.AcceptanceCheck.SkillBonus_Doer : targetCOM.AcceptanceCheck.SkillBonus_Receiver))
            {
                var j = self.GetSkill(i);
                var k = j.GetSkillLevel;
                if (k <= 0) continue;
                AddModifier(self.RefID, $"[{self.FirstName} {j.DisplayName}]", k);
                bonus += k;
            }*/


            // float diceMax = 20;
            //float diceMin = 0;

            var attitude = self.GetCurrentAttitude();
            var modvalue = attitude == null ? 0 : attitude.GetObedienceMod(rel);
            if (isThreat)
            {
                modvalue *= 2;
                if (labels && modvalue != 0) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_rel_tooltip_pressure")}]", modvalue);
            }
            else
            {
                if (labels && modvalue != 0) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_rel_tooltip_obedience")}]", modvalue);
            }

            bonus += modvalue;


            // read once: the getter runs hasStatKeyword each time
            var mood = self.Stats.Mood;
            if (mood != null)
            {
                var sev = mood.Severity;
                if (Math.Abs(sev) >= 1)
                {
                    AddModifier(self.RefID, "Mood", (int)sev);
                    bonus += (int)sev;
                }
            }

            if (self.Stats.Lust != null)
            {

                var lustSev = (int)self.Stats.Lust.Severity;

                if (extraCOMTags.Contains("sex") || extraCOMTags.Contains("service"))
                {
                    lustSev -= 2;

                    if (lustSev > 0) AddModifier(self.RefID, "[Lust]", lustSev);
                    else if (lustSev < 0) AddModifier(self.RefID, "[not enough Lust]", lustSev);

                    bonus += lustSev;
                }
                else if (extraCOMTags.Contains("massage"))
                {
                    lustSev -= 1;

                    if (lustSev > 0) AddModifier(self.RefID, "[Lust]", lustSev);
                    else if (lustSev < 0) AddModifier(self.RefID, "[not enough Lust]", lustSev);

                    bonus += lustSev;
                }
                else if (extraCOMTags.Contains("touch"))
                {
                    if (lustSev > 0) AddModifier(self.RefID, "[Lust]", lustSev);
                    else if (lustSev < 0) AddModifier(self.RefID, "[not enough Lust]", lustSev);

                    bonus += lustSev;
                }
            }

            // Get Recent Interaction Memory Adjustment
            // to allow loose memory match, only run this in parent and not child
            bonus += self.Memory.GetMemoryAdjustment(this, rel.TargetID, targetCOM, extraCOMTags);


            var blacklistMatch = self.Memory.MatchBlacklist(rel, targetCOM);
            if (!isThreat && blacklistMatch > 0)
            {
                //Debug.LogError($"blacklist match {blacklistMatch}");
                if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_repeatRefusal")}]", -2 * blacklistMatch);
                bonus -= 2 * blacklistMatch;
            }
            RecentRefusalPenalty = blacklistMatch;

            // If self is in party with target chara, add bonus
            if (target != null && target.RefID == 0 && scr_System_CampaignManager.current.PlayerPartyMembers.Contains(self.RefID))
            {   // party members shouldnt include player himself right ?
                AddModifier(self.RefID, "In same party!", 2);
                bonus += 2;
            }

            if (self.isMale && target != null && target.isFemale)
            {
                AddModifier(self.RefID, "horny", 2);
                bonus += 2;
            }
            else if (self.isImprisoned)
            {
                if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_imprisoned")}]", 5);
                bonus += 5;
            }
            float consciousness = self.Stats.Consciousness.Severity;

            if (this.parent == null)
            {
                if (false && extraCOMTags.Contains("debug_refuse") && self.RefID > 0)
                {
                    AddModifier(self.RefID, "Debug Refusal", 0);
                    _responseRate = 0;
                }
                else if (targetCOM.AcceptanceCheck != null && targetCOM.AcceptanceCheck.alwaysAccept)
                {
                    _responseRate = 100;
                }
                else if (self.isTimeStopped)
                {
                    //mod.Clear();
                    if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_timestopped")}]", 0);
                    _responseRate = !isDoer ? 100 : 0;
                }
                else if (self.Climaxing)
                {
                    //mod.Clear();
                    AddModifier(self.RefID, "Climaxing!", 0);
                    _responseRate = !isDoer ? 100 : 0;
                }
                else if (self.Stats.isConsciousnessUnconscious)
                {
                    //mod.Clear();
                    if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_unconscious")} {self.Stats.Consciousness.Severity} {self.Stats.isConsciousnessUnconscious}]", 0);

                    if (!isDoer && !targetCOM.requirements.requirement.req_Receivers.requireConscious) _responseRate = 100;
                    else if (isDoer && !targetCOM.requirements.requirement.req_Doers.requireConscious) _responseRate = 100;
                    else _responseRate = 0;
                }
                else if (self.isRestrained)
                {
                    //mod.Clear();
                    if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_restrained")}]", 0);
                    _responseRate = 100;
                }
                else if (self.cannotRefuse)
                {
                    if (labels) AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_cannotRefuse")}]", 0);
                    _responseRate = 100;
                }
                else
                {
                    int consciousPenalty = Math.Clamp((100 - (int)consciousness * 100) * 10, 0, 100);
                    _responseRate = Math.Max(minRate, (int)Math.Clamp((20 + bonus - baseValue) * 5, 5, 95));
                }
                rateValue = _responseRate;
            }


            if (self == null)
            {
                attitudeRate_neg = 0;
                attitudeRate_pos = 0;
            }
            else if (target == null || self == target)
            {        //if (receiver == null || doer.RefID == receiver.RefID)
                attitudeRate_neg = 0;
                attitudeRate_pos = 0;
            }
            else if (self.isTimeStopped || self.Stats.isConsciousnessUnconscious)
            {
                attitudeRate_neg = 100;
                attitudeRate_pos = 0;
            }
            else
            {
                float average = 50f;

                bool forced = isThreat;
                int moodSeverity = mood == null ? 0 : (int)mood.Severity;
                var stress = self.Stats.Stress;
                int stressSeverity = stress == null ? 0 : (int)stress.Severity;
                float negativeScore = Math.Max(rel.Badwill, rel.Fear);

                average += (moodSeverity + stressSeverity) * 8f;

                if (!forced && moodSeverity > 0 && stressSeverity >= 0) average += (rel.Goodwill / 10f - negativeScore / 20f);
                else if (forced || moodSeverity < 0 || stressSeverity < 0) average += (rel.Goodwill / 20f - negativeScore / 10f);
                else average += (rel.Goodwill / 20f - negativeScore / 20f);

                if (!hasPermission) average -= 10f;

                // lower consciousness (100 to 0) higher is penalty (0 to 100)
                if (self.Stats.isConsciousnessReduced) average -= Math.Clamp((100 - (int)consciousness * 100), 0, 100);

                attitudeRate_pos = (int)Math.Clamp(25f + (average - 50f), 0f, 100f);
                attitudeRate_neg = (int)Math.Clamp(25f + (50f - average), 0f, 100f);
            }

        }


    }
}
