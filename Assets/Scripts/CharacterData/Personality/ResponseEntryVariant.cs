using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class ResponseEntry
{
    public enum RefusalContext { None, ReceiverDeclined, DeclinedOrder }

    /// <summary>
    /// Permission filter for kojo variants. Default Unchecked (legacy false/omitted) does not filter.
    /// Any requires any permission (Granted or Coerced, i.e., not None). Legacy JSON true maps to Granted.
    /// </summary>
    public enum PermissionRequirement
    {
        Unchecked,
        None,
        Coerced,
        Granted,
        Any
    }

    public sealed class PermissionRequirementConverter : JsonConverter<PermissionRequirement>
    {
        public override PermissionRequirement ReadJson(JsonReader reader, Type objectType, PermissionRequirement existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Boolean)
                return (bool)reader.Value ? PermissionRequirement.Granted : PermissionRequirement.Unchecked;
            if (reader.TokenType == JsonToken.String)
            {
                string s = ((string)reader.Value)?.Trim();
                if (string.IsNullOrEmpty(s)) return PermissionRequirement.Unchecked;
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return PermissionRequirement.Granted;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return PermissionRequirement.Unchecked;
                if (Enum.TryParse(s, true, out PermissionRequirement parsed)) return parsed;
                return PermissionRequirement.Unchecked;
            }
            if (reader.TokenType == JsonToken.Integer)
            {
                int v = Convert.ToInt32(reader.Value);
                if (Enum.IsDefined(typeof(PermissionRequirement), v)) return (PermissionRequirement)v;
            }
            return PermissionRequirement.Unchecked;
        }

        public override void WriteJson(JsonWriter writer, PermissionRequirement value, JsonSerializer serializer)
        {
            writer.WriteValue(value.ToString());
        }
    }

    public enum ResponseDisplayType
    {
        Hidden,// no display
        AlwaysDisplay,// display regardless of location, unimplemented
        DisplayWhenVisible, // as long as visible, display
        DisplayWhenRelated // if target is player or job include player
    }

    public class Variant
    {
        public bool requireCOMStrongVariant = false;
        public ResponseDisplayType displayType = ResponseDisplayType.DisplayWhenRelated;
        public bool requireSelfDoer = false;
        public bool requireSelfReceiver = false;
        [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
        public RefusalContext requireRefusalContext = RefusalContext.None;

        public bool requireSelfOnly = false;

       // public bool requireSelfAPDoer = false;
       // public bool requireSelfAPReceiver = false;


        public bool requireMaster = false;
        /// <summary>
        /// Valid when self is master or when no master
        /// </summary>
        public bool requireSelfMaster = false;
        /// <summary>
        /// Valid when self is not master or when no master
        /// </summary>
        public bool requireSelfNotMaster = false;

        public List<string> tags = new List<string>();
        public List<string> extraSelfPortraitTags = new List<string>();
        public List<string> extraTargetPortraitTags = new List<string>();
        /// <summary>
        /// Ongoing action tags on the self portrait: the kojo's EP action tags (UtilityEX.GetEPPortraitActionTags: COM tags, role, sex for service)
        /// when the EP has the owner as doer/receiver, else the owner's live action tags (PortraitManager.GetOwnerActionTagsByPriority).
        /// <br/>false: neither - the variant's extraSelfPortraitTags are its custom ongoing tags.
        /// </summary>
        public bool useActiveTags = true;
        public bool forbidPortaitDisplay = false;
        public Requirement requirement = new Requirement();
        public List<string> responses = new List<string>();
        public List<Results> results = new List<Results>();
        public bool keepLooking = false;
        public string selfEventCall = "";
        public bool hideWhenNotFocused = true;  // Do not display message if Owner is not CurrentTarget (not focused) or Target is not Player nor CurrentTarget (not focused)

        public List<Variant> variants = new List<Variant>();

        /// <summary>
        /// Deliberate silence: the variant passes and says nothing on purpose, ending the search (e.g. a time-stopped
        /// sleeper in DisruptSleep). Keeps a variant with no possible output enabled (see disabled).
        /// </summary>
        public bool silent = false;

        /// <summary>
        /// Nothing in this subtree can produce output - no response text, selfEventCall or results - and it isn't
        /// silent: GetRandomResponse fails at once without checking conditions. Set by RefreshDisabled after load.
        /// </summary>
        [JsonIgnore] public bool disabled = false;

        /// <summary>Recomputes disabled for this subtree; returns whether this variant can produce output.</summary>
        public bool RefreshDisabled()
        {
            bool output = silent || !string.IsNullOrEmpty(selfEventCall) || (results != null && results.Count > 0);
            if (!output && responses != null)
                for (int i = 0; i < responses.Count && !output; i++) if (!string.IsNullOrEmpty(responses[i])) output = true;
            if (variants != null)
                for (int i = 0; i < variants.Count; i++) if (variants[i] != null && variants[i].RefreshDisabled()) output = true;
            disabled = !output;
            return output;
        }

        public bool HasResponses()
        {
            for (int i = 0; i < responses.Count; i++) if (!string.IsNullOrEmpty(responses[i])) return true;
            for (int i = 0; i < variants.Count; i++) if (variants[i].HasResponses()) return true;
            return false;
        }

        public void ValidateIntegrity()
        {
            foreach (var r in this.responses)
            {
                if (r.Length < 1) continue;
                var ss = r.Split(' ');
                if (ss.Length > 1) continue;
                var s2 = r.Split('_');
                if (s2.Length < 2) continue;
                var s3 = r.Split('$');
                if (s3.Length > 1) continue;
                if (LocalizeDictionary.QueryThenParse(r, "error") == "error")
                {
                    Debug.LogError($"Error kojo missing translation for {r}");
                }
            }
            foreach (var v in this.variants)
            {
                v.ValidateIntegrity();
            }
        }
        /// <summary>
        /// Scoped response-key deduplication set used during same-room greeting passes.
        /// Set/restored via try/finally by callers such as <see cref="RelationshipManager.NotifyMeeting"/>.
        /// </summary>
        internal static HashSet<string> ActiveExcludeResponseKeys;

        static string PickResponseKey(List<string> responses, HashSet<string> excludeResponseKeys)
        {
            if (responses == null || responses.Count == 0) return "";
            if (excludeResponseKeys == null) return Utility.GetRandomElement(responses);

            int unusedCount = 0;
            for (int i = 0; i < responses.Count; i++)
            {
                string key = responses[i];
                if (!string.IsNullOrEmpty(key) && !excludeResponseKeys.Contains(key)) unusedCount++;
            }

            string chosen;
            if (unusedCount > 0)
            {
                int pick = UnityEngine.Random.Range(0, unusedCount);
                chosen = "";
                for (int i = 0; i < responses.Count; i++)
                {
                    string key = responses[i];
                    if (string.IsNullOrEmpty(key) || excludeResponseKeys.Contains(key)) continue;
                    if (pick == 0) { chosen = key; break; }
                    pick--;
                }
            }
            else
            {
                chosen = Utility.GetRandomElement(responses);
            }

            if (!string.IsNullOrEmpty(chosen)) excludeResponseKeys.Add(chosen);
            return chosen;
        }

        public bool GetRandomResponse(out MessageCollect_KojoEntry response, KojoCollector kol, bool skipExecute = false, HashSet<string> excludeResponseKeys = null)
        {
            // first apply cost
            if (disabled || !isValid(kol))
            {
                response = null;
                return false;
            }

            var activeExcludes = excludeResponseKeys ?? ActiveExcludeResponseKeys;
            MessageCollect_KojoEntry returnV = new MessageCollect_KojoEntry(-1);

            if (this.variants.Count > 0)
            {
                foreach (var variant in variants)
                {
                    if (variant.GetRandomResponse(out response, kol, skipExecute, activeExcludes))
                    {
                        if (!variant.keepLooking) return true;
                        returnV.Merge(response);
                    }
                }
            }


            MessageCollect_KojoEntry returnV2 = null;

            string result = "";
            if (responses.Count > 0)
            {
                result = LocalizeDictionary.ExpandChoices(LocalizeDictionary.QueryThenParse(PickResponseKey(responses, activeExcludes)));
                result = result.Replace("$self$", kol.Owner.FirstName).Replace("$target$", kol.Target != null ? kol.Target.FirstName : !string.IsNullOrEmpty(kol.targetNameOverride) ? kol.targetNameOverride : "null");
            }

            MessageCollect_KojoEntry sss = null;
            if (selfEventCall != "" && kol.Owner != null) 
            {
                var newmessage = kol.Copy();
                newmessage.eventID = selfEventCall;

                sss = newmessage.Owner.Relationships.Personality.GetKOJOMessage(newmessage);
                Debug.Log($"SelfEventCall on kol {newmessage.eventID}{newmessage.suffix}, result {(sss == null ? "null" : sss.message)}");
            }

            // D1. This filter runs before the event collector sees the line, including
            // generic fallback and body reactions. BeginEventAct scopes the exception.
            var campaign = scr_System_CampaignManager.current;
            if (hideWhenNotFocused && !kol.isPlayerInvolved && kol.Owner?.Body?.InPlayerDuelAct != true &&
                kol.Owner != campaign.CurrentTarget && kol.Target != campaign.CurrentTarget &&
                kol.Owner != campaign.Player && kol.Target != campaign.Player && !scr_UpdateHandler.current.isLastUpdate() &&
                (kol.Owner == null || !campaign.isCharaVisibleToPlayer(kol.Owner.RefID)) &&
                (kol.Target == null || !campaign.isCharaVisibleToPlayer(kol.Target.RefID)))
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log(kol.Owner.FirstName + " kojo text skipped, no display");
            }
            else
            {
                if (result != "" && result.Replace("\n", "").Length > 0)
                {
                    returnV2 = new MessageCollect_KojoEntry(forbidPortaitDisplay ? -1 : kol.Owner.RefID);
                    if (!forbidPortaitDisplay)
                    {
                        returnV2.selfPortraitTag.AddRange(extraSelfPortraitTags);
                        returnV2.targetPortraitTag.AddRange(extraTargetPortraitTags);
                        returnV2.selfPortraitTag.AddRange(kol.SelfTags);
                        returnV2.targetPortraitTag.AddRange(kol.TargetTags);
                        UtilityEX.AddPortraitTargetID(returnV2.targetPortraitTag, kol.Target);
                        // EP action tags when the kojo's EP has the owner as doer/receiver, else live action tags
                        if (useActiveTags) returnV2.selfPortraitTag.AddRange(kol.ActionTags.Count > 0 ? kol.ActionTags : kol.Owner.PortraitManager.GetOwnerActionTagsByPriority());
                        Utility.DistinctInPlace(returnV2.selfPortraitTag);
                        Utility.DistinctInPlace(returnV2.targetPortraitTag);
                    }
                    returnV2.message = result;

                }
                if (sss != null)
                {
                    if (returnV2 == null) returnV2 = sss;
                    else returnV2.nexts.Add(sss);
                }
            }
            if (!skipExecute) foreach (var i in results) i.Execute(returnV2, kol);

            returnV.Merge(returnV2);
            response = returnV;

            return true;
        }
        public bool GetRandomResponse(out MessageCollect_KojoEntry response, Character_Relationship rel, EvaluationPackage ep, List<string> selfTags, List<string> targetTags, bool isPlayerInvolved = false, bool skipExecute = false, HashSet<string> excludeResponseKeys = null)
        {
            // first apply cost
            if (disabled || !isValid(rel, selfTags, targetTags, ep))
            {
                response = null;
                return false;
            }

            var activeExcludes = excludeResponseKeys ?? ActiveExcludeResponseKeys;
            MessageCollect_KojoEntry returnV = new MessageCollect_KojoEntry(-1);

            if (this.variants.Count > 0)
            {
                foreach (var variant in variants)
                {
                    if (variant.GetRandomResponse(out response, rel, ep, selfTags, targetTags, isPlayerInvolved, skipExecute, activeExcludes))
                    {
                        if (!variant.keepLooking) return true;
                        returnV.Merge(response);
                    }
                }
            }


            MessageCollect_KojoEntry returnV2 = null;

            string result = "";
            if (responses.Count > 0)
            {
                result = LocalizeDictionary.ExpandChoices(LocalizeDictionary.QueryThenParse(PickResponseKey(responses, activeExcludes)));
                result = result.Replace("$self$", rel.Owner.FirstName).Replace("$target$", rel.Target.FirstName);
            }

            MessageCollect_KojoEntry sss = null;
            if (selfEventCall != "")
            {
                Debug.Log($"SelfEventCall on {selfEventCall}");
                sss = rel.Owner.Relationships.Personality.GetKOJOMessage(selfEventCall, rel, selfTags, targetTags);

            }
            var target = scr_System_CampaignManager.current.CurrentTarget;
            var player = scr_System_CampaignManager.current.Player;
            bool ownerInPlayerRoom = rel.Owner != null && scr_System_CampaignManager.current.isCharaVisibleToPlayer(rel.Owner.RefID);
            bool targetInPlayerRoom = rel.Target != null && scr_System_CampaignManager.current.isCharaVisibleToPlayer(rel.Target.RefID);
            if (hideWhenNotFocused && !isPlayerInvolved &&
                rel.Owner != target && rel.Target != target && rel.Owner != player && rel.Target != player &&
                !ownerInPlayerRoom && !targetInPlayerRoom)
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log(rel.Owner.FirstName + " kojo text skipped, no display");
            }
            else
            {
                if (result != "" && result.Replace("\n", "").Length > 0)
                {
                    returnV2 = new MessageCollect_KojoEntry(forbidPortaitDisplay ? -1 : rel.Owner.RefID);
                    if (!forbidPortaitDisplay)
                    {
                        returnV2.selfPortraitTag.AddRange(extraSelfPortraitTags);
                        returnV2.targetPortraitTag.AddRange(extraTargetPortraitTags);
                        returnV2.selfPortraitTag.AddRange(selfTags);
                        returnV2.targetPortraitTag.AddRange(targetTags);
                        UtilityEX.AddPortraitTargetID(returnV2.targetPortraitTag, rel.Target);

                        // EP action tags when the EP has the owner as doer/receiver, else live action tags
                        if (useActiveTags)
                        {
                            var epTags = UtilityEX.GetEPPortraitActionTags(ep, rel.Owner);
                            returnV2.selfPortraitTag.AddRange(epTags.Count > 0 ? epTags : rel.Owner.PortraitManager.GetOwnerActionTagsByPriority());
                        }

                        Utility.DistinctInPlace(returnV2.selfPortraitTag);
                        Utility.DistinctInPlace(returnV2.targetPortraitTag);
                    }
                    returnV2.message = result;

                }
                if (sss != null)
                {
                    if (returnV2 == null) returnV2 = sss;
                    else returnV2.nexts.Add(sss);
                }
            }
            if (!skipExecute) foreach (var i in results) i.Execute(returnV2, rel, selfTags, targetTags);

            returnV.Merge(returnV2);
            response = returnV;

            return true;
        }

        protected bool isValid(KojoCollector kol)
        {
            if (requireRefusalContext != RefusalContext.None && requireRefusalContext != kol.refusalContext) return false;
            if (requireSelfOnly && kol.targetRef != -1 && kol.targetRef != kol.selfRef) return false;
            if (!requireSelfOnly && kol.targetRef != -1 && kol.targetRef == kol.selfRef) return false;
            if (requireCOMStrongVariant && (!kol.hasPackageData || !kol.isStrongP)) return false;
            if (requireSelfDoer && kol.doerRef != kol.selfRef) return false;
            if (requireSelfReceiver)
            {
                if (kol.doerRef == kol.selfRef && kol.receiverRef == -1) { }
                else if (kol.receiverRef == kol.selfRef) { }
                else return false;
            }
            /*
            if (requireSelfAPDoer)
            {
                if (!kol.hasPackageData) return false;
                if (kol.doerRef != kol.selfRef) return false;
            }
            if (requireSelfAPReceiver)
            {
                if (!kol.hasPackageData) return false;
                if (kol.doerRef == kol.selfRef && kol.receiverRef == -1) { }
                else if (kol.receiverRef == kol.selfRef) { }
                else return false;
            }*/
            if (requireMaster && kol.masterRef == -1) return false;
            if (requireSelfMaster && kol.masterRef != kol.selfRef) return false;
            if (requireSelfNotMaster && kol.masterRef == kol.selfRef) return false;

            List<string> ttips = new List<string>();

            var rel = requirement.requireRelationshipTypes != null && requirement.requireRelationshipTypes.Count > 0
                ? kol.Owner?.Relationships?.PeekRelationshipWith(kol.Target) : kol.Relation;
            if (!requirement.Validate(kol.Owner, kol.Target, kol.SelfTags, kol.TargetTags, kol, rel, out var hadlock)) return false;

            return true;
        }


        protected bool isValid(Character_Relationship rel, List<string> selfTags, List<string> targetTags, EvaluationPackage ep)
        {
            // This lookup doesn't carry the dispatch context of a refusal line.
            if (requireRefusalContext != RefusalContext.None) return false;
            if (rel != null)
            {
                if (requireSelfOnly && rel.Owner != rel.Target) return false;
                if (!requireSelfOnly && rel.Owner == rel.Target) return false;
            }

            if (ep != null && rel != null)
            {
                if (requireSelfOnly && (ep.job.Actors.Count != 1 || ep.job.Actors[0] != rel.Owner)) return false;
                if (requireCOMStrongVariant && !ep.isStrongP) return false;
                if (requireSelfDoer && ep.Doer != rel.Owner) return false;
                else if (requireSelfReceiver)
                {
                    if (ep.Receiver == null && ep.Doer != rel.Owner) return false;
                    else if (ep.Receiver != null && ep.Receiver != rel.Owner) return false;
                }

               // if (requireSelfAPDoer && !ep.Package.doer.Contains(rel.Owner)) return false;
              //  if (requireSelfAPReceiver && !ep.Package.receiver.Contains(rel.Owner)) return false;

                if (requireMaster && ep.Package.Master == null) return false;

                if (requireSelfMaster && ep.Package.Master != null && ep.Package.Master != rel.Owner) return false;
                if (requireSelfNotMaster && ep.Package.Master != null && ep.Package.Master == rel.Owner) return false;
            }
            else if (ep == null)
            {

            }
            List<string> ttips = new List<string>();

            if (!requirement.Validate(rel.Owner, rel.Target, selfTags, targetTags, ep, rel, out var hadlock)) return false;
            //if (!requirement.Validate(rel, selfTags, targetTags, ep))

            return true;
        }

        public class Requirement
        {
            public string targetBaseID = "";
            public bool requireSelfAction = true;
            public bool requireTargetAction = true;
            public bool requireEPSuccess = true;
            /// <summary>
            /// requireEPFailure takes priority over requireEPSuccess, and both conditions are mutually exclusive.
            /// if require failure, then success is ignored
            /// require success only valid when not requiring failure
            /// </summary>
            public bool requireEPFailure = false;
            public Memory_Response requireEPSuccessGTE = Memory_Response.None;
            public Memory_Response requireEPSuccessLTE = Memory_Response.None;
            public Memory_Attitude requireSelfAttitudeGTE = Memory_Attitude.None;
            public AP_Status requireAPStatus = AP_Status.none;
            [JsonConverter(typeof(PermissionRequirementConverter))]
            public PermissionRequirement requirePermission = PermissionRequirement.Unchecked;
            public string requireInCooldownID = "";
            public string requireNotInCooldownID = "";
            public List<string> selfTags = new List<string>();
            public List<string> excludeSelfTags = new List<string>();
            public List<string> targetTags = new List<string>();
            /// <summary>Any listed type on the supplied speaker -> listener relationship; null/empty means no filter.</summary>
            public List<string> requireRelationshipTypes = null;
            /// <summary>When negative, requires speaker -> listener same-room presence Stress delta to be <= this value.</summary>
            public int requirePresenceStressLTE = 0;
            public List<string> excludeTargetTags = new List<string>();
            public bool requireSelfForced = false;
            public int variantID = -1;
            public CharaReq selfReq = null;
            public bool allowRecording = false;
            public CharaReq targetReq = null;
            public string requireSelfAttitudeKey = "";
            public RequireKojoVariable requireKojoVariable = new RequireKojoVariable();
            public List<RequireStatValue> requireSelfStatValue = new List<RequireStatValue>();
            public RequireMemory requireSelfMemory = new RequireMemory();

            public bool Validate(Character_Trainable self, Character_Trainable target, List<string> selfTags, List<string> targetTags, I_ResultStorage ep, Character_Relationship rel, out bool hardlock)
            {

                hardlock = false;
                if (requireRelationshipTypes != null && requireRelationshipTypes.Count > 0
                    && (rel == null || !rel.HasRelationshipType(requireRelationshipTypes))) return false;
                if (requirePresenceStressLTE < 0
                    && (rel == null || rel.GetPresenceStressDelta() > requirePresenceStressLTE)) return false;
                //if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log("Validating kojo req [" + (self == null ? "null" : self.FirstName) + "->" + (target == null ? "null" : target.FirstName) + $"], self[{String.Join("|", selfTags)}" + "] target[" + String.Join("|", targetTags) + "]");

                List<string> tooltips = new List<string>();

                if (selfReq != null && !CharaReqUtility.Validate(selfReq, ref tooltips, self, out hardlock))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, CharaReqUtility.Validate selfReq failure");
                    return false;
                }
                if (targetReq != null && !CharaReqUtility.Validate(targetReq, ref tooltips, target, out hardlock))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, CharaReqUtility.Validate targetReq failure");
                    return false;
                }
                if (requireSelfAttitudeKey != "")
                {
                    var att = self.GetCurrentAttitude();
                    if (att == null || !att.tags.Contains(requireSelfAttitudeKey))
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireSelfAttitudeKey {requireSelfAttitudeKey}, att {(att == null ? "null" : $"tags [{String.Join(" ", att.tags)}] not contain key")}");
                        return false;
                    }
                }
                if (requireInCooldownID != "" && !self.Relationships.BehaviorInCooldown(requireInCooldownID))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireInCooldownID {requireInCooldownID}");
                    return false;
                }
                if (requireNotInCooldownID != "" && self.Relationships.BehaviorInCooldown(requireNotInCooldownID))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireNotInCooldownID {requireNotInCooldownID}");
                    return false;
                }


                if (ep != null)
                {
                    if (!allowRecording && ep.isRecording)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, allowRecording {allowRecording} ep isrecording? {ep.isRecording}");
                        return false;
                    }
                    //if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validating EP reqFailure? {requireEPFailure && ep.Response > Memory_Response.Refuse} reqSuccess? {!requireEPFailure && requireEPSuccess && ep.Response < Memory_Response.Accept} ");
                    if (requireEPFailure && (ep.requestAccepted || ep.Response != Memory_Response.Refuse))
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireEPFailure, accepted? {ep.requestAccepted}, not refuse? {ep.Response != Memory_Response.Refuse}");
                        return false;
                    }
                    else if (!requireEPFailure && requireEPSuccess && (!ep.requestAccepted || ep.Response < Memory_Response.Accept))
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireEPSuccess, refused? {!ep.requestAccepted}, refuse? {ep.Response < Memory_Response.Accept}");
                        return false;
                    }
                    if (requirePermission != PermissionRequirement.Unchecked)
                    {
                        var permState = EvaluationPackage.ResolvePermissionState(ep, self, target);
                        bool permOk = requirePermission switch
                        {
                            PermissionRequirement.None => permState == EPPermissionState.None,
                            PermissionRequirement.Coerced => permState == EPPermissionState.Coerced,
                            PermissionRequirement.Granted => permState == EPPermissionState.Granted,
                            PermissionRequirement.Any => permState != EPPermissionState.None,
                            _ => true
                        };
                        if (!permOk)
                        {
                            if (scr_System_CentralControl.current?.LogPrefs != null && scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations)
                                Debug.Log($"validation failed, requirePermission {requirePermission}, actual {permState}");
                            return false;
                        }
                    }

                    if (requireEPSuccessGTE != Memory_Response.None && ep.Response < requireEPSuccessGTE)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireEPSuccessGTE {requireEPSuccessGTE}, ep {ep.Response}, {ep.Response < requireEPSuccessGTE}");
                        return false;
                    }
                    if (requireEPSuccessLTE != Memory_Response.None && (ep.Response > requireEPSuccessLTE || (requireEPSuccessLTE >= Memory_Response.CriticalFailure && ep.Response < Memory_Response.CriticalFailure)))
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireEPSuccessLTE {requireEPSuccessLTE}, ep {ep.Response}");
                        return false;
                    }
                    if (requireSelfAttitudeGTE != Memory_Attitude.None && ep.GetActorAttitude(self.RefID) < requireSelfAttitudeGTE)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireSelfAttitudeGTE {requireSelfAttitudeGTE}, ep {ep.GetActorAttitude(self.RefID)} {ep.GetActorAttitude(self.RefID) < requireSelfAttitudeGTE}");
                        return false;
                    }
                    if (requireAPStatus != AP_Status.none && ep.APStatus != requireAPStatus)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireAPStatus {requireAPStatus}, ep {ep.APStatus}");
                        return false;
                    }

                }
                if (this.targetBaseID != "")
                {
                    if (target == null)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, require baseID {targetBaseID}, null target");
                        return false;
                    }
                    else if (targetBaseID == "PLAYER" && target != scr_System_CampaignManager.current.Player)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, require baseID {targetBaseID}, target not player");
                        return false;
                    }
                    else if (targetBaseID != "PLAYER" && target.BaseID != this.targetBaseID)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, require baseID {targetBaseID}, targetID {target.BaseID}");
                        return false;
                    }
                }
                //if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.LogError($"validating requireSelfAction {requireSelfAction} {self.canAct} {self.Stats.isConsciousnessUnconscious}");
                if (requireSelfAction && (self == null || !self.canAct))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireSelfAction, self {(self == null ? "null" : $"{self.FirstName} cannotAct? {!self.canAct}")}");
                    return false;
                }
                if (requireTargetAction && target != null && !target.canAct)
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireTargetAction, target {(target == null ? "null" : $"{target.FirstName} cannotAct? {!target.canAct}")}");
                    return false;
                }
                if (requireSelfForced)
                {
                    //Debug.Log($"requireSelfForced on {rel.Owner.CallName}");
                    if (self.cannotRefuse || self.isImprisoned)
                    {

                    }
                    else if (ep != null && ep.isForced)
                    {

                    }
                    else
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents_validations) Debug.Log($"validation failed, requireSelfForced, self cannotrefuse? {self.cannotRefuse}, imprisoned? {self.isImprisoned}, ep {(ep == null ? "null" :  "isforced? {ep.isForced}")}");
                        return false;
                    }
                }
                //if (selfTags.Count < this.selfTags.Count) return false;
                if (this.selfTags.Count > 0 && !Utility.ListContainsStrict(selfTags, this.selfTags)) return false;
                //if (targetTags.Count < this.targetTags.Count) return false;
                if (this.excludeSelfTags.Count > 0 && Utility.ListContainsLoose(selfTags, this.excludeSelfTags)) return false;
                if (this.targetTags.Count > 0 && !Utility.ListContainsStrict(targetTags, this.targetTags)) return false;
                if (this.excludeTargetTags.Count > 0 && Utility.ListContainsLoose(targetTags, this.excludeTargetTags)) return false;
                if (this.variantID > -1 && (ep == null || ep.VariantID != this.variantID)) return false;
                if (this.requireKojoVariable != null && this.requireKojoVariable.isValid && rel != null && !this.requireKojoVariable.Validate(rel)) return false;
                if (this.requireSelfStatValue.Count > 0)
                {
                    foreach (var i in this.requireSelfStatValue)
                    {
                        //Debug.Log($"{self.FirstName} RequireStatValue isvalid? {i.isValid} {i.statID} {i.operand} {i.value} == {self.CompareStatValue(i.statID, i.operand, i.value)}");
                        if (!i.isValid) continue;
                        if (!i.Validate(self)) return false;
                    }
                }
                if (this.requireSelfMemory != null && this.requireSelfMemory.isValid && rel != null && !this.requireSelfMemory.Validate(rel.Owner)) return false;
                return true;

            }

            public class RequireMemory
            {
                public int minuteRollback = 0;
                public List<string> selfTags = new List<string>();
                public List<string> targetTags = new List<string>();
                [JsonIgnore] public bool isValid { get { return minuteRollback > 0 && (selfTags.Count > 0 || targetTags.Count > 0); } }
                public bool Validate(Character_Trainable chara)
                {
                    List<Memory_Entry> list = chara.Memory.GetAllMemoryMatch(selfTags, targetTags, minuteRollback);
                    return list.Count > 0;
                }

            }

            // RequireStatValue, RequireStatusValue, and RequireKojoVariable were promoted to standalone
            // top-level classes in Assets/Scripts/Expeditions/CharaRequirement.cs, alongside CharaReq,
            // so they can be reused by the quest system (Assets/Scripts/Missions).
        }

        public class Results
        {   // mainly use to manipulate kojo variables

            public ModKojoVariable modifyKojoVariables = new ModKojoVariable();
            public EventInitializer launchEvent = new EventInitializer();
            public Result_Character.ModStatusValue modifyStatusValue = new Result_Character.ModStatusValue();
            public List<ModRelationship> modifyRelationship = new List<ModRelationship>();
            public string addCooldownID = "";
            public int addCooldownDuration = 0;
            public bool flushLog = false;
            public void Execute(MessageCollect_KojoEntry message, KojoCollector rel)
            {
                if (flushLog)
                {
                    scr_System_CampaignManager.current.AddLog(message);
                }
                if (addCooldownID != "" && addCooldownDuration > 0 && rel != null && rel.Owner != null)
                {
                    rel.Owner.Relationships.BehaviorCooldown(addCooldownID, 0, addCooldownDuration);
                }
                if (modifyKojoVariables != null && modifyKojoVariables.isValid) modifyKojoVariables.Execute(rel.Relation);
                if (this.launchEvent != null && this.launchEvent.isValid)
                {
                    launchEvent.Execute(rel.Relation);
                }
                if (modifyStatusValue != null && modifyStatusValue.isValid) modifyStatusValue.Execute(rel.Owner, null);
                if (modifyRelationship != null) foreach (var mod in modifyRelationship) mod.Execute(rel);
            }
            public void Execute(MessageCollect_KojoEntry message, Character_Relationship rel, List<string> selfTags, List<string> targetTags)
            {
                if (flushLog)
                {
                    scr_System_CampaignManager.current.AddLog(message);
                }
                if (modifyKojoVariables != null && modifyKojoVariables.isValid) modifyKojoVariables.Execute(rel);
                if (this.launchEvent != null && this.launchEvent.isValid)
                {
                    launchEvent.Execute(rel);
                }
                if (modifyStatusValue != null && modifyStatusValue.isValid) modifyStatusValue.Execute(rel.Owner, null);
            }


            public class EventInitializer
            {
                public string eventID = "";
                public string eventLabel = "";
                public bool reverseTargets = false;
                public string targetKeyword = "";
                public bool startImmediate = false;
                [JsonIgnore] public bool isValid { get { return this.eventID != ""; } }

                public void Execute(Character_Relationship rel)
                {
                    //Debug.LogError($"Startevent execute {reverseTargets} {rel.Owner.FirstName} {rel.Target.FirstName} {eventID} {eventLabel}");
                    EventInstance newEvent = null;
                    if (reverseTargets)
                    {
                        newEvent = new EventInstance(rel.Target, eventID, eventLabel);
                        if (targetKeyword != "") newEvent.Targets.Add(targetKeyword, new List<Character_Trainable>() { rel.Owner });
                    }
                    else
                    {
                        newEvent = new EventInstance(rel.Owner, eventID, eventLabel);
                        if (targetKeyword != "") newEvent.Targets.Add(targetKeyword, new List<Character_Trainable>() { rel.Target });
                    }

                    if (newEvent != null)
                    {
                        if (startImmediate) scr_UpdateHandler.current.EventHandler.StartEvent(newEvent, false);
                        else scr_UpdateHandler.current.AddEventCallback(() => scr_UpdateHandler.current.EventHandler.StartEvent(newEvent, false));
                    }
                }
            }

            /// <summary>
            /// Relationship score change between kojo owner and target. reverse: target's score toward owner instead.
            /// Goes through IncreaseRelationshipWith (mood/stress/lust + attitude scaling, skipped while the scoring
            /// side is unconscious/timestopped) and registers into the kojo's expLog for display.
            /// </summary>
            [System.Serializable]
            public class ModRelationship
            {
                public RelationshipScoreType type = RelationshipScoreType.None;
                public float value = 0;
                public bool reverse = false;

                public void Execute(KojoCollector kol)
                {
                    if (type == RelationshipScoreType.None || value == 0 || kol == null) return;
                    var owner = kol.Owner;
                    var target = kol.Target;
                    if (owner == null || target == null || owner == target) return;
                    if (reverse) target.Relationships.IncreaseRelationshipWith(owner.RefID, type, value, kol.expLog);
                    else owner.Relationships.IncreaseRelationshipWith(target.RefID, type, value, kol.expLog);
                }
            }

            [System.Serializable]
            public class ModKojoVariable
            {
                public bool isDailyVariable = false;
                public string variableID = "";
                public bool isSetValue = false;
                public int value = 0;

                [JsonIgnore] public bool isValid { get { return this.variableID != ""; } }
                public void Execute(Character_Relationship rel)
                {
                    if (isSetValue) rel.Owner.Relationships.SetKojoVariable(isDailyVariable, rel, variableID, value);
                    else rel.Owner.Relationships.ModKojoVariable(isDailyVariable, rel, variableID, value);
                }
            }
        }
    }
}
