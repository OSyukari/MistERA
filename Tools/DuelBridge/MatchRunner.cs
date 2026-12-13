using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Program
{
    private sealed record Opening(bool shuffle, string first, uint? seed);

    // Separate the coin toss from both hands. Switching who starts must
    // reproduce the same cards, even if the two decks have different sizes.
    private static uint NewSeed() => (uint)RandomNumberGenerator.GetInt32(1,int.MaxValue);

    private static LiveSession StartMatch(JsonElement template, string[] controls, Opening request)
    {
        if (request == null) return new LiveSession(template,controls);
        uint seed = request.seed ?? NewSeed();
        if (seed == 0) throw new ArgumentException("Choose a positive shuffle seed.");
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes,seed);
        byte[] entropy = SHA256.HashData(bytes);
        int starter = request.first switch {
            "p1" => 0, "p2" => 1, "random" => entropy[8] & 1,
            _ => throw new ArgumentException("Choose p1, p2 or random as the starting player.")
        };
        var spec = JsonNode.Parse(template.GetRawText()).AsObject();
        if (spec["turn"]?.GetValue<int>() != 1 || spec["phase"]?.GetValue<string>() != "MP1" ||
            spec["players"] is not JsonArray { Count:2 } players)
            throw new ArgumentException("Opening settings require a fresh turn-one setup.");
        spec["seed"] = seed;
        spec["active"] = starter;
        for (int seat = 0; seat < 2; seat++)
        {
            var side = players[seat];
            if (side?["cards"] is not JsonArray cards || cards.Count > 75 ||
                side["summons"]?.GetValue<int>() > 0 || side["normalUsed"]?.GetValue<bool>() == true ||
                cards.Any(c => c?["zone"]?.GetValue<string>() is not ("Hand" or "Deck" or "ExtraDeck")))
                throw new ArgumentException("Use the saved setup directly to keep an existing field.");
            if (!request.shuffle) continue;
            var main = cards.Where(c => c["zone"].GetValue<string>() != "ExtraDeck").ToArray();
            if (main.Length < 5 || main.Any(c => c["top"] != null))
                throw new ArgumentException("Shuffling requires at least five main-deck cards and no pinned draws.");
            // Shuffle references only. Stable physical slots let a restart deal
            // from the saved hand + deck without keeping another template.
            new Random(BinaryPrimitives.ReadInt32LittleEndian(entropy.AsSpan(4*seat))).Shuffle(main);
            for (int i = 0; i < main.Length; i++) main[i]["zone"] = i < 5 ? "Hand" : "Deck";
        }
        return new LiveSession(JsonSerializer.SerializeToElement(spec),controls,request with {seed=seed});
    }

    // Match the editor's default opening hands and card order.
    private static JsonElement DefaultMatch(uint seed)
    {
        var db = TwinDeck();
        object Side(params int[] hand) => new {
            life = 8000, cards = db.data.Where(c => c.copies > 0)
                .SelectMany(c => Enumerable.Range(0,c.copies).Select(i => new {
                    c.id, zone = c.recipe != null ? "ExtraDeck" : i < hand.Count(id => id == c.id) ? "Hand" : "Deck"
                })).ToArray()
        };
        return JsonSerializer.SerializeToElement(new {
            name = "Evil Twin mirror", turn = 1, active = 0, phase = "MP1", seed,
            players = new[] { Side(36326160,54257392,14558128,10045474,80801743),
                              Side(73810864,37582948,61976639,60764609,98567237) }
        });
    }

    private static int MatchMain(string[] args)
    {
        if (args[0] == "matches")
        {
            // Each atomic summary is one index entry. No shared append lock or stale duplicates.
            if (!Directory.Exists(MatchRoot)) return 0;
            foreach (var path in Directory.EnumerateFiles(MatchRoot,"summary.json",SearchOption.AllDirectories)
                .OrderDescending(StringComparer.Ordinal))
            {
                string summary = ReadArchive(path);
                if (args.Skip(1).All(t => summary.Contains(t,StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine(summary);
            }
            return 0;
        }
        if (args[0] == "verify-match" && args.Length == 2)
        {
            var session = LiveSession.Restore(JsonSerializer.Deserialize<DuelSave>(ReadArchive(args[1])));
            Console.WriteLine(JsonSerializer.Serialize(session.Verified()));
            return 0;
        }
        const string usage = "match [--setup mirror.json] [--hands shuffle|preset] [--first p1|p2|random] " +
            "[--seed N] [--turns N] [--steps 1..2048] [--count N] [--p1 bot|idle] [--p2 bot|idle]";
        if (args[0] != "match" || args.Length % 2 != 1) throw new ArgumentException(usage);
        uint? seed = null;
        int turns = 20, steps = 2048, count = 1;
        string setup = null, hands = null, starter = null;
        string[] controls = ["bot","bot"];
        for (int i = 1; i < args.Length; i += 2)
        {
            string value = args[i+1];
            switch (args[i])
            {
                case "--setup": setup = ReadArchive(value); break;
                case "--hands": hands = value; break;
                case "--first": starter = value; break;
                case "--p1": controls[0] = value; break;
                case "--p2": controls[1] = value; break;
                case "--seed": seed = uint.Parse(value); break;
                case "--turns": turns = int.Parse(value); break;
                case "--steps": steps = int.Parse(value); break;
                case "--count": count = int.Parse(value); break;
                default: throw new ArgumentException(usage);
            }
        }
        if (turns < 1 || steps is < 1 or > 2048 || count < 1 || seed == 0 ||
            hands is not (null or "shuffle" or "preset") || controls.Any(x => x is not ("bot" or "idle")))
            throw new ArgumentException(usage);
        var spec = setup == null ? JsonSerializer.SerializeToNode(DefaultMatch(seed ?? NewSeed())) : JsonNode.Parse(setup);
        var savedOpening = spec?["opening"]?.Deserialize<Opening>();
        if (spec?["setup"] != null) spec = spec["setup"];
        uint first = seed ?? spec?["seed"]?.GetValue<uint>() ?? throw new ArgumentException(usage);
        if ((long)first + count - 1 > uint.MaxValue) throw new ArgumentException("Seed range overflow.");
        for (uint i = 0; i < count; i++)
        {
            spec["seed"] = first + i;
            var template = JsonSerializer.SerializeToElement(spec);
            // Preserve the exact supplied position until a fresh deal is requested.
            // Changing a recorded opening seed reruns its original deal and coin toss.
            bool redeal = savedOpening != null && savedOpening.seed != first+i;
            LiveSession session;
            if (setup != null && hands == null && starter == null && !redeal)
                session = new LiveSession(template,controls,savedOpening);
            else
            {
                bool shuffle = hands == null ? (savedOpening?.shuffle ?? (setup == null)) : hands == "shuffle";
                string who = starter ?? savedOpening?.first ?? (setup == null ? "random" :
                    template.GetProperty("active").GetInt32() == 1 ? "p2" : "p1");
                session = StartMatch(template,controls,new Opening(shuffle,who,first+i));
            }
            session.Run(turns,steps);
        }
        return 0;
    }

    private sealed partial class LiveSession
    {
        internal object Verified() => new { verified = commands.Count, cursor = index, result = point.result };
        internal void Run(int turns, int steps)
        {
            Persist("headless");
            Console.WriteLine(Path.Combine(MatchRoot,archive.DatePath,archive.id));
            Console.WriteLine($"Seed {origin.Seed} · P{point.actor+1} starts · " +
                (opening?.shuffle == true ? "Shuffled hands" : "Preset hands"));
            while (true)
            {
                try { Step(-1,null); }
                catch (Exception)
                {
                    Persist("headless","simulation error");
                    throw;
                }
                string stop = point.result ?? (point.state.Turn - origin.State.Turn >= turns ? "turn limit" :
                    index >= steps ? "step limit" : null);
                Persist("headless",stop);
                if (stop == null) continue;
                Console.WriteLine($"Seed {origin.Seed} · {stop} · {index} steps");
                return;
            }
        }
    }
}
