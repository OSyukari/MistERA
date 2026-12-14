using System;
using System.Linq;
using System.Text.Json;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckLiveSession()
    {
        // Exercise the same serialized session commands as the browser, including
        // restoration while priority is held and while a choice is outstanding.
        static JsonElement Call(string route, object payload) => JsonSerializer.SerializeToElement(
            LiveRequest("/api/live/" + route,JsonSerializer.Serialize(payload)));
        static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Live timeline · " + why);
        }
        static object Card(int id, string zone = "Hand") => new { id, zone };
        static JsonElement Start(object[] mine, object[] other) => Call("start", new {
            setup = new { name = "Live test", seed = 137, turn = 1, active = 0, phase = "MP1", players = new[] {
                new { life = 8000, cards = mine }, new { life = 8000, cards = other }
            } }, modes = new[] {"player","player"}
        });
        const int ki = 36326160, lil = 73810864, ash = 14558128, lurrie = 97651498;
        var game = Start([Card(ki),Card(lil,"Deck")],[Card(ash)]);
        string Token() => game.GetProperty("token").GetString();
        int Index() => game.GetProperty("index").GetInt32();
        int Actor() => game.GetProperty("actor").GetInt32();
        JsonElement[] Moves() => game.GetProperty("moves").EnumerateArray().ToArray();
        void Choose(string kind = null, string match = "")
        {
            int at = -1;
            if (kind != null)
            {
                at = Array.FindIndex(Moves(), m => m.GetProperty("kind").GetString() == kind &&
                    m.GetProperty("label").GetString().Contains(match));
                Require(at >= 0, "Missing " + kind + " " + match + " at " + Index() + " " + game.GetProperty("prompt"));
            }
            game = Call("step",new {token=Token(),action=at});
        }
        void Reload()
        {
            var restored = Call("load",new {save = game.GetProperty("save")});
            foreach (var field in new[] {"state","log","actor","prompt","moves","index","timingPass","timingAuto"})
                Require(game.GetProperty(field).GetRawText() == restored.GetProperty(field).GetRawText(), "Restoring " + field);
            game = restored;
        }
        JsonElement Calculate()
        {
            var token = Token();
            int cached = history.Count;
            var result = Call("calculate",new {save = game.GetProperty("save")});
            Require(history.Count == cached && JsonSerializer.SerializeToElement(sessions[token].View(token)).GetRawText() == game.GetRawText(),
                "Debug calculation changed a live session or the analysis cache");
            return result.GetProperty("lines");
        }
        void Timing(bool canPass, bool prompt = true)
        {
            int pass = game.GetProperty("timingPass").GetInt32();
            Require((pass >= 0) == canPass && (!canPass || Moves()[pass].GetProperty("kind").GetString() == "pass") &&
                game.GetProperty("timingAuto").GetBoolean() == prompt,
                "Timing at " + game.GetProperty("prompt") + " for P" + (Actor()+1));
        }
        Timing(false);
        Require(Calculate().EnumerateArray().Any(l => l.GetProperty("steps").ToString().Contains("Normal summon")),
            "Debug opening continuation");
        Choose("normal");
        Timing(true); // Optional summon trigger.
        Choose("activate","partner");
        Timing(true); // Response to a chain.
        Require(!game.GetProperty("canCalculate").GetBoolean(),"Calculation exposed during a pending chain");
        Require(Actor()==1,"Opponent response");
        int atChain = Index();
        Reload();
        Choose("activate","Ash");
        Choose();
        Choose();
        Require(game.GetProperty("log").ToString().Contains("negated"),"Reverse chain resolution");
        game = Call("seek",new {token=Token(),index=atChain});
        Reload();
        Choose("pass");
        Choose();
        Timing(false); // Required selection, even with timing Off.
        Require(Actor()==0 && game.GetProperty("log").GetArrayLength()==Index()+1,"New branch");
        Require(Moves().Any(m => m.GetProperty("choiceId").GetInt32() == lil) &&
            game.GetProperty("state").GetProperty("cards").EnumerateArray()
                .All(c => c.GetProperty("zone").GetString() != "Deck" || c.GetProperty("id").GetInt32() == 0),
            "Search artwork must stay scoped to eligible choices");
        Reload();
        Choose("choice","Lil-la");
        Timing(false);
        Reload();
        Require(Moves().Length == 8 && Moves().All(m => m.GetProperty("kind").GetString()=="position" &&
            m.GetProperty("zone").GetString()=="Monster" && m.GetProperty("position").GetInt32() is >= 1 and <= 4 &&
            m.GetProperty("stance").GetString() is "Attack" or "Defense"), "Arrival destinations");
        var legacy = LiveSession.Restore(game.GetProperty("save").Deserialize<DuelSave>());
        legacy.Step(1,null,zoned:false);
        var prior = JsonSerializer.SerializeToElement(legacy.View("legacy"));
        var imported = Call("load",new {save=prior.GetProperty("save")});
        Require(prior.GetProperty("state").GetRawText()==imported.GetProperty("state").GetRawText() &&
            prior.GetProperty("log").GetRawText()==imported.GetProperty("log").GetRawText(), "Legacy stance replay");
        Choose("position","Monster 5 · Defense");
        Reload();
        Require(game.GetProperty("state").GetProperty("cards").EnumerateArray().Any(c =>
            c.GetProperty("id").GetInt32()==lil && c.GetProperty("position").GetInt32()==4 &&
            c.GetProperty("stance").GetString()=="Defense"),"Arrival position");

        game = Start([Card(ki), Card(10045474)], [Card(97268402)]);
        Choose("normal");
        Timing(true); // Veiler on the opponent's Normal Summon.
        Choose("pass");
        Choose("set");
        Timing(true, false); // A legal Veiler with no matching hint.
        int quiet = Index();
        Reload();
        game = Call("mode", new {token=Token(),player=1,mode="idle"});
        Timing(false);
        game = Call("mode", new {token=Token(),player=1,mode="player"});
        Timing(true, false);
        game = Call("step", new {token=Token(),action=game.GetProperty("timingPass").GetInt32()});
        Timing(false);
        Choose("phase","End");
        Timing(true); // Last opportunity in Main Phase.
        Reload();
        game = Call("seek", new {token=Token(),index=quiet});
        Timing(true, false);
        game = Call("seek", new {token=Token(),index=quiet+2});
        Timing(true);

        game = Start([Card(ki),Card(ki),Card(ki),Card(lil),Card(lil),Card(lil),Card(lurrie)],[Card(ki,"Deck")]);
        Choose("phase","End");
        Choose();
        Choose("phase","Draw");
        Choose("discard","Lurrie");
        Timing(false); // Mandatory trigger.
        Require(Moves().Length == 1 && Moves()[0].GetProperty("kind").GetString()=="activate","Mandatory discard trigger");
        Choose("activate");
        Choose();
        Choose("position","Defense");
        Choose("phase","Draw");
        Choose();
        Require(game.GetProperty("state").GetProperty("turn").GetInt32()==2 && Actor()==1,"New turn");
        Reload();
        Choose("phase","Standby");
        Choose();
        Choose("phase","Main Phase 1");
        Choose();
        Require(Calculate().EnumerateArray().Any(l => l.GetProperty("steps").ToString().Contains("Ki-sikil")),
            "Debug continuation from the second seat after its draw");
        game = Start([new {id=6636319,zone="Monster",position=0,stance="Attack",proper=true,special=true},
            Card(lil,"Deck"),Card(lil,"Deck"),Card(ki,"Deck"),Card(36609519,"ExtraDeck")],
            [Card(81078880,"Deck")]);
        var costs = Moves().Where(m => m.GetProperty("ability").GetString() == "watch").ToArray();
        Require(costs.Select(m => m.GetProperty("cost").GetInt32()).Order().SequenceEqual(new[] {1,2,4}) &&
            costs.All(m => m.GetProperty("costId").GetInt32() == (m.GetProperty("cost").GetInt32() == 4 ? 0 : lil)),
            "Only legal own-deck cost copies carry private identity hints");
        JsonElement Tile(int slot) => game.GetProperty("state").GetProperty("cards").EnumerateArray()
            .Single(c => c.GetProperty("slot").GetInt32() == slot);
        Require(new[] {1,2,3,5}.All(i => Tile(i).GetProperty("hidden").GetBoolean() &&
            Tile(i).GetProperty("id").GetInt32() == 0), "Deck snapshots must remain masked");
        int secondCopy = Array.FindIndex(Moves(),m => m.GetProperty("cost").GetInt32() == 2);
        game = Call("step",new {token=Token(),action=secondCopy});
        Require(Tile(2).GetProperty("zone").GetString() == "Graveyard" &&
            Tile(1).GetProperty("zone").GetString() == "Deck", "Pay the selected physical copy");
        Reload();
        Console.WriteLine("Passed live timeline, chain saves, alternate branch, discard trigger, turn transfer and deck cost checks.");
    }
}
