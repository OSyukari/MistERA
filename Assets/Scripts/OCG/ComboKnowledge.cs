using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Library = MistEra.Duels.DeckAnalysis.ComponentLibrary;
using Module = MistEra.Duels.DeckAnalysis.ComponentLibrary.Module;
using Play = MistEra.Duels.DeckAnalysis.ComboPlay;
using Decision = MistEra.Duels.DeckAnalysis.Decision;
using Kind = MistEra.Duels.DeckAnalysis.PlayKind;

namespace MistEra.Duels
{
    // Unlike the portable component library, these branches refer to physical slots.
    // Change the version for incompatible search rules or binary format changes.
    internal sealed class OpeningMemory
    {
        internal sealed class Node
        {
            internal int parent;
            internal Play play;
            internal string hand;
            internal bool done;
        }

        internal sealed class Winner
        {
            internal string hand, board;
            internal Play[] plays;
        }

        internal readonly List<Node> nodes = new List<Node>();
        internal readonly List<Winner> winners = new List<Winner>();
        // Fully explored branches no longer need their physical plays. Roots
        // still need an exact key so a restart cannot enqueue them again.
        internal long retired;
        internal readonly HashSet<string> completedHands = new HashSet<string>(StringComparer.Ordinal);
        internal bool limited;
        internal int[] slots;
        internal string identity, fingerprint;
        internal OpeningMemory prior;

        const string LegacyPrefix = "Opening.v2.";
        const int LegacyNodes = 65536, LegacyBytes = 16 * 1024 * 1024;
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
        const string Prefix = "Opening.v3.";
        internal const int MaxNodes = 2 * LegacyNodes;
        const int MaxBytes = 2 * LegacyBytes;
#else
        const string Prefix = LegacyPrefix;
        internal const int MaxNodes = LegacyNodes;
        const int MaxBytes = LegacyBytes;
#endif
        const int MaxFiles = 32, DigestSize = 32, MaxWinners = 128, MaxGroup = 1024, MaxSlot = 65534;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        readonly string path;

        OpeningMemory(string path) { this.path = path; }

        static bool CacheError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Security.SecurityException or CryptographicException or JsonException or ArgumentException or
            FormatException or OverflowException or NotSupportedException;

