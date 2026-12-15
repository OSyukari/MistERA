using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using MistEra.Duels;

internal sealed partial class Program
{
    private static CardsDB TwinDeck() => DeckCatalog.Load(Path.Combine(Scripts, "..", "..", "Data", "Cards"))
        .FromJson(Scenario.ReadPreset(Scripts, "EvilTwin.json"));

    private static readonly Lazy<HashSet<int>> ArtIds = new(() =>
        DeckCatalog.Load(Path.Combine(Scripts, "..", "..", "Data", "Cards")).AllCards.Select(c => c.id).ToHashSet());
    private static string ArtPath(string route)
    {
        if (!route.EndsWith(".jpg", StringComparison.Ordinal) || route.Length <= 9 ||
            !int.TryParse(route[5..^4], out int id) || !ArtIds.Value.Contains(id)) return null;
        string path = Path.Combine(Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3",
            "Picture", "Art", id + ".jpg");
        return File.Exists(path) ? path : null;
    }

    private static object MirrorCatalog()
    {
        var catalog = DeckCatalog.Load(Path.Combine(Scripts, "..", "..", "Data", "Cards"));
        var evilTwin = catalog.FromJson(Scenario.ReadPreset(Scripts, "EvilTwin.json"));
        var cards = evilTwin.data.Where(c => c.type != "Token").Select(c =>
        {
            var effects = new List<object>();
            void Add(string id, string name, string limit, string group = null) => effects.Add(new { id, name, limit, group });
            foreach (var a in c.abilities.Where(a => a.limit is Limit.NameTurn or Limit.CopyTurn))
                Add(a.id, char.ToUpperInvariant(a.id[0]) + a.id[1..] + " · " + a.timing, a.limit.ToString(), a.sharedLimit);
            if (c.onceProcedure) Add("procedure", "Summoning procedure", "NameTurn");
            if (c.onceSpecial) Add("special", "Special summon", "NameTurn");
            return new { c.id, c.name, c.copies, c.type, text = Descriptions.Value.GetValueOrDefault(c.id, c.desc ?? ""), extra = c.recipe != null,
                materials = c.recipe?.CandidateIds, maxMaterials = c.recipe?.max,
                equip = c.equipment != null, continuous = c.race is "Continuous" or "Field",
                attack = c.atk, defense = c.linkRating > 0 ? (int?)null : c.def, link = c.linkRating, effects };
        }).ToArray();
        var deckDefs = new (string file, string name)[]
        {
            ("EvilTwin.json", "Evil Twin"),
            ("Witchcrafter.json", "Witchcrafter"),
            ("Dracotail.json", "Dracotail"),
            ("Maliss.json", "Maliss"),
            ("WhiteForestAzamina.json", "White Forest Azamina"),
            ("Branded.json", "Branded"),
            ("SkyStriker.ydk", "Sky Striker")
        };
        var decks = new List<object>();
        foreach (var (file, name) in deckDefs)
        {
            string path = DeckCatalog.FindPreset(Path.Combine(Scripts, "..", "..", "Presets", "Decks"), file);
            if (path == null) continue;
            string text = File.ReadAllText(path);
            var deckDb = file.EndsWith(".ydk", StringComparison.OrdinalIgnoreCase)
                ? catalog.FromYdk(text) : catalog.FromJson(text);
            decks.Add(new { name, ids = deckDb.data.Where(c => c.copies > 0).SelectMany(c => Enumerable.Repeat(c.id, c.copies)).ToArray() });
        }
        return new { cards, decks };
    }

    private static object MirrorRequest(HttpListenerRequest request, string route)
    {
        int limit = route is "/api/live/load" or "/api/live/calculate" ? 32 : 1;
        if (request.ContentType?.Split(';')[0].Trim() != "application/json" ||
            request.ContentLength64 < 1 || request.ContentLength64 > limit * 1048576)
            throw new ArgumentException($"Expected JSON up to {limit} MiB.");
        using var reader = new StreamReader(request.InputStream);
        string body = reader.ReadToEnd();
        if (route.StartsWith("/api/live/", StringComparison.Ordinal)) return LiveRequest(route, body);
        var q = request.QueryString;
        if (route == "/api/mirror/advance") return Advance(q["token"], int.Parse(q["choice"]));
        var scenario = Scenario.Mirror(body, Scripts);
        return route switch {
            "/api/mirror" => Position(scenario),
            "/api/mirror/search" => Search(scenario, true),
            "/api/mirror/play" => StartBot(scenario, q["mode"]),
            _ => throw new ArgumentException("Unknown sandbox command.")
        };
    }
}
