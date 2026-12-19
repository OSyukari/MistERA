using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using ArtImporter = MistEra.Duels.DuelArtImporter;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace MistEra.EditorTools
{
    public class OcgCardImporterWindow : EditorWindow
    {
        const string PrefMdpro4 = "MistEra.OcgImporter.Mdpro4Path";
        const string PrefMdpro3 = "MistEra.OcgImporter.Mdpro3Path";
        const string PrefMasterDuel = "MistEra.OcgImporter.MasterDuelPath";
        const string PrefEraOcg = "MistEra.OcgImporter.EraOcgPath";
        const string PrefExtractArt = "MistEra.OcgImporter.ExtractArtOnExport";

        [MenuItem("Tools/OCG/OCG Card Importer", priority = 120)]
        public static void Open()
        {
            var win = GetWindow<OcgCardImporterWindow>("OCG Card Importer");
            win.minSize = new Vector2(800, 620);
            win.Show();
        }

        class SearchItem
        {
            public int id;
            public string cn, en, jp, type, existingModule;
            public List<int> alternateArt = new List<int>();
            public bool selected;
        }

        class InspectCard
        {
            public int id, level, atk, def, eraocgId;
            public string cn, cnDesc, en, enDesc, jp, type, race, attribute, eraGender, artPath, existingModule;
            public List<string> setcodes = new List<string>();
            public List<string> tags = new List<string>();
            public List<int> generatedCards = new List<int>();
            public List<int> alternateArt = new List<int>();
            public string archetypeOverride = "";
            public string tagsOverride = "";
            public bool hasLua, luaInSource, inCoreCardsJson, hasArt;
            public bool expanded;
        }

        class SetcodeEntry
        {
            public string hex = "0x";
            public string tag = "";
            public string zh = "";
            public string en = "";
            public bool mapped;
            public bool userAdded;
        }

        static readonly string[] ExistingModeLabels =
        {
            "Skip if in another module (merges missing alt-art IDs into base entry)",
            "Update in original module (Keep module ownership)",
            "Move to Target Module (Remove from old module)"
        };
        static readonly string[] ExistingModeValues = { "skip", "update-in-place", "move" };

        string mdpro4Path;
        string mdpro3Path;
        string masterDuelPath;
        string eraOcgPath;
        bool showPaths;

        // Search
        string searchQuery = "";
        readonly List<SearchItem> searchResults = new List<SearchItem>();
        Vector2 searchScroll;

        // Import by ID
        string idListText = "";
        Vector2 idScroll;

        // View Cards Found (compact by default)
        readonly List<InspectCard> inspectedCards = new List<InspectCard>();
        readonly List<int> missingIds = new List<int>();
        readonly List<string> collapsedNotices = new List<string>();
        readonly List<int> suggestedTokens = new List<int>();
        readonly List<SetcodeEntry> setcodeEntries = new List<SetcodeEntry>();
        readonly Dictionary<string, Texture2D> thumbCache = new Dictionary<string, Texture2D>();
        Vector2 cardsScroll;
        bool showSetcodeEditor;
        string batchArchetypeOverride = "";

        // Export
        string targetModule = "";
        string[] existingModules = Array.Empty<string>();
        int selectedModuleIndex = -1;
        int existingModeIndex = 0;
        bool updateOfficialCount = true;
        bool extractArtOnExport = true;
        string statusMessage = "";
        MessageType statusType = MessageType.None;

        void OnEnable()
        {
            mdpro4Path = EditorPrefs.GetString(PrefMdpro4, @"D:\Games\MDPro4");
            mdpro3Path = EditorPrefs.GetString(PrefMdpro3, @"D:\Game\MDPro3");
            masterDuelPath = EditorPrefs.GetString(PrefMasterDuel, "");
            eraOcgPath = EditorPrefs.GetString(PrefEraOcg, @"D:\Era Repository\[本体]eraOCG2");
            extractArtOnExport = EditorPrefs.GetBool(PrefExtractArt, true);
            RefreshModuleList();
        }

        void OnDisable()
        {
            foreach (var tex in thumbCache.Values)
                if (tex != null) DestroyImmediate(tex);
            thumbCache.Clear();
        }

        string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        string ScriptPath => Path.Combine(ProjectRoot, "Tools", "OcgCardImporter.py");

        void RefreshModuleList()
        {
            string dir = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards", "OCG");
            if (Directory.Exists(dir))
            {
                existingModules = Directory.GetFiles(dir, "*.json")
                    .Select(Path.GetFileNameWithoutExtension)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            else
            {
                existingModules = Array.Empty<string>();
            }
        }

        void OnGUI()
        {
            DrawPathsSection();
            EditorGUILayout.Space(4);
            DrawSearchSection();
            EditorGUILayout.Space(6);
            DrawImportByIdSection();
            EditorGUILayout.Space(6);
            DrawViewCardsSection();
            EditorGUILayout.Space(6);
            DrawExportSection();
            EditorGUILayout.Space(6);
            DrawUtilitiesSection();

            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }
        }

        void DrawPathsSection()
        {
            showPaths = EditorGUILayout.Foldout(showPaths, "Source Paths (MDPro4, MDPro3, Master Duel & eraOCG2)", true);
            if (!showPaths) return;

            EditorGUI.indentLevel++;
            DrawFolderField("MDPro4 Folder", ref mdpro4Path, PrefMdpro4);
            DrawFolderField("MDPro3 Folder", ref mdpro3Path, PrefMdpro3);
            DrawFolderField("Master Duel Folder", ref masterDuelPath, PrefMasterDuel);
            DrawFolderField("eraOCG2 Folder", ref eraOcgPath, PrefEraOcg);
            EditorGUI.indentLevel--;
        }

        void DrawFolderField(string label, ref string value, string prefKey)
        {
            EditorGUILayout.BeginHorizontal();
            string updated = EditorGUILayout.TextField(label, value);
            if (updated != value)
            {
                value = updated;
                EditorPrefs.SetString(prefKey, value);
            }
            if (GUILayout.Button("...", GUILayout.Width(30)))
            {
                string picked = EditorUtility.OpenFolderPanel($"Select {label}", value, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    value = picked;
                    EditorPrefs.SetString(prefKey, value);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        void DrawSearchSection()
        {
            EditorGUILayout.LabelField("1. Search by Card Name (JP / EN / CN, or 0xSetcode)", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            GUI.SetNextControlName("OcgSearchField");
            searchQuery = EditorGUILayout.TextField(searchQuery);
            bool enterPressed = UnityEngine.Event.current.type == EventType.KeyDown
                && UnityEngine.Event.current.keyCode == KeyCode.Return
                && GUI.GetNameOfFocusedControl() == "OcgSearchField";
            if (GUILayout.Button("Search", GUILayout.Width(90)) || enterPressed)
            {
                RunSearch();
                if (enterPressed) UnityEngine.Event.current.Use();
            }
            EditorGUILayout.EndHorizontal();

            if (searchResults.Count > 0)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Found {searchResults.Count} base card(s):", EditorStyles.miniLabel);
                if (GUILayout.Button("Select New", GUILayout.Width(85)))
                    foreach (var r in searchResults) r.selected = string.IsNullOrEmpty(r.existingModule);
                if (GUILayout.Button("All", GUILayout.Width(40)))
                    foreach (var r in searchResults) r.selected = true;
                if (GUILayout.Button("None", GUILayout.Width(48)))
                    foreach (var r in searchResults) r.selected = false;
                if (GUILayout.Button("Add Selected -> IDs", GUILayout.Width(145)))
                    AppendIdsToImportBox(searchResults.Where(r => r.selected).Select(r => r.id));
                if (GUILayout.Button("Add All -> IDs", GUILayout.Width(115)))
                    AppendIdsToImportBox(searchResults.Select(r => r.id));
                EditorGUILayout.EndHorizontal();

                searchScroll = EditorGUILayout.BeginScrollView(searchScroll, EditorStyles.helpBox, GUILayout.Height(140));
                foreach (var item in searchResults)
                {
                    EditorGUILayout.BeginHorizontal();
                    item.selected = EditorGUILayout.Toggle(item.selected, GUILayout.Width(18));
                    EditorGUILayout.LabelField(item.id.ToString(), GUILayout.Width(72));
                    string altNote = item.alternateArt.Count > 0 ? $" (+{item.alternateArt.Count} alt)" : "";
                    EditorGUILayout.LabelField($"{item.cn}  |  {item.en}{altNote}", GUILayout.ExpandWidth(true));
                    EditorGUILayout.LabelField(item.type, EditorStyles.miniLabel, GUILayout.Width(120));
                    EditorGUILayout.LabelField(
                        string.IsNullOrEmpty(item.existingModule) ? "[New]" : $"[{item.existingModule}]",
                        string.IsNullOrEmpty(item.existingModule) ? EditorStyles.miniLabel : EditorStyles.miniBoldLabel,
                        GUILayout.Width(95));
                    if (GUILayout.Button("+", GUILayout.Width(24)))
                        AppendIdsToImportBox(new[] { item.id });
                    EditorGUILayout.EndHorizontal();
                }
                EditorGUILayout.EndScrollView();
            }
        }

        void DrawImportByIdSection()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("2. Import by ID (one OCG card ID per line)", EditorStyles.boldLabel);
            if (GUILayout.Button("Clear", GUILayout.Width(60)))
            {
                idListText = "";
                inspectedCards.Clear();
                missingIds.Clear();
                collapsedNotices.Clear();
                suggestedTokens.Clear();
                setcodeEntries.Clear();
            }
            if (GUILayout.Button("Lookup / Preview (Optional)", GUILayout.Width(180)))
                RunInspect();
            EditorGUILayout.EndHorizontal();

            idScroll = EditorGUILayout.BeginScrollView(idScroll, GUILayout.Height(80));
            idListText = EditorGUILayout.TextArea(idListText, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void DrawViewCardsSection()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"3. Cards Found ({inspectedCards.Count})", EditorStyles.boldLabel);
            if (suggestedTokens.Count > 0)
            {
                if (GUILayout.Button($"Add {suggestedTokens.Count} Token(s) & Refresh", GUILayout.Width(185)))
                {
                    AppendIdsToImportBox(suggestedTokens);
                    RunInspect();
                }
            }
            if (inspectedCards.Count > 0)
            {
                if (GUILayout.Button("Collapse All", GUILayout.Width(85)))
                    foreach (var c in inspectedCards) c.expanded = false;
            }
            EditorGUILayout.EndHorizontal();

            if (collapsedNotices.Count > 0)
                EditorGUILayout.HelpBox("Alt-art IDs merged into base card: " + string.Join(", ", collapsedNotices), MessageType.Info);
            if (missingIds.Count > 0)
                EditorGUILayout.HelpBox("IDs not found in MDPro4/MDPro3 cards.cdb: " + string.Join(", ", missingIds), MessageType.Warning);

            // Setcode & Tag Editor (collapsible; auto-populated from era_archetypes.json + MDPro3 strings.conf)
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            showSetcodeEditor = EditorGUILayout.Foldout(showSetcodeEditor, $"Setcodes & Tags ({setcodeEntries.Count})", true);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Add Setcode", GUILayout.Width(105)))
            {
                showSetcodeEditor = true;
                setcodeEntries.Add(new SetcodeEntry { hex = "0x", userAdded = true });
            }
            EditorGUILayout.EndHorizontal();

            if (showSetcodeEditor)
            {
                if (setcodeEntries.Count == 0)
                {
                    EditorGUILayout.LabelField("Auto-detected on Lookup or Export. Click '+ Add Setcode' to override/add manually.", EditorStyles.miniLabel);
                }
                else
                {
                    int removeIdx = -1;
                    for (int i = 0; i < setcodeEntries.Count; i++)
                    {
                        var sc = setcodeEntries[i];
                        EditorGUILayout.BeginHorizontal();
                        EditorGUILayout.LabelField(sc.mapped ? "[Mapped]" : "[Auto]", EditorStyles.miniLabel, GUILayout.Width(54));
                        sc.hex = EditorGUILayout.TextField(sc.hex, GUILayout.Width(65));
                        sc.tag = EditorGUILayout.TextField(sc.tag, GUILayout.Width(130));
                        sc.zh = EditorGUILayout.TextField(sc.zh, GUILayout.Width(120));
                        sc.en = EditorGUILayout.TextField(sc.en, GUILayout.ExpandWidth(true));
                        if (sc.userAdded && GUILayout.Button("X", GUILayout.Width(22)))
                            removeIdx = i;
                        EditorGUILayout.EndHorizontal();
                    }
                    if (removeIdx >= 0) setcodeEntries.RemoveAt(removeIdx);
                }

                EditorGUILayout.BeginHorizontal();
                batchArchetypeOverride = EditorGUILayout.TextField("Batch Archetype Override", batchArchetypeOverride);
                if (GUILayout.Button("Apply to All", GUILayout.Width(95)))
                {
                    string arch = batchArchetypeOverride.Trim();
                    foreach (var c in inspectedCards)
                    {
                        c.archetypeOverride = arch;
                        if (!string.IsNullOrEmpty(arch) && string.IsNullOrWhiteSpace(c.tagsOverride))
                            c.tagsOverride = arch;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();

            cardsScroll = EditorGUILayout.BeginScrollView(cardsScroll, EditorStyles.helpBox, GUILayout.MinHeight(140), GUILayout.ExpandHeight(true));
            foreach (var c in inspectedCards)
            {
                // Compact 1-line summary row
                EditorGUILayout.BeginHorizontal();
                c.expanded = GUILayout.Toggle(c.expanded, c.expanded ? "v" : ">", "Button", GUILayout.Width(22));
                EditorGUILayout.LabelField(c.id.ToString(), GUILayout.Width(72));
                string altBadge = c.alternateArt.Count > 0 ? $" (+{c.alternateArt.Count} alt)" : "";
                EditorGUILayout.LabelField($"{c.cn}  /  {c.en}{altBadge}", GUILayout.ExpandWidth(true));
                EditorGUILayout.LabelField(c.type, EditorStyles.miniLabel, GUILayout.Width(115));
                EditorGUILayout.LabelField(string.IsNullOrEmpty(c.archetypeOverride) ? "-" : c.archetypeOverride, EditorStyles.miniLabel, GUILayout.Width(95));
                string luaWarn = c.hasLua ? "" : (c.luaInSource ? "+Lua " : "!Lua ");
                string warn = luaWarn + (!c.inCoreCardsJson ? "!Core " : "") + (!c.hasArt ? "!Art " : "");
                string status = string.IsNullOrEmpty(warn)
                    ? (string.IsNullOrEmpty(c.existingModule) ? "[New]" : $"[{c.existingModule}]")
                    : warn.Trim();
                EditorGUILayout.LabelField(status, EditorStyles.miniBoldLabel, GUILayout.Width(95));
                EditorGUILayout.EndHorizontal();

                if (c.expanded)
                {
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    EditorGUILayout.BeginHorizontal();
                    var tex = GetThumb(c.artPath);
                    if (tex != null) GUILayout.Label(tex, GUILayout.Width(52), GUILayout.Height(52));
                    else GUILayout.Box("No Art", GUILayout.Width(52), GUILayout.Height(52));

                    EditorGUILayout.BeginVertical();
                    string stats = string.IsNullOrEmpty(c.race)
                        ? $"{c.type} | JP: {c.jp}"
                        : $"{c.type} | {c.attribute} {c.race} | Lv/R/L {c.level} | ATK {c.atk} / DEF {c.def} | JP: {c.jp}";
                    EditorGUILayout.LabelField(stats, EditorStyles.miniLabel);

                    string meta = $"Setcodes: {string.Join(", ", c.setcodes)}";
                    if (c.alternateArt.Count > 0) meta += $" | alternateArt: [{string.Join(", ", c.alternateArt)}]";
                    if (c.eraocgId > 0) meta += $" | eraocgId: {c.eraocgId}";
                    if (!string.IsNullOrEmpty(c.eraGender)) meta += $" ({c.eraGender})";
                    if (c.generatedCards.Count > 0) meta += $" | Tokens: {string.Join(", ", c.generatedCards)}";
                    EditorGUILayout.LabelField(meta, EditorStyles.miniLabel);

                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField("Archetype:", EditorStyles.miniLabel, GUILayout.Width(64));
                    c.archetypeOverride = EditorGUILayout.TextField(c.archetypeOverride, GUILayout.Width(130));
                    EditorGUILayout.LabelField("Tags (csv):", EditorStyles.miniLabel, GUILayout.Width(62));
                    c.tagsOverride = EditorGUILayout.TextField(c.tagsOverride, GUILayout.ExpandWidth(true));
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.SelectableLabel(c.cnDesc, EditorStyles.wordWrappedMiniLabel, GUILayout.MinHeight(34));
                    EditorGUILayout.SelectableLabel(c.enDesc, EditorStyles.wordWrappedMiniLabel, GUILayout.MinHeight(34));
                    EditorGUILayout.EndVertical();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawExportSection()
        {
            EditorGUILayout.LabelField("4. Export to Mods/OcgScripts/Cards/OCG/<Module>.json", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            targetModule = EditorGUILayout.TextField("Target Module", targetModule);
            if (existingModules.Length > 0)
            {
                int picked = EditorGUILayout.Popup(selectedModuleIndex, existingModules, GUILayout.Width(170));
                if (picked != selectedModuleIndex && picked >= 0 && picked < existingModules.Length)
                {
                    selectedModuleIndex = picked;
                    targetModule = existingModules[picked];
                }
            }
            EditorGUILayout.EndHorizontal();

            existingModeIndex = EditorGUILayout.Popup("Already-Imported Cards", existingModeIndex, ExistingModeLabels);

            EditorGUILayout.BeginHorizontal();
            updateOfficialCount = EditorGUILayout.ToggleLeft("Update officialCount in DuelNameChecks.cs", updateOfficialCount, GUILayout.Width(280));
            bool newExtractArt = EditorGUILayout.ToggleLeft("Extract Card Art -> _DuelArt", extractArtOnExport, GUILayout.Width(205));
            if (newExtractArt != extractArtOnExport)
            {
                extractArtOnExport = newExtractArt;
                EditorPrefs.SetBool(PrefExtractArt, extractArtOnExport);
            }
            GUILayout.FlexibleSpace();
            bool hasAnyId = !string.IsNullOrEmpty(ExtractCompactIds());
            using (new EditorGUI.DisabledScope(!hasAnyId || string.IsNullOrWhiteSpace(targetModule)))
            {
                if (GUILayout.Button("Export Cards", GUILayout.Width(160), GUILayout.Height(26)))
                    RunExport();
            }
            EditorGUILayout.EndHorizontal();
        }

        void DrawUtilitiesSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("5. Local Maintenance & Art Extraction (Gitignored Mods/Assetpacks)", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Prune Unused Lua Scripts", GUILayout.Height(24)))
                RunPruneScripts();
            if (GUILayout.Button("Check Label Collisions", GUILayout.Height(24)))
                RunCheckCollisions();
            if (GUILayout.Button("Extract All Catalog OCG Art -> _DuelArt", GUILayout.Height(24)))
                RunExtractAllOcgArt();
            if (GUILayout.Button("Extract ERAOCG Art -> _EraOCGArt", GUILayout.Height(24)))
                RunExtractEraOcgArt();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        string ExtractCompactIds()
        {
            return string.Join(",", (idListText ?? "")
                .Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => int.TryParse(s, out _))
                .Distinct());
        }

        Texture2D GetThumb(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            if (thumbCache.TryGetValue(path, out var existing)) return existing;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    thumbCache[path] = tex;
                    return tex;
                }
                DestroyImmediate(tex);
            }
            catch { }
            return null;
        }

        void AppendIdsToImportBox(IEnumerable<int> newIds)
        {
            var existing = new HashSet<int>();
            var ordered = new List<int>();
            foreach (var tok in (idListText ?? "").Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(tok.Trim(), out int v) && existing.Add(v))
                    ordered.Add(v);
            }
            foreach (int id in newIds)
            {
                if (existing.Add(id))
                    ordered.Add(id);
            }
            idListText = string.Join("\n", ordered);
        }

        bool RunPython(string arguments, out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            if (!File.Exists(ScriptPath))
            {
                stderr = "Missing script: " + ScriptPath;
                return false;
            }
            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{ScriptPath}\" {arguments}",
                WorkingDirectory = ProjectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            try
            {
                using (var proc = Process.Start(psi))
                {
                    stdout = proc.StandardOutput.ReadToEnd();
                    stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    return proc.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return false;
            }
        }

        static string Quote(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        string BuildMdproArgs() => $"--mdpro4 {Quote(mdpro4Path)} --mdpro3 {Quote(mdpro3Path)}";

        void RunSearch()
        {
            statusMessage = "";
            string args = $"search --query {Quote(searchQuery)} {BuildMdproArgs()}";
            if (!RunPython(args, out string stdout, out string stderr))
            {
                statusMessage = "Search failed: " + stderr;
                statusType = MessageType.Error;
                return;
            }
            var root = JObject.Parse(stdout);
            searchResults.Clear();
            foreach (var r in root["results"] as JArray ?? new JArray())
            {
                searchResults.Add(new SearchItem
                {
                    id = (int)r["id"],
                    cn = (string)r["cn"] ?? "",
                    en = (string)r["en"] ?? "",
                    jp = (string)r["jp"] ?? "",
                    type = (string)r["type"] ?? "",
                    existingModule = (string)r["existingModule"] ?? "",
                    alternateArt = r["alternateArt"]?.ToObject<List<int>>() ?? new List<int>(),
                });
            }
            statusMessage = $"Search returned {searchResults.Count} base card(s).";
            statusType = MessageType.Info;
        }

        void RunInspect()
        {
            statusMessage = "";
            string compactIds = ExtractCompactIds();
            if (string.IsNullOrEmpty(compactIds))
            {
                inspectedCards.Clear();
                missingIds.Clear();
                collapsedNotices.Clear();
                suggestedTokens.Clear();
                setcodeEntries.Clear();
                statusMessage = "Enter at least one OCG card ID.";
                statusType = MessageType.Warning;
                return;
            }

            string args = $"inspect --ids {Quote(compactIds)} {BuildMdproArgs()} --eraocg {Quote(eraOcgPath)}";
            if (!RunPython(args, out string stdout, out string stderr))
            {
                statusMessage = "Lookup failed: " + stderr;
                statusType = MessageType.Error;
                return;
            }

            var root = JObject.Parse(stdout);
            inspectedCards.Clear();
            foreach (var c in root["cards"] as JArray ?? new JArray())
            {
                var tagsList = c["tags"]?.ToObject<List<string>>() ?? new List<string>();
                inspectedCards.Add(new InspectCard
                {
                    id = (int)c["id"],
                    cn = (string)c["cn"] ?? "",
                    cnDesc = (string)c["cnDesc"] ?? "",
                    en = (string)c["en"] ?? "",
                    enDesc = (string)c["enDesc"] ?? "",
                    jp = (string)c["jp"] ?? "",
                    type = (string)c["type"] ?? "",
                    race = (string)c["race"] ?? "",
                    attribute = (string)c["attribute"] ?? "",
                    level = (int)(c["level"] ?? 0),
                    atk = (int)(c["atk"] ?? 0),
                    def = (int)(c["def"] ?? 0),
                    eraocgId = (int)(c["eraocgId"] ?? 0),
                    eraGender = (string)c["eraGender"] ?? "",
                    artPath = (string)c["artPath"] ?? "",
                    existingModule = (string)c["existingModule"] ?? "",
                    setcodes = c["setcodes"]?.ToObject<List<string>>() ?? new List<string>(),
                    tags = tagsList,
                    archetypeOverride = (string)c["archetype"] ?? "",
                    tagsOverride = string.Join(", ", tagsList),
                    generatedCards = c["generatedCards"]?.ToObject<List<int>>() ?? new List<int>(),
                    alternateArt = c["alternateArt"]?.ToObject<List<int>>() ?? new List<int>(),
                    hasLua = (bool)(c["hasLua"] ?? false),
                    luaInSource = (bool)(c["luaInSource"] ?? false),
                    inCoreCardsJson = (bool)(c["inCoreCardsJson"] ?? false),
                    hasArt = (bool)(c["hasArt"] ?? false),
                });
            }

            missingIds.Clear();
            missingIds.AddRange(root["missingIds"]?.ToObject<List<int>>() ?? new List<int>());
            collapsedNotices.Clear();
            foreach (var ca in root["collapsedAltArts"] as JArray ?? new JArray())
                collapsedNotices.Add($"{(int)ca["altId"]} -> {(int)ca["baseId"]}");
            suggestedTokens.Clear();
            suggestedTokens.AddRange(root["suggestedTokens"]?.ToObject<List<int>>() ?? new List<int>());

            var manualEntries = setcodeEntries.Where(u => u.userAdded).ToList();
            setcodeEntries.Clear();
            foreach (var sc in root["setcodeInfos"] as JArray ?? new JArray())
            {
                setcodeEntries.Add(new SetcodeEntry
                {
                    hex = (string)sc["hex"] ?? "",
                    tag = (string)sc["tag"] ?? "",
                    zh = (string)sc["zh"] ?? "",
                    en = (string)sc["en"] ?? "",
                    mapped = (bool)(sc["mapped"] ?? false),
                    userAdded = false,
                });
            }
            foreach (var m in manualEntries)
            {
                if (!setcodeEntries.Any(e => string.Equals(e.hex, m.hex, StringComparison.OrdinalIgnoreCase)))
                    setcodeEntries.Add(m);
            }

            statusMessage = $"Loaded {inspectedCards.Count} card(s).";
            statusType = MessageType.Info;
        }

        void RunExport()
        {
            statusMessage = "";
            string compactIds = ExtractCompactIds();
            if (string.IsNullOrEmpty(compactIds))
            {
                statusMessage = "Enter at least one OCG card ID.";
                statusType = MessageType.Warning;
                return;
            }

            var scPayload = setcodeEntries
                .Where(u => !string.IsNullOrWhiteSpace(u.hex) && !string.IsNullOrWhiteSpace(u.tag))
                .Select(u => new { u.hex, u.tag, u.zh, u.en })
                .ToList();
            string scJson = scPayload.Count > 0 ? JsonConvert.SerializeObject(scPayload) : "";

            var ovDict = new Dictionary<string, object>();
            foreach (var c in inspectedCards)
            {
                var ovTags = (c.tagsOverride ?? "")
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.Trim())
                    .Where(t => !string.IsNullOrEmpty(t))
                    .ToList();
                bool tagsChanged = !ovTags.SequenceEqual(c.tags);
                bool archChanged = !string.IsNullOrWhiteSpace(c.archetypeOverride);
                if (tagsChanged || archChanged)
                    ovDict[c.id.ToString()] = new { archetype = c.archetypeOverride.Trim(), tags = ovTags };
            }
            string ovJson = ovDict.Count > 0 ? JsonConvert.SerializeObject(ovDict) : "";
            string existingMode = ExistingModeValues[Mathf.Clamp(existingModeIndex, 0, ExistingModeValues.Length - 1)];

            var sb = new StringBuilder();
            sb.Append($"export --module {Quote(targetModule.Trim())} --ids {Quote(compactIds)} --existing-mode {existingMode} {BuildMdproArgs()} --eraocg {Quote(eraOcgPath)}");
            if (!string.IsNullOrEmpty(scJson))
                sb.Append($" --setcodes-json {Quote(scJson)}");
            if (!string.IsNullOrEmpty(ovJson))
                sb.Append($" --card-overrides-json {Quote(ovJson)}");
            if (updateOfficialCount)
                sb.Append(" --update-counts");

            if (!RunPython(sb.ToString(), out string stdout, out string stderr))
            {
                statusMessage = "Export failed: " + stderr;
                statusType = MessageType.Error;
                return;
            }

            var res = JObject.Parse(stdout);
            var added = res["added"]?.ToObject<List<int>>() ?? new List<int>();
            var updated = res["updated"]?.ToObject<List<int>>() ?? new List<int>();
            var updatedInPlace = res["updatedInPlace"] as JArray ?? new JArray();
            var altMerged = res["altArtsMerged"] as JArray ?? new JArray();
            var moved = res["moved"] as JArray ?? new JArray();
            var skipped = res["skippedOtherModule"] as JArray ?? new JArray();
            var extractedScripts = res["extractedScripts"] as JArray ?? new JArray();
            var exportedArtIds = res["exportedArtIds"]?.ToObject<List<int>>() ?? new List<int>();
            var warnings = res["warnings"]?.ToObject<List<string>>() ?? new List<string>();
            var newCount = res["newOfficialCount"];

            var msg = new StringBuilder();
            msg.Append($"Exported to {res["module"]}.json: {added.Count} added, {updated.Count} updated");
            if (updatedInPlace.Count > 0) msg.Append($", {updatedInPlace.Count} updated in original module");
            if (altMerged.Count > 0) msg.Append($", {altMerged.Count} base card(s) received new alternateArt IDs");
            if (moved.Count > 0) msg.Append($", {moved.Count} moved");
            if (skipped.Count > 0) msg.Append($", {skipped.Count} skipped (other module)");
            if (extractedScripts.Count > 0) msg.Append($" | {extractedScripts.Count} Lua script(s) extracted");
            if (newCount != null && newCount.Type == JTokenType.Integer) msg.Append($" | officialCount = {(int)newCount}");

            if (extractArtOnExport && exportedArtIds.Count > 0)
            {
                string artSummary = ExtractOcgArtForIds(exportedArtIds, includeFrames: false);
                if (!string.IsNullOrEmpty(artSummary))
                    msg.Append($"\n{artSummary}");
            }

            if (warnings.Count > 0) msg.Append("\nWarnings:\n- " + string.Join("\n- ", warnings));

            statusMessage = msg.ToString();
            statusType = warnings.Count > 0 ? MessageType.Warning : MessageType.Info;
            RefreshModuleList();
            AssetDatabase.Refresh();
            if (inspectedCards.Count > 0) RunInspect();
        }

        string ExtractOcgArtForIds(IReadOnlyCollection<int> ids, bool includeFrames)
        {
            if (ids == null || ids.Count == 0) return "";
            string assetPacksRoot = Path.Combine(ProjectRoot, "Mods", "Assetpacks");
            Directory.CreateDirectory(assetPacksRoot);

            int md4Count = 0, md3Count = 0, mdCount = 0, frameCount = 0, skippedCount = 0;
            var notes = new List<string>();

            try
            {
                if (!string.IsNullOrWhiteSpace(mdpro4Path) && Directory.Exists(mdpro4Path))
                {
                    EditorUtility.DisplayProgressBar("Extract OCG Art", "Copying card art from MDPro4...", 0.2f);
                    var r = ArtImporter.ImportMdpro3(mdpro4Path, assetPacksRoot, ids);
                    if (r.Success)
                    {
                        md4Count = r.ImportedCount;
                        skippedCount = r.SkippedCount;
                    }
                }

                if (!string.IsNullOrWhiteSpace(mdpro3Path) && Directory.Exists(mdpro3Path))
                {
                    EditorUtility.DisplayProgressBar("Extract OCG Art", "Copying missing card art from MDPro3...", 0.45f);
                    var r = ArtImporter.ImportMdpro3(mdpro3Path, assetPacksRoot, ids);
                    if (r.Success)
                    {
                        md3Count = r.ImportedCount;
                        if (skippedCount == 0) skippedCount = r.SkippedCount;
                    }
                    if (includeFrames)
                    {
                        ArtImporter.ImportMdpro3BundledFrames(mdpro3Path, assetPacksRoot, out int fi, out _);
                        frameCount += fi;
                    }
                }

                if (!string.IsNullOrWhiteSpace(masterDuelPath) && Directory.Exists(masterDuelPath))
                {
                    string cidMapPath = Path.Combine(ProjectRoot, "Data", "OcgCards", "cid_map.json");
                    EditorUtility.DisplayProgressBar("Extract OCG Art", "Planning Master Duel bundle extraction...", 0.65f);
                    var plan = ArtImporter.PlanMasterDuelImport(masterDuelPath, assetPacksRoot, ids, cidMapPath);
                    if (plan.Success && plan.Items.Count > 0)
                    {
                        var session = ArtImporter.StartMasterDuelSession(plan);
                        while (!session.IsComplete)
                        {
                            float p = 0.65f + 0.35f * (session.Total > 0 ? (float)session.Done / session.Total : 1f);
                            EditorUtility.DisplayProgressBar("Extract OCG Art", $"Extracting Master Duel art ({session.Done}/{session.Total})...", p);
                            session.Step(8);
                        }
                        mdCount = session.ImportedCount;
                    }
                    else if (!plan.Success && !string.IsNullOrEmpty(plan.Error))
                    {
                        notes.Add("Master Duel: " + plan.Error);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            int totalImported = md4Count + md3Count + mdCount + frameCount;
            var parts = new List<string>();
            if (md4Count > 0) parts.Add($"MDPro4: {md4Count}");
            if (md3Count > 0) parts.Add($"MDPro3: {md3Count}");
            if (mdCount > 0) parts.Add($"Master Duel: {mdCount}");
            if (frameCount > 0) parts.Add($"Frames: {frameCount}");

            string detail = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
            string noteStr = notes.Count > 0 ? " [" + string.Join("; ", notes) + "]" : "";
            return $"Local Art -> Mods/Assetpacks/_DuelArt: +{totalImported} imported{detail}, {skippedCount} already present.{noteStr}";
        }

        List<int> CollectAllCatalogOcgIds()
        {
            var ids = new SortedSet<int>();
            string[] roots =
            {
                Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards"),
                Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Cards")
            };
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string file in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), "Localization", StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        var j = JObject.Parse(File.ReadAllText(file));
                        var mods = j["Cards"]?["modules"] as JObject;
                        if (mods == null) continue;
                        foreach (var prop in mods.Properties())
                        {
                            var data = prop.Value?["data"] as JArray;
                            if (data == null) continue;
                            foreach (var card in data)
                            {
                                int id = (int)(card["id"] ?? 0);
                                int ocgId = (int)(card["ocgId"] ?? 0);
                                int eraId = (int)(card["eraocgId"] ?? 0);
                                if (ocgId > 0) ids.Add(ocgId);
                                if (id > 0 && eraId == 0) ids.Add(id);
                                if (card["alternateArt"] is JArray alts)
                                {
                                    foreach (var a in alts)
                                        if ((int)a > 0) ids.Add((int)a);
                                }
                                if (card["generatedCards"] is JArray gens)
                                {
                                    foreach (var g in gens)
                                        if ((int)g > 0) ids.Add((int)g);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            return ids.ToList();
        }

        void RunPruneScripts()
        {
            if (!RunPython("prune-scripts --dry-run", out string previewOut, out string previewErr))
            {
                statusMessage = "Prune preview failed: " + previewErr;
                statusType = MessageType.Error;
                return;
            }
            var preview = JObject.Parse(previewOut);
            int total = (int)(preview["totalScripts"] ?? 0);
            int kept = (int)(preview["keptScripts"] ?? 0);
            int removed = (int)(preview["removedCount"] ?? 0);
            int core = (int)(preview["keptCoreFiles"] ?? 0);
            if (removed == 0)
            {
                statusMessage = $"Mods/OcgScripts/OcgScripts is already pruned ({kept} card scripts + {core} core files).";
                statusType = MessageType.Info;
                return;
            }

            bool ok = EditorUtility.DisplayDialog(
                "Prune Unused OCG Lua Scripts",
                $"Remove {removed} unused c<id>.lua files from Mods/OcgScripts/OcgScripts?\n\n" +
                $"Keeping {kept} needed card scripts (catalog + tests + references) and {core} core files out of {total} total.",
                "Prune",
                "Cancel");
            if (!ok) return;

            if (!RunPython("prune-scripts", out string runOut, out string runErr))
            {
                statusMessage = "Prune failed: " + runErr;
                statusType = MessageType.Error;
                return;
            }
            var res = JObject.Parse(runOut);
            statusMessage = $"Pruned {(int)(res["removedCount"] ?? 0)} unused Lua scripts; kept {(int)(res["keptScripts"] ?? 0)} card scripts + {(int)(res["keptCoreFiles"] ?? 0)} core files.";
            statusType = MessageType.Info;
            AssetDatabase.Refresh();
        }

        void RunCheckCollisions()
        {
            if (!RunPython("check-collisions", out string stdout, out string stderr))
            {
                statusMessage = "Collision check failed: " + stderr;
                statusType = MessageType.Error;
                return;
            }
            var root = JObject.Parse(stdout);
            var zhCols = root["zhCollisions"] as JArray ?? new JArray();
            var enCols = root["enCollisions"] as JArray ?? new JArray();
            var spaced = root["spacedKeys"] as JArray ?? new JArray();

            var sb = new StringBuilder();
            sb.AppendLine($"zh-cn collisions: {zhCols.Count} | en-us collisions: {enCols.Count} | spaced deck_value keys: {spaced.Count}");
            if (zhCols.Count > 0)
            {
                sb.AppendLine("\n[zh-cn duplicate labels]");
                foreach (var item in zhCols)
                {
                    var keys = item["keys"]?.ToObject<List<string>>() ?? new List<string>();
                    sb.AppendLine($"- '{item["label"]}': {string.Join(", ", keys)}");
                }
            }
            if (enCols.Count > 0)
            {
                sb.AppendLine("\n[en-us duplicate labels]");
                foreach (var item in enCols)
                {
                    var keys = item["keys"]?.ToObject<List<string>>() ?? new List<string>();
                    sb.AppendLine($"- '{item["label"]}': {string.Join(", ", keys)}");
                }
            }
            if (spaced.Count > 0)
            {
                sb.AppendLine("\n[Spaced deck_value_* keys]");
                foreach (var item in spaced)
                    sb.AppendLine($"- {item["key"]} (zh: '{item["zh"]}', en: '{item["en"]}')");
            }

            string report = sb.ToString().Trim();
            UnityEngine.Debug.Log("[OCG Importer] Label Collision Check\n" + report);
            bool anyIssue = zhCols.Count > 0 || enCols.Count > 0 || spaced.Count > 0;
            statusMessage = $"Label check: {zhCols.Count} zh-cn collision(s), {enCols.Count} en-us collision(s), {spaced.Count} spaced key(s). Full report logged to Console.";
            statusType = anyIssue ? MessageType.Warning : MessageType.Info;
            EditorUtility.DisplayDialog("Deck Builder Label Collision Check", report, "OK");
        }

        void RunExtractAllOcgArt()
        {
            var ids = CollectAllCatalogOcgIds();
            if (ids.Count == 0)
            {
                statusMessage = "No OCG catalog card IDs found.";
                statusType = MessageType.Warning;
                return;
            }
            statusMessage = ExtractOcgArtForIds(ids, includeFrames: true);
            statusType = MessageType.Info;
        }

        void RunExtractEraOcgArt()
        {
            if (string.IsNullOrWhiteSpace(eraOcgPath) || !Directory.Exists(eraOcgPath))
            {
                statusMessage = "Set a valid eraOCG2 Folder in Source Paths first.";
                statusType = MessageType.Warning;
                return;
            }
            string assetPacksRoot = Path.Combine(ProjectRoot, "Mods", "Assetpacks");
            string rulesPath = Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "About", "EraOCGArtRules.json");
            Directory.CreateDirectory(assetPacksRoot);
            try
            {
                EditorUtility.DisplayProgressBar("Extract ERAOCG Art", $"Importing ERAOCG art from {eraOcgPath}...", 0.3f);
                var res = ArtImporter.ImportEraOcg(eraOcgPath, assetPacksRoot, rulesPath, (done, total) =>
                {
                    if (total > 0)
                        EditorUtility.DisplayProgressBar("Extract ERAOCG Art", $"Copying ERAOCG art ({done}/{total})...", (float)done / total);
                });
                if (res.Success)
                {
                    statusMessage = $"Local Art -> Mods/Assetpacks/_EraOCGArt: +{res.ImportedCount} imported, {res.SkippedCount} skipped ({res.TotalFilesInDestination} total).";
                    statusType = MessageType.Info;
                }
                else
                {
                    statusMessage = "ERAOCG art extraction failed: " + res.Error;
                    statusType = MessageType.Error;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
