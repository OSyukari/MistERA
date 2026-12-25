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
        internal struct HandArrival
        {
            internal int slot, owner;
            internal CardZone from;
            internal bool known, draw;
        }

        // Only the live journal installs this buffer. Never copy it into rules forks.
        internal List<HandArrival> handLog;
        partial void RecordHandArrival(int slot, int owner)
        {
            if (handLog == null) return;
            handLog.Add(new HandArrival { slot = slot, owner = owner, from = Zone(slot),
                known = VisibleId(0, slot) != 0 && VisibleId(1, slot) != 0 });
        }

        partial void MarkHandArrival(int slot, bool draw, CardQuery query)
        {
            if (handLog == null) return;
            for (int i = handLog.Count - 1; i >= 0; i--)
            {
                var entry = handLog[i];
                if (entry.slot != slot) continue;
                if (draw) entry.draw = true;
                else if (query == null || entry.from == CardZone.Deck && !UnrestrictedCard(query))
                    entry.known = true;
                handLog[i] = entry;
                return;
            }
        }

        internal bool LastResolutionNegated { get; private set; }
        partial void RecordResolution(bool negated) => LastResolutionNegated = negated;

        internal bool MarkedForEndBanish(int slot) => Zone(slot) == CardZone.Monster &&
            cards[slot].up && cards[slot].endBanishTurn == Turn;

        internal int LinkEffectIndex(int index)
        {
            var link = chain[index];
            return cards[link.source].card.abilities.IndexOf(link.ability);
        }

        // Group validators may also set the scalar fields for resolution.
        // Report the complete validated group once, in activation order.
        internal (int first, int second, int[] group) LinkTargets(int index)
        {
            var link = chain[index];
            return (link.target, link.secondTarget, link.targets);
        }
    }

    [Serializable]
    public sealed class DuelLogEntry
    {
        public string text;
        public bool debug;
        // Zero defaults keep plain history from existing saves readable. Do not store
        // localized tooltip bodies in saves, or consult the current chain on hover.
        public int player, effectSlot, effectNumber;
        public bool continuation;
    }

    public sealed partial class EraDuelHost
    {
        string diagnosticPath;
        StringBuilder journal;
        bool committing;

        // root: the game folder (logs go to <game folder>/DuelLogs), not persistentDataPath.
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
            string label = id is -1 or -2 ? Word("Duelist") + " " + (-id) : DuelNames.Card(id,state.EraName(slot));
            int actorId = state.EraActorId(slot);
            if (actorId > 0 && actorId != id)
                label += " (" + DuelNames.Card(actorId, actorId.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ")";
            return label;
        }

        string Stage() => Word(state.CurrentPhase == Phase.Main && state.EraSecondMain
            ? "Main 2" : state.CurrentPhase.ToString());
        string Result() => state.Life(0) == state.Life(1) ? Word("Tie") :
            "P" + (state.Life(0) > 0 ? 1 : 2) + " " + Word("wins");

        int AbilityDisplayNumber(int source, int index) =>
            DuelAbility.DisplayNumber((uint)source < (uint)state.Count ? state.EraCard(source) : null, index);

        string Ability(int source, int index)
        {
            if (index < 0) return Word("Effect");
            int number = AbilityDisplayNumber(source, index);
            return number == 0 ? Word("Activate") : Word("Effect") + " " + number;
        }

        internal string BoardEffectTooltip(int slot, int index)
        {
            if ((uint)slot >= (uint)state.Count || index < 0) return null;
            var card = state.EraCard(slot);
            return card.abilities != null && index < card.abilities.Count
                ? DuelNames.EffectTooltip(card, index) : null;
        }

        internal string ChainEffectLabel(int link) =>
            Ability(state.BoardLink(link).source, state.LinkEffectIndex(link));
        internal string ChainEffectTooltip(int link) =>
            BoardEffectTooltip(state.BoardLink(link).source, state.LinkEffectIndex(link));
        internal string TopEffectTooltip => BoardEffectTooltip(state.EraChainSource, state.EraChainAbility);

        string Prompt()
        {
            var prompt = state.EraPrompt();
            int source = state.EraChainSource;
            if (source < 0 || !prompt.StartsWith(state.EraName(source) + " · ",StringComparison.Ordinal))
                return Word(prompt);
            return Display(source) + " · " + Ability(source,state.EraChainAbility);
        }

        void Log(string text, bool debug = false, int player = 0, bool continuation = false,
            int effectSlot = -1, int index = -1)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (player != 0) text = $"P{player} · " + text;
            Save.log.Add(new DuelLogEntry { text = text, debug = debug, player = player,
                continuation = continuation, effectSlot = effectSlot, effectNumber = index + 1 });
            journal?.AppendLine(text);
            if (!committing) FlushDiagnostics();
        }

        internal IEnumerable<DuelLogEntry> HistoryEntries(bool debug)
        {
            for (int i = Save.log.Count - 1; i >= 0; i--)
                if (debug || !Save.log[i].debug) yield return Save.log[i];
        }

        public IEnumerable<string> History(bool debug)
        {
            foreach (var entry in HistoryEntries(debug)) yield return entry.text;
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
        bool[] negatedBefore = Array.Empty<bool>();
        readonly List<DuelState.HandArrival> handArrivals = new List<DuelState.HandArrival>();

        void ApplyLogged(Move move)
        {
            int count = state.Count;
            if (before.Length < count) Array.Resize(ref before,count + 8);
            for (int i = 0; i < count; i++)
                before[i] = (state.Zone(i),state.Controller(i),state.AttachedTo(i),state.MachineCounters(i));
            int a = state.Life(0), b = state.Life(1), links = state.ChainCount;
            if (negatedBefore.Length < links) Array.Resize(ref negatedBefore,links + 4);
            for (int i = 0; i < links; i++) negatedBefore[i] = state.BoardLink(i).negated;
            int source = state.EraChainSource, effect = state.EraChainAbility;
            int controller = links > 0 ? state.BoardLink(links - 1).player : -1;
            string top = links > 0 ? Display(source) + " · " + Ability(source,effect) : "";
            int seat = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            string who = "P" + (seat + 1) + " · ";
            int s = move.slot;
            string card = s >= 0 && s < count && move.kind != Kind.Set && move.kind != Kind.Accept
                ? Display(s) : "";
            var activation = move.kind == Kind.Activate ? state.EraCard(s).abilities[move.abilityIndex] : null;
            int lastPlayer = 0;
            void ActionLine(int owner, string line, int slot = -1, int index = -1)
            {
                int player = owner + 1;
                Log(line, player: player, continuation: lastPlayer == player, effectSlot: slot, index: index);
                lastPlayer = player;
            }
            int first = -1, second = -1;
            bool page = move.kind == Kind.Accept && state.PageReveal(s, out first, out second);
            handArrivals.Clear();
            state.handLog = handArrivals;
            try { Apply(move); }
            finally { state.handLog = null; }
            if (page) ActionLine(seat, top + " · " + Display(first) + " · " + Display(second) + " · " + Display(s), source, effect);
            switch (move.kind)
            {
                case Kind.NextTurn:
                case Kind.Phase: LogStage(); break;
                case Kind.Activate:
                    if (state.ChainCount > links)
                    {
                        string suffix = AbilityDisplayNumber(s, move.abilityIndex) == 0 ? "" : " · " + Ability(s, move.abilityIndex);
                        ActionLine(seat, $"C{state.ChainCount} {Word("Activate")} {card}{suffix}", s, move.abilityIndex);
                        var targets = state.LinkTargets(links);
                        int total = targets.group?.Length ?? (targets.second >= 0 ? 2 : targets.first >= 0 ? 1 : 0);
                        for (int i = 0; i < total; i++)
                        {
                            int slot = targets.group != null ? targets.group[i] : i == 0 ? targets.first : targets.second;
                            if (slot < 0) continue;
                            string number = total > 1 ? " " + (i + 1) : "";
                            ActionLine(seat, $"{Word("Target")}{number} · {TargetDescription(slot)}");
                        }
                    }
                    break;
                case Kind.Normal: ActionLine(seat, Word("Normal summon") + " " + card); break;
                case Kind.Attack: ActionLine(seat, card + " → " + (move.target < 0 ? Word("Direct attack") : PublicName(move.target))); break;
                case Kind.Position: ActionLine(seat, Word("Change position") + " " + card); break;
                case Kind.Protect: ActionLine(seat, Word(move.target < 0 ? "Cancel protection" : "Protect") + " " + PublicName(s)); break;
                case Kind.Review: Log(who + Word(seat == state.ActivePlayer ? "Review responses" : "Pass"),true); break;
                case Kind.Accept: Log(who + Word("Accept"),true); break;
                case Kind.Decline: Log(who + Word("Decline"),true); break;
                case Kind.Damage: Log(Word("Continue battle") + " · " + Word("Damage " + state.CurrentDamageStep),true); break;
            }
            if (links > state.ChainCount)
            {
                ActionLine(controller, $"C{links} {Word("Resolve")} · {top}", source, effect);
                if (state.LastResolutionNegated) ActionLine(controller, Word("Negated"));
            }
            for (int i = Math.Min(links, state.ChainCount) - 1; i >= 0; i--)
            {
                var link = state.BoardLink(i);
                if (!negatedBefore[i] && link.negated)
                    ActionLine(controller, $"{Word("Negate link")} C{i+1} {Display(link.source)} · {ChainEffectLabel(i)}",
                        link.source, state.LinkEffectIndex(i));
            }
            foreach (var arrival in handArrivals)
            {
                if (arrival.draw)
                {
                    ActionLine(arrival.owner, Word("Draw card"));
                    continue;
                }
                if (arrival.from == CardZone.None || arrival.from == CardZone.Deck && !arrival.known)
                {
                    ActionLine(arrival.owner, Word("Add to hand"));
                    continue;
                }
                bool search = arrival.from == CardZone.Deck;
                string name = arrival.known ? Display(arrival.slot) : Word("Hidden");
                string verb = search ? Word("Search") :
                    arrival.from is CardZone.Graveyard or CardZone.Banished ? Word("Recover") : Word("Return");
                ActionLine(arrival.owner, $"{verb} {name} · {Word(arrival.from.ToString())} → {Word("Hand")}");
            }
            for (int i = 0; i < state.Count; i++)
            {
                var old = i < count ? before[i] : (zone:CardZone.None,owner:-1,host:-1,counters:0);
                var zone = state.Zone(i);
                int owner = state.Controller(i);
                bool paid = activation != null && (i == s && (activation.selfToGrave || activation.selfTribute || activation.selfBanish)
                    || (move.materials == null ? move.cost == i : Array.IndexOf(move.materials,i) >= 0)
                    || activation.banishDeckCost > 0 && old.zone == CardZone.Deck && zone == CardZone.Banished);
                void Movement(string line) => ActionLine(paid ? seat : owner, paid ? "COST " + line : line);
                if (zone != old.zone || state.Controller(i) != old.owner ||
                    zone == CardZone.Attached && old.host != state.AttachedTo(i))
                {
                    if (old.zone == CardZone.Attached && zone != CardZone.Attached)
                        Movement(Word("Detach") + " · #" + (i+1));
                    if (zone == CardZone.Attached) Movement(Word("Attach") + " " + PublicName(i) + " → " + PublicName(state.AttachedTo(i)));
                    else if (zone == CardZone.Monster)
                    {
                        if (old.zone == CardZone.Monster) Movement(Word("Control") + " " + PublicName(i));
                        else if (move.kind != Kind.Normal || i != s) Movement(Word("Special summon") + " " + PublicName(i));
                    }
                    else if (zone == CardZone.Hand) { /* Recorded in movement order above. */ }
                    else if (zone == CardZone.BackRow && state.VisibleId(1-state.Controller(i),i) == 0)
                        Movement(Word("Set"));
                    else if (zone != CardZone.None)
                    {
                        var reason = state.EraMoveEvent(i);
                        string verb = reason == DuelEvent.Destroyed || reason == DuelEvent.Discarded
                            ? Word(reason.ToString()) + " " : "";
                        Movement(verb + PublicName(i) + " → " + Word(zone.ToString()));
                    }
                    else if (old.zone != CardZone.None && old.zone != CardZone.Attached) Movement(Word("Leave field"));
                }
                int counters = state.MachineCounters(i);
                if (counters != old.counters && zone != CardZone.None)
                    ActionLine(owner, PublicName(i) + " · " + Word("Counters") + " ×" + counters);
            }
            for (int i=0;i<2;i++)
            {
                int diff = state.Life(i) - (i == 0 ? a : b);
                if (diff != 0) ActionLine(i, (activation != null && i == seat && diff < 0 ? "COST " : "") +
                    $"LP {diff:+0;-0} → {state.Life(i)}");
            }
            if (Finished) Log(Result());
        }

        string TargetDescription(int slot)
        {
            // Snapshot on activation, after paying costs and before the next link.
            var zone = state.Zone(slot);
            int column = zone == CardZone.Monster ? state.MonsterPosition(slot) : state.Column(slot);
            string location = zone switch
            {
                CardZone.Monster when column >= 5 => "EMZ " + (column - 4),
                CardZone.Monster when column >= 0 => "M" + (column + 1),
                CardZone.BackRow when column == DuelState.FieldColumn => Word("Field spell"),
                CardZone.BackRow when column >= 0 => "S/T " + (column + 1),
                _ => Word(zone.ToString())
            };
            return $"P{state.Controller(slot)+1} · {location} · {PublicName(slot)}";
        }

        string PublicName(int i) => i >= 0 && state.VisibleId(0,i) != 0 && state.VisibleId(1,i) != 0
            ? Display(i) : Word("Hidden");
    }
}
