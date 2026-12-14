using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MistEra.Duels;

internal sealed partial class Program
{
    // Older saves selected only a stance and had no arrival step for Links.
    // Record the choice format per command so a branch from an old timeline
    // can use direct placement while its original signatures remain intact.
    private sealed record Command(int action, int? slot, string signature,
        [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool zoned = false,
        [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BotTrace trace = null);
    private sealed record DuelSave(int version, JsonElement setup, string[] modes, int index, List<Command> commands,
        [property:JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Opening opening = null);
    private static readonly Dictionary<string,LiveSession> sessions = new();
    private static bool Mode(string mode) => mode is "bot" or "player" or "idle";
    private static object Describe(LiveMove m) => new {m.kind,m.label,m.source,m.target,m.zone,m.position};

    private sealed partial class LiveSession
    {
        private readonly JsonElement setup;
        private readonly Opening opening;
        private readonly Scenario origin;
        private readonly List<LivePoint> timeline = [];
        private readonly List<Command> commands = [];
        private readonly string[] modes;
        private LiveBot[] bots = [new(),new()];
        private int index;
        private LivePoint point => timeline[index];
        private List<LiveMove> moves;

        internal LiveSession(JsonElement input, string[] controls, Opening dealt = null)
        {
            if (controls?.Length != 2 || !controls.All(Mode)) throw new ArgumentException("Choose a control mode for both players.");
            modes = controls;
            setup = input.Clone();
            opening = dealt;
            origin = Scenario.Mirror(input.GetRawText(), Scripts, fixedSeats:opening != null);
            if (opening != null && (opening.seed != origin.Seed || opening.first is not ("p1" or "p2" or "random") ||
                opening.first == "p1" && origin.State.ActivePlayer != 0 || opening.first == "p2" && origin.State.ActivePlayer != 1))
                throw new ArgumentException("Saved opening settings do not match the setup.");
            timeline.Add(new LivePoint(origin.State.Fork()) {
                entry = new LiveLog($"Turn {origin.State.Turn} · P{origin.State.ActivePlayer+1} · {origin.State.PhaseLabel}",
                    opening == null ? [origin.Name] : [origin.Name, $"Seed {origin.Seed} · " +
                        (opening.shuffle ? "Shuffled hands" : "Preset hands")])
            });
            moves = point.Offers();
        }

        internal static LiveSession Restore(DuelSave save)
        {
            if (save?.version != 1 || save.commands == null || save.commands.Count > 2048 ||
                (uint)save.index > save.commands.Count)
                throw new ArgumentException("Invalid duel save or incompatible version.");
            var session = new LiveSession(save.setup,save.modes,save.opening);
            foreach (var cmd in save.commands)
            {
                if (cmd == null || cmd.action < 0 || cmd.signature == null) throw new ArgumentException("Invalid saved move.");
                session.Step(cmd.action,cmd.slot,cmd.signature,cmd.zoned,cmd.trace);
            }
            session.Seek(save.index);
            session.inherited = save.commands.Count;
            return session;
        }

        internal void Seek(int at)
        {
            if ((uint)at >= timeline.Count) throw new ArgumentException("Unknown timeline point.");
            index = at;
            ResetPlanner("Timeline restored or rewound.");
            moves = point.Offers();
        }

        internal static object Calculate(DuelSave save)
        {
            // Replay only the prefix at the cursor. Never run a live bot, read
            // its queued continuation or populate the analysis replay cache.
            if (save?.commands == null || (uint)save.index > save.commands.Count)
                throw new ArgumentException("Invalid calculation checkpoint.");
            var session = Restore(save with {commands = save.commands.GetRange(0,save.index)});
            var point = session.point;
            if (!point.CanCalculate)
                throw new ArgumentException("Finish pending choices and responses, then calculate in a Main or Battle Phase.");
            var state = point.state;
            var scenario = session.origin.After(state.Fork(), "Debug calculation", []);
            if (state.ActivePlayer == 1)
            {
                var deck = TwinDeck();
                foreach (var c in deck.data) c.copies = 0;
                var initial = session.origin.State;
                for (int i = 0; i < initial.Count; i++)
                    if (initial.Owner(i) == 1 && initial.ScenarioCard(i).type != "Token")
                        deck.GetDefinition(initial.ScenarioCard(i).id).copies++;
                scenario = new Scenario(session.origin,deck,new DuelState(state,deck));
            }
            var report = Search(scenario);
            return new {
                lines = report.lines.Select(line => new {
                    line.title, line.actions, line.damage, line.lethal, line.combat, line.cleared, line.recycled,
                    line.demonstrated, line.hand, life = line.steps[^1].state.life,
                    steps = line.steps.Skip(1).Select(s => new {s.label,s.detail,s.state.phase})
                })
            };
        }

        internal void SetMode(int player, string value)
        {
            if ((uint)player > 1 || !Mode(value)) throw new ArgumentException("Unknown seat or controller.");
            if (modes[player] == value) return;
            modes[player] = value;
            bots[player] = new();
            resets[player] = "Controller changed.";
        }

        private List<LiveMove> DebugList(int slot)
        {
            if ((uint)slot >= point.state.Count || point.state.Zone(slot) == CardZone.None)
                throw new ArgumentException("Unknown card.");
            if (!point.Settled) throw new ArgumentException("Finish the chain, battle or pending choice before editing the field.");
            return DebugMoves(point.state,slot);
        }

        internal object Debug(int slot)
        {
            var options = DebugList(slot);
            var s = point.state;
            var pile = Enumerable.Range(0,s.Count)
                .Where(i => s.Controller(i) == s.Controller(slot) && s.Zone(i) == s.Zone(slot))
                .OrderBy(i => s.Zone(slot) == CardZone.Deck ? s.LiveOrder(i) : i)
                .Select(i => new { slot = i, s.ScenarioCard(i).id, s.ScenarioCard(i).name }).ToArray();
            return new { name = s.ScenarioCard(slot).name, moves = options.Select(Describe), pile };
        }

        private int Auto()
        {
            int p = point.actor;
            if (p < 0) return 0;
            if (modes[p] == "player") throw new ArgumentException("Choose a legal action.");
            if (moves.Count == 1) return 0;
            if (modes[p] == "bot") return bots[p].Choose(origin,point.state,p,moves);
            // Idle declines optional plays, and completes mandatory choices deterministically.
            int pick = moves.FindIndex(m => m.kind == "pass" || m.pick?.accept == false);
            if (pick < 0) pick = moves.FindIndex(m => m.kind == "phase" && m.zone == "End");
            if (pick < 0) pick = moves.FindIndex(m => m.kind == "phase");
            return Math.Max(0,pick);
        }

        internal void Step(int action, int? slot, string expected = null, bool zoned = true, BotTrace trace = null)
        {
            if (index >= 2048) throw new InvalidOperationException("Duel reached the 2,048-step timeline limit.");
            if (point.result != null) throw new InvalidOperationException("Duel has ended.");
            var options = slot.HasValue ? DebugList(slot.Value) : moves;
            if (!zoned && options.FirstOrDefault()?.kind == "position")
                options = LivePositions(point.state,options[0].source,legacy:true);
            if (slot == null && expected == null)
            {
                if (action == -1)
                {
                    int p = point.actor;
                    bool bot = p >= 0 && modes[p] == "bot";
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    action = Auto();
                    if (bot)
                    {
                        var reason = moves.Count == 1
                            ? new BotReason("Only legal action", "The rules offered no alternative.", "forced")
                            : bots[p].LastReason ?? throw new InvalidOperationException("Missing bot decision.");
                        trace = new BotTrace(p,moves.Count,reason,resets[p],
                            System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,EngineVersion,PolicyVersion);
                    }
                }
                else if (point.actor < 0 || modes[point.actor] != "player") throw new ArgumentException("Controller is automatic.");
            }
            if ((uint)action >= options.Count) throw new ArgumentException("Unavailable action.");
            if (trace != null && (trace.decision == null || trace.player != point.actor ||
                trace.options != options.Count || slot != null || point.actor < 0))
                throw new ArgumentException("Invalid bot trace.");
            var move = options[action];
            var nextPoint = point.After(move,slot.HasValue,legacy:!zoned);
            var offers = nextPoint.Offers();
            var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { move = Describe(move), nextPoint.entry, nextPoint.actor, nextPoint.prompt })));
            if (expected != null && signature != expected)
                throw new ArgumentException($"Saved move {index+1} no longer matches the rules.");
            if (slot.HasValue || nextPoint.state.Turn != point.state.Turn)
            {
                ResetPlanner(slot.HasValue ? "Debug edit." : "New turn.");
            }
            else if (move.kind == "activate" && point.actor != point.state.ActivePlayer)
            {
                int active = point.state.ActivePlayer;
                resets[active] = "Non-turn player activated an effect.";
                bots[active].Invalidate(resets[active]);
                resets[point.actor] = null;
            }
            else if (trace != null && trace.options > 1) resets[trace.player] = null;
            if (commands.Count > index)
            {
                ForkArchive();
                chosen.RemoveRange(index,chosen.Count-index);
                commands.RemoveRange(index, commands.Count-index);
                timeline.RemoveRange(index+1, timeline.Count-index-1);
            }
            commands.Add(new Command(action,slot,signature,
                zoned && (move.kind == "position" || offers.FirstOrDefault()?.kind == "position"),trace));
            chosen.Add(trace == null ? null : Selected(move));
            timeline.Add(nextPoint);
            index++;
            moves = offers;
        }

        // Presentation hints are outside Describe(), which is part of the save signature.
        // Reveal private deck identities only for offered searches and the
        // acting player's own legal activation costs. Snapshot stays masked.
        private object PlayerMove(LiveMove m)
        {
            var state = point.state;
            var effect = m.kind == "activate" ? state.ReactionAbility(m.play.activation) : null;
            int id = m.pick is { slot: >= 0 } choice ? state.ChoiceId(point.actor, choice.slot) : 0;
            int cost = effect == null ? -1 : m.play.activation.cost;
            int costId = cost >= 0 && state.Zone(cost) == CardZone.Deck &&
                state.Controller(cost) == point.actor ? state.ScenarioCard(cost).id : 0;
            return new {
                m.kind, m.label, m.source, m.target, m.zone, m.position, m.stance,
                choiceId = id, choiceName = id == 0 ? null : state.BoardName(id),
                selected = m.pick?.slot, group = m.pick?.group ?? m.play?.materials,
                ability = effect?.id, inherent = effect?.inherent ?? false,
                cost, costId, costName = costId == 0 ? null : state.BoardName(costId),
                second = effect == null ? -1 : m.play.activation.secondTarget
            };
        }

        internal object View(string token)
        {
            bool human = point.actor >= 0 && modes[point.actor] == "player";
            int timingPass = human ? point.TimingPass(moves) : -1;
            return new {
                token, state = Snapshot(point.state, [], modes), point.actor, modes, point.prompt,
                timingPass, timingAuto = timingPass < 0 || point.TimingAuto(moves),
                finished = point.result != null, index, canCalculate = point.CanCalculate,
                moves = human ? moves.Select(PlayerMove).ToArray() : [],
                log = timeline.Select((p,i) => new {p.entry.label,p.entry.details,
                    bot = i == 0 ? null : commands[i-1].trace?.decision}).ToArray(),
                save = Save(), archive = ArchiveStatus()
            };
        }
    }

