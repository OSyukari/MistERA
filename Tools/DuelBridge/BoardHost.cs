extern alias player;
using Calculator = player::MistEra.Duels.PlayerCalculator;
using System.Threading;
using System.Threading.Tasks;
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

    private static string Root => Path.GetFullPath(Path.Combine(Bridge, "../.."));
    private static void CheckCalculator(string log) => Calculator.Check(Root, log).GetAwaiter().GetResult();
    private static readonly Lazy<object> OpeningCatalog = new(() => Calculator.Initialize(Root,
        Path.Combine(browserTestRoot ?? Path.Combine(Bridge, "obj"), "ComboKnowledge"), Descriptions.Value));

    private sealed class OpeningJob(Guid id, int deck, int[] hand, int goal, string preset, int turn, bool phased)
    {
        internal readonly Guid Id = id;
        internal readonly CancellationTokenSource Stop = new();
        internal volatile int Progress;
        private readonly long started = Environment.TickCount64;
        internal object Status() => new { id = Id, deck, hand, goal, preset, turn, phased, progress = Progress,
            elapsedMs = Environment.TickCount64 - started };
    }
    private static OpeningJob opening;
    private static Guid lastId;
    private static object lastResult;

    private static object OpeningProgress(string id)
    {
        lock (OpeningCatalog)
        {
            if (Guid.TryParse(id, out var requested) && requested == lastId && lastResult != null)
                return lastResult;
            return opening?.Status() ?? new { progress = 0 };
        }
    }
    private static async Task<object> OpeningRequest(HttpListenerRequest request, string route)
    {
        if (request.ContentType?.Split(';')[0].Trim() != "application/json" ||
            request.ContentLength64 is < 1 or > 1048576) throw new ArgumentException("Expected JSON up to 1 MiB.");
        using var input = JsonDocument.Parse(request.InputStream);
        var data = input.RootElement;
        var id = data.GetProperty("id").GetGuid();
        if (route == "/api/calculator/cancel")
        {
            lock (OpeningCatalog)
            {
                if (opening?.Id == id) opening.Stop.Cancel();
            }
            return new { };
        }
        _ = OpeningCatalog.Value;
        int deck = data.GetProperty("deck").GetInt32(), goal = data.GetProperty("goal").GetInt32();
        var hand = data.GetProperty("hand").Deserialize<int[]>();
        string preset = data.TryGetProperty("preset", out var option) ? option.GetString() : "standard";
        if (preset is not ("standard" or "disruption" or "efficiency" or "damage"))
            throw new ArgumentException("Unknown search preset.");
        int turn = data.TryGetProperty("turn", out var selectedTurn) ? selectedTurn.GetInt32()
            : preset is "efficiency" or "damage" ? 2 : 1;
        if (turn is not (1 or 2)) throw new ArgumentException("Select turn 1 or 2.");
        bool phased = data.TryGetProperty("phased", out var experiment) && experiment.GetBoolean();
        if (phased && preset is not ("damage" or "disruption"))
            throw new ArgumentException("Phased search requires Max Damage or Max Disruption.");
        var job = new OpeningJob(id, deck, hand, goal, preset, turn, phased);
        using var stop = job.Stop;
        lock (OpeningCatalog)
        {
            if (opening != null) return opening.Status();
            opening = job;
        }
        object result = null;
        try
        {
            // Retain just the response for reconnecting tabs, never the solver's state graph.
            result = JsonSerializer.SerializeToElement(await Calculator.Calculate(deck, hand, goal,
                stop.Token, value => job.Progress = value, preset, turn, phased));
            return result;
        }
        catch (OperationCanceledException)
        {
            result = new { error = "Calculation cancelled." };
            throw new InvalidOperationException("Calculation cancelled.");
        }
        catch (Exception ex)
        {
            result = new { error = ex.Message };
            throw;
        }
        finally
        {
            lock (OpeningCatalog)
            {
                lastId = id;
                lastResult = result;
                opening = null;
            }
        }
    }

    private static int BoardMain(string[] args)
    {
        if (args[0] == "check") return CheckBoard();
        if (args[0] == "report")
        {
            // An isolated test build can read a fixture from a source checkout
            // without writing any build output into the checkout.
            var scenario = args.Length == 3
                ? Scenario.Load(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]))
                : Load(args.Length > 1 ? args[1] : "ghost");
            Console.WriteLine(JsonSerializer.Serialize(Search(scenario)));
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
        if (args.Length == 3 && args[2] == "--open")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url + "#calculator") { UseShellExecute = true });
        // Live commands remain serialized. A single detached debug search can
        // run alongside them and has no access to the live session registry.
        var debug = System.Threading.Tasks.Task.CompletedTask;
        while (true)
        {
            var context = server.GetContext();
            if (context.Request.HttpMethod == "POST" && context.Request.Url.AbsolutePath == "/api/live/calculate")
            {
                if (!debug.IsCompleted) Serve(context,true).GetAwaiter().GetResult();
                else debug = System.Threading.Tasks.Task.Run(() => Serve(context));
            }
            else if (context.Request.HttpMethod == "POST" && context.Request.Url.AbsolutePath == "/api/calculator")
                _ = Serve(context);
            else Serve(context).GetAwaiter().GetResult();
        }

        async Task Serve(HttpListenerContext context, bool busy = false)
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
                    else if (route is "/api/calculator" or "/api/calculator/cancel" or "/api/calculator/progress")
                    {
                        response.ContentType = "application/json";
                        object result;
                        if (request.HttpMethod == "GET" && route == "/api/calculator") result = OpeningCatalog.Value;
                        else if (request.HttpMethod == "GET" && route == "/api/calculator/progress")
                        {
                            result = OpeningProgress(request.QueryString["id"]);
                        }
                        else if (request.HttpMethod == "POST" && route != "/api/calculator/progress")
                            result = await OpeningRequest(request, route);
                        else { response.StatusCode = 405; return; }
                        bytes = JsonSerializer.SerializeToUtf8Bytes(result);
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
                    else if (route is "/" or "/index.html" or "/style.css" or "/app.js" or "/editor.css" or "/editor.js" or "/play.js" or "/live.js" or "/live.css" or "/log.js" or "/log.css" or "/calculator.css" or "/calculator.js")
                    {
                        response.ContentType = route switch {
                            "/style.css" or "/editor.css" or "/live.css" or "/log.css" or "/calculator.css" => "text/css",
                            "/" or "/index.html" => "text/html", _ => "text/javascript" };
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
