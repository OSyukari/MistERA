using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MistEra.Duels;

internal sealed partial class Program
{
    internal sealed record BotReason(string strategy, string reason, string rule,
        string replan = null, JsonElement? evaluation = null);
    private sealed record BotTrace(int player, int options, BotReason decision, string reset, double elapsedMs,
        string engine = null, string policy = null);
    private static bool archiveBrowser;
    private static string browserTestRoot;
    private static string MatchRoot => Path.Combine(Bridge,"MatchLogs");
    private static readonly string EngineVersion = typeof(Program).Module.ModuleVersionId.ToString("N");
    private const string PolicyVersion = "live-evil-twin/P12.19";

    private static string ReadArchive(string path)
    {
        using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed partial class LiveSession
    {
        private readonly string[] resets = new string[2];
        private readonly System.Collections.Generic.List<object> chosen = [];
        private string parent, archiveError;
        private int inherited;
        private void ResetPlanner(string reason)
        {
            bots = [new(),new()];
            resets[0] = resets[1] = reason;
        }
        private static object Selected(LiveMove m) => new {
            m.kind, m.label, m.source, m.target, m.position, m.zone, m.stance,
            cost = m.kind == "activate" ? m.play.activation.cost : (int?)null,
            second = m.kind == "activate" ? m.play.activation.secondTarget : (int?)null,
            ability = m.kind == "activate" ? m.play.activation.abilityIndex : (int?)null,
            selected = m.pick?.slot, accept = m.pick?.accept, group = m.pick?.group ?? m.play?.materials
        };
        private int forkAt;
        private MatchArchive archive;
        private DuelSave Save() => new(1,setup,modes,index,commands,opening);
        private object ArchiveStatus() => archive == null ? null : new { archive.id, error = archiveError };

        private void ForkArchive()
        {
            inherited = index;
            if (archive == null) return;
            parent = archive.id;
            forkAt = index;
            archive = null;
        }

        internal void Persist(string source, string stop = null, string root = null)
        {
            archive ??= new MatchArchive(root ?? MatchRoot,source);
            try
            {
                archive.Write(this,stop);
                archiveError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Leave any existing archive intact. Retry from the complete timeline
                // in a fresh directory, without issuing the gameplay command twice.
                archiveError = ex.Message;
                Console.Error.WriteLine($"Match {archive.id}: {archiveError}");
                if (source != "browser") throw;
                archive.failed = true;
            }
        }

        private sealed class MatchArchive(string root, string source)
        {
            private int[][] openingHands;
            private object[] deckLists;
            internal string id { get; private set; }
            internal bool failed;
            private string directory;
            private int written;
            private DateTimeOffset started;
            internal string DatePath => started.ToString("yyyy-MM-dd");

            private void Replace(string file, object value)
            {
                string path = Path.Combine(directory,file);
                using (var stream = File.Create(path + ".tmp")) JsonSerializer.Serialize(stream,value);
                // Windows readers without FileShare.Delete temporarily prevent
                // atomic replacement. Retry only the rename, never an append.
                for (int attempt = 0; ; attempt++)
                {
                    try { File.Move(path + ".tmp",path,true); return; }
                    catch (Exception ex) when (attempt < 7 && ex is IOException or UnauthorizedAccessException)
                    {
                        System.Threading.Thread.Sleep(10 << attempt);
                    }
                }
            }

            private void Start(LiveSession s)
            {
                started = DateTimeOffset.UtcNow;
                id = $"{started:HHmmss}_" + Guid.NewGuid().ToString("N")[..12];
                directory = Path.Combine(root,DatePath,id);
                Directory.CreateDirectory(directory);
                using (var log = new FileStream(Path.Combine(directory,"decisions.jsonl"),FileMode.CreateNew)) {}
                using var report = new StreamWriter(new FileStream(Path.Combine(directory,"report.md"),FileMode.CreateNew));
                report.WriteLine($"# {s.origin.Name} · {id}\n\n{started:u} · {source} · Seed {s.origin.Seed}\n");
                report.WriteLine($"Engine {EngineVersion} · Policy {PolicyVersion}\n");
                if (s.parent != null) report.WriteLine($"Branched from {s.parent} after step {s.forkAt}.\n");
                var initial = s.origin.State;
                openingHands = new int[2][];
                deckLists = new object[2];
                report.WriteLine($"P{initial.ActivePlayer+1} starts · " +
                    (s.opening?.shuffle == true ? "Shuffled hands" : "Preset hands") + "\n");
                for (int seat = 0; seat < 2; seat++)
                {
                    openingHands[seat] = Enumerable.Range(0,initial.Count)
                        .Where(i => initial.Controller(i) == seat && initial.Zone(i) == CardZone.Hand)
                        .Select(i => initial.ScenarioCard(i).id).ToArray();
                    deckLists[seat] = Enumerable.Range(0,initial.Count).Where(i => initial.Owner(i) == seat)
                        .GroupBy(i => initial.ScenarioCard(i).id)
                        .Select(g => new {id=g.Key,copies=g.Count()}).ToArray();
                    report.WriteLine($"- P{seat+1} opening hand — " +
                        string.Join(", ",openingHands[seat].Select(initial.BoardName)));
                }
                report.WriteLine();
                report.WriteLine(s.timeline[0].entry.label);
                written = 0;
                ended = false;
                failed = false;
            }

            // Private, offline projections. The planner only receives DuelState and legal offers.
            private static object Board(LivePoint p) => new {
                frame = Snapshot(p.state,[],["player","player"]), p.actor, p.prompt,
                chain = p.state.ChainCount,
                deck = Enumerable.Range(0,p.state.Count).Where(i => p.state.Zone(i) == CardZone.Deck)
                    .OrderBy(p.state.Controller).ThenBy(p.state.LiveOrder)
                    .Select(i => new {slot=i, player=p.state.Controller(i), p.state.ScenarioCard(i).id})
            };

            private void Append(LiveSession s, int i)
            {
                var cmd = s.commands[i-1];
                var before = s.timeline[i-1];
                var after = s.timeline[i];
                var text = new StringBuilder().AppendLine().AppendLine(
                    $"## {i} · Turn {before.state.Turn} · {before.state.PhaseLabel} · {after.entry.label}").AppendLine();
                foreach (string detail in after.entry.details) text.AppendLine("- " + detail);
                if (cmd.trace is { } trace)
                {
                    var d = trace.decision;
                    text.AppendLine().AppendLine($"**P{trace.player+1} · {d.strategy}** ({d.rule}, {trace.options} legal options)").AppendLine()
                        .AppendLine(d.reason);
                    if (trace.reset != null) text.AppendLine().AppendLine("Planner reset — " + trace.reset);
                    if (d.replan != null) text.AppendLine().AppendLine("Replan — " + d.replan);
                    var row = new {
                        match = id, step = i, seed = s.origin.Seed, trace.engine, trace.policy,
                        inherited = i <= s.inherited, move = s.chosen[i-1],
                        trace.player, trace.options, trace.elapsedMs, trace.reset, trace.decision,
                        cmd.action, cmd.signature, after.entry, before = Board(before), after = Board(after)
                    };
                    File.AppendAllText(Path.Combine(directory,"decisions.jsonl"),JsonSerializer.Serialize(row) + "\n");
                }
                File.AppendAllText(Path.Combine(directory,"report.md"),text.ToString());
            }

            internal void Write(LiveSession s, string stop)
            {
                if (directory == null || failed) Start(s);
                Replace("match.json",s.Save());
                while (written < s.commands.Count) Append(s,++written);
                var current = s.point;
                var traces = s.commands.Take(s.index).Select(c => c.trace).Where(t => t != null).ToArray();
                var result = current.result ?? stop ?? "incomplete";
                if (stop != null || current.result != null && !ended)
                {
                    File.AppendAllText(Path.Combine(directory,"report.md"),$"\n**{result}**\n");
                    ended = true;
                }
                Replace("summary.json",new {
                    id, started, updated = DateTimeOffset.UtcNow, source, parent = s.parent, forkAt = s.forkAt,
                    name = s.origin.Name, seed = s.origin.Seed, engine = EngineVersion, policy = PolicyVersion,
                    starter = s.origin.State.ActivePlayer, openingHands, s.opening,
                    revision = s.origin.Revision, result, turn = current.state.Turn,
                    turns = s.timeline.Take(s.index).Select(p => p.state.Turn).Distinct().Count(),
                    inheritedSteps = s.inherited,
                    life = new[] {current.state.Life(0),current.state.Life(1)},
                    cursor = s.index, steps = s.commands.Count, decisions = traces.Length,
                    botMs = traces.Sum(t => t.elapsedMs), maxDecisionMs = traces.Select(t => t.elapsedMs).DefaultIfEmpty().Max(),
                    modes = s.modes, decks = deckLists
                });
            }
            private bool ended;
        }
    }
}
