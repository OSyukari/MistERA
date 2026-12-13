using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using MistEra.Duels;

internal sealed partial class Program
{
    private static CardsDB TwinDeck() => DeckCatalog.Load(Path.Combine(Scripts, "Cards"))
        .FromJson(File.ReadAllText(Path.Combine(Scripts, "Decks", "EvilTwin.json")));

    private static readonly Lazy<HashSet<int>> ArtIds = new(() => TwinDeck().data.Select(c => c.id).ToHashSet());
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
        var db = TwinDeck();
        var cards = db.data.Where(c => c.copies > 0).Select(c =>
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
        return new { cards, decks = new[] { new { name = "Evil Twin", ids = cards.SelectMany(c => Enumerable.Repeat(c.id, c.copies)) } } };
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
