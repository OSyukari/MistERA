using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new GeneratorWindow());
    }
}

/// <summary>The app's own inputs, kept between runs in %LocalAppData%/MistEra/ImageGenerator/settings.json. The templates
/// are the JSON files of the templates folder beside the exe (one per template); workflows and stage defaults start from
/// defaults.json; each work folder's choices live in its own _image_generator.json.</summary>
sealed class Settings
{
    /// <summary>settings.json written before this version still holds the templates; the first run moves them into files.</summary>
    const int TemplateFiles = 8;
    public static readonly string DataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MistEra", "ImageGenerator");
    /// <summary>The tool's templates folder: each *.json file in it is the template of its file name.</summary>
    public static readonly string TemplatesDirectory = Path.Combine(AppContext.BaseDirectory, "templates");
    static string FilePath => Path.Combine(DataDirectory, "settings.json");

    /// <summary>Mods root (Mods/Assetpacks, Mods/&lt;mod&gt;/Assetpacks): its work folders are the folders of the window.</summary>
    public string root { get; set; } = "";
    public int version { get; set; }
    /// <summary>Python 3.13+ with its standard library only; it runs generator.py.</summary>
    public string python { get; set; } = "python";
    public string endpoint { get; set; } = "http://127.0.0.1:8188";
    /// <summary>The definitions loaded from disk, updated after each successful template write.</summary>
    public JsonObject templates { get; set; } = new();
    /// <summary>The imported workflows ({ name: { file, source, stage, family, output?, sceneLoraNode?, characterLoraNode?, inputs? } })
    /// and the default workflow of each stage ({ pose, quick, full }).</summary>
    public JsonObject workflows { get; set; } = new();
    public JsonObject stages { get; set; } = new();
    public JsonObject actionDefaults { get; set; } = new();

