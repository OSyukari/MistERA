using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
#if DUEL_BRIDGE
using Debug = MistEra.Duels.PlayerCalculator;
#elif !DUEL_DIAGNOSTICS
using UnityEngine;
#endif
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    // The catalog owns card definitions. Deck files store card IDs, counts and optional metadata.
    // An active match retains its own immutable JSON, independent of this library.
    public static class DuelDecks
    {
        // NoRules is the persisted identifier for ERAOCG in existing decks and saves.
        public enum Ruleset { MasterRule, NoRules }
        public enum DeckIssue { None, Empty, Main, Extra, Side, Copies, EraMain, EraCards }

        // Only ERAOCG decks may contain E.R.A cards.
        static DeckIssue RuleIssue(Ruleset rule, int main, int extra, int side, bool hasEraCards) =>
            rule == Ruleset.MasterRule && hasEraCards ? DeckIssue.EraCards : SizeIssue(rule, main, extra, side);

        static DeckIssue SizeIssue(Ruleset rule, int main, int extra, int side)
        {
            if (rule == Ruleset.NoRules)
                return main == 0 ? DeckIssue.Empty : main < 30 ? DeckIssue.EraMain : DeckIssue.None;
            if (main < 40 || main > 60) return DeckIssue.Main;
            if (extra > 15) return DeckIssue.Extra;
            return side > 15 ? DeckIssue.Side : DeckIssue.None;
        }
        public const string DefaultBanlist = "None";
        public const int MaxSignatures = 3;

        // Hook for future campaign setting / world-time default banlist assignment.
        public static string CampaignDefaultBanlist() => DefaultBanlist;

        public readonly struct Breakdown
        {
            public int Main { get; }
            public int Extra { get; }
            public int Monsters { get; }
            public int NormalMonsters { get; }
            public int EffectMonsters { get; }
            public int RitualMonsters { get; }
            public int PendulumMonsters { get; }
            public int Spells { get; }
            public int Traps { get; }
            public int Fusion { get; }
            public int Synchro { get; }
            public int Hyperdimension { get; }
            public int Xyz { get; }
            public int Link { get; }
            public int OtherExtra { get; }

            internal Breakdown(int main, int extra, int monsters, int normalMonsters, int effectMonsters,
                int ritualMonsters, int pendulumMonsters, int spells, int traps,
                int fusion, int synchro, int xyz, int link, int otherExtra, int hyperdimension = 0)
            {
                Main = main;
                Extra = extra;
                Monsters = monsters;
                NormalMonsters = normalMonsters;
                EffectMonsters = effectMonsters;
                RitualMonsters = ritualMonsters;
                PendulumMonsters = pendulumMonsters;
                Spells = spells;
                Traps = traps;
                Fusion = fusion;
                Synchro = synchro;
                Hyperdimension = hyperdimension;
                Xyz = xyz;
                Link = link;
                OtherExtra = otherExtra;
            }
        }

        public sealed class Entry
        {
            public string key { get; }
            public string fileName { get; }
            public string name { get; }
            public string customName { get; }
            public string description { get { EnsureLoaded(); return lazyDescription; } }
            public Ruleset ruleset { get; }
            public string banlist { get; }
            public IReadOnlyList<int> signatures { get { EnsureLoaded(); return lazySignatures; } }
            public IReadOnlyList<string> signatureArt { get { EnsureLoaded(); return lazySignatureArt; } }
            public Breakdown details { get { EnsureLoaded(); return lazyDetails; } }
            public Breakdown sideDetails { get { EnsureLoaded(); return lazySideDetails; } }
            public bool custom { get; }
#if UNITY_EDITOR
            internal readonly string presetPath;
            public bool editable => custom || presetPath != null;
#else
            public bool editable => custom;
#endif
            public string json
            {
                get
                {
                    if (lazyJson != null || loadError != null) return lazyJson;
                    var draft = lazyDraft ?? ParseDraft();
                    lazyJson = draft.Json();
                    lazyDraft = null;
                    return lazyJson;
                }
            }
            public string loadError { get; }
            public bool legal { get; }
            public bool hasEraCards { get; }
            public int main { get; }
            public int extra { get; }
            public int side { get; }
            public DeckIssue issue { get; }
            readonly bool overCopyLimit;
#if UNITY_5_3_OR_NEWER
            // Keep deck contents independent of the active campaign. Picker rows and
            // dismantle previews need these counts without parsing each deck again.
            internal (int id, int count)[] ownershipSlots { get { EnsureLoaded(); return lazyOwnershipSlots; } }
            (int id, int count)[] lazyOwnershipSlots = Array.Empty<(int, int)>();
#endif
            DeckCatalog lazyCatalog;
            bool lazyYdk;
            Draft lazyDraft;
            bool loaded;
            string lazyDescription = "";
            IReadOnlyList<int> lazySignatures = Array.Empty<int>();
            IReadOnlyList<string> lazySignatureArt = Array.Empty<string>();
            Breakdown lazyDetails;
            Breakdown lazySideDetails;
            string lazyJson;

            Draft ParseDraft() => lazyYdk ? lazyCatalog.PreviewYdk(source) : lazyCatalog.Preview(source);

            void EnsureLoaded()
            {
                if (loaded || loadError != null || lazyCatalog == null) return;
                loaded = true;
                var deck = lazyDraft ?? ParseDraft();
                lazyDraft = deck;
                PopulateFromDraft(deck);
            }

            void PopulateFromDraft(Draft deck)
            {
                lazyDescription = deck.Description ?? "";
                lazySignatures = deck.Signatures.ToArray();
                var choices = lazySignatures.Count == 0 ? Array.Empty<string>() : new string[lazySignatures.Count];
                for (int i = 0; i < choices.Length; i++) choices[i] = deck.SignatureArt(i);
                lazySignatureArt = choices;
                lazyDetails = deck.GetBreakdown();
                lazySideDetails = deck.GetSideBreakdown();
#if UNITY_5_3_OR_NEWER
                lazyOwnershipSlots = DeckOwnership.Slots(deck).ToArray();
#endif
            }

            static string ResolveDisplayName(string stem, bool isCustom, string customName, string relative)
            {
                if (relative != null) return relative;
#if DUEL_BRIDGE || DUEL_DIAGNOSTICS
                return !string.IsNullOrWhiteSpace(customName) ? customName : stem;
#else
                string labelKey = "phone_duel_" + stem;
                return !string.IsNullOrWhiteSpace(customName) ? customName
                    : !isCustom && LocalizeDictionary.HasKey(labelKey)
                    ? LocalizeDictionary.QueryThenParse(labelKey) : stem;
#endif
            }

            public DeckIssue IssueFor(Ruleset rule)
            {
                var size = RuleIssue(rule, main, extra, side, hasEraCards);
                return size == DeckIssue.None && overCopyLimit ? DeckIssue.Copies : size;
            }

            // Tournament decks were built for their own event's list, like the random online opponent's.
            readonly bool anyBanlist;

            public bool MatchesBanlist(string selected) => anyBanlist ||
                string.Equals(banlist, NormalizeBanlist(selected), StringComparison.OrdinalIgnoreCase);

            public bool Playable(Ruleset rule, string selected) =>
                loadError == null && IssueFor(rule) == DeckIssue.None && MatchesBanlist(selected);

            // Record the selected ruleset in the match snapshot.
            public string MatchJson(Ruleset rule)
            {
                if (rule == ruleset) return json;
                var root = JObject.Parse(json);
                root["ruleset"] = rule.ToString();
                return root.ToString(Formatting.None);
            }
            internal readonly string source;

            // Picker-only rows never reserve a playable key, even when a later deck shares this stem.
            internal Entry(string relativePath, bool isCustom, string error)
            {
                key = "Unreadable/" + relativePath;
                custom = isCustom;
                name = Path.GetFileName(relativePath);
                fileName = Path.GetFileNameWithoutExtension(relativePath);
                loadError = error;
                legal = false;
                loaded = true;
            }

            // Lightweight summary entry for library listings; full card details and serialized json load lazily on demand.
            internal Entry(string stem, bool isCustom, string text, DeckCatalog catalog, bool ydk,
                string deckName, Ruleset deckRuleset, string deckBanlist,
                int mainCount, int extraCount, int sideCount, bool copyLimitExceeded, bool hasEra,
                string relative = null, string file = null)
            {
#if UNITY_EDITOR
                if (!isCustom && file != null && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    presetPath = file;
#endif
                custom = isCustom;
                fileName = stem;
                key = relative == null ? (custom ? "Custom/" : "Default/") + stem : "Preset/" + relative;
                customName = deckName ?? "";
                name = ResolveDisplayName(stem, isCustom, customName, relative);
                ruleset = deckRuleset;
                banlist = NormalizeBanlist(deckBanlist);
                source = text;
                lazyCatalog = catalog;
                lazyYdk = ydk;
                main = mainCount;
                extra = extraCount;
                side = sideCount;
                overCopyLimit = copyLimitExceeded;
                hasEraCards = hasEra;
                issue = IssueFor(ruleset);
                legal = issue == DeckIssue.None;
            }

            internal Entry(string stem, bool isCustom, string text, Draft deck, string relative = null,
                string file = null, bool tournament = false)
            {
                anyBanlist = tournament;
#if UNITY_EDITOR
                // Library keys can omit the directory and extension, even for YDK files.
                if (!isCustom && file != null && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    presetPath = file;
#endif
                custom = isCustom;
                fileName = stem;
                key = tournament ? "Tournament/" + stem
                    : relative == null ? (custom ? "Custom/" : "Default/") + stem : "Preset/" + relative;
                customName = deck.Name ?? "";
                name = ResolveDisplayName(stem, isCustom, customName, relative);
                ruleset = deck.Ruleset;
                banlist = NormalizeBanlist(deck.Banlist);
                source = text;
                lazyDraft = deck;
                loaded = true;
                PopulateFromDraft(deck);
                main = deck.Main;
                extra = deck.Extra;
                side = deck.Side;
                overCopyLimit = deck.ExceedsCopyLimit();
                hasEraCards = deck.HasEraCards();
                issue = IssueFor(ruleset);
                legal = issue == DeckIssue.None;
            }
        }

        public static bool Deckable(Card card) =>
            card.type != "Token" && card.id != 199655;

        internal static bool IsEraCard(Card card) =>
            card.tags?.Contains("E.R.A") == true;

        public static string NormalizeBanlist(string value) =>
            string.IsNullOrWhiteSpace(value) ? DefaultBanlist : value.Trim();

        static int Identity(Card card) => card.deckIdentity > 0 ? card.deckIdentity :
            card.alias > 0 ? card.alias : card.id;

        static bool SameCard(Card a, Card b) =>
            a.id == DeckCatalog.PlayerCardId || b.id == DeckCatalog.PlayerCardId
                ? a.id == b.id : a.name == b.name || Identity(a) == Identity(b);

        // A restriction on one printing applies even if the deck contains only another.
        internal static void PrepareCopyLimits(List<Card> cards)
        {
            // A same-name printing and an alias can both point to the same original.
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            var links = new Dictionary<int, int>();
            int Root(int id)
            {
                while (links.TryGetValue(id, out int next)) id = next;
                return id;
            }
            void Join(int a, int b)
            {
                a = Root(a);
                b = Root(b);
                if (a != b) links[a] = b;
            }
            foreach (var card in cards)
            {
                if (card.alias > 0) Join(card.id, card.alias);
                if (names.TryGetValue(card.name, out int first)) Join(card.id, first);
                else names.Add(card.name, card.id);
            }
            var byIdentity = new Dictionary<int, Dictionary<string, int>>();
            foreach (var source in cards)
            {
                source.deckIdentity = Root(source.id);
                if (!(source.banlist_info is JObject info)) continue;
                foreach (var entry in info.Properties())
                {
                    string name = entry.Name.StartsWith("ban_", StringComparison.OrdinalIgnoreCase)
                        ? entry.Name.Substring(4).ToUpperInvariant() : entry.Name;
                    name = NormalizeBanlist(name);
                    if (name.Equals(DefaultBanlist, StringComparison.OrdinalIgnoreCase)) continue;
                    int limit;
                    switch ((string)entry.Value)
                    {
                        case "Forbidden": limit = 0; break;
                        case "Limited": limit = 1; break;
                        case "Semi-Limited": limit = 2; break;
                        case "Unlimited":
                        case "Unrestricted": limit = 3; break;
                        default: throw new JsonSerializationException("Invalid banlist status for " + source.id + " on " + name);
                    }
                    if (!byIdentity.TryGetValue(source.deckIdentity, out var limits))
                        byIdentity.Add(source.deckIdentity, limits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
                    if (!limits.TryGetValue(name, out int current) || limit < current) limits[name] = limit;
                }
            }
            foreach (var card in cards) byIdentity.TryGetValue(card.deckIdentity, out card.deckLimits);
        }

        public enum Position { Any, Attack, Defense, FaceUp, FaceDown }

        public sealed class Requirement
        {
            public int CardId;
            public int Count = 1;
            public CardZone Zone;
            // Physical monster columns 0..6, back row 0..4, Field Zone 5 (including Set cards).
            public int Column = -1;
            public Position Position;
            public int HostId;
            public bool Opponent;

            public int Controller(int player) => Opponent ? 1 - player : player;

            int MirroredColumn => Column < 0 ? Column : Column < 5 ? 4 - Column :
                Zone == CardZone.Monster ? 11 - Column : Column;

            internal Requirement Copy(bool mirror = false)
            {
                var result = (Requirement)MemberwiseClone();
                if (mirror) result.Column = MirroredColumn;
                return result;
            }

            internal bool Accepts(DuelState state, int player, int slot, bool mirror = false)
            {
                if (state.Zone(slot) != Zone || CardId <= 0) return false;
                if (Opponent)
                {
                    if ((Zone != CardZone.Monster && Zone != CardZone.BackRow) ||
                        state.Controller(slot) != Controller(player)) return false;
                    // A token supplied by the player remains known across a change of control.
                    if (state.VisibleId(player, slot) == 0 &&
                        (state.Owner(slot) != player || state.EraCard(slot).type != "Token")) return false;
                }
                else if (Zone == CardZone.Attached)
                {
                    int host = state.AttachedTo(slot);
                    if (host < 0 || state.Controller(host) != player ||
                        HostId != 0 && state.EraCard(host).id != HostId) return false;
                }
                else if (state.Controller(slot) != player) return false;
                var card = state.EraCard(slot);
                if (card.id != CardId) return false;
                bool up = state.FaceUp(slot);
                if (Column != -1)
                {
                    int location = Zone == CardZone.Monster ? state.MonsterPosition(slot) : state.Column(slot);
                    if ((mirror ? MirroredColumn : Column) != location) return false;
                }
                return Position switch
                {
                    Position.Any => true,
                    Position.FaceDown => !up,
                    Position.FaceUp => up,
                    Position.Attack => Zone == CardZone.Monster && up && !state.EraDefending(slot),
                    Position.Defense => Zone == CardZone.Monster && up && state.EraDefending(slot),
                    _ => false
                };
            }
        }

        // Per-layout search preferences. Stable ability IDs survive reordering
        // in the catalog. Zero leaves the activation target unrestricted.
        public sealed class ActionHint
        {
            public int CardId;
            public string EffectId;
            public int TargetId;
            // Used by the duel bot's search (OcgActionHint); kept so that saving a deck does not lose them.
            public string ActionKind;
            public long Description;
            public int After;
            public bool Avoid;

            internal ActionHint Copy() => (ActionHint)MemberwiseClone();

            internal void Validate()
            {
                if (CardId <= 0 || string.IsNullOrWhiteSpace(EffectId) || TargetId < 0)
                    throw new JsonSerializationException("Invalid endboard action hint.");
            }
        }

        public sealed class Goal
        {
            public string Name = "";
            public bool Active = true;
            public bool Mirror = true;
            internal int? MaxSummons;
            // Only assigned on search snapshots. Mirrors and alternatives belong to one UI row.
            internal int SearchIndex = -1;
            public readonly List<Requirement> Requirements = new List<Requirement>();
            // Alternative legal destinations for intermediate plays. These cards
            // need not remain on the final board or be played at all.
            public readonly List<Requirement> Placements = new List<Requirement>();
            public readonly List<ActionHint> Hints = new List<ActionHint>();
            public readonly List<Goal> Alternatives = new List<Goal>();

            public Goal Copy()
            {
                var result = CopyBoard();
                foreach (var alternative in Alternatives)
                {
                    var copy = alternative.CopyBoard();
                    copy.MaxSummons = MaxSummons;
                    result.Alternatives.Add(copy);
                }
                return result;
            }

            public Goal CopyBoard(bool mirror = false)
            {
                var result = new Goal { Name = Name, Active = Active, Mirror = Mirror, MaxSummons = MaxSummons };
                foreach (var requirement in Requirements) result.Requirements.Add(requirement.Copy(mirror));
                foreach (var placement in Placements) result.Placements.Add(placement.Copy(mirror));
                foreach (var hint in Hints)
                    result.Hints.Add(hint.Copy());
                return result;
            }

            // Explicit alternatives include legacy decks with unrelated configurations.
            // Only synthesize another layout for automatic Extra Monster Zone placement.
            bool MirrorExtraZone => Mirror && Alternatives.Count == 0 &&
                (Requirements.Exists(InExtraZone) || Placements.Exists(InExtraZone));

            static bool InExtraZone(Requirement item) => item.Zone == CardZone.Monster && item.Column >= 5;

            // Snapshot independent endboards before handing a shared frontier to a worker.
            // Each route must complete one whole layout with its own cap and action hints.
            internal static List<Goal> SearchBoards(IReadOnlyList<Goal> goals)
            {
                var boards = new List<Goal>();
                if (goals == null) return boards;
                for (int index = 0; index < goals.Count; index++)
                {
                    var goal = goals[index];
                    if (goal == null || !goal.Active) continue;
                    Add(goal, false);
                    if (goal.MirrorExtraZone) Add(goal, true);
                    foreach (var alternative in goal.Alternatives) Add(alternative, false);

                    void Add(Goal source, bool mirror)
                    {
                        var board = source.CopyBoard(mirror);
                        board.Active = true;
                        board.Mirror = false;
                        board.Name = goal.Name;
                        board.SearchIndex = index;
                        board.MaxSummons = goal.MaxSummons;
                        boards.Add(board);
                    }
                }
                return boards;
            }

            public bool Matches(DuelState state, int player)
            {
                if (state.ChainCount != 0 || state.PendingChoice || state.EraBattle ||
                    MaxSummons.HasValue && state.SummonCount(player) > MaxSummons.Value) return false;
                Progress(state, player, out bool complete);
                if (complete) return true;
                if (MirrorExtraZone)
                {
                    Progress(state, player, out complete, true);
                    return complete;
                }
                foreach (var alternative in Alternatives)
                {
                    alternative.Progress(state, player, out complete);
                    if (complete) return true;
                }
                return false;
            }

            // An unconstrained requirement and an exact one may compete for the same
            // physical copy. Reassign earlier matches along an augmenting path.
            internal int Progress(DuelState state, int player, out bool complete, bool mirror = false)
            {
                if (MaxSummons.HasValue && state.SummonCount(player) > MaxSummons.Value)
                {
                    complete = false;
                    return 0;
                }
                int[] assigned = new int[state.Count], seen = new int[state.Count];
                int matched = 0, attempt = 0;
                complete = Requirements.Count != 0;
                for (int i = 0; i < Requirements.Count; i++)
                {
                    if (Requirements[i].Count < 1) complete = false;
                    for (int n = 0; n < Requirements[i].Count; n++)
                    {
                        attempt++;
                        if (!Assign(i)) { complete = false; break; }
                        matched++;
                    }
                }
                return matched;

                bool Assign(int index)
                {
                    for (int slot = 0; slot < state.Count; slot++)
                    {
                        if (seen[slot] == attempt || !Requirements[index].Accepts(state, player, slot, mirror)) continue;
                        seen[slot] = attempt;
                        if (assigned[slot] != 0 && !Assign(assigned[slot] - 1)) continue;
                        assigned[slot] = index + 1;
                        return true;
                    }
                    return false;
                }
            }
        }

        public static JArray WriteGoals(List<Goal> goals)
        {
            var output = new JArray();
            foreach (var goal in goals)
            {
                var entry = new JObject { ["name"] = goal.Name, ["active"] = goal.Active, ["mirror"] = goal.Mirror };
                if (goal.MaxSummons.HasValue)
                {
                    if (goal.MaxSummons.Value < 0) throw new JsonSerializationException("Invalid endboard maxSummons.");
                    entry["maxSummons"] = goal.MaxSummons.Value;
                }
                WriteBoard(entry, goal);
                if (goal.Alternatives.Count != 0)
                {
                    var alternatives = new JArray();
                    foreach (var board in goal.Alternatives)
                    {
                        if (board.Alternatives.Count != 0)
                            throw new JsonSerializationException("Nested endboard alternatives are invalid.");
                        var option = new JObject();
                        WriteBoard(option, board);
                        alternatives.Add(option);
                    }
                    entry["alternatives"] = alternatives;
                }
                output.Add(entry);
            }
            return output;

            static void WriteBoard(JObject entry, Goal goal)
            {
                entry["requirements"] = WriteRows(goal.Requirements);
                if (goal.Placements.Count != 0) entry["placements"] = WriteRows(goal.Placements);
                if (goal.Hints.Count == 0) return;
                var hints = new JArray();
                foreach (var hint in goal.Hints)
                {
                    hint.Validate();
                    var row = new JObject { ["cardId"] = hint.CardId, ["effectId"] = hint.EffectId };
                    if (hint.TargetId != 0) row["targetId"] = hint.TargetId;
                    if (!string.IsNullOrEmpty(hint.ActionKind)) row["actionKind"] = hint.ActionKind;
                    if (hint.Description != 0) row["desc"] = hint.Description;
                    if (hint.After != 0) row["after"] = hint.After;
                    if (hint.Avoid) row["avoid"] = true;
                    hints.Add(row);
                }
                entry["actionHints"] = hints;
            }

            static JArray WriteRows(List<Requirement> items)
            {
                var rows = new JArray();
                foreach (var item in items)
                {
                    var row = new JObject
                    {
                        ["cardId"] = item.CardId, ["count"] = item.Count, ["zone"] = item.Zone.ToString(),
                        ["column"] = item.Column, ["position"] = item.Position.ToString(), ["hostId"] = item.HostId
                    };
                    if (item.Opponent) row["opponent"] = true;
                    rows.Add(row);
                }
                return rows;
            }
        }

        public static List<Goal> ReadGoals(string json) =>
            ParseGoals(string.IsNullOrWhiteSpace(json) ? null : JObject.Parse(json)["goals"]);

        static List<Goal> ParseGoals(JToken token)
        {
            var result = new List<Goal>();
            if (token == null) return result;
            if (!(token is JArray presets)) throw new JsonSerializationException("Expected goals array.");
            foreach (var preset in presets)
            {
                if (!(preset is JObject obj) || obj["name"]?.Type != JTokenType.String)
                    throw new JsonSerializationException("Invalid endboard goal.");
                var goal = ReadBoard(obj);
                goal.Name = (string)obj["name"];
                // Older decks searched every named goal at exactly the saved columns.
                goal.Active = Flag(obj, "active", true);
                goal.Mirror = Flag(obj, "mirror", false);
                if (obj["maxSummons"] != null)
                {
                    int limit = Number(obj, "maxSummons", -1);
                    if (limit < 0) throw new JsonSerializationException("Invalid endboard maxSummons.");
                    goal.MaxSummons = limit;
                }
                if (obj["alternatives"] != null)
                {
                    if (!(obj["alternatives"] is JArray alternatives))
                        throw new JsonSerializationException("Expected alternatives array.");
                    foreach (var option in alternatives)
                    {
                        if (!(option is JObject board) || board["alternatives"] != null)
                            throw new JsonSerializationException("Invalid endboard alternative.");
                        var alternative = ReadBoard(board);
                        alternative.MaxSummons = goal.MaxSummons;
                        alternative.Active = goal.Active;
                        alternative.Mirror = false;
                        goal.Alternatives.Add(alternative);
                    }
                }
                result.Add(goal);
            }
            return result;

            static bool Flag(JObject obj, string key, bool fallback)
            {
                if (obj[key] == null) return fallback;
                if (obj[key].Type != JTokenType.Boolean)
                    throw new JsonSerializationException($"Invalid endboard {key}.");
                return (bool)obj[key];
            }

            static Goal ReadBoard(JObject obj)
            {
                if (!(obj["requirements"] is JArray conditions))
                    throw new JsonSerializationException("Expected requirements array.");
                var goal = new Goal();
                ReadRows(conditions, goal.Requirements, false);
                if (obj["placements"] != null)
                {
                    if (!(obj["placements"] is JArray placements))
                        throw new JsonSerializationException("Expected placements array.");
                    ReadRows(placements, goal.Placements, true);
                }
                if (obj["actionHints"] != null)
                {
                    if (!(obj["actionHints"] is JArray hints))
                        throw new JsonSerializationException("Expected actionHints array.");
                    foreach (var value in hints)
                    {
                        if (!(value is JObject row) || row["effectId"]?.Type != JTokenType.String)
                            throw new JsonSerializationException("Expected action hint with an effect ID.");
                        var hint = new ActionHint {
                            CardId = Number(row, "cardId", 0), EffectId = (string)row["effectId"],
                            TargetId = Number(row, "targetId", 0), ActionKind = (string)row["actionKind"],
                            Description = row["desc"]?.Type == JTokenType.Integer ? (long)row["desc"] : 0,
                            After = Number(row, "after", 0),
                            Avoid = row["avoid"]?.Type == JTokenType.Boolean && (bool)row["avoid"]
                        };
                        hint.Validate();
                        goal.Hints.Add(hint);
                    }
                }
                return goal;
            }

            static void ReadRows(JArray rows, List<Requirement> destination, bool placement)
            {
                foreach (var entry in rows)
                {
                    if (!(entry is JObject row) || !Enum.TryParse(row["zone"]?.ToString(), out CardZone zone) ||
                        !Enum.IsDefined(typeof(CardZone), zone) || zone == CardZone.None ||
                        !Enum.TryParse(row["position"]?.ToString() ?? "Any", out Position position) ||
                        !Enum.IsDefined(typeof(Position), position) ||
                        row["opponent"] != null && row["opponent"].Type != JTokenType.Boolean)
                        throw new JsonSerializationException("Invalid endboard location.");
                    var item = new Requirement
                    {
                        CardId = Number(row, "cardId", 0), Count = Number(row, "count", 1),
                        Column = Number(row, "column", -1), HostId = Number(row, "hostId", 0),
                        Zone = zone, Position = position, Opponent = (bool?)row["opponent"] ?? false
                    };
                    if ((item.Opponent || placement) && zone != CardZone.Monster && zone != CardZone.BackRow ||
                        item.CardId < 1 || item.Count < 1 || item.HostId < 0 || item.Column < (placement ? 0 : -1) ||
                        item.Column > (zone == CardZone.Monster ? 6 : zone == CardZone.BackRow ? 5 : -1))
                        throw new JsonSerializationException("Invalid endboard requirement.");
                    destination.Add(item);
                }
            }

            static int Number(JObject row, string key, int fallback)
            {
                if (row[key] == null) return fallback;
                if (row[key].Type == JTokenType.Integer && int.TryParse(row[key].ToString(), out int n)) return n;
                throw new JsonSerializationException("Invalid endboard " + key);
            }
        }

        public sealed class Draft
        {
            readonly Dictionary<int, (Card card, int count)> slots = new Dictionary<int, (Card, int)>();
            Dictionary<int, (Card card, int count)> sideSlots = new Dictionary<int, (Card, int)>();
            internal IEnumerable<Card> DeckCards
            {
                get
                {
                    foreach (var slot in slots.Values) yield return slot.card;
                    foreach (var slot in sideSlots.Values)
                        if (!slots.ContainsKey(slot.card.id)) yield return slot.card;
                }
            }
            readonly List<int> signatures = new List<int>(MaxSignatures);
            // Parallel to signatures. One-based copy within the ID's stack, negative for Side, zero for empty.
            readonly int[] signatureCopies = new int[MaxSignatures];
            // Per-copy art choices by card ID. Main and Extra share one map. A missing or
            // empty entry uses the card's default art. Copy order follows the deck slot order.
            readonly Dictionary<int, List<string>> art = new Dictionary<int, List<string>>();
            readonly Dictionary<int, List<string>> sideArt = new Dictionary<int, List<string>>();
            public string Name { get; set; } = "";
            public string Description { get; set; } = "";
            public Ruleset Ruleset { get; set; } = Ruleset.MasterRule;
            public string Banlist { get; set; } = CampaignDefaultBanlist();
            public int HandSize = 5;
            public readonly List<DeckProbability.Category> Categories = new List<DeckProbability.Category>();
            public readonly List<Goal> Goals = new List<Goal>();
            internal int MainCopies(int id) => slots.TryGetValue(id, out var slot) && slot.card.recipe == null ? slot.count : 0;
            // Left, middle, right. Card IDs are positive, so zero reserves an empty position.
            // Trailing empty positions are omitted to keep compact legacy lists unchanged.
            public IReadOnlyList<int> Signatures => signatures;
            public int SignatureCount
            {
                get
                {
                    int count = 0;
                    foreach (int id in signatures)
                        if (id != 0) count++;
                    return count;
                }
            }
            public int Main { get; private set; }
            public int Extra { get; private set; }
            public int Side { get; private set; }
            public DeckIssue Issue => IssueFor(Ruleset);
            internal DeckIssue IssueFor(Ruleset rule)
            {
                var size = RuleIssue(rule, Main, Extra, Side, HasEraCards());
                if (size != DeckIssue.None) return size;
                return ExceedsCopyLimit() ? DeckIssue.Copies : DeckIssue.None;
            }
            public bool Legal => Issue == DeckIssue.None;
            public int Count(int id) => slots.TryGetValue(id, out var slot) ? slot.count : 0;
            public int SideCount(int id) => sideSlots.TryGetValue(id, out var slot) ? slot.count : 0;
            public bool IsSignature(int id) => id > 0 && signatures.Contains(id);

            internal bool HasEraCards()
            {
                // Catalog definitions have zero copies. The draft owns both main and extra counts.
                foreach (var slot in slots.Values)
                    if (slot.count > 0 && IsEraCard(slot.card)) return true;
                return false;
            }

            public Draft() { }

            public Draft(CardsDB db) : this(db, null) { }

            static string OptionalString(JObject obj, string key)
            {
                var token = obj[key];
                if (token == null || token.Type == JTokenType.Null) return null;
                if (token.Type != JTokenType.String)
                    throw new JsonSerializationException("Expected string " + key);
                return (string)token;
            }

            public Draft(CardsDB db, string metadataJson)
            {
                foreach (var card in db.data)
                    if (card.copies > 0) LoadSlot(card, card.copies);
                if (!string.IsNullOrWhiteSpace(metadataJson))
                {
                    var meta = DeckCatalog.Parse(metadataJson);
                    ApplyJsonImplicitArt(meta, db.ResolveBaseId);
                    LoadMetadata(meta, db.GetDefinition, db.ResolveBaseId);
                }
            }

            internal Draft(DeckCatalog catalog, Dictionary<int, (bool extra, int copies)> counts, JObject metadata,
                Dictionary<int, List<string>> implicitArt = null)
            {
                // The draft owns counts. Never write copies onto shared catalog definitions.
                foreach (var pair in counts)
                    LoadSlot(catalog.Definition(pair.Key), pair.Value.copies);
                ApplyImplicitArt(implicitArt, false);
                if (metadata != null) LoadMetadata(metadata, catalog.Definition, catalog.ResolveBaseId);
            }

            private void ApplyImplicitArt(Dictionary<int, List<string>> implicitArt, bool side)
            {
                if (implicitArt == null) return;
                foreach (var pair in implicitArt)
                    for (int i = 0; i < pair.Value.Count; i++)
                        if (pair.Value[i] != null) SetArt(pair.Key, i, side, pair.Value[i]);
            }

            private void ApplyJsonImplicitArt(JObject meta, Func<int, int> resolveBaseId)
            {
                var seen = new Dictionary<int, int>();
                Dictionary<int, List<string>> implicitArt = null;
                Scan(meta["main"]);
                Scan(meta["extra"]);
                ApplyImplicitArt(implicitArt, false);

                void Scan(JToken section)
                {
                    if (!(section is JArray entries)) return;
                    foreach (var token in entries)
                    {
                        if (!(token is JObject entry)) continue;
                        if (entry["id"]?.Type != JTokenType.Integer || entry["copies"]?.Type != JTokenType.Integer) continue;
                        if (!int.TryParse(entry["id"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawId) ||
                            !int.TryParse(entry["copies"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int copies) ||
                            copies < 1) continue;
                        int baseId = resolveBaseId(rawId);
                        seen.TryGetValue(baseId, out int offset);
                        DeckCatalog.RecordImplicitArt(ref implicitArt, baseId, rawId, offset, copies);
                        seen[baseId] = offset + copies;
                    }
                }
            }

            private void LoadSlot(Card card, int copies)
            {
                if (!Deckable(card) || copies > int.MaxValue - Main - Extra)
                    throw new JsonSerializationException("Invalid deck entry " + card.id);
                slots[card.id] = (card, Count(card.id) + copies);
                if (card.recipe == null) Main += copies;
                else Extra += copies;
            }

            private void LoadMetadata(JObject meta, Func<int, Card> definition, Func<int, int> resolveBaseId)
            {
                if (meta["side"] != null)
                {
                    sideSlots = DeckCatalog.ReadSide(meta["side"], definition, out var sideImplicitArt);
                    foreach (var slot in sideSlots.Values)
                    {
                        if (!Deckable(slot.card) || slot.count > int.MaxValue - Side - Main - Extra)
                            throw new JsonSerializationException("Invalid side deck entry " + slot.card.id);
                        Side += slot.count;
                    }
                    ApplyImplicitArt(sideImplicitArt, true);
                }
                string rulesetStr = OptionalString(meta, "ruleset");
                if (Enum.TryParse(rulesetStr, true, out Ruleset parsed)) Ruleset = parsed;
                Name = (OptionalString(meta, "name") ?? "").Trim();
                Description = (OptionalString(meta, "description") ?? "").Trim();
                Banlist = NormalizeBanlist(OptionalString(meta, "banlist"));
                if (meta["goals"] != null) Goals.AddRange(ParseGoals(meta["goals"]));
                if (meta["probability"] is JObject probability)
                {
                    HandSize = ReadNumber(probability["handSize"], HandSize);
                    if (probability["categories"] is JArray categories)
                        foreach (var entry in categories.OfType<JObject>())
                        {
                            var category = new DeckProbability.Category
                            {
                                Name = OptionalString(entry, "name") ?? "",
                                Min = ReadNumber(entry["min"], 1),
                                Max = ReadNumber(entry["max"], int.MaxValue)
                            };
                            if (entry["ids"] is JArray ids)
                            {
                                var seen = new HashSet<int>();
                                foreach (var token in ids)
                                {
                                    int id = resolveBaseId(ReadNumber(token, 0));
                                    if (MainCopies(id) > 0 && seen.Add(id)) category.CardIds.Add(id);
                                }
                            }
                            Categories.Add(category);
                        }
                }
                if (meta["signatures"] is JArray sigs)
                {
                    var copies = meta["signatureCopies"] as JArray;
                    foreach (var token in sigs)
                    {
                        if (signatures.Count >= MaxSignatures) break;
                        int id = token.Type == JTokenType.Integer && int.TryParse(token.ToString(), out int rawId)
                            ? resolveBaseId(rawId) : 0;
                        int index = signatures.Count;
                        // Legacy ID-only decks prefer the first active copy, then the first side copy.
                        int position = Count(id) > 0 ? 1 : -1;
                        if (copies != null && (index >= copies.Count || copies[index].Type != JTokenType.Integer ||
                            !int.TryParse(copies[index].ToString(), out position))) position = 0;
                        if (id <= 0 || position == 0 || position > Count(id) || position < -SideCount(id) ||
                            SignatureSlot(id, position) >= 0)
                        {
                            signatures.Add(0);
                            continue;
                        }
                        signatures.Add(id);
                        signatureCopies[index] = position;
                    }
                    TrimSignatures();
                }
                // Art is cosmetic. An unreadable entry falls back to the default art instead of rejecting the deck.
                if (meta["art"] is JObject choices)
                {
                    ReadArt(choices["main"], false);
                    ReadArt(choices["side"], true);
                }

                void ReadArt(JToken section, bool side)
                {
                    if (!(section is JObject ids)) return;
                    foreach (var property in ids.Properties())
                    {
                        if (!int.TryParse(property.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawId) ||
                            !(property.Value is JArray copies)) continue;
                        int id = resolveBaseId(rawId);
                        int count = side ? SideCount(id) : Count(id);
                        for (int i = 0; i < copies.Count && i < count; i++)
                            if (copies[i].Type == JTokenType.String) SetArt(id, i, side, (string)copies[i]);
                    }
                }

                static int ReadNumber(JToken token, int fallback) =>
                    token?.Type == JTokenType.Integer && int.TryParse(token.ToString(), out int value) && value >= 0
                        ? value : fallback;
            }

            public bool ExceedsCopyLimit() => ExceedsLimit(slots) || ExceedsLimit(sideSlots);

            bool ExceedsLimit(Dictionary<int, (Card card, int count)> entries)
            {
                foreach (var item in entries.Values)
                {
#if UNITY_5_3_OR_NEWER
                    if (MergeParents.TryGet(item.card, out var pair))
                    {
                        if (MergedSlots() > 3 || TotalCopies(pair.first) > CopyLimit(pair.first) ||
                            TotalCopies(pair.second) > CopyLimit(pair.second)) return true;
                        continue;
                    }
#endif
                    if (TotalCopies(item.card) > CopyLimit(item.card))
                        return true;
                }
                return false;
            }

            static int MatchingCopies(Card card, Dictionary<int, (Card card, int count)> entries)
            {
                int count = 0;
                foreach (var item in entries.Values)
                {
                    var other = item.card;
#if UNITY_5_3_OR_NEWER
                    if (MergeParents.TryGet(other, out var pair))
                    {
                        if (SameCard(card, pair.first) || SameCard(card, pair.second)) count += item.count;
                        continue;
                    }
#endif
                    if (SameCard(card, other))
                        count += item.count;
                }
                return count;
            }

            public int TotalCopies(Card card) => MatchingCopies(card, slots) + MatchingCopies(card, sideSlots);

            public int CopyLimit(Card card) => card.id == DeckCatalog.PlayerCardId ? 1 : card.deckLimits != null &&
                card.deckLimits.TryGetValue(NormalizeBanlist(Banlist), out int limit) ? limit : 3;

#if UNITY_5_3_OR_NEWER
            int MergedSlots()
            {
                int count = 0;
                foreach (var entry in slots.Values) if (MergeParents.IsMerge(entry.card.id)) count += entry.count;
                foreach (var entry in sideSlots.Values) if (MergeParents.IsMerge(entry.card.id)) count += entry.count;
                return count;
            }
#endif

            public bool CanAdd(Card card)
            {
                if (!Deckable(card) || Main + Extra + Side >= int.MaxValue) return false;
#if UNITY_5_3_OR_NEWER
                if (MergeParents.TryGet(card, out var pair))
                    return MergedSlots() < 3 && TotalCopies(pair.first) < CopyLimit(pair.first) &&
                        TotalCopies(pair.second) < CopyLimit(pair.second);
#endif
                return TotalCopies(card) < CopyLimit(card);
            }

            public bool AddSide(Card card)
            {
                if (!CanAdd(card)) return false;
                InsertSide(card);
                return true;
            }

            void InsertSide(Card card)
            {
                sideSlots[card.id] = (card, SideCount(card.id) + 1);
                Side++;
            }

            public bool RemoveSide(int id) => RemoveSide(id, -1);

            // A negative copy removes the last one.
            public bool RemoveSide(int id, int copy)
            {
                if (!sideSlots.TryGetValue(id, out var slot) || copy >= slot.count) return false;
                if (copy < 0) copy = slot.count - 1;
                ShiftSignatures(id, copy, true, removing: true);
                if (slot.count == 1) sideSlots.Remove(id);
                else sideSlots[id] = (slot.card, slot.count - 1);
                Side--;
                DropArt(sideArt, id, copy, slot.count - 1);
                return true;
            }

            public bool Move(Card card, bool toSide) => Move(card, toSide, -1);

            // Moves append by default. Undo can put a copy back at its original index.
            public bool Move(Card card, bool toSide, int copy, int insertAt = -1)
            {
                if (!Deckable(card)) return false;
                int count = toSide ? Count(card.id) : SideCount(card.id);
                if (count <= 0 || copy >= count) return false;
                if (copy < 0) copy = count - 1;
                string choice = Art(card.id, copy, !toSide);
                int ace = SignatureSlot(card.id, Position(copy, !toSide));
                if (!(toSide ? Remove(card.id, copy) : RemoveSide(card.id, copy))) return false;
                RestoreRemovedCopy(card, toSide, choice, insertAt, ace);
                return true;
            }

            // Only for transfers and undoing a removal, including from a legacy draft.
            internal void RestoreRemovedCopy(Card card, bool side, string choice = null, int insertAt = -1, int ace = -1)
            {
                int id = card.id;
                int count = side ? SideCount(id) : Count(id);
                if (insertAt < 0 || insertAt > count) insertAt = count;
                if (insertAt < count)
                {
                    ShiftSignatures(id, insertAt, side, removing: false);
                    if ((side ? sideArt : art).TryGetValue(id, out var list) && insertAt < list.Count)
                        list.Insert(insertAt, null);
                }
                if (side) InsertSide(card);
                else Insert(card);
                SetArt(id, insertAt, side, choice);
                if (ace >= 0 && (ace >= signatures.Count || signatures[ace] == 0))
                    ToggleSignature(id, ace, insertAt, side);
            }

            public string Art(int id, int copy, bool side) =>
                (side ? sideArt : art).TryGetValue(id, out var list) && (uint)copy < (uint)list.Count ? list[copy] : null;

            public void SetArt(int id, int copy, bool side, string choice)
            {
                var map = side ? sideArt : art;
                if (copy < 0 || copy >= (side ? SideCount(id) : Count(id))) return;
                if (string.IsNullOrEmpty(choice)) choice = null;
                if (!map.TryGetValue(id, out var list))
                {
                    if (choice == null) return;
                    map[id] = list = new List<string>();
                }
                while (list.Count <= copy) list.Add(null);
                list[copy] = choice;
                while (list.Count > 0 && list[list.Count - 1] == null) list.RemoveAt(list.Count - 1);
                if (list.Count == 0) map.Remove(id);
            }

            static void DropArt(Dictionary<int, List<string>> map, int id, int copy, int remaining)
            {
                if (!map.TryGetValue(id, out var list)) return;
                if ((uint)copy < (uint)list.Count) list.RemoveAt(copy);
                if (list.Count > remaining) list.RemoveRange(remaining, list.Count - remaining);
                while (list.Count > 0 && list[list.Count - 1] == null) list.RemoveAt(list.Count - 1);
                if (list.Count == 0) map.Remove(id);
            }

            public bool Add(Card card)
            {
                if (!CanAdd(card)) return false;
                Insert(card);
                return true;
            }

            void Insert(Card card)
            {
                slots[card.id] = (card, Count(card.id) + 1);
                if (card.recipe == null) Main++;
                else Extra++;
            }

            public bool Remove(int id) => Remove(id, -1);

            // A negative copy removes the last one.
            public bool Remove(int id, int copy)
            {
                if (!slots.TryGetValue(id, out var slot) || copy >= slot.count) return false;
                if (copy < 0) copy = slot.count - 1;
                ShiftSignatures(id, copy, false, removing: true);
                DropArt(art, id, copy, slot.count - 1);
                if (slot.count == 1)
                {
                    slots.Remove(id);
                    foreach (var category in Categories) category.CardIds.Remove(id);
                }
                else slots[id] = (slot.card, slot.count - 1);
                if (slot.card.recipe == null) Main--;
                else Extra--;
                return true;
            }

            static int Position(int copy, bool side) => side ? -(copy + 1) : copy + 1;

            int SignatureSlot(int id, int position)
            {
                for (int i = 0; i < signatures.Count; i++)
                    if (signatures[i] == id && signatureCopies[i] == position) return i;
                return -1;
            }

            public bool MatchesSignature(int slot, int id, int copy, bool side) =>
                (uint)slot < (uint)signatures.Count && id > 0 && copy >= 0 &&
                signatures[slot] == id && signatureCopies[slot] == Position(copy, side);

            public string SignatureArt(int slot)
            {
                if ((uint)slot >= (uint)signatures.Count || signatures[slot] == 0) return null;
                int position = signatureCopies[slot];
                return Art(signatures[slot], Math.Abs(position) - 1, position < 0);
            }

            void ShiftSignatures(int id, int copy, bool side, bool removing)
            {
                // Clearing the last occupied slot also trims any preceding empty slots.
                for (int i = 0; i < signatures.Count; i++)
                {
                    int position = signatureCopies[i];
                    if (signatures[i] != id || (position < 0) != side) continue;
                    int index = Math.Abs(position) - 1;
                    if (index < copy) continue;
                    if (removing && index == copy) ClearSignatureSlot(i);
                    else signatureCopies[i] = Position(removing ? index - 1 : index + 1, side);
                }
            }

            public void ClearSignatureSlot(int slot)
            {
                if ((uint)slot >= (uint)signatures.Count) return;
                signatures[slot] = 0;
                signatureCopies[slot] = 0;
                TrimSignatures();
            }

            public bool ToggleSignature(int id)
            {
                int slot = signatures.IndexOf(id);
                if (slot < 0) slot = signatures.IndexOf(0);
                return ToggleSignature(id, slot < 0 ? signatures.Count : slot);
            }

            public bool ToggleSignature(int id, int slot)
            {
                int previous = signatures.IndexOf(id);
                if (previous < 0) return ToggleSignature(id, slot, 0, Count(id) == 0);
                int position = signatureCopies[previous];
                return ToggleSignature(id, slot, Math.Abs(position) - 1, position < 0);
            }

            public bool ToggleSignature(int id, int slot, int copy, bool side)
            {
                if (slot < 0 || slot >= MaxSignatures || id <= 0 || copy < 0 ||
                    copy >= (side ? SideCount(id) : Count(id))) return false;
                int position = Position(copy, side);
                int previous = SignatureSlot(id, position);
                if (previous >= 0) ClearSignatureSlot(previous);
                if (previous == slot) return true;
                while (signatures.Count <= slot) signatures.Add(0);
                signatures[slot] = id;
                signatureCopies[slot] = position;
                return true;
            }

            private void TrimSignatures()
            {
                while (signatures.Count > 0 && signatures[signatures.Count - 1] == 0)
                    signatures.RemoveAt(signatures.Count - 1);
            }

            public Breakdown GetBreakdown() => CountTypes(slots);

            // Side Deck cards retain their Main or Extra type without affecting the active counts.
            public Breakdown GetSideBreakdown() => Side == 0 ? default : CountTypes(sideSlots);

            static Breakdown CountTypes(Dictionary<int, (Card card, int count)> entries)
            {
                int monsters = 0, normalM = 0, effectM = 0, ritualM = 0, pendulumM = 0;
                int spells = 0, traps = 0;
                int fusion = 0, synchro = 0, xyz = 0, link = 0, otherExtra = 0;
                int hyperdimension = 0;
                foreach (var item in entries.Values)
                {
                    var card = item.card;
                    int c = item.count;
                    if (card.recipe == null)
                    {
                        if (card.type == "Spell Card") spells += c;
                        else if (card.type == "Trap Card") traps += c;
                        else
                        {
                            monsters += c;
                            if (card.type == "Normal Monster") normalM += c;
                            else if (card.type == "Ritual Monster") ritualM += c;
                            else if (card.type != null && card.type.IndexOf("Pendulum", StringComparison.OrdinalIgnoreCase) >= 0) pendulumM += c;
                            else effectM += c;
                        }
                    }
                    else
                    {
                        if (card.type == "Fusion Monster") fusion += c;
                        else if (card.type == "Synchro Monster") synchro += c;
                        else if (card.type == "Hyperdimension Monster") hyperdimension += c;
                        else if (card.type == "XYZ Monster") xyz += c;
                        else if (card.type == "Link Monster") link += c;
                        else otherExtra += c;
                    }
                }
                return new Breakdown(monsters + spells + traps, fusion + synchro + xyz + link + otherExtra + hyperdimension,
                    monsters, normalM, effectM, ritualM, pendulumM,
                    spells, traps, fusion, synchro, xyz, link, otherExtra, hyperdimension);
            }

            public string Json()
            {
                var entries = slots.Values.OrderBy(s => s.card.id).ToArray();
                var root = new JObject();
                string trimmedName = (Name ?? "").Trim();
                string trimmedDesc = (Description ?? "").Trim();
                string normalizedBanlist = NormalizeBanlist(Banlist);
                if (!string.IsNullOrEmpty(trimmedName)) root["name"] = trimmedName;
                if (!string.IsNullOrEmpty(trimmedDesc)) root["description"] = trimmedDesc;
                if (Ruleset != Ruleset.MasterRule) root["ruleset"] = Ruleset.ToString();
                if (!string.Equals(normalizedBanlist, DefaultBanlist, StringComparison.OrdinalIgnoreCase))
                    root["banlist"] = normalizedBanlist;
                if (signatures.Count > 0)
                {
                    root["signatures"] = new JArray(signatures);
                    root["signatureCopies"] = new JArray(signatureCopies.Take(signatures.Count));
                }
                if (Goals.Count > 0) root["goals"] = WriteGoals(Goals);
                if (HandSize != 5 || Categories.Count != 0)
                {
                    var categories = new JArray();
                    foreach (var category in Categories)
                    {
                        var entry = new JObject { ["name"] = category.Name, ["min"] = category.Min };
                        if (category.Max != int.MaxValue) entry["max"] = category.Max;
                        entry["ids"] = new JArray(category.CardIds);
                        categories.Add(entry);
                    }
                    root["probability"] = new JObject { ["handSize"] = HandSize, ["categories"] = categories };
                }
                root["main"] = new JArray(entries.Where(s => s.card.recipe == null)
                    .Select(s => WriteSlot(s.card, s.count)));
                root["extra"] = new JArray(entries.Where(s => s.card.recipe != null)
                    .Select(s => WriteSlot(s.card, s.count)));
                if (Side > 0)
                    root["side"] = new JArray(sideSlots.Values.OrderBy(s => s.card.id)
                        .Select(s => WriteSlot(s.card, s.count)));
                if (art.Count > 0 || sideArt.Count > 0)
                {
                    var choices = new JObject();
                    if (art.Count > 0) choices["main"] = WriteArt(art);
                    if (sideArt.Count > 0) choices["side"] = WriteArt(sideArt);
                    root["art"] = choices;
                }
                return root.ToString(Formatting.Indented);

                static JObject WriteSlot(Card card, int count)
                {
#if UNITY_5_3_OR_NEWER
                    return CustomCards.Entry(card.id, count);
#else
                    return new JObject { ["id"] = card.id, ["copies"] = count };
#endif
                }

                static JObject WriteArt(Dictionary<int, List<string>> map)
                {
                    var section = new JObject();
                    foreach (int id in map.Keys.OrderBy(id => id))
                    {
                        var copies = new JArray();
                        foreach (string choice in map[id]) copies.Add(choice ?? "");
                        section[id.ToString(CultureInfo.InvariantCulture)] = copies;
                    }
                    return section;
                }
            }
        }

        public static Draft Preview(this DeckCatalog catalog, string json)
        {
            var root = DeckCatalog.Parse(json);
            var counts = catalog.ReadJsonCounts(root, true, out var implicitArt);
            return new Draft(catalog, counts, root, implicitArt);
        }

        public static Draft PreviewYdk(this DeckCatalog catalog, string text)
        {
            var counts = catalog.ReadYdkCounts(text, out var implicitArt);
            return new Draft(catalog, counts, null, implicitArt);
        }

        // Read on demand when entering the deck library. A damaged file must not hide other decks.
#if !DUEL_DIAGNOSTICS
        public static List<Entry> List() => List(null, null);

        internal static List<Entry> ListForPicker() => ReadLibrary(null, null, true);

        // Preserve the library's duplicate-stem ordering while parsing only the
        // requested decks and any earlier candidates with the same filename.
        internal static List<Entry> List(string first, string second) => ReadLibrary(first, second, false);

        static List<Entry> ReadLibrary(string first, string second, bool includeErrors)
        {
            var index = DuelCatalog.Current;
#if UNITY_5_3_OR_NEWER
            CardConflicts.ScanRoot(DuelCatalog.PresetRoot, index);
#endif
            var files = DeckCatalog.PresetFiles(DuelCatalog.PresetRoot, true,
                (dir, ex) => Debug.LogWarning($"Cannot read duel folder {dir}: {ex.Message}"));
            var result = ReadEntries(index, files, ReadSource, first, second, includeErrors,
                (file, ex) => Debug.LogWarning($"Cannot read duel deck {file}: {ex.Message}"));
#if UNITY_EDITOR
            AddTournamentDecks(index, result, first, second, includeErrors);
#endif
            return result;

            static string ReadSource(string file)
            {
                RejectLink(file);
                string source = File.ReadAllText(file);
#if UNITY_5_3_OR_NEWER
                if (CardConflicts.IsBlocked(file))
                {
                    bool invalid = CardConflicts.IsInvalid(file);
                    string key = invalid ? "deck_card_invalid_blocked" : "deck_card_conflict_blocked";
                    throw new JsonSerializationException(LocalizeDictionary.Instance != null &&
                        LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : key);
                }
                if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    source = CardConflicts.EffectiveSource(file, source);
#endif
                return source;
            }
        }

#if UNITY_EDITOR
        const string TournamentPrefix = "Tournament/";

        // Editor only: the deck picker also offers every tournament deck, so the bot can be tested with a chosen one.
        // `all` lists them for the picker; otherwise only the requested keys are read. The deck builder never sees them.
        static void AddTournamentDecks(DeckCatalog catalog, List<Entry> result, string first, string second, bool all)
        {
            bool Wanted(string key) => all || key == first || key == second;
            if (!all && first?.StartsWith(TournamentPrefix, StringComparison.Ordinal) != true &&
                second?.StartsWith(TournamentPrefix, StringComparison.Ordinal) != true) return;
            foreach (var source in TournamentDecks.All())
            {
                string stem = Path.GetFileNameWithoutExtension(source.file);
                if (!Wanted(TournamentPrefix + stem)) continue;
                try
                {
                    var text = new System.Text.StringBuilder("#main\n");
                    foreach (uint id in source.main) text.Append(id).Append('\n');
                    text.Append("#extra\n");
                    foreach (uint id in source.extra) text.Append(id).Append('\n');
                    text.Append("!side\n");
                    foreach (uint id in source.side) text.Append(id).Append('\n');
                    var deck = catalog.PreviewYdk(text.ToString());
                    deck.Name = $"[{source.format} {source.placement}] {source.name} · {source.DisplayName}";
                    if (source.goalsJson != null) deck.Goals.AddRange(ReadGoals(source.goalsJson));
                    result.Add(new Entry(stem, false, text.ToString(), deck, tournament: true));
                }
                catch (Exception ex) when (ex is JsonException || ex is KeyNotFoundException)
                {
                    Debug.LogWarning($"Cannot list tournament deck {source.file}: {ex.Message}");
                }
            }
        }
#endif

        struct CachedDeckEntry
        {
            public long length;
            public long writeTicks;
            public bool hasResolution;
            public DeckCatalog catalog;
            public bool custom;
            public string relative;
            public string presetFile;
            public Entry entry;
        }

        static readonly Dictionary<string, CachedDeckEntry> entryCache =
            new Dictionary<string, CachedDeckEntry>(StringComparer.OrdinalIgnoreCase);

        internal static void InvalidateCache() => entryCache.Clear();

        static int SummaryCopyLimit(Card card, string normalizedBanlist) =>
            card.id == DeckCatalog.PlayerCardId ? 1 :
            card.deckLimits != null && card.deckLimits.TryGetValue(normalizedBanlist, out int limit) ? limit : 3;

        static Entry SummarizeDeck(DeckCatalog catalog, string stem, bool isCustom, string source, bool ydk,
            string relative, string presetFile)
        {
            if (ydk)
            {
                var counts = catalog.ReadYdkCounts(source);
                int main = 0, extra = 0;
                bool overLimit = false, hasEra = false;
                foreach (var pair in counts)
                {
                    var card = catalog.Definition(pair.Key);
                    int copies = pair.Value.copies;
                    if (!Deckable(card) || copies > int.MaxValue - main - extra)
                        throw new JsonSerializationException("Invalid deck entry " + card.id);
                    if (card.recipe == null) main += copies;
                    else extra += copies;
                    if (copies > SummaryCopyLimit(card, DefaultBanlist)) overLimit = true;
                    if (IsEraCard(card)) hasEra = true;
                }
                return new Entry(stem, isCustom, source, catalog, true, "", Ruleset.MasterRule, DefaultBanlist,
                    main, extra, 0, overLimit, hasEra, relative, presetFile);
            }

            // Custom-card decks with portable uuid entries fall back to full Preview for variant validation.
            if (source.IndexOf("\"uuid\"", StringComparison.Ordinal) >= 0)
                return new Entry(stem, isCustom, source, catalog.Preview(source), relative, presetFile);

            var root = DeckCatalog.Parse(source);
            Ruleset ruleset = Ruleset.MasterRule;
            string rulesetStr = root["ruleset"]?.Type == JTokenType.String ? (string)root["ruleset"] : null;
            if (rulesetStr != null && Enum.TryParse(rulesetStr, true, out Ruleset parsed)) ruleset = parsed;
            string deckName = (root["name"]?.Type == JTokenType.String ? (string)root["name"] : "")?.Trim() ?? "";
            string banlist = NormalizeBanlist(root["banlist"]?.Type == JTokenType.String ? (string)root["banlist"] : null);

            var mainExtra = catalog.ReadJsonCounts(root, true);
            int mainCount = 0, extraCount = 0, sideCount = 0;
            bool overCopyLimit = false, hasEraCards = false;
            Dictionary<int, int> totals = null;

            foreach (var pair in mainExtra)
            {
                var card = catalog.Definition(pair.Key);
                int copies = pair.Value.copies;
                if (!Deckable(card) || copies > int.MaxValue - mainCount - extraCount)
                    throw new JsonSerializationException("Invalid deck entry " + card.id);
                if (card.recipe == null) mainCount += copies;
                else extraCount += copies;
                if (copies > SummaryCopyLimit(card, banlist)) overCopyLimit = true;
                if (IsEraCard(card)) hasEraCards = true;
            }

            if (root["side"] != null)
            {
                var sideSlots = DeckCatalog.ReadSide(root["side"], catalog.Definition);
                totals = new Dictionary<int, int>(mainExtra.Count);
                foreach (var pair in mainExtra) totals[pair.Key] = pair.Value.copies;
                foreach (var slot in sideSlots.Values)
                {
                    if (!Deckable(slot.card) || slot.count > int.MaxValue - sideCount - mainCount - extraCount)
                        throw new JsonSerializationException("Invalid side deck entry " + slot.card.id);
                    sideCount += slot.count;
                    totals.TryGetValue(slot.card.id, out int prior);
                    if (prior + slot.count > SummaryCopyLimit(slot.card, banlist)) overCopyLimit = true;
                    if (IsEraCard(slot.card)) hasEraCards = true;
                }
            }

            return new Entry(stem, isCustom, source, catalog, false, deckName, ruleset, banlist,
                mainCount, extraCount, sideCount, overCopyLimit, hasEraCards, relative, presetFile);
        }

        static List<Entry> ReadEntries(DeckCatalog catalog, IEnumerable<string> files, Func<string, string> readSource,
            string first, string second, bool includeErrors, Action<string, Exception> failed)
        {
            string Stem(string key) => key == null ? null : Path.GetFileNameWithoutExtension(
                key.StartsWith("Preset/", StringComparison.Ordinal) ? key : key + ".json");
            string a = Stem(first), b = Stem(second);
            var result = new List<Entry>();
            string root = DuelCatalog.PresetRoot;
            string customDir = Path.GetFullPath(Path.Combine(root, "Custom"));
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files.OrderBy(path => DeckCatalog.PresetOrder(root, path))
                         .ThenBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                bool ydk = file.EndsWith(".ydk", StringComparison.OrdinalIgnoreCase);
                bool custom = !ydk && string.Equals(Path.GetDirectoryName(file), customDir, StringComparison.OrdinalIgnoreCase);
                string name = Path.GetFileNameWithoutExtension(file);
                if (first != null && !name.Equals(a, StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals(b, StringComparison.OrdinalIgnoreCase)) continue;
                if (custom && !ValidName(name)) continue;
                try
                {
                    bool privatePreset = !custom && file.StartsWith(customDir + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase);
                    bool hasResolution = false;
#if UNITY_5_3_OR_NEWER
                    hasResolution = !custom && !ydk && CardConflicts.HasLocalResolution(file);
#endif
                    string fullPath = Path.GetFullPath(file);
                    var info = new FileInfo(fullPath);
                    long len = info.Exists ? info.Length : -1;
                    long ticks = info.Exists ? info.LastWriteTimeUtc.Ticks : -1;
                    bool blocked = false;
#if UNITY_5_3_OR_NEWER
                    blocked = CardConflicts.IsBlocked(file);
#endif
                    string provisionalKey = (custom ? "Custom/" : "Default/") + name;
                    bool reserveKey = !privatePreset;
                    bool duplicateKey = reserveKey && keys.Contains(provisionalKey);
                    string rel = privatePreset || duplicateKey
                        ? DeckCatalog.RelativePresetPath(root, file) : null;
#if UNITY_EDITOR
                    // A local resolution is a read-only view. Editing its bundled source
                    // would invalidate the resolution and affect other campaigns.
                    if (hasResolution) privatePreset = true;
#endif
                    string pFile = privatePreset ? null : file;
                    if (!blocked && !hasResolution && info.Exists &&
                        (info.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        entryCache.TryGetValue(fullPath, out var cached) &&
                        cached.length == len && cached.writeTicks == ticks &&
                        cached.hasResolution == hasResolution && cached.catalog == catalog &&
                        cached.custom == custom &&
                        cached.relative == rel && string.Equals(cached.presetFile, pFile, StringComparison.Ordinal))
                    {
                        if (reserveKey) keys.Add(provisionalKey);
                        result.Add(cached.entry);
                        continue;
                    }

                    string source = readSource(file);
                    var entry = SummarizeDeck(catalog, name, custom, source, ydk, rel, pFile);
                    if (reserveKey) keys.Add(provisionalKey);
                    if (!hasResolution && len >= 0)
                    {
                        entryCache[fullPath] = new CachedDeckEntry
                        {
                            length = len,
                            writeTicks = ticks,
                            hasResolution = hasResolution,
                            catalog = catalog,
                            custom = custom,
                            relative = rel,
                            presetFile = pFile,
                            entry = entry
                        };
                    }
                    result.Add(entry);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    if (includeErrors)
                        result.Add(new Entry(DeckCatalog.RelativePresetPath(root, file), custom, ex.Message));
                    failed?.Invoke(file, ex);
                }
            }
            return result;
        }

        public static bool ValidName(string name)
        {
            return PlayerFileName.ValidJsonStem(name) && name == name.Trim() && !name.EndsWith(".", StringComparison.Ordinal);
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked deck paths are not supported.");
        }

        static void CheckDirectory(string dir)
        {
            var root = DuelCatalog.PresetRoot;
            foreach (string path in new[] { Path.GetDirectoryName(root), root, dir })
                if (Directory.Exists(path)) RejectLink(path);
        }

        static string CustomPath(string name)
        {
            if (!ValidName(name)) throw new ArgumentException(nameof(name));
            string dir = Path.Combine(DuelCatalog.PresetRoot, "Custom");
            if (name.Length > PlayerFileName.MaxStemLength(dir)) throw new PathTooLongException();
            CheckDirectory(dir);
            return Path.Combine(dir, name + ".json");
        }

        public static string DeriveFileName(string displayName, IEnumerable<Entry> existingCustom = null)
        {
            var clean = new string((displayName ?? "").Trim().Where(c => !PlayerFileName.InvalidCharacter(c)).ToArray()).Trim().TrimEnd('.');
            int limit = PlayerFileName.MaxStemLength(Path.Combine(DuelCatalog.PresetRoot, "Custom"));
            if (clean.Length > limit && limit > 10)
            {
                // Leave room for copy suffixes without splitting a UTF-16 surrogate pair.
                int end = limit - 8;
                if (char.IsHighSurrogate(clean[end - 1])) end--;
                clean = clean.Substring(0, end).TrimEnd(' ', '.');
            }
            if (!ValidName(clean)) clean = "Deck";
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingCustom != null)
                foreach (var e in existingCustom)
                    if (e.custom) taken.Add(e.fileName);
            string candidate = clean;
            int suffix = 2;
            while (taken.Contains(candidate))
            {
                candidate = clean + " " + suffix++;
                if (!ValidName(candidate) || candidate.Length > limit)
                {
                    if (clean == "Deck") throw new PathTooLongException();
                    candidate = clean = "Deck";
                }
            }
            return candidate;
        }

        // An open editor is a snapshot. Do not overwrite an externally changed deck.
        static string Unchanged(Entry original)
        {
            if (original == null || !original.custom) throw new InvalidOperationException("Expected custom deck.");
            string path = CustomPath(original.fileName);
            RejectLink(path);
            if (File.ReadAllText(path) != original.source) throw new IOException("Deck changed on disk.");
            return path;
        }

#if UNITY_EDITOR
        static string UnchangedPreset(Entry original)
        {
            string path = original.presetPath;
            // Recheck membership before writing, including links in nested directories.
            if (!DeckCatalog.PresetFiles(DuelCatalog.PresetRoot).Contains(path, StringComparer.Ordinal) ||
                File.ReadAllText(path) != original.source)
                throw new IOException("Preset changed on disk.");
            return path;
        }
#endif

        public static Entry Save(string fileName, Draft draft, Entry original = null)
        {
            if (original != null && !original.editable) throw new InvalidOperationException("Read-only deck.");
            string stem = original != null ? original.fileName : fileName;
            if (original != null && !string.Equals(original.fileName, fileName, StringComparison.Ordinal))
                throw new ArgumentException(nameof(fileName));
            string path;
#if UNITY_EDITOR
            if (original?.presetPath != null) path = UnchangedPreset(original);
            else
#endif
            {
                path = CustomPath(stem);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
            }
            string text = draft.Json();
            string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, text);
#if UNITY_EDITOR
                if (original?.presetPath != null)
                {
                    const string prefix = "Preset/";
                    string relative = original.key.StartsWith(prefix, StringComparison.Ordinal)
                        ? original.key.Substring(prefix.Length) : null;
                    var saved = new Entry(stem, false, text, draft, relative, path);
                    File.Replace(temp, UnchangedPreset(original), null);
                    InvalidateCache();
                    return saved;
                }
#endif
                if (original == null) File.Move(temp, path);
                else File.Replace(temp, Unchanged(original), null);
                InvalidateCache();
                return new Entry(stem, true, text, draft);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static Entry Rename(Entry original, string newFileName)
        {
            string from = Unchanged(original);
            if (newFileName == original.fileName) return original;
            string to = CustomPath(newFileName);
            var next = new Entry(newFileName, true, original.source, DuelCatalog.Current.Preview(original.json));
            File.Move(from, to);
            InvalidateCache();
            return next;
        }

        public static void Delete(Entry original)
        {
            File.Delete(Unchanged(original));
            InvalidateCache();
        }
#endif
    }
}