        static string Digest(string text)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes(text))).Replace("-", "");
        }

        internal static OpeningMemory Load(string directory, CardsDB deck, CancellationToken token, string identity = null)
        {
            token.ThrowIfCancellationRequested();
            identity ??= "";
            var ids = new List<int>();
            var active = new CardsDB { data = new List<CardsDB.CardInfo>() };
            foreach (var card in deck.data)
            {
                if (card.copies <= 0) continue;
                if (card.copies > MaxSlot + 1 - ids.Count)
                    return new OpeningMemory(null) { identity = identity, slots = Array.Empty<int>(), limited = true };
                active.data.Add(card);
                for (int i = 0; i < card.copies; i++) ids.Add(card.id);
            }
            string path = null, fingerprint = null;
            OpeningMemory prior = null;
            try
            {
                // Serialize the selected definitions in slot order without preparing
                // or changing any shared catalog objects. Copies are part of CardInfo.
                fingerprint = Digest(active.ToJson());
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(directory))
                {
                    string key = identity.Length == 0 ? "anon." + fingerprint : "deck." + Digest(identity);
                    path = Path.Combine(directory, Prefix + key + ".bin");
                    var saved = Read(path, path, identity, token);
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                    // Validate the original name in its signed header. Redirect
                    // future writes to v3 only, leaving the v2 snapshot untouched.
                    saved ??= Read(Path.Combine(directory, LegacyPrefix + key + ".bin"), path, identity, token);
#endif
                    if (saved != null)
                    {
                        if (saved.fingerprint == fingerprint)
                        {
                            if (ids.SequenceEqual(saved.slots)) return saved;
                        }
                        // After an edit only replayable winners may carry over.
                        // The caller remaps slots and validates them on the new deck.
                        else if (identity.Length != 0) prior = saved;
                    }
                }
            }
            catch (Exception e) when (CacheError(e)) { token.ThrowIfCancellationRequested(); }
            return new OpeningMemory(path) { identity = identity, fingerprint = fingerprint, slots = ids.ToArray(),
                prior = prior, limited = fingerprint == null };
        }

        static IEnumerable<FileInfo> Files(string directory) =>
            new DirectoryInfo(directory).EnumerateFiles(Prefix + "*.bin")
                .Where(file => file.Name.Length == Prefix.Length + 5 + 64 + 4);

        internal bool Save(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (path == null || nodes.Count > MaxNodes || winners.Count > MaxWinners ||
                retired < completedHands.Count || retired > long.MaxValue - MaxNodes) return false;
            try
            {
                string directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);
                if (!File.Exists(path) && Files(directory).Skip(MaxFiles - 1).Any()) return false;
                using var buffer = new MemoryStream();
                using var output = new BinaryWriter(buffer, Utf8, true);
                WriteText(output, identity ?? "", 1024);
                WriteText(output, fingerprint, 64);
                WriteText(output, Path.GetFileName(path), 128);
                output.Write(limited);
                output.Write(slots.Length);
                foreach (int id in slots) output.Write(id);
                output.Write(nodes.Count);
                foreach (var node in nodes)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(node.parent);
                    output.Write(node.done);
                    if (node.parent == -1) WriteText(output, node.hand, 1024);
                    else WritePlay(output, node.play);
                    if (buffer.Length > MaxBytes - DigestSize) return false;
                }
                output.Write(winners.Count);
                foreach (var winner in winners)
                {
                    token.ThrowIfCancellationRequested();
                    WriteText(output, winner.hand, 1024);
                    WriteText(output, winner.board, 4096);
                    if (winner.plays.Length > ComboTraining.Depth) return false;
                    output.Write(winner.plays.Length);
                    foreach (var play in winner.plays)
                    {
                        WritePlay(output, play);
                        if (buffer.Length > MaxBytes - DigestSize) return false;
                    }
                }
#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
                output.Write(retired);
                output.Write(completedHands.Count);
                foreach (string hand in completedHands)
                {
                    token.ThrowIfCancellationRequested();
                    WriteText(output, hand, 1024);
                    if (buffer.Length > MaxBytes - DigestSize) return false;
                }