    public static Settings Load()
    {
        Settings settings = null;
        try
        {
            if (File.Exists(FilePath)) settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath, Encoding.UTF8));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException) { }
        settings ??= new Settings();
        settings.workflows ??= new();
        settings.stages ??= new();
        if (settings.version < TemplateFiles)
        {
            // the templates of an older settings.json: brought up to date from the shipped files, then moved into the folder
            settings.templates ??= new();
            var installed = settings.ReadTemplates();
            settings.UpgradeTemplates(installed);
            settings.version = TemplateFiles;
            foreach (var (id, definition) in installed)
                settings.templates[id] ??= definition.DeepClone();
            var upgraded = settings.templates;
            settings.templates = installed;
            settings.SaveTemplates(upgraded);
            settings.Save();
        }
        else settings.templates = settings.ReadTemplates();
        if (string.IsNullOrWhiteSpace(settings.root)) settings.root = FindAbove("Mods") ?? "";
        return settings;
    }

    /// <summary>The templates of a settings.json written before version 8: it keeps its own, and gains the ones later
    /// versions ship, from the template files beside the exe (those keep their slot indices, which saved images use).</summary>
    void UpgradeTemplates(JsonObject shipped)
    {
        if (version >= 7 && templates.Count != 0 && workflows.Count != 0 && stages.Count != 0) return;
        var defaults = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "defaults.json"), Encoding.UTF8)).AsObject();
        if (templates.Count == 0) templates = (JsonObject)shipped.DeepClone();
        else if (version < 3)
        {
            const string basePortraits = "Emotion portraits";
            const string extendedPortraits = "Extended emotion portraits";
            templates[basePortraits] ??= shipped[basePortraits].DeepClone();
            templates[extendedPortraits] ??= shipped[extendedPortraits].DeepClone();
            if (templates[basePortraits] is JsonObject portraits && portraits["slots"] is JsonArray slots)
            {
                // Existing entries and previews use slot indices, so keep the original slots in place.
                foreach (var slot in shipped[basePortraits]["slots"].AsArray())
                {
                    string name = (string)slot["name"];
                    if (!slots.Any(existing => existing is JsonObject item && (string)item["name"] == name))
                        slots.Add(slot.DeepClone());
                }
            }
        }
        if (version < 4)
            templates["Human sex scene"] ??= shipped["Human sex scene"].DeepClone();
        if (version < 5)
        {
            templates["Human multi-actor scene"] ??= shipped["Human multi-actor scene"].DeepClone();
            // Keep slot indices stable for existing images and previews.
            if (templates["Human sex scene"] is JsonObject humanScenes && humanScenes["slots"] is JsonArray slots)
                foreach (var slot in slots)
                    if (slot is JsonObject scene && scene["group"] is JsonValue group && group.TryGetValue<bool>(out bool grouped) && grouped)
                        scene["retired"] = true;
        }
        if (version < 7)
        {
            const string povType = "SDStudio POV scenes";
            const string legacyType = "SDStudio POV non-penetrative";
            const int originalPovSlotCount = 56;
            var combined = shipped[povType].AsObject();
            var legacy = templates[legacyType] as JsonObject;
            if (legacy == null)
            {
                legacy = (JsonObject)combined.DeepClone();
                legacy["slots"] = new JsonArray(combined["slots"].AsArray().Skip(originalPovSlotCount).Select(slot => slot.DeepClone()).ToArray());
                templates[legacyType] = legacy;
            }
            // Existing copies keep their old slot indices, including previews and image entries.
            legacy["hidden"] = true;
            templates[povType] ??= combined.DeepClone();
            if (templates[povType] is JsonObject pov && pov["slots"] is JsonArray povSlots && legacy["slots"] is JsonArray legacySlots)
            {
                var names = povSlots.OfType<JsonObject>().Select(slot => (string)slot["displayName"] ?? (string)slot["name"]).ToHashSet();
                foreach (var slot in legacySlots.OfType<JsonObject>())
                    if (names.Add((string)slot["displayName"] ?? (string)slot["name"]))
                        povSlots.Add(slot.DeepClone());
            }
        }
        // settings from before the stage workflows (one profile per template, with previewInputs) take the default
        // pose / quick / full workflows; the templates lose their single workflow
        if (stages.Count == 0)
        {
            workflows = (JsonObject)defaults["workflows"].DeepClone();
            stages = (JsonObject)defaults["stages"].DeepClone();
            foreach (var template in templates)
                if (template.Value is JsonObject entry) entry.Remove("workflow");
        }
        if (workflows.Count == 0) workflows = (JsonObject)defaults["workflows"].DeepClone();
    }

    // Preserve the original text, including formatting, to detect edits made outside the app.
    readonly Dictionary<string, string> templateSources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every *.json file of the templates folder (its subfolders are not templates), keyed by its file name: any JSON
    /// file added to the folder is a template at the next launch. A file that is not a JSON object is an error, not a template.</summary>
    JsonObject ReadTemplates()
    {
        var templates = new JsonObject();
        if (!Directory.Exists(TemplatesDirectory)) return templates;
        foreach (var file in Directory.EnumerateFiles(TemplatesDirectory, "*.json"))
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            if (JsonNode.Parse(text) is not JsonObject template)
                throw new InvalidDataException($"{Path.GetFileName(file)}: a template file must hold a JSON object.");
            templates[Path.GetFileNameWithoutExtension(file)] = template;
            templateSources.Add(file, text);
        }
        return templates;
    }

    void CheckSource(string file)
    {
        bool loaded = templateSources.TryGetValue(file, out var source);
        if (loaded != File.Exists(file) || (loaded && File.ReadAllText(file, Encoding.UTF8) != source))
            throw new IOException($"{Path.GetFileName(file)} changed on disk. Save a copy with Save As or restart to load the external changes.");
    }

    public void SaveTemplate(string id, JsonObject definition)
    {
        string file = TemplateFile(id);
        if (templateSources.ContainsKey(file) && !templates.ContainsKey(id))
            throw new InvalidOperationException($"Template {id}: its name differs from another template's only in case.");
        Directory.CreateDirectory(TemplatesDirectory);
        string text = TemplateText(definition);
        var temp = Path.Combine(TemplatesDirectory, Guid.NewGuid() + ".tmp");
        try
        {
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            CheckSource(file);
            if (templateSources.ContainsKey(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
        finally { File.Delete(temp); }
        templateSources[file] = text;
        templates[id] = definition.DeepClone();
    }

    /// <summary>The advanced JSON editor can add, change and remove definitions in one operation.
    /// Check for conflicts before starting, and leave untouched definitions alone.</summary>
    public void SaveTemplates(JsonObject updated)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<(string Id, JsonObject Definition)>();
        foreach (var (id, template) in updated)
        {
            if (template is not JsonObject definition) throw new InvalidOperationException($"Template {id}: expected an object.");
            string file = TemplateFile(id);
            if (!files.Add(file) || (templateSources.ContainsKey(file) && !templates.ContainsKey(id)))
                throw new InvalidOperationException($"Template {id}: its name differs from another template's only in case.");
            if (JsonNode.DeepEquals(templates[id], definition)) continue;
            CheckSource(file);
            changes.Add((id, definition));
        }
        var removed = templateSources.Keys.Where(file => !files.Contains(file)).ToArray();
        foreach (var file in removed) CheckSource(file);
        foreach (var (id, definition) in changes) SaveTemplate(id, definition);
        foreach (var file in removed)
        {
            CheckSource(file);
            File.Delete(file);
            templateSources.Remove(file);
            templates.Remove(Path.GetFileNameWithoutExtension(file));
        }
    }

    /// <summary>The template's file: its id is the file name, so an id must be a sound file name.</summary>
    static string TemplateFile(string id)
    {
        bool sound = !string.IsNullOrWhiteSpace(id) && id.Trim() == id && id is not ("." or "..") && !id.EndsWith('.')
            && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        if (!sound) throw new InvalidOperationException($"Template \"{id}\" is not a usable file name: no path separators, colons or trailing dots.");
        return Path.Combine(TemplatesDirectory, id + ".json");
    }

    static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A template file, laid out like the old defaults.json: a property per line, and each member of an array on
    /// its own line unless it is itself an array (a slot is one line, a POV slot's prompt groups are one line each).</summary>
    public static string TemplateText(JsonNode template) => Lines(template, 0) + "\n";

    static string Lines(JsonNode node, int depth)
    {
        string pad = new(' ', depth * 2);
        if (node is JsonObject Object)
            return Object.Count == 0 ? "{}" : "{\n" + string.Join(",\n", Object.Select(p =>
                $"{pad}  {JsonSerializer.Serialize(p.Key, Plain)}: {(p.Value is JsonArray ? Lines(p.Value, depth + 1) : Flat(p.Value))}")) + $"\n{pad}}}";
        if (node is JsonArray array)
            return array.Count == 0 ? "[]" : "[\n" + string.Join(",\n", array.Select(item =>
                $"{pad}  {(item is JsonArray ? Lines(item, depth + 1) : Flat(item))}")) + $"\n{pad}]";
        return Flat(node);
    }

    static string Flat(JsonNode node)
    {
        if (node is JsonObject Object) return "{" + string.Join(", ", Object.Select(p => $"{JsonSerializer.Serialize(p.Key, Plain)}: {Flat(p.Value)}")) + "}";
        if (node is JsonArray array) return "[" + string.Join(", ", array.Select(Flat)) + "]";
        return node?.ToJsonString(Plain) ?? "null";
    }

    /// <summary>Save application settings independently of the template files.</summary>
    public void Save()
    {
        Directory.CreateDirectory(DataDirectory);
        var temp = Path.Combine(DataDirectory, Guid.NewGuid() + ".tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new { root, python, version, endpoint, workflows, stages, actionDefaults },
                new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(temp, FilePath, true);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>A game folder (Mods) beside or above the exe: Tools/ImageGenerator sits in the game folder.</summary>
    static string FindAbove(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }
}

/// <summary>
/// The whole window is one WebView2: ui/app.html (embedded) holds the Mods folder tree, the actions on the ticked folders and
/// the configuration of the focused folder. Native work goes through chrome.webview messages (OnMessage); the folder images
/// load from the root through the folder host and LoRA previews from ComfyUI through the comfy host (both WebResourceRequested).
/// The Python worker (generator.py) does the scanning, prompt building and rendering.
/// </summary>
sealed class GeneratorWindow : Form
{
    const string AppHost = "generator.mistera.invalid";
    const string AppUrl = "https://" + AppHost + "/app.html";
    const string FolderHost = "folder.mistera.invalid";
    const string ComfyHost = "comfy.mistera.invalid";
    const string PreviewHost = "preview.mistera.invalid";

    readonly WebView2 view = new() { Dock = DockStyle.Fill };
    readonly Settings settings = Settings.Load();
    readonly CancellationTokenSource closing = new();
    // one generator.py call at a time: a save, scan or render asked for while another runs waits for it
    readonly SemaphoreSlim workerGate = new(1, 1);
    Process worker;
    bool canceled;
    bool templateDirty;
    public GeneratorWindow()
    {
        Text = "Mist Era Image Generator";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 560);
        ClientSize = new Size(1500, 900);
        Controls.Add(view);
        Load += async (_, _) => await InitializeViewAsync();
        FormClosing += (_, e) =>
        {
            if (templateDirty && MessageBox.Show(this, "Discard unsaved template changes and close the generator?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            closing.Cancel();
            try { if (worker != null && !worker.HasExited) worker.Kill(true); } catch (InvalidOperationException) { }
        };
    }

    async Task InitializeViewAsync()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.DataDirectory, "WebView2"));
            await view.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "This app needs the Microsoft Edge WebView2 Runtime. Install the Evergreen Runtime from " +
                "https://developer.microsoft.com/microsoft-edge/webview2/ and start the app again.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); Close(); return; }

        var core = view.CoreWebView2;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        foreach (var host in new[] { AppHost, FolderHost, ComfyHost, PreviewHost })
            core.AddWebResourceRequestedFilter("https://" + host + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        static string Resource(string name)
        {
            using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name), Encoding.UTF8);
            return reader.ReadToEnd();
        }
        var page = Encoding.UTF8.GetBytes(Resource("app.html").Replace("/* prompt editors */",
            Resource("scene_editor.js") + "\n" + Resource("prompt_editor.js") + "\n" +
            Resource("template_fields.js") + "\n" + Resource("template_editor.js")));
        core.WebResourceRequested += async (_, e) =>
        {
            var uri = new Uri(e.Request.Uri);
            if (uri.Host == FolderHost) { e.Response = RootFile(core, uri); return; }
            if (uri.Host == PreviewHost) { e.Response = PreviewFile(core, uri); return; }
            if (uri.Host == ComfyHost)
            {
                var deferral = e.GetDeferral();
                try { e.Response = await ComfyResourceAsync(core, uri); }
                finally { deferral.Complete(); }
                return;
            }
            if (!e.Request.Uri.StartsWith(AppUrl, StringComparison.Ordinal)) return;
            e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(page, writable: false), 200, "OK",
                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        // only the app page may show; the folder host serves the images of the work folders, the comfy host ComfyUI's files
        core.NavigationStarting += (_, e) => e.Cancel = templateDirty || !e.Uri.StartsWith(AppUrl, StringComparison.Ordinal);
        core.FrameNavigationStarting += (_, e) => e.Cancel = e.Uri != "about:blank";
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += async (_, e) =>
        {
            if (e.Source.StartsWith(AppUrl, StringComparison.Ordinal)) await OnMessageAsync(JsonNode.Parse(e.WebMessageAsJson).AsObject());
        };
        core.Navigate(AppUrl);
    }

    // ---------------------------------------------------------------- page messages

    async Task OnMessageAsync(JsonObject message)
    {
        var reply = new JsonObject { ["id"] = message["id"]?.DeepClone() };
        try
        {
            switch ((string)message["cmd"])
            {
                case "ready": Post(new { type = "settings", settings }); break;
                case "comfy": reply["value"] = await ComfyJsonAsync((string)message["path"]); break;
                case "settings": ApplySettings(message["settings"]?.AsObject()); break;
                case "templateDirty": templateDirty = (bool)message["dirty"]; return;
                case "saveTemplate":
                {
                    string id = (string)message["templateId"];
                    if (message.TryGetPropertyValue("original", out var original) && !JsonNode.DeepEquals(original, settings.templates[id]))
                        throw new InvalidOperationException("This template changed while you were editing. Use Save As or reopen the template.");
                    settings.SaveTemplate(id, TemplateDefinition(message["definition"]));
                    Post(new { type = "settings", settings });
                    reply["value"] = true;
                    break;
                }
                case "importTemplate":
                {
                    using var picker = new OpenFileDialog
                    {
                        Title = "Import a template", Filter = "Template (*.json)|*.json",
                        InitialDirectory = Settings.TemplatesDirectory, RestoreDirectory = true, AddToRecent = false
                    };
                    if (picker.ShowDialog(this) == DialogResult.OK)
                    {
                        var definition = TemplateDefinition(JsonNode.Parse(File.ReadAllText(picker.FileName, Encoding.UTF8)));
                        reply["value"] = new JsonObject
                        {
                            ["name"] = Path.GetFileNameWithoutExtension(picker.FileName), ["definition"] = definition
                        };
                    }
                    else reply["value"] = null;
                    break;
                }
                case "exportTemplate":
                    reply["value"] = ExportTemplate((string)message["name"], TemplateDefinition(message["definition"]));
                    break;
                case "browse": await BrowseAsync((string)message["field"]); break;
                // the folder picker of "Select folder": any existing folder, the page keeps it when it is under the root
                case "pickFolder":
                {
                    using var picker = new FolderBrowserDialog { SelectedPath = settings.root, ShowNewFolderButton = false };
                    reply["value"] = picker.ShowDialog(this) == DialogResult.OK ? picker.SelectedPath : null;
                    break;
                }
                // the workflow file to import (a ComfyUI API export)
                case "pickWorkflow":
                {
                    using var picker = new OpenFileDialog { Filter = "ComfyUI API workflow (*.json)|*.json|All files|*.*", Title = "Import a ComfyUI API workflow" };
                    reply["value"] = picker.ShowDialog(this) == DialogResult.OK ? picker.FileName : null;
                    break;
                }
                case "pickSDStudio":
                {
                    using var picker = new OpenFileDialog { Filter = "SDStudio presets (*.json)|*.json", Title = "Select SDStudio presets", Multiselect = true };
                    if (picker.ShowDialog(this) == DialogResult.OK) reply["value"] = JsonSerializer.SerializeToNode(picker.FileNames);
                    break;
                }
                case "openTool": OpenUnderTool((string)message["path"]); break;
                case "worker": reply["value"] = await WorkerAsync(message["request"].AsObject(), message["withImage"]?.GetValue<bool>() ?? false); break;
                case "cancel": CancelWorker(); break;
                case "open": OpenUnderRoot((string)message["path"], Directory.Exists); break;
                case "openFile": OpenUnderRoot((string)message["path"], File.Exists); break;
                case "classifier": LaunchClassifier((string)message["name"]); break;
                default: throw new InvalidOperationException("Unknown operation.");
            }
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested) { return; }
        catch (Exception ex) { reply["error"] = ex.Message; }
        Post(reply);
    }

    static JsonObject TemplateDefinition(JsonNode node)
    {
        if (node is not JsonObject definition || definition["slots"] is not JsonArray slots || slots.Any(slot => slot is not JsonObject))
            throw new InvalidDataException("Expected one template with a slots array containing slot objects.");
        return definition;
    }

    bool ExportTemplate(string name, JsonObject definition)
    {
        using var picker = new SaveFileDialog
        {
            Title = "Export template to a new file", Filter = "Template (*.json)|*.json", DefaultExt = "json",
            InitialDirectory = AppContext.BaseDirectory, RestoreDirectory = true, AddToRecent = false,
            FileName = string.Join("_", (name ?? "Template").Split(Path.GetInvalidFileNameChars())) + ".json",
            OverwritePrompt = false
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return false;
        string file = Path.GetFullPath(picker.FileName);
        if (string.Equals(Path.GetDirectoryName(file), Settings.TemplatesDirectory, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a location outside the live templates folder. Use Save As to add a template to the library.");
        if (File.Exists(file)) throw new IOException("Choose a new file name. Export keeps existing files intact.");
        var temp = Path.Combine(Path.GetDirectoryName(file), Guid.NewGuid() + ".tmp");
        try
        {
            File.WriteAllText(temp, Settings.TemplateText(definition), new UTF8Encoding(false));
            File.Move(temp, file);
        }
        finally { File.Delete(temp); }
        return true;
    }

    void ApplySettings(JsonObject values)
    {
        if (values == null) return;
        string Text(string name) => values[name] is JsonValue value && value.TryGetValue<string>(out string text) ? text.Trim() : null;
        if (values["templates"] is JsonObject templates) settings.SaveTemplates(templates);
        settings.root = Text("root") ?? settings.root;
        settings.python = Text("python") ?? settings.python;
        settings.endpoint = Text("endpoint") ?? settings.endpoint;
        if (values["workflows"] is JsonObject workflows) settings.workflows = (JsonObject)workflows.DeepClone();
        if (values["stages"] is JsonObject stages) settings.stages = (JsonObject)stages.DeepClone();
        if (values["actionDefaults"] is JsonObject defaults) settings.actionDefaults = (JsonObject)defaults.DeepClone();
        if (values.Any(pair => pair.Key != "templates")) settings.Save();
        Post(new { type = "settings", settings });
    }

    async Task BrowseAsync(string field)
    {
        string picked = null;
        if (field == "root")
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = settings.root, ShowNewFolderButton = false };
            if (dialog.ShowDialog(this) == DialogResult.OK) picked = dialog.SelectedPath;
        }
        else if (field == "python")
        {
            using var dialog = new OpenFileDialog { FileName = settings.python, Filter = "Python (python.exe)|python.exe|All files|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK) picked = dialog.FileName;
        }
        if (picked != null) ApplySettings(new JsonObject { [field] = picked });
    }

    /// <summary>A root-relative path ('/' separated) as a full path under the root; null when it leaves the root or does not exist.</summary>
    string UnderRoot(string relativePath, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(settings.root) || string.IsNullOrWhiteSpace(relativePath)) return null;
        string root = Path.GetFullPath(settings.root).TrimEnd('\\') + "\\";
        string path = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && exists(path) ? path : null;
    }

    void OpenUnderRoot(string relativePath, Func<string, bool> exists)
    {
        string path = UnderRoot(relativePath, exists);
        if (path != null) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>A file or folder of the tool folder (the workflows, the templates), in its default program.</summary>
    static void OpenUnderTool(string relativePath)
    {
        string root = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\') + "\\";
        string path = Path.GetFullPath(Path.Combine(root, (relativePath ?? "").Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
        if (relativePath is "workflows" or "templates") Directory.CreateDirectory(path);
        if (File.Exists(path) || Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp",
    };

    /// <summary>https://folder.mistera.invalid/&lt;root-relative path&gt;: an image of the root (the folder and slot images of the page).</summary>
    CoreWebView2WebResourceResponse RootFile(CoreWebView2 core, Uri uri) =>
        ImageResponse(core, UnderRoot(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')), File.Exists));

    /// <summary>https://preview.mistera.invalid/&lt;file&gt;: a slot's stored preview, in %LocalAppData%/MistEra/ImageGenerator/previews.</summary>
    CoreWebView2WebResourceResponse PreviewFile(CoreWebView2 core, Uri uri)
    {
        string name = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        string path = name.Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? Path.Combine(Settings.DataDirectory, "previews", name) : null;
        return ImageResponse(core, path != null && File.Exists(path) ? path : null);
    }

    CoreWebView2WebResourceResponse ImageResponse(CoreWebView2 core, string path)
    {
        if (path == null || !ImageTypes.TryGetValue(Path.GetExtension(path), out string type))
            return core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new MemoryStream();
            file.CopyTo(bytes);
            bytes.Position = 0;
            return core.Environment.CreateWebResourceResponse(bytes, 200, "OK", $"Content-Type: {type}\r\nCache-Control: no-store");
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
        }
    }

    // ---------------------------------------------------------------- ComfyUI (the LoRA list and its previews)

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };

    Uri ComfyUri(string pathAndQuery)
    {
        if (!Uri.TryCreate(settings.endpoint.TrimEnd('/') + pathAndQuery, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new InvalidOperationException("Set the ComfyUI URL under Settings.");
        return uri;
    }

    /// <summary>One JSON GET on ComfyUI: the "comfy" call of the page, eg. /models/loras or LoRA Manager's /api/lm/loras/list.</summary>
    async Task<JsonNode> ComfyJsonAsync(string pathAndQuery)
    {
        if (string.IsNullOrEmpty(pathAndQuery) || pathAndQuery[0] != '/') throw new InvalidOperationException("Invalid ComfyUI path.");
        using var response = await http.GetAsync(ComfyUri(pathAndQuery), closing.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"ComfyUI HTTP {(int)response.StatusCode} for {pathAndQuery}");
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(closing.Token));
    }

    /// <summary>https://comfy.mistera.invalid/&lt;path?query&gt;: the same GET on ComfyUI (LoRA preview images and videos).</summary>
    async Task<CoreWebView2WebResourceResponse> ComfyResourceAsync(CoreWebView2 core, Uri uri)
    {
        try
        {
            using var response = await http.GetAsync(ComfyUri(uri.PathAndQuery), closing.Token);
            if (!response.IsSuccessStatusCode) return core.Environment.CreateWebResourceResponse(null, (int)response.StatusCode, "Error", "");
            var bytes = new MemoryStream(await response.Content.ReadAsByteArrayAsync(closing.Token));
            string type = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            return core.Environment.CreateWebResourceResponse(bytes, 200, "OK", $"Content-Type: {type}\r\nCache-Control: max-age=3600");
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is InvalidOperationException)
        {
            return core.Environment.CreateWebResourceResponse(null, 502, "Bad Gateway", "");
        }
    }

    /// <summary>The classifier on this work folder: it takes the root and a root-relative work folder name.</summary>
    void LaunchClassifier(string name)
    {
        string exe = FindClassifier() ?? throw new FileNotFoundException("Tools/ImageClassifier/ImageClassifier.exe is missing.");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var arg in new[] { "--root", settings.root, "--folder", name }) start.ArgumentList.Add(arg);
        Process.Start(start)?.Dispose();
    }

    static string FindClassifier()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "Tools", "ImageClassifier", "ImageClassifier.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    // ---------------------------------------------------------------- the Python worker

    /// <summary>One generator.py call: the request as JSON on stdin, the answer as JSON on stdout. With withImage, a saved
    /// PNG comes back as a data URL. CancelWorker stops the call in progress; a render already queued in ComfyUI finishes there.</summary>
    async Task<JsonNode> WorkerAsync(JsonObject request, bool withImage)
    {
        var start = new ProcessStartInfo(settings.python)
        {
            WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-B", "-X", "utf8", Path.Combine(AppContext.BaseDirectory, "generator.py") }) start.ArgumentList.Add(arg);
        request["dataDir"] = Settings.DataDirectory;
        await workerGate.WaitAsync(closing.Token);
        canceled = false;
        try
        {
            using var process = worker = Process.Start(start);
            var output = process.StandardOutput.ReadToEndAsync(closing.Token);
            var errors = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(request.ToJsonString());
            process.StandardInput.Close();
            await process.WaitForExitAsync(closing.Token);
            string error = (await errors).Trim();
            if (process.ExitCode != 0)
                throw new InvalidOperationException(canceled ? "Canceled." : error.Length > 0 ? error : $"generator.py exited with code {process.ExitCode}.");
            var result = JsonNode.Parse(await output);
            if ((string)request["mode"] == "inspectSDStudio" && result is JsonObject import && import["routes"] is JsonObject routes && routes.Count > 0)
            {
                string root = Path.GetFullPath((string)request["config"]["root"], AppContext.BaseDirectory);
                string rulesPath = Path.Combine(root, "Assetpacks", "Image_Generation_Config.json");
                SDStudioClassifier.AddSuggestions(import, rulesPath);
            }
            if (withImage && result?["path"] != null)
                result["image"] = "data:image/png;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync((string)result["path"], closing.Token));
            return result;
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"Python could not be started ({settings.python}): {ex.Message} Set the Python executable under Settings.");
        }
        finally
        {
            worker = null;
            workerGate.Release();
        }
    }

    void CancelWorker()
    {
        canceled = true;
        try { if (worker != null && !worker.HasExited) worker.Kill(true); } catch (InvalidOperationException) { }
    }

    void Post(object message) => view.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message));
}
