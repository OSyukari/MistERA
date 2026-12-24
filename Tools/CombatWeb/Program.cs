using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using CombatBoard;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CombatWeb
{
    internal static class Program
    {
        static string toolDir, root;
        static GameData data;
        static string stamp = "";
        static readonly Dictionary<string, WebFight> fights = new Dictionary<string, WebFight>();
        static readonly JsonSerializerSettings slim = new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore };

        static int Main(string[] args)
        {
            toolDir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(toolDir, "party.json"))) toolDir = Path.GetDirectoryName(toolDir) ?? throw new DirectoryNotFoundException("Tools/CombatWeb not found");
            root = Path.GetFullPath(Path.Combine(toolDir, "..", ".."));
            Refresh();
            if (args.Length > 0 && args[0] == "check") return Checks.Run(data, args.Length > 1 ? int.Parse(args[1]) : 60);
            Serve(args.Length > 0 && int.TryParse(args[0], out int port) ? port : 5187);
            return 0;
        }

        /// <summary>Read the def files again if any changed</summary>
        static void Refresh()
        {
            string now = GameData.Stamp(root, toolDir);
            if (now == stamp) return;
            data = new GameData(root, toolDir);
            stamp = now;
            Console.WriteLine($"{data.Rules.Actions.Count} actions, {data.Rules.Sets.Count} sets, {data.Fields.Count} fields, {data.Encounters.Count} encounters");
            foreach (var p in data.Problems) Console.WriteLine("  ! " + p);
        }

        static void Serve(int port)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/"); // this computer only
            listener.Start();
            Console.WriteLine($"Combat page: http://127.0.0.1:{port}/  (Ctrl+C to stop)");
            while (true)
            {
                var c = listener.GetContext(); // one player, one request at a time
                try { Answer(c); }
                catch (Exception e)
                {
                    Console.WriteLine(e);
                    try { Send(c, 500, "application/json", Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { error = e.Message }))); } catch (Exception) { } // the page went away
                }
            }
        }
        static void Send(HttpListenerContext c, int status, string type, byte[] body)
        {
            c.Response.StatusCode = status;
            c.Response.ContentType = type;
            c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.OutputStream.Write(body, 0, body.Length);
            c.Response.Close();
        }

        static void Answer(HttpListenerContext c)
        {
            string path = Uri.UnescapeDataString(c.Request.Url.AbsolutePath);
            if (c.Request.HttpMethod == "GET")
            {
                if (path == "/") { Send(c, 200, "text/html; charset=utf-8", File.ReadAllBytes(Path.Combine(toolDir, "Web", "index.html"))); return; }
                Picture(c, path);
                return;
            }
            JObject ask;
            using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) ask = JObject.Parse(r.ReadToEnd());
            string id = GameData.Text(ask, "id");
            object reply;
            if (path == "/api/start")
            {
                Refresh();
                var s = GameData.Get(ask, "settings")?.ToObject<Settings>() ?? new Settings();
                if (id == "") id = Guid.NewGuid().ToString("N");
                var f = new WebFight(data, s);
                fights[id] = f;
                reply = new { id, options = Options(s), faces = f.Faces, screen = f.Session.View(), problems = data.Problems };
            }
            else
            {
                if (!fights.TryGetValue(id, out var f)) { Send(c, 410, "application/json", Encoding.UTF8.GetBytes("{\"error\":\"restart\"}")); return; } // the tool was restarted, e.g. after a change to the engine
                switch (path)
                {
                    case "/api/do": f.Session.Do(GameData.Text(ask, "command")); break;
                    case "/api/hover": f.Session.Hover(GameData.Text(ask, "command")); break;
                    case "/api/key": f.Session.PressNumber(GameData.Int(ask, "number"), GameData.Get(ask, "all")?.Value<bool>() == true); break;
                    case "/api/language": f.Language = GameData.Text(ask, "language"); break;
                    default: throw new ArgumentException("unknown request " + path);
                }
                reply = new { screen = f.Session.View() };
            }
            Send(c, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(reply, slim)));
        }

        /// <summary>Pictures below Data/, nothing else</summary>
        static void Picture(HttpListenerContext c, string path)
        {
            string folder = Path.Combine(root, "Data") + Path.DirectorySeparatorChar, file = Path.GetFullPath(Path.Combine(folder, path.TrimStart('/'))), type = Path.GetExtension(file).ToLowerInvariant();
            if (!file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || (type != ".png" && type != ".jpg") || !File.Exists(file)) { Send(c, 404, "text/plain", Array.Empty<byte>()); return; }
            Send(c, 200, type == ".png" ? "image/png" : "image/jpeg", File.ReadAllBytes(file));
        }

        /// <summary>What the toolbar offers, named in the current language</summary>
        static object Options(Settings s)
        {
            object Named(string id, string key) { string name = data.Query(key, s.language); return new { id, name = name == key ? id : name }; }
            var encounters = new List<object>();
            foreach (var e in data.Encounters.Values)
            {
                bool complete = true;
                foreach (var id in GameData.Strings(e, "frontline")) complete &= data.Generators.ContainsKey(id) || data.Characters.ContainsKey(id);
                if (complete) encounters.Add(Named(GameData.Text(e, "ID"), GameData.Text(e, "ID")));
            }
            var fields = new List<object>();
            foreach (var f in data.Fields) fields.Add(Named(f.ID, "board_field_" + f.ID));
            var spares = new List<object>();
            foreach (var id in new[] { "weapon_simple_cutlass", "weapon_simple_club", "weapon_simple_shortbow", "firearm_handgun", "firearm_rifle" }) spares.Add(Named(id, id));
            data.Encounters.TryGetValue(s.encounter, out var now);
            return new { encounters, fields, spares, field = WebFight.FieldOf(data, s, GameData.Text(now, "field")) };
        }
    }
}
