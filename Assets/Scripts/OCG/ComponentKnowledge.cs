using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        public ComponentLibrary ImportModules(IEnumerable<string> jsons)
        {
            if (jsons == null) throw new ArgumentNullException(nameof(jsons));
            var result = new ComponentLibrary(this);
            result.LoadModules(jsons);
            return result;
        }

        public sealed partial class ComponentLibrary
        {
            // Store only observed steps and zone changes. Recompute roles and all lookup
            // tables against the receiving deck, which can have different search targets.
            internal sealed class Module
            {
                public int version;
                public string name;
                public Dictionary<int, string> definitions = new Dictionary<int, string>();
                public List<Route> parts = new List<Route>();
            }

            internal sealed class Route
            {
                public string[] steps;
                public int[][] consumed, products;
                public List<string> next = new List<string>();
            }

            private static string Digest(string text)
            {
                using var hash = SHA256.Create();
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(text)));
            }

            private Dictionary<int, string> Definitions(bool activeOnly)
            {
                // The catalog serializer preserves effect type discriminators and excludes
                // prepared candidate lists. Never modify the shared definitions to hash them.
                var db = graph.catalog;
                if (activeOnly)
                {
                    // The shared catalog can contain hundreds of unrelated definitions.
                    db = new CardsDB { data = new List<CardsDB.CardInfo>(graph.Count) };
                    foreach (var piece in graph.Pieces) db.data.Add(piece.card);
                }
                using var input = new StringReader(db.ToJson());
                using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
                var hashes = new Dictionary<int, string>();
                foreach (JObject card in JObject.Load(reader)["data"])
                {
                    int id = (int)card["id"];
                    if (!graph.pieces.ContainsKey(id)) continue;
                    card.Remove("copies");
                    hashes.Add(id, Digest(card.ToString(Formatting.None)));
                }
                return hashes;
            }

            // Version 1 follows Pattern in ComboAssembly. Repeated captures include costs,
            // both targets, material groups and every selected card. Zero is anonymous.
            private static readonly Regex StepPattern = new Regex(
                @"\A(?<kind>[0-3])/(?<source>[0-9]+)/[1-8]" +
                @"(?:/(?<index>[0-9]+)/(?<card>[0-9]+)(?::(?:-|(?<card>[0-9]+)@[1-8])){2})?" +
                @"(?:[+<>](?<card>[0-9]+))*\z", RegexOptions.CultureInvariant);

            private bool ReadSteps(string[] steps, SortedSet<int> ids,
                List<(PlayKind kind, int id, int index)> moves, out PieceRole roles)
            {
                roles = PieceRole.None;
                if (steps == null || steps.Length == 0 || steps.Length > 4) return false;
                foreach (string step in steps)
                {
                    if (step == null) return false;
                    var match = StepPattern.Match(step);
                    if (!match.Success || !int.TryParse(match.Groups["source"].Value, out int source) ||
                        !graph.pieces.TryGetValue(source, out var piece)) return false;
                    var kind = (PlayKind)(step[0] - '0');
                    var index = match.Groups["index"];
                    int ability = 0;
                    if (index.Success != (kind == PlayKind.Activate) ||
                        index.Success && (!int.TryParse(index.Value, out ability) || ability >= piece.abilities.Count))
                        return false;
                    roles |= index.Success ? piece.abilities[ability].roles : piece.roles;
                    moves.Add((kind, source, ability));
                    ids.Add(source);
                    foreach (Capture capture in match.Groups["card"].Captures)
                    {
                        if (!int.TryParse(capture.Value, out int id)) return false;
                        if (id != 0) ids.Add(id);
                    }
                }
                return true;
            }

            private static int[][] Pack(IReadOnlyList<(int id, CardZone zone)> changes, SortedSet<int> ids)
            {
                var rows = new int[changes.Count][];
                for (int i = 0; i < changes.Count; i++)
                {
                    var change = changes[i];
                    if (change.id != 0) ids.Add(change.id);
                    rows[i] = new[] { change.id, (int)change.zone };
                }
                return rows;
            }

            private static IReadOnlyList<(int, CardZone)> Unpack(int[][] rows, SortedSet<int> ids)
            {
                if (rows == null) return null;
                var result = new List<(int, CardZone)>(rows.Length);
                foreach (var row in rows)
                {
                    if (row == null || row.Length != 2 || row[0] < 0 || row[1] < 0 ||
                        row[1] > (int)CardZone.Attached) return null;
                    if (row[0] != 0) ids.Add(row[0]);
                    result.Add((row[0], (CardZone)row[1]));
                }
                return result.AsReadOnly();
            }

            // An edge to a different module is valid only when its exact destination
            // survived validation. Input order and the set of loaded modules are arbitrary.
            internal static string Address(string key, SortedSet<int> ids, Dictionary<int, string> hashes)
            {
                var signature = new StringBuilder(key);
                foreach (int id in ids) signature.Append('|').Append(hashes[id]);
                return Digest(signature.ToString());
            }

            public Dictionary<string, string> ExportModules(Func<int, string> module)
            {
                if (module == null) throw new ArgumentNullException(nameof(module));
                var result = new Dictionary<string, string>();
                var serializer = JsonSerializer.Create();
                foreach (var group in BuildModules(module, CancellationToken.None).Values)
                    result.Add(group.name, JObject.FromObject(group, serializer).ToString(Formatting.None));
                return result;
            }

            // The player cache stores one module per exact component address. Multiple
            // revisions of the same card can then coexist without mixing their hashes.
            internal Dictionary<string, Module> BuildModules(Func<int, string> module, CancellationToken token)
            {
                var hashes = Definitions(module == null);
                var groups = new Dictionary<string, Module>();
                var routes = new Dictionary<Component, Route>();
                var addresses = new Dictionary<Component, string>();
                foreach (var pair in parts)
                {
                    token.ThrowIfCancellationRequested();
                    var part = pair.Value;
                    var ids = new SortedSet<int>();
                    if (!ReadSteps(part.steps, ids, new List<(PlayKind, int, int)>(), out _))
                    {
                        // Some live moves (for example changing position) have no portable signature.
                        if (module == null) continue;
                        throw new InvalidOperationException("Invalid component signature.");
                    }
                    var route = new Route { steps = part.steps, consumed = Pack(part.consumed, ids),
                        products = Pack(part.products, ids) };
                    if (!ids.IsSubsetOf(hashes.Keys)) continue;
                    string address = Address(pair.Key, ids, hashes);
                    string name = module == null ? address : module(part.sourceId);
                    if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Missing module name.", nameof(module));
                    if (!groups.TryGetValue(name, out var group))
                        groups.Add(name, group = new Module { version = 1, name = name });
                    foreach (int id in ids) group.definitions[id] = hashes[id];
                    group.parts.Add(route);
                    routes.Add(part, route);
                    addresses.Add(part, address);
                }
                foreach (var pair in routes)
                    foreach (var successor in pair.Key.next)
                        if (addresses.TryGetValue(successor, out var address)) pair.Value.next.Add(address);
                return groups;
            }

            internal void LoadModules(IEnumerable<string> jsons)
            {
                var serializer = JsonSerializer.Create(new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
                    CheckAdditionalContent = true, MaxDepth = 16
                });
                IEnumerable<Module> Read()
                {
                    foreach (string json in jsons)
                    {
                        using var reader = new JsonTextReader(new StringReader(json));
                        yield return serializer.Deserialize<Module>(reader);
                    }
                }
                BindModules(Read(), false, CancellationToken.None);
            }

            internal void BindModules(IEnumerable<Module> modules, bool byAddress, CancellationToken token)
            {
                portablePatterns = byAddress;
                var hashes = Definitions(byAddress);
                var accepted = new Dictionary<string, Component>();
                var links = new List<(Component from, List<string> next)>();
                foreach (var group in modules)
                {
                    token.ThrowIfCancellationRequested();
                    if (group == null || group.version != 1 || group.definitions == null || group.parts == null) continue;
                    if (byAddress && !Compatible(group.definitions.Keys, hashes, group.definitions)) continue;
                    foreach (var route in group.parts)
                    {
                        var ids = new SortedSet<int>();
                        var moves = new List<(PlayKind kind, int id, int index)>();
                        if (route == null || !ReadSteps(route.steps, ids, moves, out var roles)) continue;
                        var consumed = Unpack(route.consumed, ids);
                        var products = Unpack(route.products, ids);
                        if (consumed == null || products == null || !Compatible(ids, hashes, group.definitions)) continue;
                        string key = string.Join("|", route.steps);
                        string address = Address(key, ids, hashes);
                        if (byAddress && group.name != address) continue;
                        var part = Register(key, new Component { sourceId = moves[0].id, roles = roles,
                            steps = route.steps, consumed = consumed, products = products });
                        actions.UnionWith(moves);
                        accepted[address] = part;
                        if (route.next != null) links.Add((part, route.next));
                    }
                }
                foreach (var link in links)
                    foreach (var address in link.next)
                        if (address != null && accepted.TryGetValue(address, out var target) && !link.from.next.Contains(target))
                            link.from.next.Add(target);
            }

            private static bool Compatible(IEnumerable<int> ids, Dictionary<int, string> current,
                Dictionary<int, string> stored)
            {
                foreach (int id in ids)
                    if (!current.TryGetValue(id, out string actual) || !stored.TryGetValue(id, out string expected)
                        || actual != expected) return false;
                return true;
            }

            private Component Register(string key, Component part)
            {
                if (parts.TryGetValue(key, out var existing)) return existing;
                parts.Add(key, part);
                for (int i = 0; i < part.steps.Length; i++)
                {
                    if (!entries.TryGetValue(part.steps[i], out var matches))
                        entries.Add(part.steps[i], matches = new List<ComponentMatch>());
                    matches.Add(new ComponentMatch(part, i, 1));
                }
                return part;
            }

            public void Merge(ComponentLibrary other)
            {
                if (other == null || other.graph != graph)
                    throw new ArgumentException("Expected components from this deck analysis.", nameof(other));
                if (other == this) return;
                var bound = new Dictionary<Component, Component>();
                foreach (var pair in other.parts)
                {
                    var part = pair.Value;
                    bound[part] = Register(pair.Key, new Component { sourceId = part.sourceId, roles = part.roles,
                        steps = (string[])part.steps.Clone(), consumed = part.consumed, products = part.products });
                }
                foreach (var pair in bound)
                    foreach (var successor in pair.Key.next)
                        if (!pair.Value.next.Contains(bound[successor])) pair.Value.next.Add(bound[successor]);
                actions.UnionWith(other.actions);
            }
        }
    }
}
