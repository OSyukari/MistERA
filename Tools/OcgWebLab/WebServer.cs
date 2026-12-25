using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OcgWebLab
{
    public sealed class WebServer
    {
        readonly CardCatalogService catalog;
        readonly DeckStore decks;
        readonly DuelSessionManager sessions;
        readonly string webRoot;
        readonly int port;

        public WebServer(CardCatalogService catalog, DeckStore decks, DuelSessionManager sessions, string webRoot, int port)
        {
            this.catalog = catalog;
            this.decks = decks;
            this.sessions = sessions;
            this.webRoot = webRoot;
            this.port = port;
        }

        public async Task RunAsync(CancellationToken ct = default)
        {
            string prefix = $"http://127.0.0.1:{port}/";
            using var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();
            Console.WriteLine($"OCG Web Lab listening at {prefix}  (Ctrl+C to stop)");

            while (!ct.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().WaitAsync(ct); }
                catch (OperationCanceledException) { break; }
                catch (HttpListenerException) { break; }
                _ = Task.Run(() => HandleAsync(ctx), ct);
            }
        }

        async Task HandleAsync(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var res = ctx.Response;
            string path = req.Url?.AbsolutePath ?? "/";
            string method = req.HttpMethod;
            string lang = req.QueryString["lang"] ?? "zh-cn";

            try
            {
                res.Headers["Cache-Control"] = "no-store";

                // SSE stream for live spectating (e.g. watching an agent play in real time)
                if (method == "GET" && path.StartsWith("/api/duel/", StringComparison.Ordinal) && path.EndsWith("/events", StringComparison.Ordinal))
                {
                    string id = ExtractDuelId(path);
                    await HandleSseAsync(ctx, id);
                    return;
                }

                // Local card artwork (optional; 404 triggers clean blank text-card rendering in UI)
                if (method == "GET" && path.StartsWith("/art/", StringComparison.Ordinal))
                {
                    string stem = Path.GetFileNameWithoutExtension(path.Substring(5));
                    if (uint.TryParse(stem, out uint code) && catalog.FindArtPath(code) is string artPath)
                    {
                        res.ContentType = artPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
                        res.Headers["Cache-Control"] = "private, max-age=3600";
                        byte[] img = await File.ReadAllBytesAsync(artPath);
                        res.ContentLength64 = img.Length;
                        await res.OutputStream.WriteAsync(img);
                        res.Close();
                        return;
                    }
                    res.StatusCode = 404;
                    res.Close();
                    return;
                }

                // Static WebUI assets
                if (method == "GET" && !path.StartsWith("/api/", StringComparison.Ordinal))
                {
                    string file = path == "/" ? "index.html" : path.TrimStart('/');
                    if (file.Contains("..", StringComparison.Ordinal)) { res.StatusCode = 403; res.Close(); return; }
                    string full = Path.Combine(webRoot, file);
                    if (File.Exists(full))
                    {
                        res.ContentType = file.EndsWith(".css") ? "text/css; charset=utf-8"
                            : file.EndsWith(".js") ? "application/javascript; charset=utf-8"
                            : "text/html; charset=utf-8";
                        byte[] bytes = await File.ReadAllBytesAsync(full);
                        res.ContentLength64 = bytes.Length;
                        await res.OutputStream.WriteAsync(bytes);
                        res.Close();
                        return;
                    }
                    res.StatusCode = 404;
                    res.Close();
                    return;
                }

                // JSON API routes
                JToken result = await RouteApiAsync(method, path, req, lang);
                await WriteJsonAsync(res, 200, result);
            }
            catch (ArgumentException ex)
            {
                await WriteJsonAsync(res, 400, new JObject { ["error"] = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                await WriteJsonAsync(res, 409, new JObject { ["error"] = ex.Message });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[HTTP] {method} {path}: {ex}");
                await WriteJsonAsync(res, 500, new JObject { ["error"] = ex.Message });
            }
        }

        async Task HandleSseAsync(HttpListenerContext ctx, string duelId)
        {
            var session = sessions.Get(duelId);
            var res = ctx.Response;
            if (session == null) { res.StatusCode = 404; res.Close(); return; }

            res.StatusCode = 200;
            res.ContentType = "text/event-stream";
            res.Headers["Cache-Control"] = "no-cache";
            res.Headers["Connection"] = "keep-alive";

            using var writer = new StreamWriter(res.OutputStream, new UTF8Encoding(false), leaveOpen: true);
            using var signal = new SemaphoreSlim(0);
            string latestPayload = $"{{\"id\":\"{duelId}\",\"version\":{session.Version}}}";

            var sub = session.Subscribe(payload =>
            {
                latestPayload = payload;
                try { signal.Release(); } catch { }
            });

            try
            {
                await writer.WriteAsync($"data: {latestPayload}\n\n");
                await writer.FlushAsync();

                while (true)
                {
                    bool got = await signal.WaitAsync(15000);
                    if (got)
                    {
                        await writer.WriteAsync($"data: {latestPayload}\n\n");
                        await writer.FlushAsync();
                    }
                    else
                    {
                        await writer.WriteAsync(": ping\n\n");
                        await writer.FlushAsync();
                    }
                }
            }
            catch { }
            finally
            {
                session.Unsubscribe(sub);
                try { res.Close(); } catch { }
            }
        }

        async Task<JToken> RouteApiAsync(string method, string path, HttpListenerRequest req, string lang)
        {
            if (method == "GET" && path == "/api/health")
                return new JObject { ["ok"] = true, ["cards"] = catalog.Cards.Count, ["decks"] = decks.All.Count };

            if (method == "GET" && path == "/api/cards")
            {
                string q = req.QueryString["q"] ?? "";
                string type = req.QueryString["type"] ?? "";
                bool? era = req.QueryString["era"] == "true" ? true : req.QueryString["era"] == "false" ? false : (bool?)null;
                bool playableOnly = req.QueryString["playable"] != "false";
                int limit = int.TryParse(req.QueryString["limit"], out int l) ? Math.Clamp(l, 1, 500) : 120;
                var arr = new JArray();
                foreach (var c in catalog.Search(q, lang, type, era, playableOnly, limit))
                    arr.Add(SerializeCardMeta(c, lang));
                return new JObject { ["cards"] = arr };
            }

            if (method == "GET" && path.StartsWith("/api/card/", StringComparison.Ordinal))
            {
                if (!uint.TryParse(path.Substring(10), out uint code)) throw new ArgumentException("Invalid card ID.");
                var meta = catalog.Get(code);
                if (meta == null) throw new ArgumentException($"Card {code} not found.");
                return SerializeCardMeta(meta, lang);
            }

            if (method == "GET" && path == "/api/decks")
            {
                var arr = new JArray();
                foreach (var d in decks.All.OrderBy(x => x.Category).ThenBy(x => x.Name))
                {
                    arr.Add(new JObject
                    {
                        ["key"] = d.Key,
                        ["category"] = d.Category,
                        ["name"] = d.Name,
                        ["isCustom"] = d.IsCustom,
                        ["ruleset"] = d.Ruleset,
                        ["mainCount"] = d.MainTotal,
                        ["extraCount"] = d.ExtraTotal,
                        ["sideCount"] = d.SideTotal,
                        ["goalCount"] = d.Goals.Count
                    });
                }
                return new JObject { ["decks"] = arr };
            }

            if (method == "GET" && path == "/api/deck")
            {
                string key = req.QueryString["key"] ?? "";
                var d = decks.Get(key) ?? throw new ArgumentException($"Deck not found: {key}");
                return SerializeDeck(d, lang);
            }

            if (method == "POST" && path == "/api/deck/save")
            {
                var body = await ReadJsonAsync(req);
                bool overwritePreset = body["overwritePreset"]?.Value<bool>() == true;
                var rec = ParseDeckRecord(body);
                var saved = decks.Save(rec, overwritePreset);
                return SerializeDeck(saved, lang);
            }

            if (method == "POST" && path == "/api/deck/import-ydk")
            {
                var body = await ReadJsonAsync(req);
                string ydk = (string)body["ydk"] ?? "";
                string name = (string)body["name"] ?? "Imported";
                var parsed = DeckStore.ParseYdkText(ydk, name);
                return SerializeDeck(parsed, lang);
            }

            if (method == "GET" && path == "/api/deck/export-ydk")
            {
                string key = req.QueryString["key"] ?? "";
                var d = decks.Get(key) ?? throw new ArgumentException($"Deck not found: {key}");
                return new JObject { ["ydk"] = DeckStore.ExportYdk(d) };
            }

            // DeckEdit Opening Combo Calculator
            if (method == "POST" && path == "/api/calculator/opening")
            {
                var body = await ReadJsonAsync(req);
                uint[] main, extra;
                List<OcgGoal> goals;
                if (body["deckKey"] != null && body["main"] == null)
                {
                    var d = decks.Get((string)body["deckKey"]) ?? throw new ArgumentException("Unknown deckKey.");
                    main = d.ExpandMain();
                    extra = d.ExpandExtra();
                    goals = body["goals"] != null ? OcgGoal.ParseGoals(body["goals"]) : d.Goals;
                }
                else
                {
                    var parsed = ParseDeckRecord(body);
                    main = parsed.ExpandMain();
                    extra = parsed.ExpandExtra();
                    goals = parsed.Goals;
                }
                uint[] hand = (body["hand"] as JArray)?.Select(x => (uint)(long)x).ToArray() ?? Array.Empty<uint>();
                var opts = ParseComboOptions(body, goals);
                var calc = new OcgComboCalculator();
                var res = await Task.Run(() => calc.CalculateOpening(main, extra, hand, opts));
                return SerializeComboResult(res, lang);
            }

            // Duel sessions
            if (method == "GET" && path == "/api/duels")
            {
                var arr = new JArray();
                foreach (var s in sessions.List())
                    arr.Add(new JObject
                    {
                        ["id"] = s.Id,
                        ["deck0"] = s.DeckNames[0],
                        ["deck1"] = s.DeckNames[1],
                        ["mode0"] = s.SeatModes[0],
                        ["mode1"] = s.SeatModes[1],
                        ["paused"] = s.Paused,
                        ["turn"] = s.Host.Duel.Turn,
                        ["finished"] = s.Host.Finished
                    });
                return new JObject { ["duels"] = arr };
            }

            if (method == "POST" && path == "/api/duel")
            {
                var body = await ReadJsonAsync(req);
                var session = sessions.Create(body);
                return session.SerializeState(lang);
            }

            if (path.StartsWith("/api/duel/", StringComparison.Ordinal))
            {
                string id = ExtractDuelId(path);
                string sub = ExtractDuelSubpath(path);
                var session = sessions.Get(id) ?? throw new ArgumentException($"Duel session not found: {id}");

                if (method == "GET" && (sub == "" || sub == "state"))
                {
                    int? viewer = int.TryParse(req.QueryString["viewer"], out int v) ? v : (int?)null;
                    bool revealAll = req.QueryString["revealAll"] != "false";
                    return session.SerializeState(lang, viewer, revealAll);
                }

                if (method == "POST" && sub == "act")
                {
                    var body = await ReadJsonAsync(req);
                    session.ApplyAction(body, lang);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "seat")
                {
                    var body = await ReadJsonAsync(req);
                    int seat = (int)body["seat"];
                    string mode = (string)body["mode"] ?? "human";
                    session.SetSeatMode(seat, mode);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "pause")
                {
                    var body = await ReadJsonAsync(req);
                    bool paused = body["paused"]?.Value<bool>() ?? !session.Paused;
                    if (body["stepDelayMs"]?.Type == JTokenType.Integer)
                        session.StepDelayMs = Math.Max(0, (int)body["stepDelayMs"]);
                    session.SetPaused(paused);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "step")
                {
                    session.StepOnce();
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "rewind")
                {
                    var body = await ReadJsonAsync(req);
                    int target = body["replyCount"]?.Type == JTokenType.Integer ? (int)body["replyCount"] : Math.Max(0, session.Host.Replies.Count - 1);
                    session.RewindToReply(target);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "rematch")
                {
                    var body = await ReadJsonAsync(req);
                    sessions.Rematch(id, body);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "autoplay")
                {
                    var body = await ReadJsonAsync(req);
                    int promptSeat = session.Host.HasPrompt ? session.Host.PromptSeat : 0;
                    var goals = body["goals"] != null ? OcgGoal.ParseGoals(body["goals"]) : session.GetSeatGoalsCopy(promptSeat);
                    var opts = ParseComboOptions(body, goals);
                    var (executed, route, stopReason) = await Task.Run(() => session.AutoplayToEndboard(opts, lang));
                    var state = session.SerializeState(lang);
                    state["autoplay"] = new JObject
                    {
                        ["executed"] = executed,
                        ["totalSteps"] = route?.Steps.Count ?? 0,
                        ["goalName"] = route?.Goal?.GoalName ?? "",
                        ["goalMatched"] = route?.Goal?.MatchedCount ?? 0,
                        ["goalTotal"] = route?.Goal?.TotalCount ?? 0,
                        ["stopReason"] = stopReason
                    };
                    return state;
                }

                if (method == "POST" && sub == "debug")
                {
                    var body = await ReadJsonAsync(req);
                    session.ApplyDebugOp(body);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && sub == "goals")
                {
                    var body = await ReadJsonAsync(req);
                    int seat = body["seat"]?.Type == JTokenType.Integer ? (int)body["seat"] : 0;
                    var goals = OcgGoal.ParseGoals(body["goals"]);
                    session.SetSeatGoals(seat, goals);
                    return session.SerializeState(lang);
                }

                if (method == "POST" && (sub == "calculate" || sub == "bot-compare"))
                {
                    var body = await ReadJsonAsync(req);
                    var save = session.SnapshotSave();
                    int promptSeat = session.Host.HasPrompt ? session.Host.PromptSeat : 0;
                    var goals = body["goals"] != null ? OcgGoal.ParseGoals(body["goals"]) : session.GetSeatGoalsCopy(promptSeat);
                    var opts = ParseComboOptions(body, goals);
                    var calc = new OcgComboCalculator();
                    var res = await Task.Run(() => calc.CalculateFromSave(save, null, opts));
                    var json = SerializeComboResult(res, lang);

                    if (body["agentOptionIndex"]?.Type == JTokenType.Integer)
                    {
                        int agentIdx = (int)body["agentOptionIndex"];
                        var top = res.RootCandidates.FirstOrDefault();
                        var agentCand = res.RootCandidates.FirstOrDefault(c => c.OptionIndex == agentIdx);
                        int agentRank = agentCand != null ? res.RootCandidates.IndexOf(agentCand) + 1 : -1;
                        json["comparison"] = new JObject
                        {
                            ["agentOptionIndex"] = agentIdx,
                            ["agentRank"] = agentRank,
                            ["botTopOptionIndex"] = top?.OptionIndex ?? -1,
                            ["botTopLabel"] = top != null ? EnrichStepLabel(top.Step, lang) : "",
                            ["agentLabel"] = agentCand != null ? EnrichStepLabel(agentCand.Step, lang) : "",
                            ["scoreDelta"] = (agentCand != null && top != null) ? agentCand.BestLineScore - top.BestLineScore : 0.0,
                            ["matchesBot"] = top != null && top.OptionIndex == agentIdx
                        };
                    }
                    return json;
                }
            }

            throw new ArgumentException($"Unknown endpoint: {method} {path}");
        }

        static OcgComboOptions ParseComboOptions(JObject body, IReadOnlyList<OcgGoal> goals) => new OcgComboOptions
        {
            MaxRoutes = body["maxRoutes"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["maxRoutes"], 1, 24) : 12,
            Width = body["width"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["width"], 2, 32) : 10,
            MaxDepth = body["maxDepth"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["maxDepth"], 1, 80) : 40,
            NodeBudget = body["nodeBudget"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["nodeBudget"], 50, 20000) : 2500,
            TimeLimitMs = body["timeLimitMs"]?.Type == JTokenType.Integer ? Math.Clamp((long)body["timeLimitMs"], 200, 30000) : 4000,
            MaskHidden = body["maskHidden"]?.Type != JTokenType.Boolean || (bool)body["maskHidden"],
            UseDisruptionProbe = body["useDisruptionProbe"]?.Type != JTokenType.Boolean || (bool)body["useDisruptionProbe"],
            ProbeShortlist = body["probeShortlist"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["probeShortlist"], 0, 20) : 10,
            Turn = body["turn"]?.Type == JTokenType.Integer ? Math.Clamp((int)body["turn"], 1, 2) : 1,
            Seed = body["seed"]?.Type == JTokenType.Integer ? (uint)(long)body["seed"] : 137u,
            Goals = goals
        };

        JObject SerializeComboResult(OcgComboResult r, string lang)
        {
            var routes = new JArray();
            foreach (var rt in r.Routes)
            {
                var steps = new JArray();
                foreach (var st in rt.Steps)
                    steps.Add(SerializeStep(st, lang));
                routes.Add(new JObject
                {
                    ["rank"] = rt.Rank,
                    ["score"] = Math.Round(rt.Score, 2),
                    ["terminal"] = rt.Terminal,
                    ["breakdown"] = SerializeBreakdown(rt.Breakdown),
                    ["goal"] = rt.Goal == null ? null : new JObject
                    {
                        ["name"] = rt.Goal.GoalName,
                        ["matched"] = rt.Goal.MatchedCount,
                        ["total"] = rt.Goal.TotalCount,
                        ["complete"] = rt.Goal.Complete,
                        ["bonus"] = rt.Goal.BonusScore,
                        ["unmet"] = new JArray(rt.Goal.Unmet)
                    },
                    ["disruption"] = rt.Disruption == null ? null : new JObject
                    {
                        ["effective"] = Math.Round(rt.Disruption.EffectiveDisruption, 2),
                        ["sources"] = rt.Disruption.DistinctSources,
                        ["negates"] = rt.Disruption.Negates,
                        ["removals"] = rt.Disruption.Removals,
                        ["incomingDamage"] = rt.Disruption.IncomingDamage,
                        ["scoreBonus"] = Math.Round(rt.Disruption.ScoreBonus, 2),
                        ["events"] = new JArray(rt.Disruption.Events.Select(ev => new JObject
                        {
                            ["cardCode"] = ev.CardCode,
                            ["cardName"] = catalog.CardName(ev.CardCode, lang),
                            ["location"] = DuelSession.LocationName(ev.Location),
                            ["negated"] = ev.Negated,
                            ["removed"] = ev.RemovedOpponentCard,
                            ["weight"] = Math.Round(ev.Weight, 2)
                        }))
                    },
                    ["steps"] = steps,
                    ["endBoard"] = SerializeBoardSummary(rt.EndBoard, lang)
                });
            }

            var cands = new JArray();
            for (int i = 0; i < r.RootCandidates.Count; i++)
            {
                var c = r.RootCandidates[i];
                cands.Add(new JObject
                {
                    ["rank"] = i + 1,
                    ["optionIndex"] = c.OptionIndex,
                    ["chosenByBot"] = c.ChosenByBot,
                    ["label"] = EnrichStepLabel(c.Step, lang),
                    ["actionKind"] = c.Step.ActionKind,
                    ["cardCode"] = c.Step.CardCode,
                    ["cardName"] = c.Step.CardCode != 0 ? catalog.CardName(c.Step.CardCode, lang) : "",
                    ["immediateScore"] = double.IsFinite(c.ImmediateScore) ? Math.Round(c.ImmediateScore, 2) : -999999,
                    ["bestLineScore"] = double.IsFinite(c.BestLineScore) ? Math.Round(c.BestLineScore, 2) : -999999,
                    ["breakdown"] = SerializeBreakdown(c.BestBreakdown)
                });
            }

            return new JObject
            {
                ["turn"] = r.Turn,
                ["phase"] = r.Phase,
                ["phaseName"] = DuelSession.PhaseName(r.Phase),
                ["nodes"] = r.Nodes,
                ["milliseconds"] = r.Milliseconds,
                ["truncated"] = r.Truncated,
                ["error"] = r.Error ?? "",
                ["baseline"] = SerializeBreakdown(r.BaselineBreakdown),
                ["rootCandidates"] = cands,
                ["routes"] = routes
            };
        }

        JObject SerializeStep(OcgComboStep st, string lang) => new JObject
        {
            ["turn"] = st.Turn,
            ["phase"] = DuelSession.PhaseName(st.Phase),
            ["promptKind"] = st.PromptKind.ToString(),
            ["actionKind"] = st.ActionKind,
            ["cardCode"] = st.CardCode,
            ["cardName"] = st.CardCode != 0 ? catalog.CardName(st.CardCode, lang) : "",
            ["desc"] = st.Description,
            ["descText"] = st.Description != 0 ? catalog.ResolveHintDescription(st.Description, lang) : "",
            ["label"] = EnrichStepLabel(st, lang)
        };

        string EnrichStepLabel(OcgComboStep st, string lang)
        {
            string name = st.CardCode != 0 ? catalog.CardName(st.CardCode, lang) : "";
            string desc = st.Description != 0 ? catalog.ResolveHintDescription(st.Description, lang) : "";
            string baseLabel = string.IsNullOrEmpty(name) ? st.Label : $"{st.ActionKind}: {name}";
            return string.IsNullOrEmpty(desc) ? baseLabel : $"{baseLabel} ({desc})";
        }

        static JObject SerializeBreakdown(OcgScoreBreakdown b) => b == null ? null : new JObject
        {
            ["total"] = Math.Round(b.Total, 2),
            ["winLoss"] = b.WinLoss,
            ["lpDiff"] = Math.Round(b.LpDiff, 2),
            ["ownField"] = Math.Round(b.OwnField, 2),
            ["oppField"] = Math.Round(b.OppField, 2),
            ["battle"] = Math.Round(b.Battle, 2),
            ["ownHand"] = Math.Round(b.OwnHand, 2),
            ["oppHand"] = Math.Round(b.OppHand, 2),
            ["ownGrave"] = Math.Round(b.OwnGrave, 2),
            ["goalBonus"] = Math.Round(b.GoalBonus, 2),
            ["hintBonus"] = Math.Round(b.HintBonus, 2),
            ["disruptionBonus"] = Math.Round(b.DisruptionBonus, 2),
            ["effectiveDisruption"] = Math.Round(b.EffectiveDisruption, 2),
            ["disruptionSources"] = b.DisruptionSources,
            ["goalName"] = b.GoalName ?? "",
            ["goalComplete"] = b.GoalComplete,
            ["goalMatched"] = b.GoalMatched,
            ["goalTotal"] = b.GoalTotal
        };

        JObject SerializeBoardSummary(OcgBoardSummary b, string lang)
        {
            if (b == null) return null;
            JArray SideCards(List<OcgBoardCardSummary> list) => new JArray(list.Select(c => new JObject
            {
                ["code"] = c.Code,
                ["name"] = catalog.CardName(c.Code, lang),
                ["seq"] = c.Sequence,
                ["atk"] = c.Attack,
                ["def"] = c.Defense,
                ["overlay"] = c.Overlay == null ? new JArray() : new JArray(c.Overlay.Select(x => new JObject { ["code"] = x, ["name"] = catalog.CardName(x, lang) }))
            }));
            JArray PileCodes(List<uint> list) => new JArray(list.Select(x => new JObject { ["code"] = x, ["name"] = catalog.CardName(x, lang) }));
            return new JObject
            {
                ["turn"] = b.Turn,
                ["phase"] = DuelSession.PhaseName(b.Phase),
                ["lp"] = new JArray(b.LP),
                ["ownMonsters"] = SideCards(b.Monsters[0]),
                ["ownBackRow"] = SideCards(b.BackRow[0]),
                ["ownHand"] = PileCodes(b.Hand[0]),
                ["ownGrave"] = PileCodes(b.Grave[0]),
                ["ownRemoved"] = PileCodes(b.Removed[0]),
                ["oppMonsters"] = SideCards(b.Monsters[1]),
                ["oppBackRow"] = SideCards(b.BackRow[1])
            };
        }

        JObject SerializeCardMeta(CardMeta c, string lang) => new JObject
        {
            ["id"] = c.Id,
            ["name"] = c.Name(lang),
            ["nameEn"] = c.NameEn,
            ["nameZh"] = c.NameZh,
            ["desc"] = c.Desc(lang),
            ["type"] = c.Type,
            ["typeLabel"] = c.TypeLabel,
            ["attribute"] = c.AttributeLabel,
            ["race"] = c.RaceLabel,
            ["level"] = c.Level,
            ["scale"] = c.Scale,
            ["atk"] = c.Atk,
            ["def"] = c.Def,
            ["linkRating"] = c.LinkRating,
            ["isExtra"] = c.IsExtra,
            ["isEra"] = c.IsEra,
            ["supported"] = c.Supported,
            ["tags"] = new JArray(c.Tags)
        };

        JObject SerializeDeck(DeckRecord d, string lang)
        {
            JArray MapList(List<DeckCardCount> list) => new JArray(list.Select(x =>
            {
                var m = catalog.Get(x.Id);
                return new JObject
                {
                    ["id"] = x.Id,
                    ["copies"] = x.Copies,
                    ["name"] = m?.Name(lang) ?? $"#{x.Id}",
                    ["typeLabel"] = m?.TypeLabel ?? "",
                    ["isExtra"] = m?.IsExtra ?? false,
                    ["isEra"] = m?.IsEra ?? false,
                    ["supported"] = m?.Supported ?? false
                };
            }));
            return new JObject
            {
                ["key"] = d.Key,
                ["category"] = d.Category,
                ["name"] = d.Name,
                ["isCustom"] = d.IsCustom,
                ["ruleset"] = d.Ruleset,
                ["signatures"] = new JArray(d.Signatures.Select(s => (long)s)),
                ["main"] = MapList(d.Main),
                ["extra"] = MapList(d.Extra),
                ["side"] = MapList(d.Side),
                ["goals"] = OcgGoal.WriteGoals(d.Goals)
            };
        }

        static DeckRecord ParseDeckRecord(JObject body)
        {
            List<DeckCardCount> ReadList(JToken tok)
            {
                var list = new List<DeckCardCount>();
                if (!(tok is JArray arr)) return list;
                foreach (var item in arr)
                {
                    if (item is JObject o && o["id"] != null)
                        list.Add(new DeckCardCount { Id = (uint)(long)o["id"], Copies = Math.Max(1, (int)(o["copies"] ?? 1)) });
                }
                return list;
            }
            return new DeckRecord
            {
                Key = (string)body["key"] ?? "",
                Name = (string)body["name"] ?? "CustomDeck",
                Ruleset = (string)body["ruleset"] ?? "MasterRule",
                Signatures = (body["signatures"] as JArray)?.Select(x => (uint)(long)x).ToList() ?? new List<uint>(),
                Main = ReadList(body["main"]),
                Extra = ReadList(body["extra"]),
                Side = ReadList(body["side"]),
                Goals = OcgGoal.ParseGoals(body["goals"])
            };
        }

        static string ExtractDuelId(string path)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 3 ? parts[2] : "";
        }

        static string ExtractDuelSubpath(string path)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 4 ? parts[3] : "";
        }

        static async Task<JObject> ReadJsonAsync(HttpListenerRequest req)
        {
            using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
            string text = await reader.ReadToEndAsync();
            return string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text);
        }

        static async Task WriteJsonAsync(HttpListenerResponse res, int status, JToken payload)
        {
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes);
            res.Close();
        }
    }
}
