using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal bool MarkedForEndBanish(int slot) => Zone(slot) == CardZone.Monster &&
            cards[slot].up && cards[slot].endBanishTurn == Turn;
    }

    [Serializable]
    public sealed class DuelLogEntry
    {
        public string text;
        public bool debug;
    }

    public sealed partial class EraDuelHost
    {
        string diagnosticPath;
        StringBuilder journal;
        bool committing;

        internal void OpenDiagnostics(string root)
        {
            if (journal != null) return;
            try
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, "DuelLogs"));
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) return;
                // The immutable opening identifies old saves too, without adding any save fields.
                using var hash = System.Security.Cryptography.SHA256.Create();
                var key = $"{Save.seed:X8}/{Save.firstSeat}/{Save.practice}/{Save.ruleset}/{Save.firstDeck}/{Save.secondDeck}";
                var id = new Guid(new ArraySegment<byte>(hash.ComputeHash(Encoding.UTF8.GetBytes(key)), 0, 16).ToArray());
                diagnosticPath = Path.Combine(folder.FullName, $"Duel_{id:N}.log");
                journal = new StringBuilder();
                if (File.Exists(diagnosticPath))
                {
                    if ((File.GetAttributes(diagnosticPath) & FileAttributes.ReparsePoint) != 0)
                    {
                        journal = null;
                        return;
                    }
                    journal.AppendLine($"\nResume after command {Save.moves.Count} at {DateTime.UtcNow:O}");
                }
                else
                {
                    journal.AppendLine($"Duel {id:N} | {DateTime.UtcNow:O} | practice={Save.practice} | seed={Save.seed} | first=P{Save.firstSeat+1}")
                        .AppendLine($"Rules: {Save.ruleset} | banlist={Save.banlist}")
                        .AppendLine($"P1 {Save.firstModule} {Save.firstDeck}")
                        .AppendLine($"P2 {Save.secondModule} {Save.secondDeck}");
                    if (Save.moves.Count > 0) journal.AppendLine($"Recovered history through command {Save.moves.Count} (no earlier AI trace)");
                    foreach (var entry in Save.log) journal.AppendLine(entry.text);
                }
                journal.AppendLine($"Turn {state.Turn} | {Stage()} | LP {state.Life(0)}/{state.Life(1)}");
                FlushDiagnostics();
                if (journal != null) PruneDiagnostics(folder);
            }
            catch (Exception ex) { DiagnosticFailure(ex); }
        }

        void PruneDiagnostics(DirectoryInfo folder)
        {
            try
            {
                var files = new List<FileInfo>();
                foreach (var file in folder.EnumerateFiles("Duel_*.log"))
                    if (file.Name.Length == 41 && Guid.TryParseExact(file.Name.Substring(5,32), "N", out _) &&
                        file.FullName != diagnosticPath && (file.Attributes & FileAttributes.ReparsePoint) == 0)
                        files.Add(file);
                files.Sort((a,b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                for (int i = 19; i < files.Count; i++) files[i].Delete();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"Duel log cleanup deferred: {ex.Message}");
            }
        }

        void DiagnosticFailure(Exception ex)
        {
            journal = null;
            UnityEngine.Debug.LogWarning($"Duel diagnostics unavailable: {ex.Message}");
        }

        void FlushDiagnostics()
        {
            if (journal == null || journal.Length == 0) return;
            try
            {
                File.AppendAllText(diagnosticPath, journal.ToString());
                journal.Clear();
            }
            catch (Exception ex) { DiagnosticFailure(ex); }
        }

        internal static string DescribeDecisionMove(DuelState s, Move move)
        {
            string CardAt(int slot) => slot < 0 || slot >= s.Count ? "-" :
                s.VisibleId(1, slot) == 0 ? $"hidden#{slot}" : $"{s.EraName(slot)}[{s.VisibleId(1,slot)}]#{slot}";
            if (move.kind == Kind.Phase) return $"Phase {(Phase)move.target}";
            if (move.kind == Kind.Attack)
                return $"Attack {CardAt(move.slot)} -> {(move.target < 0 ? "direct" : CardAt(move.target))}" +
                    (s.MarkedForEndBanish(move.slot) ? " [attacker marked for End Phase banish]" : "");
            string result = move.kind.ToString();
            if (move.slot >= 0) result += " " + CardAt(move.slot);
            if (!string.IsNullOrEmpty(move.ability)) result += " " + move.ability;
            if (move.target >= 0) result += " target=" + CardAt(move.target);
            if (move.kind == Kind.Activate)
            {
                if (move.secondTarget >= 0) result += " second=" + CardAt(move.secondTarget);
                if (move.cost >= 0) result += " cost=" + CardAt(move.cost);
                if (move.setSearch) result += " setSearch";
            }
            if (move.choosePartners) result += " choosePartners";
            if (move.column.HasValue) result += " column=" + move.column;
            if (move.columns != null) result += " columns=" + string.Join(",", move.columns);
            if (move.targets != null) result += " targets=" + string.Join(",", move.targets);
            if (move.materials != null) result += " materials=" + string.Join(",", move.materials);
            return result;
        }

        static string Word(string value)
        {
            string key = "duel_" + value.Replace(' ', '_');
            return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : value;
        }

        string Display(int slot)
        {
            int id = state.EraDisplayId(slot);
            return id < 0 ? Word("Duelist") + " " + (-id) : DuelNames.Card(id,state.EraName(slot));
        }

        string Stage() => Word(state.CurrentPhase == Phase.Main && state.EraSecondMain
            ? "Main 2" : state.CurrentPhase.ToString());
        string Result() => state.Life(0) == state.Life(1) ? Word("Tie") :
            "P" + (state.Life(0) > 0 ? 1 : 2) + " " + Word("wins");

        string Ability(int source,int index)
        {
            if (index < 0) return Word("Effect");
            string id = state.EraCard(source).abilities[index].id;
            string label = Word(id);
            if (label == id && LocalizeDictionary.Instance?.Index?.cachedLang == "zh-cn")
                return Word("Effect") + " " + (index + 1);
            return label;
        }

        string Prompt()
        {
            var prompt = state.EraPrompt();
            int source = state.EraChainSource;
            if (source < 0 || !prompt.StartsWith(state.EraName(source) + " · ",StringComparison.Ordinal))
                return Word(prompt);
            return Display(source) + " · " + Ability(source,state.EraChainAbility);
        }

        void Log(string text,bool debug = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            Save.log.Add(new DuelLogEntry { text = text, debug = debug });
            journal?.AppendLine(text);
            if (!committing) FlushDiagnostics();
        }

        public IEnumerable<string> History(bool debug)
        {
            for (int i = Save.log.Count - 1; i >= 0; i--)
                if (debug || !Save.log[i].debug) yield return Save.log[i].text;
        }

        void LogStage()
        {
            Log($"{Word("Turn")} {state.Turn} · P{state.ActivePlayer+1} · {Stage()}");
        }

        void Commit(Move move, bool planned = false)
        {
            move.fusionPool = null;
            int actor = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            journal?.AppendLine($"#{Save.moves.Count+1} | Turn {state.Turn} | {Stage()} | P{actor+1} | {DescribeDecisionMove(state, move)}");
            committing = true;
            try { ApplyLogged(move); }
            catch (InvalidOperationException) { Log(Word("Invalid move"),true); throw; }
            catch (System.IO.InvalidDataException) { Log(Word("Invalid move"),true); throw; }
            finally
            {
                committing = false;
                FlushDiagnostics();
            }
            revision++;
            Save.moves.Add(move);
            if (ComboStatus != null) ComboCommitted(move, actor, planned);
            Pump();
        }

        // Compare only committed rule changes. Never attach campaign hooks to planner forks.
        // The history can be read from either seat, so a private zone stays anonymous.
        (CardZone zone,int owner,int host,int counters)[] before =
            Array.Empty<(CardZone,int,int,int)>();

        void ApplyLogged(Move move)
        {
            int count = state.Count;
            if (before.Length < count) Array.Resize(ref before,count + 8);
            for (int i = 0; i < count; i++)
                before[i] = (state.Zone(i),state.Controller(i),state.AttachedTo(i),state.MachineCounters(i));
            int a = state.Life(0), b = state.Life(1), links = state.ChainCount;
            string top = links > 0 ? Display(state.EraChainSource) + " · " +
                Ability(state.EraChainSource,state.EraChainAbility) : "";
            bool negated = state.TopActivationNegated || state.TopEffectNegated;
            int seat = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            string who = "P" + (seat + 1) + " · ";
            int s = move.slot;
            string card = s >= 0 && s < count && move.kind != Kind.Set && move.kind != Kind.Accept
                ? Display(s) : "";
            string activation = move.kind == Kind.Activate ? Ability(s,move.abilityIndex) : "";
            int first = -1, second = -1;
            bool page = move.kind == Kind.Accept && state.PageReveal(s, out first, out second);
            Apply(move);
            if (page) Log(top + " · " + Display(first) + " · " + Display(second) + " · " + Display(s));
            switch (move.kind)
            {
                case Kind.NextTurn:
                case Kind.Phase: LogStage(); break;
                case Kind.Activate: Log(who + Word("Activate") + " " + card + " · " + activation); break;
                case Kind.Normal: Log(who + Word("Normal summon") + " " + card); break;
                case Kind.Attack: Log(who + card + " → " + (move.target < 0 ? Word("Direct attack") : PublicName(move.target))); break;
                case Kind.Position: Log(who + Word("Change position") + " " + card); break;
                case Kind.Protect: Log(who + Word(move.target < 0 ? "Cancel protection" : "Protect") + " " + PublicName(s)); break;
                case Kind.Review: Log(who + Word(seat == state.ActivePlayer ? "Review responses" : "Pass"),true); break;
                case Kind.Accept: Log(who + Word("Accept"),true); break;
                case Kind.Decline: Log(who + Word("Decline"),true); break;
                case Kind.Damage: Log(Word("Continue battle") + " · " + Word("Damage " + state.CurrentDamageStep),true); break;
            }
            if (links > state.ChainCount) Log(Word(negated ? "Negated" : "Resolve") + " · " + top);
            for (int i = 0; i < state.Count; i++)
            {
                var old = i < count ? before[i] : (zone:CardZone.None,owner:-1,host:-1,counters:0);
                var zone = state.Zone(i);
                string player = "P" + (state.Controller(i)+1) + " · ";
                if (zone != old.zone || state.Controller(i) != old.owner ||
                    zone == CardZone.Attached && old.host != state.AttachedTo(i))
                {
                    if (old.zone == CardZone.Attached) Log(Word("Detach") + " · #" + (i+1));
                    if (zone == CardZone.Attached) Log(player + Word("Attach") + " " + PublicName(i) + " → " + PublicName(state.AttachedTo(i)));
                    else if (zone == CardZone.Monster)
                    {
                        if (old.zone == CardZone.Monster) Log(player + Word("Control") + " " + PublicName(i));
                        else if (move.kind != Kind.Normal || i != s) Log(player + Word("Special summon") + " " + PublicName(i));
                    }
                    else if (zone == CardZone.Hand && old.zone == CardZone.Deck)
                        Log(player + Word(move.kind == Kind.NextTurn ? "Draw card" : "Add to hand"));
                    else if (zone == CardZone.BackRow && state.VisibleId(1-state.Controller(i),i) == 0)
                        Log(player + Word("Set"));
                    else if (zone != CardZone.None)
                    {
                        var reason = state.EraMoveEvent(i);
                        string verb = reason == DuelEvent.Destroyed || reason == DuelEvent.Discarded
                            ? Word(reason.ToString()) + " " : "";
                        Log(player + verb + PublicName(i) + " → " + Word(zone.ToString()));
                    }
                    else if (old.zone != CardZone.None) Log(player + Word("Leave field"));
                }
                int counters = state.MachineCounters(i);
                if (counters != old.counters && zone != CardZone.None)
                    Log(PublicName(i) + " · " + Word("Counters") + " ×" + counters);
            }
            for (int i=0;i<2;i++)
            {
                int diff = state.Life(i) - (i == 0 ? a : b);
                if (diff != 0) Log($"P{i+1} · LP {diff:+0;-0} → {state.Life(i)}");
            }
            if (Finished) Log(Result());
        }

        string PublicName(int i) => i >= 0 && state.VisibleId(0,i) != 0 && state.VisibleId(1,i) != 0
            ? Display(i) : Word("Hidden");
    }
}
