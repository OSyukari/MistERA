using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;

namespace OcgWebLab
{
    public sealed class AgentNote
    {
        public int ReplyIndex;
        public int Seat;
        public string Actor = "";
        public string ActionLabel = "";
        public string Comment = "";
        public DateTime TimestampUtc;
    }

    public sealed class DuelSession : IDisposable
    {
        public string Id { get; }
        public OcgDuelHost Host { get; private set; }
        public string[] DeckKeys = new string[2];
        public string[] DeckNames = new string[2];
        public string[] SeatModes = { "human", "bot:medium" }; // "human", "agent", "bot:simple", "bot:easy", "bot:medium", "bot:passive"
        public bool Paused { get; private set; }
        public int StepDelayMs = 200;
        public int Version { get; private set; }
        public int MatchNumber { get; private set; } = 1;
        public readonly int[] Wins = new int[3]; // [seat0Wins, seat1Wins, draws]
        public readonly List<AgentNote> Notes = new List<AgentNote>();
        public readonly object Gate = new object();

        readonly CardCatalogService catalog;
        readonly List<OcgDuelSave> history = new List<OcgDuelSave>();
        readonly ConcurrentDictionary<Guid, Action<string>> subscribers = new ConcurrentDictionary<Guid, Action<string>>();
        int stepGen;
        bool disposed;
        bool resultRecorded;

        public DuelSession(string id, OcgDuelHost host, string[] deckKeys, string[] deckNames, string[] seatModes,
            List<OcgGoal>[] seatGoals, CardCatalogService catalog, bool startPaused = false)
        {
            Id = id;
            Host = host;
            DeckKeys = deckKeys;
            DeckNames = deckNames;
            this.catalog = catalog;
            Paused = startPaused;
            for (int s = 0; s < 2; s++)
            {
                if (seatGoals?[s] != null)
                {
                    Host.SeatGoals[s].Clear();
                    Host.SeatGoals[s].AddRange(seatGoals[s]);
                }
                ApplySeatModeLocked(s, seatModes[s]);
            }
            history.Add(Host.CreateSave());
            if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
        }

        public Guid Subscribe(Action<string> onEvent)
        {
            var token = Guid.NewGuid();
            subscribers[token] = onEvent;
            return token;
        }

        public void Unsubscribe(Guid token) => subscribers.TryRemove(token, out _);

        void RecordResultIfFinishedLocked()
        {
            if (!Host.Finished || resultRecorded) return;
            resultRecorded = true;
            if (Host.Winner >= 0 && Host.Winner <= 2) Wins[Host.Winner]++;
        }

        void BroadcastLocked()
        {
            RecordResultIfFinishedLocked();
            Version++;
            string payload = $"{{\"id\":\"{Id}\",\"version\":{Version},\"match\":{MatchNumber},\"paused\":{(Paused ? "true" : "false")},\"turn\":{Host.Duel.Turn},\"phase\":{Host.Duel.Phase},\"finished\":{(Host.Finished ? "true" : "false")}}}";
            foreach (var sub in subscribers.Values)
            {
                try { sub(payload); } catch { }
            }
        }

        public void Rematch(OcgDuelHost newHost, string[] deckKeys, string[] deckNames, List<OcgGoal>[] seatGoals, bool? pausedOverride = null)
        {
            lock (Gate)
            {
                if (disposed) return;
                RecordResultIfFinishedLocked();
                stepGen++;
                Host.Dispose();
                Host = newHost;
                DeckKeys = deckKeys;
                DeckNames = deckNames;
                MatchNumber++;
                resultRecorded = false;
                if (pausedOverride.HasValue) Paused = pausedOverride.Value;
                for (int s = 0; s < 2; s++)
                {
                    if (seatGoals?[s] != null)
                    {
                        Host.SeatGoals[s].Clear();
                        Host.SeatGoals[s].AddRange(seatGoals[s]);
                    }
                    ApplySeatModeLocked(s, SeatModes[s]);
                }
                history.Clear();
                history.Add(Host.CreateSave());
                Notes.Clear();
                BroadcastLocked();
                if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
            }
        }

        public void SetPaused(bool paused)
        {
            lock (Gate)
            {
                if (disposed) return;
                Paused = paused;
                // Immediate pause: bump generation so any pending timer/auto-step aborts right away with 0 animation delay.
                stepGen++;
                BroadcastLocked();
                if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
            }
        }

        public void SetSeatMode(int seat, string mode)
        {
            if (seat < 0 || seat > 1) throw new ArgumentOutOfRangeException(nameof(seat));
            lock (Gate)
            {
                if (disposed) return;
                stepGen++; // Cancel any in-flight auto-step cleanly on hotswap
                ApplySeatModeLocked(seat, mode);
                BroadcastLocked();
                if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
            }
        }

        void ApplySeatModeLocked(int seat, string mode)
        {
            string m = (mode ?? "human").Trim().ToLowerInvariant();
            SeatModes[seat] = m;
            switch (m)
            {
                case "bot:simple":
                    Host.Bot[seat] = true;
                    Host.Level[seat] = OcgBotLevel.Simple;
                    break;
                case "bot:easy":
                    Host.Bot[seat] = true;
                    Host.Level[seat] = OcgBotLevel.Easy;
                    break;
                case "bot:medium":
                case "bot":
                case "ai":
                    SeatModes[seat] = "bot:medium";
                    Host.Bot[seat] = true;
                    Host.Level[seat] = OcgBotLevel.Medium;
                    break;
                case "bot:passive":
                case "passive":
                    SeatModes[seat] = "bot:passive";
                    Host.Bot[seat] = true;
                    Host.Level[seat] = OcgBotLevel.Passive;
                    break;
                case "agent":
                    Host.Bot[seat] = false;
                    break;
                default:
                    SeatModes[seat] = "human";
                    Host.Bot[seat] = false;
                    break;
            }
        }

