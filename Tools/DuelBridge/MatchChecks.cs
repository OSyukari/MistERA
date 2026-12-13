using System;
using System.IO;
using System.Linq;
using System.Text.Json;

internal sealed partial class Program
{
    private static void CheckMatches()
    {
        CheckOpenings();
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Match log · " + message);
        }
        var setup = DefaultMatch(137);
        var session = new LiveSession(setup,["bot","bot"]);
        var control = new LiveSession(setup,["bot","bot"]);
        var root = Path.Combine(Bridge,"obj","match-checks",Guid.NewGuid().ToString("N"));
        void Write() => session.Persist("check",root:root);
        Write();
        // Exercise the Windows rename collision with a concurrent outside reader.
        using (var reader = File.OpenRead(Find("summary.json").Single()))
        {
            var release = System.Threading.Tasks.Task.Run(() => {
                System.Threading.Thread.Sleep(75);
                reader.Dispose();
            });
            Write();
            release.GetAwaiter().GetResult();
        }
        for (int i = 0; i < 5; i++)
        {
            if (i == 2) session.SetMode(1,"idle");
            session.Step(-1,null);
            control.Step(-1,null);
            if (i == 2) session.SetMode(1,"bot");
            Write();
        }
        string[] Find(string name) => Directory.GetFiles(root,name,SearchOption.AllDirectories);
        string Read(string name) => File.ReadAllText(Find(name).Single());
        var save = JsonSerializer.Deserialize<DuelSave>(Read("match.json"));
        Require(save.commands[4].trace?.decision.rule == "planned-choice",
            "Changing the other controller lost the pending partner choice");
        var restored = LiveSession.Restore(save);
        JsonElement View(LiveSession s) => JsonSerializer.SerializeToElement(s.View("test"));
        Require(View(session).GetProperty("state").GetRawText() == View(control).GetProperty("state").GetRawText(),
            "Recording changed the state");
        Require(View(session).GetProperty("log").GetRawText() == View(restored).GetProperty("log").GetRawText(),
            "Trace replay");
        var rows = File.ReadAllLines(Find("decisions.jsonl").Single());
        Require(rows.Length > 0 && rows.Length == save.commands.Count(c => c.trace != null),"Missing trace");
        foreach (string row in rows)
        {
            var r = JsonSerializer.Deserialize<JsonElement>(row);
            Require(r.GetProperty("before").GetProperty("frame").GetProperty("cards").GetArrayLength() > 0 &&
                r.GetProperty("engine").GetString() == EngineVersion && !r.GetProperty("inherited").GetBoolean() &&
                r.GetProperty("move").GetProperty("kind").GetString().Length > 0 &&
                r.GetProperty("after").GetProperty("frame").GetProperty("turn").GetInt32() == 1 &&
                r.GetProperty("decision").GetProperty("reason").GetString().Length > 0,"Incomplete trace");
        }
        Require(Read("report.md").Contains("legal options") && Read("summary.json").Contains("incomplete"),"Partial report");
        session.Seek(2);
        Write();
        string original = Read("match.json");
        session.Step(-1,null);
        Write();
        Require(Find("match.json").Length == 2 && Find("match.json").Any(f => File.ReadAllText(f) == original),
            "Branch overwrote original");
        Require(Find("decisions.jsonl").Any(f => File.ReadLines(f).First().Contains("\"inherited\":true")),
            "Missing branch provenance");
        var import = save.commands[0];
        save.commands[0] = import with {trace = import.trace with {engine = "previous"}};
        var loaded = LiveSession.Restore(save);
        loaded.Persist("check",root:root);
        Require(Find("decisions.jsonl").Any(f => File.ReadLines(f).First().Contains("\"engine\":\"previous\"")),
            "Imported decision attributed to current engine");
        Console.WriteLine("Passed match archive, replay, decision and branch checks.");
    }

    private static void CheckOpenings()
    {
        static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("New duel · " + why);
        }
        var template = DefaultMatch(137);
        static JsonElement View(LiveSession game) => JsonSerializer.SerializeToElement(game.View("opening"));
        static DuelSave Save(LiveSession game) => View(game).GetProperty("save").Deserialize<DuelSave>();
        static int[] Cards(JsonElement setup, int seat, string zone) =>
            setup.GetProperty("players")[seat].GetProperty("cards").EnumerateArray()
                .Where(c => c.GetProperty("zone").GetString() == zone)
                .Select(c => c.GetProperty("id").GetInt32()).ToArray();
        LiveSession Open(string first, uint? seed = 137, bool shuffle = true) =>
            StartMatch(template,["idle","idle"],new Opening(shuffle,first,seed));

        var second = Open("p2");
        var deal = Save(second);
        var opposite = Save(Open("p1"));
        var changed = Save(Open("p2",138));
        var preset = Save(Open("p2",137,false));
        for (int seat = 0; seat < 2; seat++)
        {
            var hand = Cards(deal.setup,seat,"Hand");
            Require(hand.Length == 5 && Cards(deal.setup,seat,"Deck").Length == 35 &&
                Cards(deal.setup,seat,"ExtraDeck").SequenceEqual(Cards(template,seat,"ExtraDeck")),
                "main and extra deck sizes");
            Require(hand.SequenceEqual(Cards(opposite.setup,seat,"Hand")) &&
                !hand.SequenceEqual(Cards(changed.setup,seat,"Hand")), "seed or starter changed the wrong cards");
            Require(Cards(preset.setup,seat,"Hand").SequenceEqual(Cards(template,seat,"Hand")),
                "preset hands changed");
        }
        var random = Save(Open("random",null));
        var restart = Save(StartMatch(random.setup,random.modes,random.opening));
        Require(random.opening.seed > 0 && random.setup.GetRawText() == restart.setup.GetRawText(),
            "same-seed restart changed the random opener or hands");
        var start = View(second);
        Require(start.GetProperty("actor").GetInt32() == 1 &&
            start.GetProperty("log")[0].GetProperty("label").GetString().Contains("P2"), "P2 starter rotated");
        for (int i = 0; i < 20 && View(second).GetProperty("state").GetProperty("turn").GetInt32() == 1; i++)
            second.Step(-1,null);
        var state = View(second).GetProperty("state");
        int InHand(int seat) => state.GetProperty("cards").EnumerateArray().Count(c =>
            c.GetProperty("player").GetInt32() == seat && c.GetProperty("zone").GetString() == "Hand");
        Require(state.GetProperty("turn").GetInt32() == 2 && state.GetProperty("active").GetInt32() == 0 &&
            InHand(0) == 6 && InHand(1) == 5, "only the second player draws on turn two");
        Require(View(LiveSession.Restore(Save(second))).GetProperty("state").GetRawText() == state.GetRawText(),
            "restoring a P2 opening changed the draw");
        var legacy = new LiveSession(preset.setup,["idle","idle"]);
        Require(View(legacy).GetProperty("actor").GetInt32() == 0 && Save(legacy).opening == null,
            "legacy setup lost its rotated seat convention");
        var asymmetric = JsonSerializer.SerializeToElement(new {
            name="Legacy seats", seed=123, turn=1, phase="MP1", active=1, players = new[] {
                new {life=6500,cards=new[] {new {id=36326160,zone="Hand"}}},
                new {life=7300,cards=new[] {new {id=73810864,zone="Hand"}}}
            }
        });
        var root = Path.Combine(Bridge,"obj","match-checks",Guid.NewGuid().ToString("N"));
        new LiveSession(asymmetric,["idle","idle"]).Persist("check",root:root);
        var summary = JsonSerializer.Deserialize<JsonElement>(ReadArchive(
            Directory.GetFiles(root,"summary.json",SearchOption.AllDirectories).Single()));
        Require(summary.GetProperty("openingHands")[0][0].GetInt32() == 73810864 &&
            summary.GetProperty("decks")[0][0].GetProperty("id").GetInt32() == 73810864,
            "legacy archive deck order disagrees with opening hands");
        var fixedSeats = View(StartMatch(asymmetric,["player","player"],new Opening(false,"p2",123)));
        Require(fixedSeats.GetProperty("state").GetProperty("life")[1].GetInt32() == 7300 &&
            fixedSeats.GetProperty("actor").GetInt32() == 1 &&
            fixedSeats.GetProperty("moves").EnumerateArray().Any(m => m.GetProperty("label").GetString().Contains("Lil-la")),
            "starting player lost their original cards or life points");
        Console.WriteLine("Passed shuffled hands, preset hands, starter, same-seed restart and turn-two draw checks.");
    }
}
