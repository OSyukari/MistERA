using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Option = Event.EventEntry.Options;
using Question = Event.EventEntry.EventEntry_QuestionCommands;

[Serializable]
public class QuestionCommandGroup
{
    public string doer = "doer", receiver = "partner";
    public bool allowReverse, allowUpgrades, directUpgrades, preparation;
    // Optional original event destination, e.g. "$alias$_s1". Deferred choices store it for later.
    public string commandRoute = "";
    public List<COMTagMatcher> matchByTag = new List<COMTagMatcher>();
    public List<string> includeCOMs = new List<string>(), excludeCOMs = new List<string>();
    public Dictionary<string, string> folders = new Dictionary<string, string>();
    public Option template = new Option();

    // Definitions are immutable after loading. Never cache the choices or APs of a particular event.
    [NonSerialized, JsonIgnore] internal Index_COM cachedIndex;
    [NonSerialized, JsonIgnore] internal List<COM> cachedCandidates;
}

public static class QuestionCommandResolver
{
    static bool Solo(string key) => string.IsNullOrEmpty(key) || key == "none";

    // Match the sandbox's ordinary sex pool. Item bindings and special scripted actions
    // cannot be inferred from tags. Preparation or touch commands are explicit inclusions.
    static bool Ordinary(COM com)
    {
        var tags = com.comTags;
        return tags.Contains("sex") && !tags.Contains("toy") && !tags.Contains("eraduel")
            && !tags.Contains("madmachine") && !tags.Contains("initSex") && !tags.Contains("endSex")
            && (string.IsNullOrEmpty(com.ActionPackageClass) || com.ActionPackageClass == "ActionPackage_Sex")
            && string.IsNullOrEmpty(com.itemFolder) && !(com is COM_EquippedToy) && !(com is COM_SexToy);
    }

    /// <summary>Stable union of tag matches and named commands, followed by their permitted upgrades.</summary>
    public static List<COM> Candidates(QuestionCommandGroup group, Index_COM index)
    {
        var result = new List<COM>();
        if (group == null || index == null) return result;
        var seen = new HashSet<string>();
        bool Allowed(COM com) => com != null && !com.hidden && !com.isHiddenParent && !(com is COM_Folder)
            && !group.excludeCOMs.Contains(com.ID);

        void Add(COM com)
        {
            if (!seen.Add(com.ID)) return;
            result.Add(com);
            if (!group.allowUpgrades || !com.HasUpgrades) return;
            foreach (var upgrade in com.upgrades)
                if (Allowed(upgrade) && Ordinary(upgrade) && seen.Add(upgrade.ID)) result.Add(upgrade);
        }

        if (group.matchByTag.Count > 0)
        {
            foreach (var com in index.LIST)
            {
                if (!Allowed(com) || com.IsUpgrade || !Ordinary(com)) continue;
                foreach (var matcher in group.matchByTag)
                    if (matcher != null && matcher.Matches(com, Solo(group.receiver)))
                    {
                        Add(com);
                        break;
                    }
            }
        }
        foreach (string id in group.includeCOMs)
        {
            if (string.IsNullOrEmpty(id)) continue;
            var com = index.GetByID(id);
            if (Allowed(com) && (!com.IsUpgrade || group.allowUpgrades)) Add(com);
        }
        return result;
    }

    static string Folder(QuestionCommandGroup group, COM com, Index_COM index)
    {
        var root = com.IsUpgrade ? index.GetByID(com.upgradeFrom) ?? com : com;
        if (group.folders.TryGetValue(com.ID, out string key) || group.folders.TryGetValue(root.ID, out key))
            return LocalizeDictionary.QueryThenParse(key);
        if (root.FolderCOM != null && !(root.FolderCOM is COM_ItemFolder)) return root.FolderCOM.DisplayName();
        if (group.allowUpgrades && root.HasUpgrades)
            foreach (var child in root.upgrades)
                if (group.cachedCandidates.Contains(child)) return root.DisplayName();
        return "";
    }

    public static string NarrationAlias(Question query, COM com)
    {
        if (query.commandAliases.TryGetValue(com.ID, out var alias)) return alias;
        if (com.IsUpgrade && query.commandAliases.TryGetValue(com.upgradeFrom, out alias)) return alias;
        return "generic";
    }