    private static object LiveRequest(string route, string body)
    {
        using var json = JsonDocument.Parse(body);
        var data = json.RootElement;
        JsonElement Field(string key) => data.GetProperty(key);
        if (route == "/api/live/calculate")
            return LiveSession.Calculate(Field("save").Deserialize<DuelSave>());
        LiveSession session;
        if (route == "/api/live/start")
            session = StartMatch(Field("setup"),Field("modes").Deserialize<string[]>(),
                data.TryGetProperty("opening",out var opening) ? opening.Deserialize<Opening>() : null);
        else if (route == "/api/live/load")
            session = LiveSession.Restore(Field("save").Deserialize<DuelSave>());
        else
        {
            string old = Field("token").GetString();
            if (old == null || !sessions.TryGetValue(old,out session))
                throw new ArgumentException("Stale duel state. Load a saved duel or start again.");
            switch (route)
            {
                case "/api/live/debug": return session.Debug(Field("slot").GetInt32());
                case "/api/live/mode": session.SetMode(Field("player").GetInt32(), Field("mode").GetString()); break;
                case "/api/live/seek": session.Seek(Field("index").GetInt32()); break;
                case "/api/live/step":
                    session.Step(Field("action").GetInt32(), data.TryGetProperty("slot",out var slot) ? slot.GetInt32() : null);
                    break;
                default: throw new ArgumentException("Unknown duel command.");
            }
            sessions.Remove(old);
        }
        if (archiveBrowser) session.Persist("browser",root:browserTestRoot);
        if (sessions.Count >= 8) sessions.Remove(sessions.Keys.First());
        string token = Guid.NewGuid().ToString("N");
        sessions.Add(token,session);
        return session.View(token);
    }
}
