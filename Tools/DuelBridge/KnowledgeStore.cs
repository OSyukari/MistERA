using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

// Shared, content-addressed modules. A manifest is published only after every
// module exists. No live hands, opponent state or physical card slots are saved.
internal sealed class KnowledgeStore
{
    private sealed record Index(string Version, string Deck, string Probe, string Family, bool Primary, int Count,
        int[] Members, Dictionary<string,string> Modules);
    private const string Version = "components-3";
    private readonly string root, deck, family;
    private readonly DeckCatalog catalog;
    private readonly DeckAnalysis graph;
    private readonly int[] members;
    internal string Status { get; private set; }
    internal int Reused { get; private set; }

    internal KnowledgeStore(string path, DeckCatalog catalog, CardsDB db, DeckAnalysis graph, params int[] scenario)
    {
        root = Path.GetFullPath(path);
        this.catalog = catalog;
        this.graph = graph;
        members = graph.Pieces.Select(p => p.card.id).OrderBy(id => id).ToArray();
        var cards = Newtonsoft.Json.Linq.JObject.Parse(db.ToJson())["data"].Children<Newtonsoft.Json.Linq.JObject>()
            .Where(c => (int)c["copies"] > 0 || scenario.Contains((int)c["id"])).ToArray();
        deck = Hash(JsonSerializer.Serialize(cards.Select(c => c.ToString(Newtonsoft.Json.Formatting.None))));
        foreach (var card in cards) card.Remove("copies");
        family = Hash(JsonSerializer.Serialize(members) +
            JsonSerializer.Serialize(cards.Select(c => c.ToString(Newtonsoft.Json.Formatting.None))));
        Directory.CreateDirectory(Path.Combine(root, "Index"));
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static void Publish(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private string ModuleFile(string name, string hash)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 100 ||
            name.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-') ||
            hash == null || hash.Length != 64 || !hash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid component file reference.");
        return Path.Combine(root, "Modules", name, hash + ".json");
    }

    private IEnumerable<string> Read(Index index)
    {
        foreach (var pair in index.Modules)
        {
            string text = File.ReadAllText(ModuleFile(pair.Key, pair.Value));
            if (Hash(text) != pair.Value) throw new InvalidDataException("Damaged component module.");
            yield return text;
        }
    }

    private static bool CacheError(Exception e) => e is IOException or InvalidDataException or
        JsonException or Newtonsoft.Json.JsonException or ArgumentException or FormatException;

    private Index TryRead(string path, string probe)
    {
        try
        {
            var index = JsonSerializer.Deserialize<Index>(File.ReadAllText(path));
            if (index?.Version == Version && (probe == null ? index.Primary : index.Probe == probe) && index.Modules != null &&
                index.Members != null && index.Deck != null) return index;
        }
        catch (Exception e) when (CacheError(e)) { }
        return null;
    }

    internal ComponentLibrary Get(int[] opening, bool primary, Func<ComponentLibrary> discover)
    {
        string probe = Hash((primary ? "starter:" : "hand:") + string.Join(",", opening.OrderBy(id => id)));
        string indexDir = Path.Combine(root, "Index");
        string path = Path.Combine(indexDir, Hash(Version + deck + probe) + ".json");
        if (File.Exists(path))
        {
            var exact = TryRead(path, probe);
            if (exact?.Deck == deck)
            {
                try
                {
                    var warm = graph.ImportModules(Read(exact));
                    if (warm.Count == exact.Count)
                    {
                        Status = "cached";
                        Reused = warm.Count;
                        return warm;
                    }
                }
                catch (Exception e) when (CacheError(e)) { }
            }
        }

        // Reuse compatible steps across lists. Recompute interactions in the new
        // graph and sample its actual copies before retaining new paths.
        ComponentLibrary compatible = null;
        bool countOnly = false;
        if (primary)
        {
            var nearest = Directory.EnumerateFiles(indexDir, "*.json")
                .Select(file => TryRead(file, null))
                .Where(i => i != null && i.Deck != deck)
                .OrderByDescending(i => i.Family == family && i.Probe == probe)
                .ThenByDescending(i => i.Members.Intersect(members).Count())
                .ThenBy(i => i.Members.Length)
                .ThenBy(i => i.Deck, StringComparer.Ordinal).FirstOrDefault();
            if (nearest != null)
            {
                try
                {
                    compatible = graph.ImportModules(Read(nearest));
                    countOnly = nearest.Family == family && nearest.Probe == probe && compatible.Count == nearest.Count;
                }
                catch (Exception e) when (CacheError(e)) { }
            }
        }
        var library = countOnly ? compatible : discover();
        Status = countOnly ? "rebound" : compatible == null ? "discovered" : "updated";
        Reused = compatible?.Count ?? 0;
        if (!countOnly && compatible != null) library.Merge(compatible);
        var modules = new Dictionary<string,string>();
        foreach (var pair in library.ExportModules(catalog.Module))
        {
            string hash = Hash(pair.Value);
            string file = ModuleFile(pair.Key, hash);
            if (!File.Exists(file) || Hash(File.ReadAllText(file)) != hash) Publish(file, pair.Value);
            modules.Add(pair.Key, hash);
        }
        Publish(path, JsonSerializer.Serialize(new Index(Version, deck, probe, family, primary, library.Count, members, modules)));
        return library;
    }
}
