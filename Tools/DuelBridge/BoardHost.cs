using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using MistEra.Duels;

internal sealed partial class Program
{
    private static readonly string Bridge = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../.."));
    private static readonly string Scripts = Path.GetFullPath(Path.Combine(Bridge, "../../Assets/Scripts"));
    private static Dictionary<string,string> Presets() =>
        Directory.GetFiles(Path.Combine(Bridge, "Presets"), "*.json")
            .OrderBy(p => Path.GetFileName(p) == "ghost.json" ? 0 : 1).ThenBy(p => p, StringComparer.Ordinal)
            .ToDictionary(Path.GetFileNameWithoutExtension);

    private static Scenario Load(string id) => Presets().TryGetValue(id, out var path)
        ? Scenario.Load(path, Scripts) : throw new ArgumentException("Unknown preset.");

    private static int BoardMain(string[] args)
    {
        if (args[0] == "check") return CheckBoard();
        if (args[0] == "report")
        {
            Console.WriteLine(JsonSerializer.Serialize(Search(Load(args.Length > 1 ? args[1] : "ghost"))));
            return 0;
        }
        int port = args.Length > 1 ? int.Parse(args[1]) : 5187;
        archiveBrowser = true;
        if (args.Length == 3 && args[2] == "--test")
            browserTestRoot = Path.Combine(Bridge,"obj","browser-checks");
        string url = $"http://127.0.0.1:{port}/";
        using var server = new HttpListener();
        server.Prefixes.Add(url);
        server.Start();
        Console.WriteLine($"Duel board at {url}  (Ctrl+C to stop)");
        // Live commands remain serialized. A single detached debug search can
        // run alongside them and has no access to the live session registry.
        var debug = System.Threading.Tasks.Task.CompletedTask;
        while (true)
        {
            var context = server.GetContext();
            if (context.Request.HttpMethod == "POST" && context.Request.Url.AbsolutePath == "/api/live/calculate")
            {
                if (!debug.IsCompleted) Serve(context,true);
                else debug = System.Threading.Tasks.Task.Run(() => Serve(context));
            }
            else Serve(context);
        }

        void Serve(HttpListenerContext context, bool busy = false)
        {
            using var response = context.Response;
            var request = context.Request;
            try
            {
                response.Headers["Cache-Control"] = "no-store";
                response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'";
                if (request.HttpMethod is not ("GET" or "POST") || request.UserHostName != $"127.0.0.1:{port}" ||
                    request.Headers["Sec-Fetch-Site"] is "cross-site" or "same-site")
                {
                    response.StatusCode = 403;
                    return;
                }
                string route = request.Url.AbsolutePath;
                byte[] bytes;
                try
                {
                    if (busy)
                    {
                        response.StatusCode = 409;
                        response.ContentType = "application/json";
                        bytes = JsonSerializer.SerializeToUtf8Bytes(new {error = "Another calculation is running. Try again shortly."});
                    }
                    else if (request.HttpMethod == "POST")
                    {
                        response.ContentType = "application/json";
                        bytes = JsonSerializer.SerializeToUtf8Bytes(MirrorRequest(request, route));
                    }
                    else if (route == "/api/catalog")
                    {
                        response.ContentType = "application/json";
                        bytes = JsonSerializer.SerializeToUtf8Bytes(MirrorCatalog());
                    }
                    else if (route.StartsWith("/art/", StringComparison.Ordinal) && ArtPath(route) is string art)
                    {
                        response.ContentType = "image/jpeg";
                        response.Headers["Cache-Control"] = "private, max-age=3600";
                        bytes = File.ReadAllBytes(art);
                    }
                    else if (route is "/" or "/index.html" or "/style.css" or "/app.js" or "/editor.css" or "/editor.js" or "/play.js" or "/live.js" or "/live.css" or "/log.js" or "/log.css")
                    {
                        response.ContentType = route switch {
                            "/style.css" or "/editor.css" or "/live.css" or "/log.css" => "text/css", "/app.js" or "/editor.js" or "/play.js" or "/live.js" or "/log.js" => "text/javascript", _ => "text/html" };
                        bytes = File.ReadAllBytes(Path.Combine(Bridge, "Board", route == "/" ? "index.html" : route.Substring(1)));
                    }
                    else if (route is "/api/presets" or "/api/load" or "/api/search" or "/api/replan")
                    {
                        response.ContentType = "application/json";
                        var q = request.QueryString;
                        bytes = JsonSerializer.SerializeToUtf8Bytes(route == "/api/replan"
                            ? Replan(q["token"], int.Parse(q["line"]), int.Parse(q["step"]))
                            : Api(route, q["id"], q["revision"]));
                    }
                    else { response.StatusCode = 404; return; }
                }
                catch (Exception e)
                {
                    response.StatusCode = 400;
                    response.ContentType = "application/json";
                    bytes = JsonSerializer.SerializeToUtf8Bytes(new { error = e.Message });
                }
                response.ContentEncoding = Encoding.UTF8;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes);
            }
            catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException)
            {
                Console.Error.WriteLine(e.Message);
            }
        }
    }

    private static string PresetName(string path)
    {
        try
        {
            using var preset = JsonDocument.Parse(File.ReadAllText(path));
            if (preset.RootElement.ValueKind == JsonValueKind.Object &&
                preset.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                return name.GetString();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(path) + " (invalid)";
    }

    private static object Api(string route, string id, string requested)
    {
        if (route == "/api/presets")
            return Presets().Select(pair => new { id = pair.Key, name = PresetName(pair.Value) }).ToArray();
        var s = Load(id);
        if (requested != null && requested != s.Revision)
            throw new InvalidOperationException("Preset changed. Reload the page to use the updated position.");
        return route == "/api/search" ? Search(s, true) : Position(s);
    }

    private static object Position(Scenario s) =>
        new { name = s.Name, description = s.Description, deck = s.Deck, seed = s.Seed, revision = s.Revision,
            targets = s.Targets, state = Snapshot(s.State, s.Unseen) };

    // The loop serves one request at a time. Only server-owned, verified prefixes
    // can be resolved. The browser cannot submit arbitrary private state.
    private static readonly Queue<(string token, Scenario scenario, MistEra.Duels.DeckAnalysis.ComboLine[] lines)> history = new();

    private static string Remember(Scenario scenario, MistEra.Duels.DeckAnalysis.ComboLine[] lines)
    {
        if (history.Count >= 8) history.Dequeue();
        string token = Guid.NewGuid().ToString("N");
        history.Enqueue((token, scenario, lines));
        return token;
    }

    private static object Replan(string token, int line, int step)
    {
        var match = history.FirstOrDefault(h => h.token == token);
        if (match.lines == null || (uint)line >= match.lines.Length)
            throw new ArgumentException("Line expired or unavailable. Reload the preset and search again.");
        var next = Resolve(match.scenario, match.lines[line], step);
        return new { scenario = Position(next), result = Search(next, true) };
    }
}
