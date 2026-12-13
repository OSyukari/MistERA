using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

internal sealed partial class Scenario
{
    private readonly string replannedDescription;
    internal int[] RevealedDraws { get; } = [];

    private Scenario(Scenario previous, DuelState state, string description, int[] revealedDraws)
    {
        input = previous.input;
        Revision = previous.Revision;
        Graph = previous.Graph;
        Targets = previous.Targets;
        MissingCards = previous.MissingCards;
        State = state;
        Unseen = previous.Unseen;
        RevealedDraws = revealedDraws;
        replannedDescription = description;
    }

    internal Scenario After(DuelState state, string description, int[] revealedDraws) =>
        new(this, state, description, revealedDraws);
}

internal sealed partial class Program
{
    // Match discovery's anonymity boundary. Selecting a card from the deck is
    // a search, not a random draw. Slot numbers here are server-side only.
    internal static int[] Drawn(DuelState before, DuelState after, ComboPlay move)
    {
        List<int> slots = null;
        for (int i = 0; i < before.Count; i++)
            if (before.Zone(i) == CardZone.Deck && after.Controller(i) == 0 &&
                after.Zone(i) == CardZone.Hand && !move.choices.Any(d => d.slot == i))
                (slots ??= new()).Add(i);
        return slots?.ToArray() ?? [];
    }

    internal static int[] Removed(DuelState before, DuelState after)
    {
        static bool OpposingField(DuelState state, int i) => state.Controller(i) == 1 &&
            state.Zone(i) is CardZone.Monster or CardZone.BackRow;
        List<int> slots = null;
        for (int i = 0; i < before.Count; i++)
            if (OpposingField(before, i) && !OpposingField(after, i)) (slots ??= new()).Add(i);
        return slots?.ToArray() ?? [];
    }

    // Execute only the requested prefix of a verified line. The caller then
    // performs a fresh search without consulting the projected continuation.
    private static Scenario Resolve(Scenario scenario, ComboLine line, int step)
    {
        if (step < 1 || step > line.plays.Count)
            throw new ArgumentOutOfRangeException(nameof(step), "Select a resolved action within this line.");
        var state = scenario.State.Fork();
        for (int n = 1; n <= step; n++)
        {
            var before = state.Fork();
            var move = line.plays[n - 1];
            if (!move.Replay(state) || state.ChainCount != 0 || state.PendingChoice ||
                state.CurrentPhase is not (Phase.Main or Phase.Battle) || state.ActivePlayer != 0 || state.Finished)
                throw new InvalidOperationException($"Cannot replan after action {n}. Replay did not reach a live decision.");
            int[] drawn = Drawn(before, state, move.turnAction?.Summon ?? move);
            int[] removed = Removed(before, state);
            bool attack = move.turnAction?.Kind == TurnKind.Attack;
            if (drawn.Length == 0 && removed.Length == 0 && !attack) continue;
            if (n != step)
                throw new ArgumentException($"Resolve action {n} before exploring another continuation.");

            var changes = new List<string>();
            if (attack) changes.Add(move.turnAction.Detail);
            foreach (int slot in drawn)
                changes.Add("Drew " + state.BoardName(state.VisibleId(0, slot)));
            foreach (int slot in removed)
            {
                int id = before.VisibleId(0, slot);
                changes.Add("Removed " + (id == 0 ? "a face-down opposing card" : before.BoardName(id)));
            }
            return scenario.After(state, $"After action {n} · " + string.Join(" · ", changes),
                scenario.RevealedDraws.Union(drawn).ToArray());
        }
        throw new ArgumentException("Choose the first draw, opposing field removal or resolved attack.");
    }

    private static void CheckResolve(Scenario scenario, ComboLine line, int step)
    {
        void Reject(int index)
        {
            try { Resolve(scenario, line, index); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException($"Unexpected replan at action {index}.");
        }

        var original = scenario.State.Fork();
        Reject(1); // The Ghost Ogre line starts with a known deck search.
        Reject(step + 1); // Cannot commit through an earlier decision point.
        var actual = Resolve(scenario, line, step);
        int slot = actual.RevealedDraws.Single();
        var projected = Snapshot(actual.State, line.unknown);
        var observed = Snapshot(actual.State, actual.Unseen);
        if (!line.IsUnseenDraw(slot) || projected.cards.Any(c => c.slot == slot) ||
            !observed.cards.Any(c => c.slot == slot && !c.hidden && c.zone == "Hand" && c.player == 0) ||
            observed.cards.Any(c => c.zone == "Deck" && !c.hidden) ||
            !scenario.State.MatchesCheckpoint(original) ||
            !actual.State.MatchesCheckpoint(Resolve(scenario, line, step).State))
            throw new InvalidOperationException("Draw resolution leaked a card or changed the original position.");
        CheckRemoval();
    }

    private static void CheckRemoval()
    {
        // A set card is unknown until destruction. Removing our own card must
        // not count as clearing a threat. Both targets use the same trigger.
        var removal = Scenario.Parse("""
            {"name":"Removal","description":"Lil-la trigger","deck":"EvilTwin.json",
             "targets":[{"label":"Sunny","card":93672138}],
             "position":{"cards":[{"id":73810864,"zone":"Monster"},{"id":36326160,"zone":"Monster"},
                {"id":36326160,"zone":"Monster"},{"id":80801743,"zone":"BackRow","player":1,"set":true},
                {"id":14558128,"zone":"Hand","player":1}]},
             "prefix":[{"action":"summon","card":36609519,"materials":[73810864,36326160]}]}
            """, Scripts);
        var offers = new List<Activation>();
        removal.State.CollectActivations(0, offers);
        ComboLine Destroy(int target)
        {
            var a = offers.Single(a => a.target == target && removal.State.VisibleId(0, a.source) == 36609519);
            return new ComboLine { plays = [new ComboPlay { kind = PlayKind.Activate,
                cardId = 36609519, source = a.source, activation = a }] };
        }
        var cleared = Resolve(removal, Destroy(3), 1);
        if (removal.State.VisibleId(0, 3) != 0 || removal.State.Zone(3) != CardZone.BackRow ||
            cleared.State.Zone(3) != CardZone.Graveyard || cleared.State.VisibleId(0, 4) != 0 ||
            cleared.RevealedDraws.Length != 0)
            throw new InvalidOperationException("Unexpected state after resolving opposing removal.");
        try { Resolve(removal, Destroy(2), 1); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Own destruction counted as opposing removal.");
    }
}
