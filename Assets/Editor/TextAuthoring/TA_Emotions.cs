using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Text authoring tool: the kojo portrait emotion vocabulary (Docs/TextAuthoring/Templates/emotions.json) for the
/// emotionTags lint rule. A printing branch should carry one extended + one base emotion key in its own
/// extraSelfPortraitTags; without any the portrait draws the neutral default face. Reloaded when the file changes; keys
/// are checked against portrait_global.emotions of Mods/Assetpacks/Image_Generation_Config.json (warnings only).
/// </summary>
public static class TA_Emotions
{
    public static string FilePath { get { return Path.Combine(TA_CaseTemplate.Dir, "emotions.json"); } }

    static string ConfigPath
    {
        get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), "Mods", "Assetpacks", GlobalPortraitTemplate.ConfigFileName); }
    }

    public static readonly HashSet<string> Base = new HashSet<string>();
    public static readonly HashSet<string> Extended = new HashSet<string>();
    public static readonly HashSet<string> Frozen = new HashSet<string>();
    public static readonly Dictionary<string, string> LegacyHints = new Dictionary<string, string>();
    public static readonly List<string> warnings = new List<string>();

    static DateTime stamp = DateTime.MinValue;

    /// <summary>False when the vocabulary file is missing or unreadable (the rule then reports nothing).</summary>
    public static bool Loaded { get { Load(); return Base.Count > 0 || Extended.Count > 0; } }

    public static bool IsEmotion(string tag) { return tag != null && (Base.Contains(tag) || Extended.Contains(tag)); }

    static void Load()
    {
        var path = FilePath;
        if (!File.Exists(path))
        {
            if (stamp != DateTime.MinValue) Clear();
            stamp = DateTime.MinValue;
            return;
        }
        var t = File.GetLastWriteTimeUtc(path);
        if (t == stamp) return;
        stamp = t;
        Clear();
        try
        {
            var o = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            Fill(o["base"] as JArray, Base);
            Fill(o["extended"] as JArray, Extended);
            Fill(o["frozenTags"] as JArray, Frozen);
            if (o["legacyHints"] is JObject hints)
                foreach (var p in hints.Properties()) LegacyHints[p.Name] = (string)p.Value;
        }
        catch (Exception e)
        {
            warnings.Add("emotions.json unreadable: " + e.Message);
            Clear();
            return;
        }
        CheckAgainstConfig();
        for (int i = 0; i < warnings.Count; i++) Debug.LogWarning("TA_Emotions: " + warnings[i]);
    }

    static void Clear()
    {
        Base.Clear(); Extended.Clear(); Frozen.Clear(); LegacyHints.Clear(); warnings.Clear();
    }

    static void Fill(JArray a, HashSet<string> into)
    {
        if (a == null) return;
        for (int i = 0; i < a.Count; i++)
        {
            var s = (string)a[i];
            if (!string.IsNullOrEmpty(s)) into.Add(s);
        }
    }

    /// <summary>Every vocabulary key must be a portrait_global.emotions key; config keys missing here are reported too.</summary>
    static void CheckAgainstConfig()
    {
        JObject emotions = null;
        try
        {
            if (File.Exists(ConfigPath)) emotions = JObject.Parse(File.ReadAllText(ConfigPath, Encoding.UTF8))["portrait_global"]?["emotions"] as JObject;
        }
        catch (Exception e) { warnings.Add("Image_Generation_Config.json unreadable: " + e.Message); return; }
        if (emotions == null) { warnings.Add("portrait_global.emotions not found in " + ConfigPath); return; }
        foreach (var k in Base) if (emotions[k] == null) warnings.Add($"base emotion `{k}` is not a portrait_global.emotions key");
        foreach (var k in Extended) if (emotions[k] == null) warnings.Add($"extended emotion `{k}` is not a portrait_global.emotions key");
        foreach (var p in emotions.Properties())
            if (p.Name != "neutral" && !Base.Contains(p.Name) && !Extended.Contains(p.Name))
                warnings.Add($"portrait_global.emotions key `{p.Name}` is in neither the base nor the extended list of emotions.json");
    }
}
