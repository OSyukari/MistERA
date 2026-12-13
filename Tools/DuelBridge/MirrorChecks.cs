using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckMirror()
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Mirror · " + reason);
        }

        const string fixture = """
        {"name":"Mirror test","turn":3,"active":1,"phase":"MP1","seed":137,"players":[
          {"life":2700,"cards":[
            {"id":14558128,"zone":"Deck","top":1},
            {"id":10045474,"zone":"BackRow","position":1,"set":true},
            {"id":73810864,"zone":"Monster","position":0,"stance":"Defense","def":4000},
            {"id":9205574,"zone":"Banished","special":true,"proper":true,"returning":true}
          ]},
          {"life":4800,"summons":5,"normalUsed":true,"cards":[
            {"id":60764609,"zone":"Hand"},
            {"id":60764609,"zone":"Graveyard","used":["find"]},
            {"id":98567237,"zone":"Deck","top":2},
            {"id":36326160,"zone":"Deck","top":1},
            {"id":2463794,"zone":"BackRow","position":1,"host":5,"proper":true,"used":["special"]},
            {"id":82135803,"zone":"Monster","position":5,"stance":"Attack","proper":true,"special":true},
            {"id":46640168,"zone":"Attached","host":7},
            {"id":79559912,"zone":"Monster","position":3,"proper":true,"special":true},
            {"id":36326160,"zone":"Hand"}
          ]}
        ]}
        """;

        var scenario = Scenario.Mirror(fixture, Scripts);
        var state = scenario.State;
        Require(state.Count == 13 && state.ActivePlayer == 0 && state.Life(0) == 4800 &&
            state.Life(1) == 2700 && state.Turn == 3 && state.PhaseLabel == "MP1" &&
            state.SummonCount(0) == 5 && !state.CanNormalSummon(0, 8), "incorrect active side or counters");
        Require(scenario.OpeningHand.SequenceEqual([60764609, 36326160]) &&
            scenario.Graph[60764609].card.copies == 2 && scenario.Graph.Pieces.All(p => p.card.id != 14558128),
            "opponent inventory contaminated the active deck");
        Require(state.EquippedTo(4) == 5 && state.AttachedTo(6) == 7 && state.MonsterPosition(5) == 6 &&
            state.MonsterPosition(11) == 4 && state.Column(4) == 3 && state.Column(10) == 3 &&
            state.InDefense(11) && state.VisibleDefense(0, 11) == 4000 && state.BoardDown(10) &&
            state.VisibleId(0, 10) == 0 && state.VisibleId(1, 10) == 10045474, "positions or visibility");
        Require(!state.Fork().TryActivate(0, 0, 0, 0) &&
            Scenario.Mirror(fixture.Replace("\"find\"", ""), Scripts).State.TryActivate(0, 0, 0, 0),
            "name usage did not gate the other copy");
        var fork = state.Fork();
        Require(fork.Draw(0, 1) && fork.Zone(3) == CardZone.Hand && fork.Zone(2) == CardZone.Deck &&
            fork.Draw(1, 1) && fork.Zone(9) == CardZone.Hand && fork.Draw(0, 1) && fork.Zone(2) == CardZone.Hand,
            "pinned draw order");
        Require(fork.BoardPending(12), "missing scheduled return");
        fork.BeginPhase(Phase.End);
        Require(fork.Zone(12) == CardZone.Monster && !fork.BoardPending(12) && state.MatchesCheckpoint(state.Fork()),
            "return or fork");
        Require(Scenario.Mirror(fixture.Replace("MP1", "MP2"), Scripts).State.InSecondMain, "MP2");
        var battle = fixture.Replace("MP1", "BP");
        Require(Scenario.Mirror(battle, Scripts).State.DeclareAttack(5, 11) &&
            !Scenario.Mirror(battle.Replace("\"stance\":\"Attack\"", "\"stance\":\"Attack\",\"attacked\":true"), Scripts)
                .State.DeclareAttack(5, 11), "BP attack history");

        const string summon = """
        {"name":"Restriction","turn":1,"active":0,"phase":"MP1","seed":9,"players":[
          {"life":8000,"fiendOnly":true,"cards":[
            {"id":36326160,"zone":"Monster"},{"id":73810864,"zone":"Monster"},
            {"id":29301450,"zone":"ExtraDeck"},{"id":9205574,"zone":"ExtraDeck"}
          ]},
          {"life":8000,"cards":[{"id":14558128,"zone":"Hand"}]}
        ]}
        """;
        var restricted = Scenario.Mirror(summon, Scripts).State;
        Require(!restricted.Fork().TrySummon(0, 2, [0, 1]) && restricted.Fork().TrySummon(0, 3, [0, 1]) &&
            Scenario.Mirror(summon.Replace("true", "false"), Scripts).State.TrySummon(0, 2, [0, 1]),
            "Fiend Extra Deck restriction");

        void Reject(string original, string invalid)
        {
            string json = fixture.Replace(original, invalid);
            Require(json != fixture, "invalid negative fixture");
            try { Scenario.Mirror(json, Scripts); }
            catch (InvalidDataException) { return; }
            catch (JsonException) { return; }
            throw new InvalidOperationException($"Mirror accepted {invalid}");
        }
        Reject("\"seed\":137", "\"seed\":137,\"seed\":138");
        Reject("\"turn\":3", "\"turn\":3,\"unknown\":true");
        Reject("2700", "0");
        Reject("\"stance\":\"Defense\"", "\"stance\":\"Attack\",\"fresh\":true");
        Reject("\"stance\":\"Defense\"", "\"stance\":\"Defense\",\"fresh\":true,\"special\":true");
        Reject("MP1", "End");
        Reject("14558128", "27204312");
        Reject("\"top\":2", "\"top\":3");
        Reject("\"top\":2", "\"top\":1");
        Reject("\"host\":7", "\"host\":5");
        Reject("46640168", "9205574");
        Reject("\"host\":5", "\"host\":9");
        Reject("\"position\":3", "\"position\":5");
        Reject("find", "invalidEffect");
        Reject("\"set\":true", "\"set\":false");
        Reject("36326160", "60764609");
        Reject("Graveyard", "ExtraDeck");
    }
}