#endif
                if (buffer.Length > MaxBytes - DigestSize) return false;
                using var hash = SHA256.Create();
                var digest = hash.ComputeHash(buffer.GetBuffer(), 0, (int)buffer.Length);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        buffer.WriteTo(file);
                        file.Write(digest, 0, digest.Length);
                    }
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                    return true;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            catch (Exception e) when (CacheError(e)) { token.ThrowIfCancellationRequested(); return false; }
        }

        static OpeningMemory Read(string path, string destination, string identity, CancellationToken token)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                bool legacy = Path.GetFileName(path).StartsWith(LegacyPrefix, StringComparison.Ordinal);
                if (file.Length <= DigestSize || file.Length > (legacy ? LegacyBytes : MaxBytes)) return null;
                token.ThrowIfCancellationRequested();
                using var header = new BinaryReader(file, Utf8, true);
                var bytes = header.ReadBytes((int)file.Length - DigestSize);
                using var hash = SHA256.Create();
                if (!hash.ComputeHash(bytes).SequenceEqual(header.ReadBytes(DigestSize))) return null;
                using var input = new BinaryReader(new MemoryStream(bytes), Utf8);
                var result = new OpeningMemory(destination) { identity = ReadText(input, 1024), fingerprint = ReadText(input, 64) };
                if (result.identity != identity || result.fingerprint.Length != 64 ||
                    !result.fingerprint.All(Uri.IsHexDigit)) return null;
                if (ReadText(input, 128) != Path.GetFileName(path)) return null;
                result.limited = Flag(input);
                result.slots = new int[Count(input, MaxSlot + 1)];
                for (int i = 0; i < result.slots.Length; i++)
                {
                    result.slots[i] = input.ReadInt32();
                    if (result.slots[i] <= 0) return null;
                }
                int count = Count(input, legacy ? LegacyNodes : MaxNodes);
                var depths = new int[count];
                for (int i = 0; i < count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var node = new Node { parent = input.ReadInt32(), done = Flag(input) };
                    if (node.parent == -1) node.hand = ReadHand(input);
                    else
                    {
                        if ((uint)node.parent >= i || depths[node.parent] >= ComboTraining.Depth) return null;
                        depths[i] = depths[node.parent] + 1;
                        node.play = ReadPlay(input);
                    }
                    result.nodes.Add(node);
                }
                count = Count(input, MaxWinners);
                for (int i = 0; i < count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var winner = new Winner { hand = ReadHand(input), board = ReadText(input, 4096),
                        plays = new Play[Count(input, ComboTraining.Depth)] };
                    for (int j = 0; j < winner.plays.Length; j++) winner.plays[j] = ReadPlay(input);
                    result.winners.Add(winner);
                }
                if (!legacy)
                {
                    result.retired = input.ReadInt64();
                    if (result.retired < 0 || result.retired > long.MaxValue - MaxNodes) return null;
                    // Each hand requires at least its byte length. Never reserve
                    // a collection from an untrusted count in a truncated file.
                    count = Count(input, (int)(bytes.Length - input.BaseStream.Position) / sizeof(int));
                    if (count > result.retired) return null;
                    for (int i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!result.completedHands.Add(ReadHand(input))) return null;
                    }
                    foreach (var node in result.nodes)
                        if (node.parent == -1 && result.completedHands.Contains(node.hand)) return null;
                }
                return input.BaseStream.Position == bytes.Length ? result : null;
            }
            catch (Exception e) when (CacheError(e)) { token.ThrowIfCancellationRequested(); return null; }
        }

        static int Count(BinaryReader input, int max)
        {
            int n = input.ReadInt32();
            if ((uint)n > max) throw new InvalidDataException();
            return n;
        }

        static bool Flag(BinaryReader input) => input.ReadByte() switch {
            0 => false, 1 => true, _ => throw new InvalidDataException() };

        static void WriteText(BinaryWriter output, string text, int limit)
        {
            if (text.Length > limit) throw new InvalidDataException();
            var bytes = Utf8.GetBytes(text);
            output.Write(bytes.Length);
            output.Write(bytes);
        }

        static string ReadText(BinaryReader input, int limit)
        {
            int length = Count(input, 3 * limit);
            var bytes = input.ReadBytes(length);
            if (bytes.Length != length) throw new InvalidDataException();
            string text = Utf8.GetString(bytes);
            if (text.Length > limit) throw new InvalidDataException();
            return text;
        }

        static string ReadHand(BinaryReader input)
        {
            string text = ReadText(input, 1024);
            if (text.Length != 0)
                foreach (var part in text.Split(','))
                    if (!int.TryParse(part, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out _)) throw new InvalidDataException();
            return text;
        }

        // Keep null distinct from empty groups. Slot -1 denotes a skipped choice.
        static void WriteGroup(BinaryWriter output, int[] values)
        {
            if (output.BaseStream.Position > MaxBytes - DigestSize) throw new InvalidDataException();
            if (values == null) { output.Write(-1); return; }
            if (values.Length > MaxGroup) throw new InvalidDataException();
            output.Write(values.Length);
            foreach (int slot in values) output.Write(slot);
        }

        static int[] ReadGroup(BinaryReader input)
        {
            int n = input.ReadInt32();
            if (n == -1) return null;
            if ((uint)n > MaxGroup) throw new InvalidDataException();
            var values = new int[n];
            for (int i = 0; i < n; i++) values[i] = Count(input, MaxSlot);
            return values;
        }

        static void WritePlay(BinaryWriter output, Play p)
        {
            var a = p.activation;
            output.Write((byte)p.kind);
            output.Write(p.source);
            output.Write(p.cardId);
            output.Write(a.source);
            output.Write(a.abilityIndex);
            output.Write(a.cost);
            output.Write(a.target);
            output.Write(a.costId);
            output.Write(a.secondTarget);
            WriteGroup(output, a.costs);
            WriteGroup(output, a.targets);
            WriteGroup(output, p.materials);
            if (p.choices.Length > MaxGroup) throw new InvalidDataException();
            output.Write(p.choices.Length);
            foreach (var d in p.choices)
            {
                output.Write(d.slot);
                output.Write(d.accept);
                WriteGroup(output, d.group);
                output.Write(d.selectedId);
            }
        }

        static Play ReadPlay(BinaryReader input)
        {
            int Slot()
            {
                int slot = input.ReadInt32();
                if (slot < -1 || slot > MaxSlot) throw new InvalidDataException();
                return slot;
            }
            var p = new Play { kind = (Kind)input.ReadByte(), source = Count(input, MaxSlot), cardId = input.ReadInt32() };
            if (p.kind > Kind.Position || p.cardId <= 0) throw new InvalidDataException();
            p.activation = new Activation(Count(input, MaxSlot), Count(input, MaxSlot), Slot(), Slot(),
                Count(input, int.MaxValue), Slot(), ReadGroup(input), ReadGroup(input));
            if (p.kind == Kind.Activate && p.activation.source != p.source) throw new InvalidDataException();
            p.materials = ReadGroup(input);
            int count = Count(input, MaxGroup);
            if (count > 0) p.choices = new Decision[count];
            for (int i = 0; i < count; i++)
                p.choices[i] = new Decision(Slot(), Flag(input), ReadGroup(input), Count(input, int.MaxValue));
            return p;
        }
    }

    // Player calculations share generic steps across decks and saves. No physical
    // slots, deck lists, hands, targets requested by the user or save IDs are stored.
    internal static class ComboKnowledge
    {
        internal const string Filename = "ComboKnowledge.v1.json";
        const int MaxRoutes = 8192, MaxLinks = 64, MaxBytes = 16 * 1024 * 1024;
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        static readonly JsonSerializerSettings settings = new JsonSerializerSettings {
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            DateParseHandling = DateParseHandling.None, MaxDepth = 16
        };

        // A published snapshot is immutable. An in-flight reader can finish binding
        // its own library while another worker adds discoveries for a different deck.
        static FileInfo cachedFile;
        static List<Module> snapshot;

        internal static Library Load(string directory, DeckAnalysis graph, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(directory)) return new Library(graph);
            try
            {
                List<Module> modules;
                gate.Wait(token);
                try { modules = Read(Path.Combine(directory, Filename), token); }
                finally { gate.Release(); }
                token.ThrowIfCancellationRequested();
                var result = new Library(graph);
                if (modules.Count > 0) result.BindModules(modules, true, token);
                return result;
            }
            catch (Exception e) when (CacheError(e))
            {
                token.ThrowIfCancellationRequested();
                return new Library(graph);
            }
        }

        internal static void Store(string directory, Library learned, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(directory) || learned.Count == 0) return;
            try
            {
                var additions = learned.BuildModules(null, token);
                if (additions.Count == 0) return;
                string path = Path.Combine(directory, Filename);
                gate.Wait(token);
                try
                {
                    var next = Merge(Read(path, token), additions, token);
                    if (next == null) return;
                    Directory.CreateDirectory(directory);
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var output = new StreamWriter(temp, false, new UTF8Encoding(false)))
                        using (var writer = new JsonTextWriter(output))
                        {
                            var serializer = JsonSerializer.Create(settings);
                            writer.WriteStartArray();
                            foreach (var entry in next)
                            {
                                token.ThrowIfCancellationRequested();
                                serializer.Serialize(writer, entry);
                            }
                            writer.WriteEndArray();
                        }
                        if (new FileInfo(temp).Length > MaxBytes) return;
                        token.ThrowIfCancellationRequested();
                        if (File.Exists(path)) File.Replace(temp, path, null);
                        else File.Move(temp, path);
                        // The next reader binds a fresh copy of the persisted data,
                        // with no alias to the submitting library's arrays.
                        cachedFile = null;
                        snapshot = null;
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                finally { gate.Release(); }
            }
            catch (Exception e) when (CacheError(e))
            {
                // A read-only or unavailable cache must not discard the calculated routes.
                token.ThrowIfCancellationRequested();
            }
        }

        static bool CacheError(Exception e) => e is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or JsonException or ArgumentException or FormatException or OverflowException or NotSupportedException;

        static List<Module> Read(string path, CancellationToken token)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > MaxBytes) return new List<Module>();
            if (cachedFile != null && cachedFile.FullName == file.FullName &&
                cachedFile.LastWriteTimeUtc == file.LastWriteTimeUtc && cachedFile.Length == file.Length)
                return snapshot;

            var modules = new List<Module>();
            var known = new HashSet<string>();
            try
            {
                using var input = file.OpenText();
                using var reader = new JsonTextReader(input) { MaxDepth = 16 };
                var serializer = JsonSerializer.Create(settings);
                if (!reader.Read() || reader.TokenType != JsonToken.StartArray) return modules;
                int count = 0;
                while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > MaxRoutes) return new List<Module>();
                    var m = serializer.Deserialize<Module>(reader);
                    if (!Usable(m) || !known.Add(m.name)) continue;
                    modules.Add(m);
                }
                if (reader.TokenType != JsonToken.EndArray || reader.Read()) return new List<Module>();
            }
            catch (Exception e) when (e is JsonException or ArgumentException or OverflowException or FormatException)
            {
                // Treat a truncated or malformed file as a miss. A completed calculation can replace it.
                return new List<Module>();
            }
            cachedFile = file;
            snapshot = modules;
            return modules;
        }

        // Reject oversized signatures before running the pattern matcher. Check the
        // address here too so a damaged record cannot block a later valid observation.
        static bool Usable(Module module)
        {
            if (module == null || module.version != 1 || module.name?.Length != 44 ||
                module.definitions == null || module.parts?.Count != 1) return false;
            var route = module.parts[0];
            if (route?.steps == null || route.steps.Length is < 1 or > 4 ||
                route.consumed == null || route.products == null || route.next == null ||
                route.next.Count > MaxLinks) return false;
            foreach (var step in route.steps)
                if (string.IsNullOrEmpty(step) || step.Length > 4096) return false;
            foreach (var next in route.next)
                if (next?.Length != 44) return false;
            if (!Valid(route.consumed) || !Valid(route.products)) return false;
            return module.name == Library.Address(string.Join("|", route.steps),
                new SortedSet<int>(module.definitions.Keys), module.definitions);

            bool Valid(int[][] rows)
            {
                foreach (var row in rows)
                    if (row == null || row.Length != 2 || row[0] < 0 || row[1] < 0 ||
                        row[1] > (int)CardZone.Attached || row[0] != 0 && !module.definitions.ContainsKey(row[0]))
                        return false;
                return true;
            }
        }

        // Keep unrelated modules and old definition variants until the size limit.
        // Move only new or extended observations to the end, avoiding writes on hits.
        static List<Module> Merge(List<Module> previous, Dictionary<string, Module> additions, CancellationToken token)
        {
            var result = new List<Module>(previous.Count + additions.Count);
            foreach (var old in previous)
            {
                token.ThrowIfCancellationRequested();
                if (additions.TryGetValue(old.name, out var incoming))
                {
                    var known = old.parts[0].next;
                    var links = incoming.parts[0].next;
                    foreach (var address in known)
                        if (!links.Contains(address)) links.Add(address);
                    if (links.Count != known.Count) continue;
                    additions.Remove(old.name);
                }
                result.Add(old);
            }
            if (additions.Count == 0) return null;
            foreach (var incoming in additions.Values)
            {
                var links = incoming.parts[0].next;
                if (links.Count > MaxLinks) links.RemoveRange(MaxLinks, links.Count - MaxLinks);
                result.Add(incoming);
            }
            if (result.Count > MaxRoutes) result.RemoveRange(0, result.Count - MaxRoutes);
            return result;
        }
    }
}