        public void SetSeatGoals(int seat, List<OcgGoal> goals)
        {
            if (seat < 0 || seat > 1) throw new ArgumentOutOfRangeException(nameof(seat));
            lock (Gate)
            {
                if (disposed) return;
                Host.SeatGoals[seat].Clear();
                if (goals != null) Host.SeatGoals[seat].AddRange(goals);
                BroadcastLocked();
            }
        }

        public bool StepOnce()
        {
            lock (Gate)
            {
                if (disposed || Host.Finished || !Host.BotTurn) return false;
                int beforeReplies = Host.Replies.Count;
                Host.Step();
                bool acted = Host.Replies.Count > beforeReplies || Host.Finished;
                if (acted)
                {
                    history.Add(Host.CreateSave());
                    BroadcastLocked();
                }
                return acted;
            }
        }

        void ScheduleAutoStepLocked()
        {
            int gen = ++stepGen;
            int delay = Math.Max(0, StepDelayMs);
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    if (delay > 0) await Task.Delay(delay);
                    lock (Gate)
                    {
                        if (disposed || Paused || gen != stepGen || Host.Finished || !Host.BotTurn) return;
                        bool stepped = Host.Step();
                        if (stepped)
                        {
                            history.Add(Host.CreateSave());
                            BroadcastLocked();
                        }
                        if (!stepped || Host.Finished || !Host.BotTurn) return;
                    }
                }
            });
        }

        public void ApplyAction(JObject req, string lang)
        {
            lock (Gate)
            {
                if (disposed) throw new InvalidOperationException("Session disposed.");
                if (Host.Finished) throw new InvalidOperationException("Duel already finished.");
                if (!Host.HasPrompt) throw new InvalidOperationException("No active prompt.");
                if (Host.Bot[Host.PromptSeat])
                    throw new InvalidOperationException($"Seat {Host.PromptSeat} is currently controlled by AI ({SeatModes[Host.PromptSeat]}). Hotswap it to human/agent first.");

                var prompt = Host.Prompt;
                OcgReply reply = BuildReplyFromRequest(prompt, req, lang, out string actionLabel);
                int seat = Host.PromptSeat;
                string comment = (string)req["comment"] ?? "";
                string actor = (string)req["actor"] ?? SeatModes[seat];
                int replyIdx = Host.Replies.Count;

                Host.Reply(reply);
                history.Add(Host.CreateSave());
                if (!string.IsNullOrWhiteSpace(comment) || actor == "agent")
                {
                    Notes.Add(new AgentNote
                    {
                        ReplyIndex = replyIdx,
                        Seat = seat,
                        Actor = actor,
                        ActionLabel = actionLabel,
                        Comment = comment,
                        TimestampUtc = DateTime.UtcNow
                    });
                }
                BroadcastLocked();
                if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
            }
        }

        public void RewindToReply(int replyCount)
        {
            lock (Gate)
            {
                if (disposed) return;
                stepGen++;
                Paused = true; // Pause immediately on rewind so user/agent can inspect or branch cleanly
                int target = Math.Max(0, Math.Min(replyCount, Host.Replies.Count));
                // Prefer exact checkpoint from history (carries valid fingerprint)
                OcgDuelSave snap = history.LastOrDefault(h => h.replies.Count == target);
                if (snap == null)
                {
                    snap = history.LastOrDefault(h => h.replies.Count <= target) ?? history[0];
                }

                var goals0 = new List<OcgGoal>(Host.SeatGoals[0]);
                var goals1 = new List<OcgGoal>(Host.SeatGoals[1]);
                var rebuilt = OcgDuelHost.Restore(snap);
                if (rebuilt.RestoreFailed)
                {
                    rebuilt.Dispose();
                    throw new InvalidOperationException("Rewind failed: " + rebuilt.Error);
                }
                Host.Dispose();
                Host = rebuilt;
                Host.SeatGoals[0].AddRange(goals0);
                Host.SeatGoals[1].AddRange(goals1);
                ApplySeatModeLocked(0, SeatModes[0]);
                ApplySeatModeLocked(1, SeatModes[1]);
                history.RemoveAll(h => h.replies.Count > Host.Replies.Count);
                Notes.RemoveAll(n => n.ReplyIndex >= Host.Replies.Count);
                BroadcastLocked();
            }
        }

        public void ApplyDebugOp(JObject req)
        {
            lock (Gate)
            {
                if (disposed) return;
                string op = ((string)req["op"] ?? "").Trim().ToLowerInvariant();
                bool ok = op switch
                {
                    "setlp" => Host.DebugSetLP((int)req["seat"], (int)req["lp"]),
                    "draw" => Host.DebugDraw((int)req["seat"]),
                    "mill" => Host.DebugMill((int)req["seat"]),
                    "shuffle" => Host.DebugShuffleDeck((int)req["seat"]),
                    "resetuses" => Host.DebugResetPlayerUses((int)req["seat"]),
                    "move" => Host.DebugMoveCard(
                        (int)req["srcSeat"], (byte)(int)req["srcLoc"], (int)req["srcSeq"],
                        (int)req["dstSeat"], (byte)(int)req["dstLoc"], (int)(req["dstSeq"] ?? 0),
                        (byte)(int)(req["dstPos"] ?? OcgPosition.FaceUpAttack),
                        (bool)(req["specialSummon"] ?? false)),
                    "position" => Host.DebugSetPosition((int)req["seat"], (byte)(int)req["loc"], (int)req["seq"], (byte)(int)req["pos"]),
                    _ => throw new ArgumentException("Unknown debug op: " + op)
                };
                if (!ok) throw new InvalidOperationException("Debug op rejected by core.");
                BroadcastLocked();
            }
        }

        public OcgDuelSave SnapshotSave()
        {
            lock (Gate)
            {
                return Host.CreateSave();
            }
        }

        public List<OcgGoal> GetSeatGoalsCopy(int seat)
        {
            lock (Gate)
            {
                return new List<OcgGoal>(Host.SeatGoals[seat]);
            }
        }

        // One-click player autoplay: calculates the best route toward the seat's active Endboard Goals
        // and executes its steps on the live duel, stopping safely if state diverges or opponent responds.
        public (int executed, OcgComboRoute route, string stopReason) AutoplayToEndboard(OcgComboOptions opts, string lang)
        {
            OcgDuelSave save;
            int mySeat;
            lock (Gate)
            {
                if (disposed || Host.Finished || !Host.HasPrompt)
                    throw new InvalidOperationException("No active prompt for autoplay.");
                mySeat = Host.PromptSeat;
                save = Host.CreateSave();
                if (opts.Goals == null || opts.Goals.Count == 0)
                    opts.Goals = new List<OcgGoal>(Host.SeatGoals[mySeat]);
            }

            var calc = new OcgComboCalculator();
            var res = calc.CalculateFromSave(save, null, opts);
            var route = res.Routes.FirstOrDefault();
            if (route == null || route.Steps.Count == 0)
                return (0, null, res.Error ?? "No combo route found.");

            int executed = 0;
            string reason = "Completed calculated route.";
            foreach (var step in route.Steps)
            {
                lock (Gate)
                {
                    if (disposed || Host.Finished || !Host.HasPrompt || Host.PromptSeat != mySeat)
                    {
                        reason = Host.Finished ? "Duel finished." : "Handed control to opponent.";
                        break;
                    }
                    // OcgDuelHost auto-passes empty SelectChain windows; skip redundant Pass steps from the solver trace.
                    if (step.PromptKind == OcgPromptKind.SelectChain && step.ActionKind == "Pass" && Host.Prompt.Kind != OcgPromptKind.SelectChain)
                        continue;

                    if (Host.Prompt.Kind != step.PromptKind)
                    {
                        reason = $"Stopped: prompt diverged (expected {step.PromptKind}, got {Host.Prompt.Kind}).";
                        break;
                    }

                    OcgReply liveReply = MatchLiveReply(Host.Prompt, step);
                    int beforeReplies = Host.Replies.Count;
                    Host.Reply(liveReply);
                    if (Host.Retries > 0)
                    {
                        reason = $"Stopped: engine rejected {step.Label} (state diverged).";
                        break;
                    }
                    if (Host.Replies.Count > beforeReplies)
                    {
                        executed++;
                        history.Add(Host.CreateSave());
                        Notes.Add(new AgentNote
                        {
                            ReplyIndex = beforeReplies,
                            Seat = mySeat,
                            Actor = "autoplay",
                            ActionLabel = step.Label,
                            Comment = route.Goal != null ? $"Autoplay → {route.Goal.GoalName} ({route.Goal.MatchedCount}/{route.Goal.TotalCount})" : "Autoplay combo",
                            TimestampUtc = DateTime.UtcNow
                        });
                        BroadcastLocked();
                    }
                }
            }
            lock (Gate)
            {
                if (!Paused && Host.BotTurn) ScheduleAutoStepLocked();
            }
            return (executed, route, reason);
        }

        // Matches a planned step by meaning (ActionKind + CardCode + Description) against the live prompt
        // so masked deck order differences never break one-click Autoplay.
        static OcgReply MatchLiveReply(OcgPrompt p, OcgComboStep step)
        {
            if (p.Kind == OcgPromptKind.SelectCard && step.CardCode != 0 && p.Min == 1 && p.Max == 1)
            {
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == step.CardCode) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.IdleCommand && step.CardCode != 0)
            {
                if (step.ActionKind == "SpSummon")
                    for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == step.CardCode) return p.SpSummon(i);
                if (step.ActionKind == "Summon")
                    for (int i = 0; i < p.Summonable.Count; i++) if (p.Summonable[i].Code == step.CardCode) return p.Summon(i);
                if (step.ActionKind == "Activate")
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == step.CardCode && p.Activatable[i].Description == step.Description) return p.Activate(i);
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == step.CardCode) return p.Activate(i);
                }
                if (step.ActionKind == "SetMonster")
                    for (int i = 0; i < p.MSettable.Count; i++) if (p.MSettable[i].Code == step.CardCode) return p.SetMonster(i);
                if (step.ActionKind == "SetSpellTrap")
                    for (int i = 0; i < p.SSettable.Count; i++) if (p.SSettable[i].Code == step.CardCode) return p.SetSpellTrap(i);
            }
            if (p.Kind == OcgPromptKind.SelectChain && step.ActionKind == "Chain" && step.CardCode != 0)
            {
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Card.Code == step.CardCode && p.Activatable[i].Description == step.Description) return p.Chain(i);
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Card.Code == step.CardCode) return p.Chain(i);
            }
            return step.Reply;
        }

        OcgReply BuildReplyFromRequest(OcgPrompt p, JObject req, string lang, out string actionLabel)
        {
            actionLabel = p.Kind.ToString();
            if (req["pass"]?.Value<bool>() == true) { actionLabel = "Pass"; return p.Pass(); }
            if (req["cancel"]?.Value<bool>() == true) { actionLabel = "Cancel"; return p.Cancel(); }
            if (req["finish"]?.Value<bool>() == true) { actionLabel = "Finish"; return p.Finish(); }

            if (req["replyBytes"] is JArray rawBytes)
            {
                actionLabel = "RawBytes";
                return OcgReply.Of(rawBytes.Select(x => (byte)(int)x).ToArray());
            }
            if (req["replyValue"] != null && req["replyValue"].Type == JTokenType.Integer)
            {
                actionLabel = "RawValue";
                return OcgReply.Int((int)req["replyValue"]);
            }

            if (req["indices"] is JArray idxArr)
            {
                var picks = idxArr.Select(x => (int)x).ToList();
                actionLabel = $"Select [{string.Join(",", picks)}]";
                if (p.Kind == OcgPromptKind.SortCard) return p.Sort(picks);
                if (p.Kind == OcgPromptKind.SelectCounter) return p.RemoveCounters(picks);
                if (p.Kind == OcgPromptKind.SelectUnselect && picks.Count == 1) return p.Pick(picks[0]);
                return p.Select(picks);
            }

            if (req["optionIndex"] != null && req["optionIndex"].Type == JTokenType.Integer)
            {
                int optIdx = (int)req["optionIndex"];
                var opts = BuildFlatOptions(p, Host, catalog, lang);
                if ((uint)optIdx >= opts.Count)
                    throw new ArgumentOutOfRangeException(nameof(optIdx), $"Option index {optIdx} out of range (0..{opts.Count - 1}).");
                actionLabel = opts[optIdx].Label;
                return opts[optIdx].Reply;
            }

            throw new ArgumentException("Action must specify optionIndex, indices, pass/cancel/finish, or replyValue/replyBytes.");
        }

        public JObject SerializeState(string lang, int? viewerSeat = null, bool revealAll = true)
        {
            lock (Gate)
            {
                RecordResultIfFinishedLocked();
                Host.Board.Read(Host.Duel, includeDeck: revealAll);
                int promptSeat = Host.HasPrompt ? Host.PromptSeat : -1;
                var playersArr = new JArray();
                for (int seat = 0; seat < 2; seat++)
                {
                    int cp = Host.SeatToCore(seat);
                    var pb = Host.Board.Players[cp];
                    bool showPrivate = revealAll || !viewerSeat.HasValue || viewerSeat.Value == seat || SeatModes[seat] == "human" || SeatModes[seat] == "agent";

                    playersArr.Add(new JObject
                    {
                        ["seat"] = seat,
                        ["deckKey"] = DeckKeys[seat],
                        ["deckName"] = DeckNames[seat],
                        ["mode"] = SeatModes[seat],
                        ["isBot"] = Host.Bot[seat],
                        ["botLevel"] = Host.Level[seat].ToString(),
                        ["lp"] = pb.LP,
                        ["deckCount"] = pb.DeckCount,
                        ["handCount"] = pb.HandCount,
                        ["graveCount"] = pb.GraveCount,
                        ["removedCount"] = pb.RemovedCount,
                        ["extraCount"] = pb.ExtraCount,
                        ["mzone"] = SerializeSlots(pb.MZone, showPrivate, lang),
                        ["szone"] = SerializeSlots(pb.SZone, showPrivate, lang),
                        ["hand"] = SerializePile(pb.Hand, showPrivate, lang),
                        ["grave"] = SerializePile(pb.Grave, true, lang),
                        ["removed"] = SerializePile(pb.Removed, showPrivate, lang),
                        ["extra"] = SerializePile(pb.Extra, showPrivate, lang),
                        ["goals"] = OcgGoal.WriteGoals(Host.SeatGoals[seat])
                    });
                }

                var chainArr = new JArray();
                foreach (var cl in Host.Board.Chain)
                {
                    chainArr.Add(new JObject
                    {
                        ["seat"] = Host.CoreToSeat(cl.Controller),
                        ["code"] = cl.Code,
                        ["name"] = catalog.CardName(cl.Code, lang),
                        ["desc"] = cl.Description,
                        ["descText"] = catalog.ResolveHintDescription(cl.Description, lang)
                    });
                }

                var logArr = new JArray();
                int logStart = Math.Max(0, Host.Log.Count - 120);
                for (int i = logStart; i < Host.Log.Count; i++)
                {
                    var e = Host.Log[i];
                    logArr.Add(new JObject
                    {
                        ["index"] = i,
                        ["turn"] = e.Turn,
                        ["seat"] = e.Seat,
                        ["kind"] = e.Kind,
                        ["kindName"] = LogKindName(e.Kind),
                        ["code"] = e.Code,
                        ["cardName"] = e.Code != 0 ? catalog.CardName(e.Code, lang) : "",
                        ["value"] = e.Value,
                        ["text"] = e.Text ?? "",
                        ["desc"] = e.Description,
                        ["descText"] = e.Description != 0 ? catalog.ResolveHintDescription(e.Description, lang) : "",
                        ["group"] = e.Group,
                        ["link"] = e.Link
                    });
                }

                var notesArr = new JArray();
                foreach (var n in Notes)
                {
                    notesArr.Add(new JObject
                    {
                        ["replyIndex"] = n.ReplyIndex,
                        ["seat"] = n.Seat,
                        ["actor"] = n.Actor,
                        ["action"] = n.ActionLabel,
                        ["comment"] = n.Comment
                    });
                }

                return new JObject
                {
                    ["id"] = Id,
                    ["version"] = Version,
                    ["matchNumber"] = MatchNumber,
                    ["wins"] = new JArray(Wins),
                    ["turn"] = Host.Duel.Turn,
                    ["turnSeat"] = Host.CoreToSeat(Host.Duel.TurnPlayer),
                    ["phase"] = Host.Duel.Phase,
                    ["phaseName"] = PhaseName(Host.Duel.Phase),
                    ["paused"] = Paused,
                    ["stepDelayMs"] = StepDelayMs,
                    ["finished"] = Host.Finished,
                    ["winner"] = Host.Winner,
                    ["error"] = Host.Error ?? "",
                    ["replyCount"] = Host.Replies.Count,
                    ["dark"] = Host.Dark,
                    ["players"] = playersArr,
                    ["chain"] = chainArr,
                    ["prompt"] = Host.HasPrompt && !Host.Finished ? SerializePrompt(Host.Prompt, Host, catalog, lang) : null,
                    ["promptSeat"] = promptSeat,
                    ["awaitingHuman"] = Host.AwaitingHuman,
                    ["botTurn"] = Host.BotTurn,
                    ["log"] = logArr,
                    ["notes"] = notesArr
                };
            }
        }

        JArray SerializeSlots(OcgCardInfo[] slots, bool showPrivate, string lang)
        {
            var arr = new JArray();
            for (int i = 0; i < slots.Length; i++)
                arr.Add(slots[i] == null ? JValue.CreateNull() : SerializeCard(slots[i], showPrivate || slots[i].FaceUp, lang, i));
            return arr;
        }

        JArray SerializePile(List<OcgCardInfo> list, bool showPrivate, string lang)
        {
            var arr = new JArray();
            for (int i = 0; i < list.Count; i++)
                arr.Add(SerializeCard(list[i], showPrivate || list[i].FaceUp, lang, i));
            return arr;
        }

        JObject SerializeCard(OcgCardInfo c, bool visible, string lang, int slotIdx)
        {
            if (!visible)
            {
                return new JObject
                {
                    ["hidden"] = true,
                    ["sequence"] = slotIdx,
                    ["location"] = c.Location,
                    ["position"] = c.Position,
                    ["faceUp"] = false
                };
            }
            var meta = catalog.Get(c.Code);
            return new JObject
            {
                ["hidden"] = false,
                ["code"] = c.Code,
                ["currentCode"] = c.CurrentCode != 0 ? c.CurrentCode : c.Code,
                ["name"] = catalog.CardName(c.CurrentCode != 0 ? c.CurrentCode : c.Code, lang),
                ["type"] = c.Type,
                ["typeLabel"] = meta?.TypeLabel ?? OcgEraCards.CardTypeName(c.Type) ?? "",
                ["attribute"] = OcgEraCards.PrimaryAttributeName(c.Attribute) ?? "",
                ["race"] = string.Join("/", OcgEraCards.RaceNames(c.Race)),
                ["level"] = (int)(c.Rank > 0 ? c.Rank : c.Link > 0 ? c.Link : c.Level),
                ["atk"] = c.Attack,
                ["def"] = c.Defense,
                ["baseAtk"] = c.BaseAttack,
                ["baseDef"] = c.BaseDefense,
                ["location"] = c.Location,
                ["sequence"] = slotIdx,
                ["position"] = c.Position,
                ["faceUp"] = c.FaceUp,
                ["attacking"] = c.Attacking,
                ["disabled"] = c.Disabled,
                ["isEra"] = meta?.IsEra ?? false,
                ["overlay"] = new JArray(c.Overlay.Select(x => new JObject { ["code"] = x, ["name"] = catalog.CardName(x, lang) })),
                ["counters"] = new JArray(c.Counters.Select(x => new JObject { ["type"] = (int)(x & 0xffff), ["count"] = (int)(x >> 16) }))
            };
        }

        public sealed class FlatOption
        {
            public int Index;
            public string ActionKind = "";
            public string Label = "";
            public uint CardCode;
            public byte Location;
            public byte Sequence;
            public uint Desc;
            public string DescText = "";
            public OcgReply Reply;
        }

        public static List<FlatOption> BuildFlatOptions(OcgPrompt p, OcgDuelHost host, CardCatalogService catalog, string lang)
        {
            var list = new List<FlatOption>();
            void Add(string kind, string label, OcgReply reply, uint code = 0, byte loc = 0, byte seq = 0, uint desc = 0)
            {
                string descText = desc != 0 ? catalog.ResolveHintDescription(desc, lang) : "";
                string fullLabel = string.IsNullOrEmpty(descText) ? label : $"{label} — {descText}";
                list.Add(new FlatOption
                {
                    Index = list.Count,
                    ActionKind = kind,
                    Label = fullLabel,
                    CardCode = code,
                    Location = loc,
                    Sequence = seq,
                    Desc = desc,
                    DescText = descText,
                    Reply = reply
                });
            }

            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    for (int i = 0; i < p.SpSummonable.Count; i++)
                    {
                        var c = p.SpSummonable[i];
                        Add("SpSummon", $"Special Summon {catalog.CardName(c.Code, lang)}", p.SpSummon(i), c.Code, c.Location, c.Sequence);
                    }
                    for (int i = 0; i < p.Summonable.Count; i++)
                    {
                        var c = p.Summonable[i];
                        Add("Summon", $"Normal Summon {catalog.CardName(c.Code, lang)}", p.Summon(i), c.Code, c.Location, c.Sequence);
                    }
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        var a = p.Activatable[i];
                        Add("Activate", $"Activate {catalog.CardName(a.Card.Code, lang)}", p.Activate(i), a.Card.Code, a.Card.Location, a.Card.Sequence, a.Description);
                    }
                    for (int i = 0; i < p.MSettable.Count; i++)
                    {
                        var c = p.MSettable[i];
                        Add("SetMonster", $"Set Monster {catalog.CardName(c.Code, lang)}", p.SetMonster(i), c.Code, c.Location, c.Sequence);
                    }
                    for (int i = 0; i < p.SSettable.Count; i++)
                    {
                        var c = p.SSettable[i];
                        Add("SetSpellTrap", $"Set S/T {catalog.CardName(c.Code, lang)}", p.SetSpellTrap(i), c.Code, c.Location, c.Sequence);
                    }
                    for (int i = 0; i < p.Repositionable.Count; i++)
                    {
                        var c = p.Repositionable[i];
                        Add("Reposition", $"Change Position {catalog.CardName(c.Code, lang)}", p.Reposition(i), c.Code, c.Location, c.Sequence);
                    }
                    if (p.CanBattlePhase) Add("BattlePhase", "Enter Battle Phase", p.BattlePhase());
                    if (p.CanEndPhase) Add("EndPhase", "End Turn", p.EndPhase());
                    break;

                case OcgPromptKind.BattleCommand:
                    for (int i = 0; i < p.Attackers.Count; i++)
                    {
                        var a = p.Attackers[i];
                        Add("Attack", $"Attack with {catalog.CardName(a.Card.Code, lang)}" + (a.DirectAttack ? " (Direct)" : ""), p.Attack(i), a.Card.Code, a.Card.Location, a.Card.Sequence);
                    }
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        var a = p.Activatable[i];
                        Add("Activate", $"Activate {catalog.CardName(a.Card.Code, lang)}", p.Activate(i), a.Card.Code, a.Card.Location, a.Card.Sequence, a.Description);
                    }
                    if (p.CanMain2) Add("Main2", "Enter Main Phase 2", p.Main2());
                    if (p.CanEndPhase) Add("EndPhase", "End Turn", p.EndPhase());
                    break;

                case OcgPromptKind.SelectChain:
                {
                    bool forced = p.Activatable.Any(a => a.Forced);
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        var a = p.Activatable[i];
                        if (forced && !a.Forced) continue;
                        Add("Chain", $"Chain {catalog.CardName(a.Card.Code, lang)}", p.Chain(i), a.Card.Code, a.Card.Location, a.Card.Sequence, a.Description);
                    }
                    if (!forced) Add("Pass", "Pass (Do not chain)", p.Pass());
                    break;
                }

                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    Add("Yes", $"Yes ({catalog.CardName(p.Card.Code, lang)})", p.Yes(), p.Card.Code, p.Card.Location, p.Card.Sequence, p.Description);
                    Add("No", "No", p.No(), p.Card.Code, p.Card.Location, p.Card.Sequence, p.Description);
                    break;

                case OcgPromptKind.Option:
                    for (int i = 0; i < p.Values.Count; i++)
                        Add("Option", $"Option #{i + 1}", p.Choose(i), 0, 0, 0, p.Values[i]);
                    break;

                case OcgPromptKind.StageAsk:
                    for (int i = 0; i < Math.Max(1, p.Count); i++)
                        Add("StageAsk", $"Stage {p.StageId} Option #{i + 1}" + (i == p.BotDefault ? " (Default)" : ""), p.Choose(i));
                    break;

                case OcgPromptKind.SelectPosition:
                    if ((p.Mask & OcgPosition.FaceUpAttack) != 0) Add("Position", "Face-up Attack", p.Position(OcgPosition.FaceUpAttack), p.Card.Code);
                    if ((p.Mask & OcgPosition.FaceUpDefense) != 0) Add("Position", "Face-up Defense", p.Position(OcgPosition.FaceUpDefense), p.Card.Code);
                    if ((p.Mask & OcgPosition.FaceDownDefense) != 0) Add("Position", "Face-down Defense", p.Position(OcgPosition.FaceDownDefense), p.Card.Code);
                    if ((p.Mask & OcgPosition.FaceDownAttack) != 0) Add("Position", "Face-down Attack", p.Position(OcgPosition.FaceDownAttack), p.Card.Code);
                    break;

                case OcgPromptKind.SelectPlace:
                case OcgPromptKind.SelectDisfield:
                {
                    var places = new List<OcgPlace>();
                    p.AvailablePlaces(places);
                    if (p.Count <= 1)
                    {
                        for (int i = 0; i < places.Count; i++)
                        {
                            var pl = places[i];
                            int seat = host.CoreToSeat(pl.Player);
                            string zoneName = pl.Location == OcgLocation.MZone ? (pl.Sequence >= 5 ? $"EMZ {pl.Sequence - 4}" : $"MMZ {pl.Sequence + 1}")
                                : pl.Sequence == 5 ? "Field Zone" : $"STZ {pl.Sequence + 1}";
                            Add("Place", $"Seat {seat + 1} {zoneName}", p.Place(new[] { pl }), 0, pl.Location, pl.Sequence);
                        }
                    }
                    break;
                }

                case OcgPromptKind.RockPaperScissors:
                    Add("RPS", "Scissors", p.Choose(1));
                    Add("RPS", "Rock", p.Choose(2));
                    Add("RPS", "Paper", p.Choose(3));
                    break;

                case OcgPromptKind.AnnounceNumber:
                    for (int i = 0; i < p.Values.Count; i++)
                        Add("Number", p.Values[i].ToString(), p.Choose(i));
                    break;

                case OcgPromptKind.AnnounceRace:
                    for (int bit = 0; bit < 26; bit++)
                    {
                        uint m = 1u << bit;
                        if ((p.Mask & m) != 0)
                            Add("Race", string.Join("/", OcgEraCards.RaceNames(m)), p.Announce(m));
                    }
                    break;

                case OcgPromptKind.AnnounceAttribute:
                    for (int bit = 0; bit < 7; bit++)
                    {
                        uint m = 1u << bit;
                        if ((p.Mask & m) != 0)
                            Add("Attribute", OcgEraCards.PrimaryAttributeName(m) ?? $"Attr {m}", p.Announce(m));
                    }
                    break;

                case OcgPromptKind.SelectCard:
                    if (p.Min == 1 && p.Max == 1)
                    {
                        for (int i = 0; i < p.Cards.Count; i++)
                        {
                            var c = p.Cards[i].Card;
                            Add("Select", $"Select {catalog.CardName(c.Code, lang)} ({LocationName(c.Location)})", p.Select(new[] { i }), c.Code, c.Location, c.Sequence);
                        }
                        if (p.Cancelable) Add("Cancel", "Cancel", p.Cancel());
                    }
                    break;
            }
            return list;
        }

        public static JObject SerializePrompt(OcgPrompt p, OcgDuelHost host, CardCatalogService catalog, string lang)
        {
            var opts = BuildFlatOptions(p, host, catalog, lang);
            var optsArr = new JArray();
            foreach (var o in opts)
            {
                optsArr.Add(new JObject
                {
                    ["index"] = o.Index,
                    ["actionKind"] = o.ActionKind,
                    ["label"] = o.Label,
                    ["cardCode"] = o.CardCode,
                    ["cardName"] = o.CardCode != 0 ? catalog.CardName(o.CardCode, lang) : "",
                    ["location"] = o.Location,
                    ["sequence"] = o.Sequence,
                    ["desc"] = o.Desc,
                    ["descText"] = o.DescText
                });
            }

            var cardsArr = new JArray();
            for (int i = 0; i < p.Cards.Count; i++)
            {
                var c = p.Cards[i].Card;
                cardsArr.Add(new JObject
                {
                    ["index"] = i,
                    ["code"] = c.Code,
                    ["name"] = catalog.CardName(c.Code, lang),
                    ["seat"] = host.CoreToSeat(c.Controller),
                    ["location"] = c.Location,
                    ["locationName"] = LocationName(c.Location),
                    ["sequence"] = c.Sequence,
                    ["param"] = p.Cards[i].Param
                });
            }

            var selectedArr = new JArray();
            for (int i = 0; i < p.Selected.Count; i++)
            {
                var c = p.Selected[i].Card;
                selectedArr.Add(new JObject
                {
                    ["index"] = i,
                    ["code"] = c.Code,
                    ["name"] = catalog.CardName(c.Code, lang),
                    ["seat"] = host.CoreToSeat(c.Controller),
                    ["location"] = c.Location,
                    ["sequence"] = c.Sequence,
                    ["param"] = p.Selected[i].Param
                });
            }

            var placesArr = new JArray();
            if (p.Kind == OcgPromptKind.SelectPlace || p.Kind == OcgPromptKind.SelectDisfield)
            {
                var avail = new List<OcgPlace>();
                p.AvailablePlaces(avail);
                for (int i = 0; i < avail.Count; i++)
                {
                    var pl = avail[i];
                    placesArr.Add(new JObject
                    {
                        ["index"] = i,
                        ["seat"] = host.CoreToSeat(pl.Player),
                        ["location"] = pl.Location,
                        ["sequence"] = pl.Sequence
                    });
                }
            }

            return new JObject
            {
                ["kind"] = p.Kind.ToString(),
                ["seat"] = host.CoreToSeat(p.Player),
                ["min"] = p.Min,
                ["max"] = p.Max,
                ["count"] = p.Count,
                ["cancelable"] = p.Cancelable,
                ["finishable"] = p.Finishable,
                ["sumTarget"] = p.SumTarget,
                ["sumExact"] = p.SumExact,
                ["cardCode"] = p.Card.Code,
                ["cardName"] = p.Card.Code != 0 ? catalog.CardName(p.Card.Code, lang) : "",
                ["description"] = p.Description,
                ["descriptionText"] = p.Description != 0 ? catalog.ResolveHintDescription(p.Description, lang) : "",
                ["options"] = optsArr,
                ["cards"] = cardsArr,
                ["selected"] = selectedArr,
                ["places"] = placesArr
            };
        }

        public static string PhaseName(int phase) => phase switch
        {
            0x01 => "Draw",
            0x02 => "Standby",
            0x04 => "Main 1",
            0x08 => "Battle Start",
            0x10 => "Battle Step",
            0x20 => "Damage",
            0x40 => "Damage Calc",
            0x80 => "Battle End",
            0x100 => "Main 2",
            0x200 => "End",
            _ => $"Phase 0x{phase:X}"
        };

        public static string LocationName(byte loc) => (loc & 0x7f) switch
        {
            OcgLocation.Deck => "Deck",
            OcgLocation.Hand => "Hand",
            OcgLocation.MZone => "Monster Zone",
            OcgLocation.SZone => "Spell/Trap Zone",
            OcgLocation.Grave => "Graveyard",
            OcgLocation.Removed => "Banished",
            OcgLocation.Extra => "Extra Deck",
            _ => $"Loc {loc}"
        };

        static string LogKindName(byte kind) => kind switch
        {
            OcgMsg.NewTurn => "NewTurn",
            OcgMsg.NewPhase => "NewPhase",
            OcgMsg.Draw => "Draw",
            OcgMsg.Summoning => "Summon",
            OcgMsg.SpSummoning => "SpSummon",
            OcgMsg.FlipSummoning => "FlipSummon",
            OcgMsg.Chaining => "Chain",
            OcgMsg.ChainSolving => "Resolve",
            OcgMsg.Attack => "Attack",
            OcgMsg.Damage => "Damage",
            OcgMsg.Recover => "Recover",
            OcgMsg.PayLpCost => "PayLP",
            OcgMsg.Move => "Move",
            OcgMsg.Set => "Set",
            OcgMsg.Win => "Win",
            OcgMsg.StageNotify => "StageNotify",
            _ => $"Msg#{kind}"
        };

        public void Dispose()
        {
            lock (Gate)
            {
                if (disposed) return;
                disposed = true;
                stepGen++;
                Host?.Dispose();
            }
        }
    }

    public sealed class DuelSessionManager
    {
        readonly ConcurrentDictionary<string, DuelSession> sessions = new ConcurrentDictionary<string, DuelSession>();
        readonly CardCatalogService catalog;
        readonly DeckStore decks;

        public DuelSessionManager(CardCatalogService catalog, DeckStore decks)
        {
            this.catalog = catalog;
            this.decks = decks;
        }

        public DuelSession Get(string id) =>
            !string.IsNullOrEmpty(id) && sessions.TryGetValue(id, out var s) ? s : null;

        public IEnumerable<DuelSession> List() => sessions.Values;

        public DuelSession Create(JObject req)
        {
            string deck0Key = (string)req["deck0"] ?? decks.All.FirstOrDefault()?.Key;
            string deck1Key = (string)req["deck1"] ?? deck0Key;
            var d0 = decks.Get(deck0Key) ?? throw new ArgumentException($"Unknown deck0: {deck0Key}");
            var d1 = decks.Get(deck1Key) ?? throw new ArgumentException($"Unknown deck1: {deck1Key}");

            uint seed = req["seed"]?.Type == JTokenType.Integer ? (uint)(long)req["seed"] : (uint)Random.Shared.Next(1, int.MaxValue);
            int firstSeat = req["firstSeat"]?.Type == JTokenType.Integer ? (int)req["firstSeat"] : 0;
            if (firstSeat < 0 || firstSeat > 1) firstSeat = Random.Shared.Next(0, 2);

            string mode0 = (string)req["mode0"] ?? "human";
            string mode1 = (string)req["mode1"] ?? "bot:medium";
            bool dark = req["dark"]?.Type == JTokenType.Boolean && (bool)req["dark"];
            bool startPaused = req["paused"]?.Type == JTokenType.Boolean && (bool)req["paused"];
            int lp = req["lp"]?.Type == JTokenType.Integer ? (int)req["lp"] : 8000;

            uint[][] topCards = null;
            int[] startHands = null;
            if (req["topCards0"] is JArray tc0 || req["topCards1"] is JArray tc1)
            {
                var t0 = (req["topCards0"] as JArray)?.Select(x => (uint)(long)x).ToArray() ?? Array.Empty<uint>();
                var t1 = (req["topCards1"] as JArray)?.Select(x => (uint)(long)x).ToArray() ?? Array.Empty<uint>();
                topCards = new[] { t0, t1 };
                startHands = new[] { t0.Length > 0 ? t0.Length : 5, t1.Length > 0 ? t1.Length : 5 };
            }

            var mains = new[] { d0.ExpandMain(), d1.ExpandMain() };
            var extras = new[] { d0.ExpandExtra(), d1.ExpandExtra() };
            if (mains[0].Length == 0 || mains[1].Length == 0)
                throw new InvalidOperationException("Both decks must have at least 1 main-deck card.");

            var host = new OcgDuelHost(seed, mains, extras, firstSeat, false, false, lp: lp, startHand: 5, drawCount: 1, dark: dark, startHands: startHands, topCards: topCards);
            // Advance to Turn 1 Main Phase 1 prompt before attaching bot seat modes.
            host.Step();
            string id = Guid.NewGuid().ToString("N").Substring(0, 10);
            var session = new DuelSession(
                id, host,
                new[] { d0.Key, d1.Key },
                new[] { d0.Name, d1.Name },
                new[] { mode0, mode1 },
                new[] { d0.BotGoals(), d1.BotGoals() },
                catalog,
                startPaused);

            if (req["stepDelayMs"]?.Type == JTokenType.Integer)
                session.StepDelayMs = Math.Max(0, (int)req["stepDelayMs"]);

            // Keep memory bounded (max 16 live sessions)
            if (sessions.Count >= 16)
            {
                var oldest = sessions.Keys.FirstOrDefault();
                if (oldest != null && sessions.TryRemove(oldest, out var old)) old.Dispose();
            }
            sessions[id] = session;
            return session;
        }

        public DuelSession Rematch(string id, JObject req)
        {
            var session = Get(id) ?? throw new ArgumentException($"Duel session not found: {id}");
            string deck0Key = (string)req["deck0"] ?? session.DeckKeys[0];
            string deck1Key = (string)req["deck1"] ?? session.DeckKeys[1];
            var d0 = decks.Get(deck0Key) ?? throw new ArgumentException($"Unknown deck0: {deck0Key}");
            var d1 = decks.Get(deck1Key) ?? throw new ArgumentException($"Unknown deck1: {deck1Key}");

            uint seed = req["seed"]?.Type == JTokenType.Integer ? (uint)(long)req["seed"] : (uint)Random.Shared.Next(1, int.MaxValue);
            int firstSeat = req["firstSeat"]?.Type == JTokenType.Integer ? (int)req["firstSeat"] : Random.Shared.Next(0, 2);
            if (firstSeat < 0 || firstSeat > 1) firstSeat = Random.Shared.Next(0, 2);
            bool dark = req["dark"]?.Type == JTokenType.Boolean ? (bool)req["dark"] : session.Host.Dark;
            int lp = req["lp"]?.Type == JTokenType.Integer ? (int)req["lp"] : 8000;
            bool? pausedOverride = req["paused"]?.Type == JTokenType.Boolean ? (bool)req["paused"] : (bool?)null;

            uint[][] topCards = null;
            int[] startHands = null;
            if (req["topCards0"] is JArray || req["topCards1"] is JArray)
            {
                var t0 = (req["topCards0"] as JArray)?.Select(x => (uint)(long)x).ToArray() ?? Array.Empty<uint>();
                var t1 = (req["topCards1"] as JArray)?.Select(x => (uint)(long)x).ToArray() ?? Array.Empty<uint>();
                topCards = new[] { t0, t1 };
                startHands = new[] { t0.Length > 0 ? t0.Length : 5, t1.Length > 0 ? t1.Length : 5 };
            }

            var mains = new[] { d0.ExpandMain(), d1.ExpandMain() };
            var extras = new[] { d0.ExpandExtra(), d1.ExpandExtra() };
            var newHost = new OcgDuelHost(seed, mains, extras, firstSeat, false, false, lp: lp, startHand: 5, drawCount: 1, dark: dark, startHands: startHands, topCards: topCards);
            newHost.Step();

            session.Rematch(newHost, new[] { d0.Key, d1.Key }, new[] { d0.Name, d1.Name }, new[] { d0.BotGoals(), d1.BotGoals() }, pausedOverride);
            return session;
        }
    }
}