    static Option Bind(Question query, QuestionCommandGroup group, COM com, string doer, string receiver, bool reverse)
    {
        var op = group.template.CloneForTarget(null);
        var preview = op.apPreviews.Count == 0 ? new EventAPPreview() : op.apPreviews[0].Copy();
        preview.comKey = "";
        preview.com = com.ID;
        preview.doer = doer;
        preview.receiver = receiver;
        if (com.IsUpgrade && group.directUpgrades) preview.ignoreRequireExisting = true;
        op.apPreviews = new List<EventAPPreview>(1) { preview };
        op.isCommand = true;
        op.selectedCOM = com;
        op.commandDoer = doer;
        op.commandReceiver = receiver;
        op.commandReverse = reverse;
        op.commandPreparation = group.preparation;
        op.commandStoreKey = query.storeKey;
        op.commandSelectionOnly = string.IsNullOrEmpty(op.apSuccessLabel);
        if (op.commandSelectionOnly) op.apSuccessLabel = query.onSelected;
        op.commandAlias = NarrationAlias(query, com);
        if (!string.IsNullOrEmpty(group.commandRoute))
        {
            op.commandRoute = group.commandRoute.Replace("$alias$", op.commandAlias);
            if (!op.commandSelectionOnly && op.commandAlias != "generic") op.apSuccessLabel = op.commandRoute;
        }
        return op;
    }

    // Compare execution settings only on overlapping groups. Conditions were checked on the way in.
    static bool Conflicts(Option a, Option b) =>
        a.commandSelectionOnly != b.commandSelectionOnly || a.apSuccessLabel != b.apSuccessLabel || a.commandRoute != b.commandRoute
        || a.apFailureLabel != b.apFailureLabel || a.isDefaultAccept != b.isDefaultAccept
        || !JToken.DeepEquals(JToken.FromObject(a.apPreviews), JToken.FromObject(b.apPreviews))
        || !JToken.DeepEquals(JToken.FromObject(a.Results), JToken.FromObject(b.Results));

    /// <summary>Expand before the ordinary question's visibility, stamina, permission and acceptance checks.</summary>
    public static List<Option> Resolve(EventInstance owner, Question query)
    {
        var choices = new List<Option>();
        var index = scr_System_Serializer.current?.MasterList?.COMs;
        if (index == null || owner == null || query.commandGroups.Count == 0) return choices;
        var seen = new Dictionary<(string, int, int), Option>();
        string firstDoer = query.commandGroups[0]?.doer;
        foreach (var group in query.commandGroups)
        {
            var template = group?.template;
            if (template == null || template.apPreviews.Count > 1 ||
                (template.apPreviews.Count == 1 && template.apPreviews[0] == null))
            {
                UnityEngine.Debug.LogError($"QuestionCommands {query.label}: expected a single AP template for {group?.doer}");
                continue;
            }
            if (!template.RunsAP && string.IsNullOrEmpty(query.onSelected))
            {
                UnityEngine.Debug.LogError($"QuestionCommands {query.label}: {group.doer} has no apSuccessLabel or onSelected");
                continue;
            }
            if (template.hideIfInvalid && !EventUtility.isValid(template, owner)) continue;
            if (group.cachedIndex != index)
            {
                group.cachedCandidates = Candidates(group, index);
                group.cachedIndex = index;
            }
            AddDirection(group.doer, group.receiver);
            if (group.allowReverse && !Solo(group.receiver)) AddDirection(group.receiver, group.doer);

            void AddDirection(string doer, string receiver)
            {
                var actor = EventUtility.ResolvePreviewActor(owner, template, doer);
                var target = EventUtility.ResolvePreviewActor(owner, template, receiver);
                if (actor == null || actor == target || (target == null && !Solo(receiver))) return;
                foreach (var com in group.cachedCandidates)
                {
                    var op = Bind(query, group, com, doer, receiver, doer != firstDoer);
                    if (op.hideIfInvalid)
                    {
                        // Like canExecuteCOM, ignore cost here. The regular preview keeps a tired
                        // actor's option visible with its disabled reason.
                        var ap = EventUtility.BuildPreviewPackage(owner, op, op.apPreviews[0]);
                        if (ap == null) continue;
                        ap.IgnoreStatCost = true;
                        if (!ap.Validate()) continue;
                    }
                    var key = (com.ID, actor.RefID, target?.RefID ?? -1);
                    if (seen.TryGetValue(key, out var previous))
                    {
                        if (Conflicts(previous, op))
                        {
                            UnityEngine.Debug.LogError($"QuestionCommands {query.label}: conflicting settings for {com.ID} ({doer} -> {receiver})");
                            choices.Remove(previous);
                        }
                        continue;
                    }
                    seen.Add(key, op);
                    op.commandName = com.DisplayName();
                    op.commandFolder = Folder(group, com, index);
                    choices.Add(op);
                }
            }
        }
        return choices;
    }
}
