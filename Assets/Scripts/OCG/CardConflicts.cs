using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MistEra.Duels
{
    // The index belongs to the preset library, never to a campaign or an active match.
    public static class CardConflicts
    {
        public sealed class Conflict
        {
            public int BaseCardId { get; internal set; }
            public Guid Uuid { get; internal set; }
            public IReadOnlyList<Variant> Variants { get; internal set; }
        }

        public sealed class Variant
        {
            public string Summary => Value.ToString(Formatting.None);
            public IReadOnlyList<string> Sources { get; internal set; }
            internal JObject Value;
            internal Reference[] Uses;
        }

        public sealed class Usage
        {
            public int SourceId { get; internal set; }
            public IReadOnlyList<(string name, int copies)> Decks { get; internal set; }
            public int Copies { get; internal set; }
            public int DeckCount => Decks.Count;
            internal (string path, string original, string local)[] Sources;
        }

        internal sealed class Document
        {
            internal string Path, Original, Local;
            internal JObject Json;
            internal bool Library, Delete;
        }

        internal sealed class Reference
        {
            internal Document Source;
            internal JObject Entry;
            internal CardInstance Card;
        }

        static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
        static readonly string[] Sections = { "main", "extra", "side" };
        static readonly HashSet<string> blocked = new HashSet<string>(Paths);
        static readonly HashSet<string> invalid = new HashSet<string>(Paths);
        // Remember which files supplied each published variant, without retaining deck JSON.
        static readonly Dictionary<int, Usage> published = new();
        public static Usage GetUsage(int sourceId) => published.TryGetValue(sourceId, out var usage) ? usage : null;
        static string deckRoot, library;
        static DeckCatalog catalog;
        static string lastScanStamp;
        public static IReadOnlyList<Conflict> Groups { get; private set; } = Array.Empty<Conflict>();

        public static bool IsBlocked(string absoluteDeckPath) =>
            !string.IsNullOrEmpty(absoluteDeckPath) &&
            (blocked.Contains(Path.GetFullPath(absoluteDeckPath)) || IsInvalid(absoluteDeckPath));

        public static bool IsInvalid(string path) =>
            !string.IsNullOrEmpty(path) && invalid.Contains(Path.GetFullPath(path));

        public static void Refresh()
        {
            lastScanStamp = null;
            ScanRoot(DuelCatalog.PresetRoot, DuelCatalog.Current);
        }

        static string ComputeScanStamp(string root, string lib)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(root).Append('|').Append(lib).Append('|');
            foreach (var path in DeckCatalog.EnumeratePresetTree(root, true, null))
            {
                if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var info = new FileInfo(path);
                    sb.Append(path).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(';');
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    sb.Append(path).Append(":err;");
                }
            }
            if (Directory.Exists(lib))
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(lib, "*.json").OrderBy(p => p, Paths))
                    {
                        var info = new FileInfo(path);
                        sb.Append(path).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(';');
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    sb.Append("lib:err;");
                }
            }
            return sb.ToString();
        }

        public static void ScanRoot(string root, DeckCatalog definitions)
        {
            CustomCards.EnsureRaces();
            string fullRoot = Path.GetFullPath(root);
            string lib = Path.Combine(Path.GetDirectoryName(fullRoot), "Cards", "Custom");
            string stamp = ComputeScanStamp(fullRoot, lib);
            if (catalog == definitions && Paths.Equals(deckRoot, fullRoot) &&
                string.Equals(lastScanStamp, stamp, StringComparison.Ordinal))
                return;
            deckRoot = fullRoot;
            library = lib;
            catalog = definitions;
            lastScanStamp = stamp;
#if !DUEL_DIAGNOSTICS
            DuelDecks.InvalidateCache();
#endif
            var metadata = new Dictionary<int, List<Document>>();
            var all = Collect(out var failures, metadata);
            invalid.Clear();
            invalid.UnionWith(failures);
            Groups = all.Where(c => c.Variants.Count > 1).ToArray();
            blocked.Clear();
            foreach (var conflict in Groups)
                foreach (var variant in conflict.Variants)
                    foreach (var use in variant.Uses)
                        if (!use.Source.Library) blocked.Add(use.Source.Path);
            published.Clear();
            foreach (var card in all)
            {
                if (card.Variants.Count != 1) continue;
                var variant = card.Variants[0];
                int code = CustomCards.Register(variant.Uses[0].Card);
                Document imported = null;
                if (!variant.Uses.Any(r => r.Source.Library))
                {
                    try
                    {
                        var local = NewCard(card.BaseCardId, card.Uuid, variant.Value);
                        Commit(new[] { local });
                        local.Original = local.Json.ToString(Formatting.Indented);
                        imported = local;
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Debug.LogWarning("Could not import custom card " + card.Uuid + ": " + e.Message);
                    }
                }
                metadata.TryGetValue(code, out var references);
                published[code] = Describe(code, variant, references, imported);
            }
            catalog.PublishVariants(all.Where(c => c.Variants.Count == 1).Select(c => c.Variants[0].Uses[0].Card));
        }

        // Cache display data during the normal preset scan. Confirmations compare content,
        // so a repeated scan without a file change does not invalidate the dialog.
        static Usage Describe(int code, Variant variant, List<Document> metadata, Document imported = null)
        {
            var counts = variant.Uses.GroupBy(r => r.Source)
                .ToDictionary(g => g.Key, g => g.Key.Library ? 0 : g.Sum(r => (int)r.Entry["copies"]));
            if (imported != null) counts[imported] = 0;
            if (metadata != null)
                foreach (var doc in metadata) counts.TryAdd(doc, 0);
            var documents = counts.Keys.OrderBy(d => d.Path, Paths).ToArray();
            var decks = documents.Where(d => !d.Library).Select(doc =>
            {
                var name = doc.Json["name"]?.ToString().Trim();
                if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(doc.Path);
                return (doc, name);
            }).ToArray();
            var duplicates = new HashSet<string>(decks.GroupBy(d => d.name, Paths)
                .Where(g => g.Count() > 1).Select(g => g.Key), Paths);
            using var hash = System.Security.Cryptography.SHA256.Create();
            string Stamp(string text) => text == null ? null :
                Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)));
            return new Usage
            {
                SourceId = code,
                Decks = decks.Select(d => (duplicates.Contains(d.name)
                    ? d.name + " (" + Path.GetRelativePath(deckRoot, d.doc.Path) + ")" : d.name, counts[d.doc])).ToArray(),
                Copies = (int)Math.Min(int.MaxValue, counts.Values.Sum(n => (long)n)),
                Sources = documents.Select(d => (d.Path, Stamp(d.Original), Stamp(d.Local))).ToArray()
            };
        }

        // Only an installed monster starts a new identity. An existing portable
        // monster is edited in place, including decks that carry its definition.
        public static CardsDB.CardInfo CreateCopy(int sourceId, CardOverrides edits)
        {
            if (catalog == null) Refresh();
            var doc = NewCard(sourceId, Guid.NewGuid(), JObject.FromObject(edits));
            // Use exactly the same validation as an imported card before writing anything.
            var instance = CardInstance.Parse(doc.Json);
            var view = catalog.Variant(instance);
            doc.Json["overrides"] = JObject.FromObject(instance.overrides);
            Commit(new[] { doc });
            lastScanStamp = null;
            ScanRoot(deckRoot, catalog);
            return view;
        }

        public static CardsDB.CardInfo UpdateCopy(int sourceId, CardOverrides edits,
            DuelDecks.Draft draft, out DuelDecks.Draft updatedDraft) =>
            ChangeCopy(sourceId, edits, null, draft, out updatedDraft);

        public static CardsDB.CardInfo DeleteCopy(Usage confirmed, DuelDecks.Draft draft, out DuelDecks.Draft updatedDraft)
        {
            if (confirmed == null) throw new IOException("Missing custom card confirmation.");
            return ChangeCopy(confirmed.SourceId, null, confirmed, draft, out updatedDraft);
        }

        static CardsDB.CardInfo ChangeCopy(int sourceId, CardOverrides edits, Usage deletion,
            DuelDecks.Draft draft, out DuelDecks.Draft updatedDraft)
        {
            updatedDraft = draft;
            if (!CustomCards.TryGetInstance(sourceId, out var source) || source.merge != null ||
                !published.TryGetValue(sourceId, out var previous))
                throw new IOException("The custom card is no longer available.");

            var references = new Dictionary<int, List<Document>>();
            var current = Collect(out _, references)
                .SingleOrDefault(c => c.BaseCardId == source.baseCardId && c.Uuid == source.uuid);
            if (current == null || current.Variants.Count != 1 ||
                current.Variants[0].Uses[0].Card.overrides.Key != source.overrides.Key)
                throw new IOException("Card sources changed. Refresh the library before editing this card.");
            references.TryGetValue(sourceId, out var metadata);
            var actual = Describe(sourceId, current.Variants[0], metadata);
            if (deletion != null ? !deletion.Sources.SequenceEqual(actual.Sources) :
                previous.Sources.Select(s => s.path).Except(actual.Sources.Select(s => s.path), Paths).Any())
                throw new IOException("Card sources changed. Refresh the library before editing this card.");

            var view = catalog.Definition(source.baseCardId);
            JObject value = null;
            if (deletion == null)
            {
                // The portable format requires at least one explicit field even when
                // reverting an existing identity to all its printed values.
                var entry = CustomCards.Entry(sourceId, 1);
                value = JObject.FromObject(edits);
                if (value.Count == 0) value["attribute"] = view.attribute.ToString();
                entry["overrides"] = value;
                var replacement = CardInstance.Parse(entry);
                view = catalog.Variant(replacement);
                if (view.id == sourceId) return view;
                value = JObject.FromObject(replacement.overrides);
            }

            var uses = current.Variants[0].Uses;
            var changes = new HashSet<Document>();
            foreach (var group in uses.GroupBy(r => r.Source))
            {
                Replace(group.Key, group.ToArray());
                changes.Add(group.Key);
            }
            if (deletion == null && !uses.Any(r => r.Source.Library))
                changes.Add(NewCard(source.baseCardId, source.uuid, value));
            if (metadata != null)
                foreach (var doc in metadata)
                    if (!changes.Contains(doc) && Replace(doc, Array.Empty<Reference>())) changes.Add(doc);
            foreach (var doc in changes)
                if (!doc.Library) catalog.Preview(doc.Json.ToString(Formatting.None));

            // Validate the unsaved draft before committing any files. It may have
            // a different slot count, art, goals and probability groups from disk.
            var pending = draft;
            if (draft != null)
            {
                var doc = new Document { Json = DeckCatalog.Parse(draft.Json()) };
                var rows = Read(doc).Where(r => r.Card.baseCardId == source.baseCardId &&
                    r.Card.uuid == source.uuid).ToArray();
                if (Replace(doc, rows))
                {
                    pending = catalog.Preview(doc.Json.ToString(Formatting.None));
                    pending.Name = draft.Name;
                    pending.Description = draft.Description;
                }
            }
            Commit(changes.OrderBy(doc => doc.Delete).Select(Writable));
            updatedDraft = pending;
            lastScanStamp = null;
            ScanRoot(deckRoot, catalog);
            return view;

            bool Replace(Document doc, Reference[] entries)
            {
                foreach (var use in entries)
                {
                    if (use.Card.overrides.Key != source.overrides.Key)
                        throw new IOException("The draft contains a conflicting card definition.");
                    if (deletion == null) use.Entry["overrides"] = value.DeepClone();
                }
                if (doc.Library)
                {
                    doc.Delete = deletion != null;
                    return true;
                }
                if (deletion != null)
                    return RestoreBase(doc.Json, entries, sourceId, source.baseCardId);
                return RemapMetadata(doc.Json, entries, sourceId, view.id);
            }
        }

        static Document NewCard(int id, Guid uuid, JObject value)
        {
            string file = Path.Combine(library, id + "_" + uuid.ToString("N") + ".json");
            // A previous split can leave a differently keyed card under the old filename.
            if (File.Exists(file)) file = Path.Combine(library, Guid.NewGuid().ToString("N") + ".json");
            return new Document
            {
                Path = file, Library = true,
                Json = new JObject { ["baseCardId"] = id, ["uuid"] = uuid.ToString("D"), ["overrides"] = value.DeepClone() }
            };
        }

        static IEnumerable<Reference> Uses(Conflict group) => group.Variants.SelectMany(v => v.Uses);

        public static void Resolve(int groupIndex, int winnerIndex, bool split)
        {
            var old = Groups[groupIndex];
            var current = Collect(out _).SingleOrDefault(c => c.BaseCardId == old.BaseCardId && c.Uuid == old.Uuid);
            if (current == null || !Uses(old).Select(r => (r.Source.Path, r.Source.Original, r.Source.Local))
                    .SequenceEqual(Uses(current).Select(r => (r.Source.Path, r.Source.Original, r.Source.Local))))
                throw new IOException("Card sources changed. Refresh the library before resolving this conflict.");
            var selected = current.Variants[winnerIndex];
            var changes = new HashSet<Document>();
            foreach (var variant in current.Variants)
            {
                if (variant == selected) continue;
                // One UUID per distinct alternative, even when several decks use the same alternative.
                var uuid = split ? Guid.NewGuid() : current.Uuid;
                foreach (var use in variant.Uses)
                {
                    if (split) use.Entry["uuid"] = uuid.ToString("D");
                    else use.Entry["overrides"] = selected.Value.DeepClone();
                    changes.Add(use.Source);
                }
                if (split && !variant.Uses.Any(r => r.Source.Library))
                    changes.Add(NewCard(current.BaseCardId, uuid, variant.Value));
            }
            if (!(split ? selected.Uses : Uses(current)).Any(r => r.Source.Library))
                changes.Add(NewCard(current.BaseCardId, current.Uuid, selected.Value));
            foreach (var deck in Uses(current).Where(r => !r.Source.Library && changes.Contains(r.Source))
                         .GroupBy(r => r.Source))
            {
                RemapMetadata(deck.Key.Json, deck);
                catalog.Preview(deck.Key.Json.ToString(Formatting.None));
            }
            Commit(changes.Select(Writable));
            lastScanStamp = null;
            ScanRoot(deckRoot, catalog);
        }

        // Use the original slot addresses even after IDs coalesce and copy numbers shift.
        static void RemapCopies(JObject deck, JArray originalIds, JArray originalCopies,
            int id, bool side, int start, int count, int destination)
        {
            if (originalIds == null || originalCopies == null || start == destination) return;
            for (int i = 0; i < originalIds.Count && i < originalCopies.Count; i++)
            {
                if (!int.TryParse(originalIds[i].ToString(), out int source) || source != id ||
                    !int.TryParse(originalCopies[i].ToString(), out int address)) continue;
                long number = side ? -(long)address : address;
                if (number <= start || number > start + count) continue;
                int moved = destination + (int)number - start;
                deck["signatureCopies"][i] = side ? -moved : moved;
            }
        }

        // Deleting a variant can combine it with existing printed copies, including
        // alternate print IDs. Use the draft reader's per-copy art choices and keep
        // each section's original order while coalescing those slots.
        static bool RestoreBase(JObject deck, Reference[] entries, int code, int baseId)
        {
            var before = entries.Length == 0 ? null : catalog.Preview(deck.ToString(Formatting.None));
            var originalIds = deck["signatures"]?.DeepClone() as JArray;
            var originalCopies = deck["signatureCopies"]?.DeepClone() as JArray;
            bool changed = RemapMetadata(deck, Array.Empty<Reference>(), code, baseId);
            if (changed)
            {
                if (originalCopies == null && deck["signatures"] is JArray signatures) Deduplicate(signatures, true);
                if ((deck["probability"] as JObject)?["categories"] is JArray categories)
                    foreach (var category in categories.OfType<JObject>())
                        if (category["ids"] is JArray ids) Deduplicate(ids, false);
            }
            foreach (var section in Sections)
            {
                if (!(deck[section] is JArray slots)) continue;
                bool side = section == "side";
                var area = side ? "side" : "main";
                var art = (deck["art"] as JObject)?[area] as JObject;
                var oldKey = code.ToString(CultureInfo.InvariantCulture);
                bool contains = entries.Any(r => r.Entry.Parent == slots);
                if (!contains)
                {
                    if (art != null && (side || !entries.Any(r => r.Entry.Parent == deck["extra"])) &&
                        art.Remove(oldKey)) changed = true;
                    continue;
                }
                JObject first = null;
                var images = new JArray();
                int printed = 0, edited = 0;
                foreach (var slot in slots.OfType<JObject>().ToArray())
                {
                    bool variant = entries.Any(r => r.Entry == slot);
                    int id = (int)slot["id"];
                    if (!variant && (slot["uuid"] != null || catalog.ResolveBaseId(id) != baseId)) continue;
                    int count = (int)slot["copies"];
                    int start = variant ? edited : printed;
                    RemapCopies(deck, originalIds, originalCopies, variant ? code : baseId, side, start, count, printed + edited);
                    for (int i = 0; i < count; i++)
                    {
                        var image = before.Art(variant ? code : baseId, start + i, side);
                        if (string.IsNullOrEmpty(image)) continue;
                        while (images.Count < printed + edited + i) images.Add("");
                        images.Add(image);
                    }
                    if (variant) edited += count;
                    else printed += count;
                    art?.Remove((variant ? code : id).ToString(CultureInfo.InvariantCulture));
                    if (first == null) first = slot;
                    else slot.Remove();
                }
                first.Remove("uuid");
                first.Remove("overrides");
                first["id"] = baseId;
                first["copies"] = printed + edited;
                string key = baseId.ToString(CultureInfo.InvariantCulture);
                art?.Remove(key);
                if (images.Count > 0)
                {
                    if (!(deck["art"] is JObject choices)) deck["art"] = choices = new JObject();
                    if (art == null) choices[area] = art = new JObject();
                    art[key] = images;
                }
                changed = true;
            }
            return changed;

            void Deduplicate(JArray values, bool preserveSlots)
            {
                bool found = false;
                for (int i = 0; i < values.Count; i++)
                {
                    if (values[i].Type != JTokenType.Integer || !int.TryParse(values[i].ToString(), out int id) || id != baseId) continue;
                    if (!found) found = true;
                    else if (preserveSlots) values[i] = 0;
                    else values.RemoveAt(i--);
                }
            }
        }

        static IEnumerable<JToken> MetadataValues(JObject deck)
        {
            if (deck["signatures"] is JArray signatures)
                foreach (var value in signatures) yield return value;
            if ((deck["probability"] as JObject)?["categories"] is JArray categories)
                foreach (var category in categories.OfType<JObject>())
                    if (category["ids"] is JArray ids)
                        foreach (var value in ids) yield return value;
            if (deck["goals"] is JArray goals)
                foreach (var property in goals.Descendants().OfType<JProperty>())
                    if (property.Name == "cardId" || property.Name == "hostId" || property.Name == "targetId")
                        yield return property.Value;
        }

        static IEnumerable<int> MetadataCodes(JObject deck)
        {
            foreach (var value in MetadataValues(deck))
                if (value.Type == JTokenType.Integer && int.TryParse(value.ToString(), out int id) && id >= 1 << 30)
                    yield return id;
            if (deck["art"] is JObject art)
                foreach (var zone in art.Properties())
                    if ((zone.Name == "main" || zone.Name == "side") && zone.Value is JObject choices)
                        foreach (var item in choices.Properties())
                            if (int.TryParse(item.Name, out int code) && code >= 1 << 30) yield return code;
        }

        // Metadata identifies the resolved variant by its numeric code. Both splitting
        // and overwriting change that code, even though the printed ID stays the same.
        static bool RemapMetadata(JObject deck, IEnumerable<Reference> uses, int oldCode = 0, int newCode = 0)
        {
            var rows = uses.Select(r => (
                before: CustomCards.Register(r.Card), after: CustomCards.Register(CardInstance.Parse(r.Entry)),
                side: r.Entry.Parent == deck["side"], index: ((JArray)r.Entry.Parent).IndexOf(r.Entry),
                count: (int)r.Entry["copies"])).OrderBy(row => row.index).ToArray();
            var codes = new Dictionary<int, int>();
            bool changed = rows.Length > 0;
            if (oldCode != 0) codes[oldCode] = newCode;
            foreach (var row in rows) codes[row.before] = row.after;
            var originalCopies = deck["signatureCopies"]?.DeepClone() as JArray;
            var choices = deck["art"] as JObject;
            foreach (var group in rows.GroupBy(row => (row.side, row.after)))
            {
                var art = choices?[group.Key.side ? "side" : "main"] as JObject;
                // Several variants can become one. Keep each copy's art in deck order,
                // including any leading copies without an explicit art choice.
                var combined = new JArray();
                int offset = 0;
                foreach (var source in group.GroupBy(row => row.before))
                {
                    string key = source.Key.ToString(CultureInfo.InvariantCulture);
                    int count = source.Sum(row => row.count);
                    RemapCopies(deck, deck["signatures"] as JArray, originalCopies, source.Key, group.Key.side, 0, count, offset);
                    if (art?[key] is JArray images)
                    {
                        foreach (var image in images.Take(count))
                        {
                            while (combined.Count < offset) combined.Add("");
                            combined.Add(image.DeepClone());
                        }
                        art.Remove(key);
                    }
                    offset = checked(offset + count);
                }
                if (combined.Count > 0) art[group.Key.after.ToString(CultureInfo.InvariantCulture)] = combined;
            }
            foreach (var value in MetadataValues(deck).ToArray()) Remap(value);
            return changed;

            void Remap(JToken value)
            {
                if (value.Type == JTokenType.Integer && int.TryParse(value.ToString(), out int old) &&
                    codes.TryGetValue(old, out int next) && old != next)
                {
                    value.Replace(new JValue(next));
                    changed = true;
                }
            }
        }

        // Keep bundled files intact. Mirror their relative path outside the preset
        // tree and invalidate a local choice whenever the shipped source changes.
        static string ResolutionPath(string path)
        {
            string root = deckRoot ?? Path.GetFullPath(DuelCatalog.PresetRoot);
            string relative = Path.GetRelativePath(root, path);
            if (Path.IsPathRooted(relative) || relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                relative.StartsWith("Custom" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return null;
            return Path.Combine(Path.GetDirectoryName(root), "Cards", "Resolutions", relative);
        }

        public static string EffectiveSource(string path, string raw) => EffectiveSource(path, raw, out _);

        internal static bool HasLocalResolution(string path) => File.Exists(ResolutionPath(path));

        static string EffectiveSource(string path, string raw, out string local)
        {
            local = null;
            string file = ResolutionPath(path);
            if (file == null || !File.Exists(file)) return raw;
            CheckPath(file);
            local = File.ReadAllText(file);
            var saved = DeckCatalog.Parse(local);
            if (saved["original"]?.Type != JTokenType.String || (string)saved["original"] != raw) return raw;
            if (!(saved["resolved"] is JObject resolved))
                throw new JsonSerializationException("Invalid local resolution for " + path);
            return resolved.ToString(Formatting.None);
        }

        static Document Writable(Document doc)
        {
            string local = doc.Library ? null : ResolutionPath(doc.Path);
            if (local == null) return doc;
            CheckPath(doc.Path);
            if (File.ReadAllText(doc.Path) != doc.Original) throw new IOException("Changed source " + doc.Path);
            return new Document
            {
                Path = local, Original = doc.Local,
                Json = new JObject { ["original"] = doc.Original, ["resolved"] = doc.Json }
            };
        }

        // Stage each replacement beside its destination before changing any source.
        // Keep backups until the full batch commits so an I/O failure can be rolled back.
        static void Commit(IEnumerable<Document> changes)
        {
            var staged = new List<(Document doc, string temp, string backup)>();
            int applied = 0;
            bool success = false;
            try
            {
                foreach (var doc in changes)
                {
                    CheckPath(doc.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(doc.Path));
                    string temp = doc.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    if (doc.Delete)
                    {
                        // Move library definitions aside only after all deck replacements
                        // are ready. Never remove the sole copy before the batch succeeds.
                        staged.Add((doc, null, temp + ".bak"));
                        continue;
                    }
                    using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    staged.Add((doc, temp, doc.Original == null ? null : temp + ".bak"));
                    using var writer = new StreamWriter(output);
                    writer.Write(doc.Json.ToString(Formatting.Indented));
                }
                foreach (var (doc, temp, backup) in staged)
                {
                    CheckPath(doc.Path);
                    if (backup == null) File.Move(temp, doc.Path);
                    else
                    {
                        if (File.ReadAllText(doc.Path) != doc.Original) throw new IOException("Changed source " + doc.Path);
                        if (doc.Delete) File.Move(doc.Path, backup);
                        else File.Replace(temp, doc.Path, backup);
                    }
                    applied++;
                }
                success = true;
            }
            finally
            {
                if (!success)
                    for (int i = applied - 1; i >= 0; i--)
                    {
                        var (doc, _, backup) = staged[i];
                        try
                        {
                            CheckPath(doc.Path);
                            if (doc.Delete)
                            {
                                File.Move(backup, doc.Path);
                                continue;
                            }
                            if (File.ReadAllText(doc.Path) != doc.Json.ToString(Formatting.Indented))
                                throw new IOException("Changed source " + doc.Path);
                            if (backup == null) File.Delete(doc.Path);
                            else File.Replace(backup, doc.Path, null);
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                        {
                            Debug.LogError("Could not undo " + doc.Path + ". Backup: " + backup + ". " + e.Message);
                        }
                    }
                foreach (var (_, temp, backup) in staged)
                {
                    try
                    {
                        CheckPath(temp ?? backup);
                        if (temp != null) File.Delete(temp);
                        if (success && backup != null) File.Delete(backup);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Debug.LogWarning("Card cleanup: " + e.Message);
                    }
                }
            }
        }

        static Variant GroupVariant(IEnumerable<Reference> references)
        {
            var uses = references.ToArray();
            return new Variant
            {
                Value = JObject.FromObject(uses[0].Card.overrides),
                Sources = uses.Select(r => r.Source.Path).Distinct(Paths).ToArray(),
                Uses = uses
            };
        }

        static void CheckPath(string path)
        {
            for (string p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
            {
                try
                {
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Linked card or deck path: " + p);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        static IEnumerable<Reference> Read(Document document)
        {
            if (document.Library)
            {
                if (document.Json["baseCardId"] == null || document.Json["overrides"] == null || document.Json.Count != 3)
                    throw new JsonSerializationException("Expected baseCardId, uuid and overrides.");
                yield return Parse(document.Json);
                yield break;
            }
            foreach (var section in Sections)
            {
                if (section == "side" && document.Json[section] == null) continue;
                if (!(document.Json[section] is JArray entries))
                    throw new JsonSerializationException("Expected a deck section: " + section);
                foreach (var item in entries)
                {
                    if (!(item is JObject entry) || entry["id"]?.Type != JTokenType.Integer ||
                        entry["copies"]?.Type != JTokenType.Integer ||
                        !int.TryParse(entry["copies"].ToString(), out int count) || count < 1)
                        throw new JsonSerializationException("Invalid card entry in " + section);
                    if (entry["merge"] == null && (entry["uuid"] != null || entry["overrides"] != null))
                        yield return Parse(entry);
                }
            }

            Reference Parse(JObject entry)
            {
                var instance = CardInstance.Parse(entry);
                // Deck entries are validated together by Preview below. Standalone
                // library cards must meet the same monster and stat restrictions.
                if (document.Library) catalog.Variant(instance);
                return new Reference { Source = document, Entry = entry, Card = instance };
            }
        }

        static List<Conflict> Collect(out HashSet<string> failures, Dictionary<int, List<Document>> metadata = null)
        {
            var bad = new HashSet<string>(Paths);
            failures = bad;
            var references = new List<Reference>();
            var files = DeckCatalog.EnumeratePresetTree(deckRoot, true, null)
                .Where(path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
            foreach (var path in files.Distinct(Paths).OrderBy(p => p, Paths)) Load(path, false);
            try
            {
                CheckPath(library);
                if (Directory.Exists(library))
                    foreach (var path in Directory.EnumerateFiles(library, "*.json").OrderBy(p => p, Paths))
                        Load(path, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Never import or overwrite when the local definitions cannot be checked.
                foreach (var r in references)
                    if (!r.Source.Library) bad.Add(r.Source.Path);
                Debug.LogWarning("Cannot inspect custom card library: " + e.Message);
                return new List<Conflict>();
            }

            return references.GroupBy(r => (r.Card.baseCardId, r.Card.uuid))
                .Select(g => new Conflict
                {
                    BaseCardId = g.Key.baseCardId,
                    Uuid = g.Key.uuid,
                    Variants = g.GroupBy(r => r.Card.overrides.Key)
                        .Select(GroupVariant).ToArray()
                }).OrderBy(c => c.BaseCardId).ThenBy(c => c.Uuid).ToList();

            void Load(string path, bool isLibrary)
            {
                try
                {
                    CheckPath(path);
                    string raw = File.ReadAllText(path);
                    var doc = new Document { Path = path, Original = raw, Library = isLibrary };
                    string effective = isLibrary ? raw : EffectiveSource(path, raw, out doc.Local);
                    doc.Json = DeckCatalog.Parse(effective);
                    // Parse the entire document before contributing anything to the index.
                    var items = Read(doc).ToArray();
                    var codes = !isLibrary && metadata != null ? MetadataCodes(doc.Json).Distinct().ToArray() : Array.Empty<int>();
                    if (!isLibrary && (items.Length != 0 || codes.Length != 0)) catalog.Preview(effective);
                    foreach (int code in codes)
                    {
                        if (!metadata.TryGetValue(code, out var docs)) metadata.Add(code, docs = new List<Document>());
                        docs.Add(doc);
                    }
                    references.AddRange(items);
                }
                catch (Exception e) when (e is JsonException || e is KeyNotFoundException ||
                    e is IOException || e is UnauthorizedAccessException || e is OverflowException)
                {
                    if (isLibrary && (e is IOException || e is UnauthorizedAccessException)) throw;
                    if (isLibrary) Debug.LogWarning("Cannot read custom card " + path + ": " + e.Message);
                    else bad.Add(path);
                    // Deck errors are surfaced separately by the deck picker.
                }
            }
        }
    }
}
