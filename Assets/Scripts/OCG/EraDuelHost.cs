using System;
using System.Collections.Generic;
using System.IO;
#if !DUEL_BRIDGE
using UnityEngine;
#endif
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal int BoardActorId(int slot) => EraActorId(slot);
        internal int BoardPileOrder(int slot) => cards[slot].movedAt;

        // Preview, projection and journaled placement share the same legal columns.
        internal sealed class BoardLocation
        {
            internal int cardId;
            internal int slot;
            internal int seat;
            internal bool backRow;
            internal bool choosePosition;
            internal int[] options;
            internal string name;
            internal int group;
        }
        internal sealed class BoardPlacement
        {
            internal readonly List<BoardLocation> steps = new List<BoardLocation>();
            internal int[] requested;
            internal bool[] defenses;
            internal bool toCenter;
            internal int viewer;
            internal bool humanReturnsOnly;
            internal bool calculator;
            internal int Index => requested?.Length ?? 0;
            internal BoardLocation Next => steps.Count > Index ? steps[Index] : null;
        }
        internal BoardPlacement arrival;

        partial void ChooseArrival(int slot, CardZone from, MoveReason reason, bool byEffectFromExtra,
            bool forcedPosition)
        {
            var pick = arrival;
            if (pick == null) return;
            var c = cards[slot];
            if (pick.humanReturnsOnly && c.player != 0) return;
            bool back = c.zone == CardZone.BackRow;
            if (back ? IsFieldSpell(slot) :
                c.zone != CardZone.Monster || reason != MoveReason.Summon && reason != MoveReason.Normal &&
                reason != MoveReason.Move) return;

            // Materials have left play at this point. Ignore the provisional
            // arrival itself, including any arrows it would contribute.
            bool extra = from == CardZone.ExtraDeck && (c.procedure || byEffectFromExtra);
            bool shared = extra && !c.procedure && c.card.tags?.Contains("DeployableAce") == true;
            bool link = c.card.linkRating > 0 || c.card.id == Vidolium;
            bool shifting = !back && from == CardZone.Monster;
            int[] leaving = back || shifting ? null : new[] { slot };
            var legal = new List<int>(7);
            for (int col = shared ? 5 : 0; col < (back ? 5 : 7); col++)
            {
                if (pick.toCenter && !back && col != 2) continue;
                if (back ? ColumnFree(c.player, col, slot) && (c.card.id != Vidolium || col == 0 || col == 4)
                    : Placement(c.player, extra, !shifting && link, leaving, col) == col)
                    legal.Add(col);
            }
            if (legal.Count == 0) return;
            // A simultaneous event can still have separate location decisions
            // (Gamma, Sanctifire). Group only the effects that select a set.
            int effect = chain.Count == 0 ? 0 : cards[chain[chain.Count - 1].source].card.id;
            int group = !back && (effect == 59773 || effect == 59651 || effect == 93672138 ||
                effect == 76072561) ? effect : 0;
            int step = pick.steps.Count;
            bool choosePosition = !back && reason == MoveReason.Summon && c.card.linkRating == 0 &&
                !forcedPosition && !(hasEra && GoblinForcesDefense(slot));
            pick.steps.Add(new BoardLocation {
                choosePosition = choosePosition,
                seat = c.player, backRow = back, options = legal.ToArray(), group = group,
                cardId = c.card.id, slot = slot,
#if !DUEL_BRIDGE
                name = pick.calculator || VisibleId(pick.viewer, slot) == 0 ? null : DuelNames.Card(c.card)
#endif
            });
            if (step < pick.Index)
            {
                int column = pick.requested[step];
                if (!legal.Contains(column)) throw new InvalidDataException("Illegal duel column.");
                if (pick.defenses != null)
                {
                    if (choosePosition) c.defending = pick.defenses[step];
                    else if (pick.defenses[step]) throw new InvalidDataException("Illegal defense position.");
                }
                if (back) columns[slot] = column;
                else
                {
                    c.position = column;
                    cards[slot] = c;
                }
            }
        }
        internal (int source, int player, bool negated) BoardLink(int index)
        {
            var link = chain[index];
            return (link.source, link.player, link.activationNegated || link.effectNegated);
        }
    }

    // Only this live session consumes character events. Rule forks have no campaign callbacks.
    public sealed partial class EraDuelHost
    {
#if !DUEL_BRIDGE
        public static CardsDB LoadDeck(string module)
        {
            if (module != "EraGoblin" && module != "EraDogmarra" && module != "EraMachines")
                throw new ArgumentException(nameof(module));
            var path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, module + ".json")
                ?? throw new FileNotFoundException("Missing duel preset " + module, module + ".json");
            return DuelCatalog.Current.FromJson(File.ReadAllText(path));
        }

        public EraDuelSave Save { get; }
        EraDuelRoster roster => Save.roster;
        readonly DuelState state;
        readonly Queue<(int actor, int target, string command)> pending = new Queue<(int,int,string)>();
        EraDuelEvents.ShadowHistory shadowHistory;
        readonly Queue<EraTrigger> pendingTriggers = new Queue<EraTrigger>();
        int revision;
        int? inspectingSeat;
        bool pumping;
        public bool Busy { get; private set; }
        public bool Finished => state.Finished;
        public bool DarkDuel => state.DarkDuel;
        public bool CanContinueDarkDuel => state.CanContinueDarkDuel;
        public void ContinueDarkDuel()
        {
            if (!state.CanContinueDarkDuel) return;
            state.ContinueDarkDuel();
            Save.darkDuelContinued = true;
            roster.SyncArousal(state, Save.reflectExperience);
            journal?.AppendLine("Dark duel continued");
            FlushDiagnostics();
            Changed?.Invoke();
        }
        public void EndDarkDuel()
        {
            if (!state.DarkDuelContinued) return;
            state.EndDarkDuel();
            Save.darkDuelContinued = false;
            roster.SyncArousal(state, Save.reflectExperience);
            journal?.AppendLine("Dark duel ended");
            FlushDiagnostics();
            Changed?.Invoke();
        }
        public event Action Changed;
        // No hot seat for now: in every duel P2 is played by the practice bot and the board stays on P1's view.
        // The !BotSeat branches are the former manual two-seat mode.
        internal bool BotSeat => true;
        internal int Viewer => BotSeat ? 0 : state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
        internal int Life(int seat) => state.Life(seat);
        internal int ActiveSeat => state.ActivePlayer;
        internal enum ResponseMode { Smart, Off, All }
        ResponseMode Mode(int seat)
        {
            int value = seat == 0 ? Save.firstTiming : Save.secondTiming;
            return (uint)value <= (uint)ResponseMode.All ? (ResponseMode)value : ResponseMode.Smart;
        }
        internal ResponseMode BoardTiming => Mode(Viewer);
        internal void CycleBoardTiming()
        {
            int next = ((int)BoardTiming + 1) % 3;
            if (Viewer == 0) Save.firstTiming = next;
            else Save.secondTiming = next;
        }
        internal bool LiveTiming { get; private set; }
        internal bool BoardResponding { get; private set; }
        internal bool BoardCanPass { get; private set; }
        internal int BoardPass { get; private set; }
        internal int BoardAuto { get; private set; }
        int passedEvent = -1;
        internal void PassBoardEvent()
        {
            passedEvent = revision;
            Changed?.Invoke();
        }

        Kind LastAction
        {
            get
            {
                for (int i = Save.moves.Count - 1; i >= 0; i--)
                    if (Save.moves[i].kind != Kind.Review && Save.moves[i].kind != Kind.ClimaxOutcome)
                        return Save.moves[i].kind;
                return Kind.Invalid;
            }
        }

        bool PreviousEvent(int slot, int index)
        {
            var card = state.EraCard(slot);
            var effect = card.abilities[index];
            return effect.timing is Timing.Trigger or Timing.Response || effect.on != DuelEvent.None ||
                DuelTimingHints.IsEventResponse(card.id, effect.id);
        }

        bool AskFor(int player, int slot, int index, Kind last, bool leaving)
        {
            var effect = state.EraCard(slot).abilities[index];
            if (effect.mandatory) return true;
            if (leaving && PreviousEvent(slot, index)) return false;
            if (effect.timing == Timing.Main || effect.inherent) return false;
            var mode = Mode(player);
            return mode == ResponseMode.All || mode == ResponseMode.Smart &&
                state.MatchesBoardTiming(player, slot, index, last, leaving);
        }

        bool CanInterrupt(int player, bool leaving)
        {
            var candidates = new List<Activation>();
            state.CollectActivations(player, candidates);
            Kind last = LastAction;
            foreach (var a in candidates)
                if (BotSeat && player == 1 && (!leaving || !PreviousEvent(a.source, a.abilityIndex)) ||
                    AskFor(player, a.source, a.abilityIndex, last, leaving))
                    return true;
            return false;
        }

        // A request to leave the phase must not invalidate the opponent's effects.
        // Review is an ordinary journaled handoff. An activation cancels the request.
        internal bool ReviewPhase(Move move)
        {
            if (!LiveTiming || move.kind is not (Kind.Phase or Kind.NextTurn) ||
                move.boardRevision != revision || Busy || Finished || state.PendingChoice ||
                RunningCombo != null || PhaseReturned || !CanInterrupt(1-state.ActivePlayer, true)) return false;
            Commit(new Move(Kind.Review) { boardRevision = revision,
                requestedPhase = move.kind == Kind.NextTurn ? Phase.Any : (Phase)move.target });
            return true;
        }

        bool DoublePass => revision >= 2 && Save.moves[revision-1].kind == Kind.Review &&
            Save.moves[revision-2].kind == Kind.Review;
        bool PhaseReturned => DoublePass && Save.moves[revision-2].requestedPhase.HasValue;
        bool ResumePhase(Move move) => Save.moves[revision-2].requestedPhase == Phase.Any
            ? move.kind == Kind.NextTurn : move.kind == Kind.Phase && (Phase)move.target == Save.moves[revision-2].requestedPhase;
        bool ReviewingPhase => revision > 0 && Save.moves[revision-1].kind == Kind.Review &&
            Save.moves[revision-1].requestedPhase.HasValue;

        // After a non-turn player's activation, the turn player has first refusal.
        // Their pass still leaves the link's controller a chance to extend it.
        internal bool ReviewExtension(Move move)
        {
            if (!LiveTiming || move.kind != Kind.Resolve || RunningCombo != null ||
                move.boardRevision != revision || state.ChainCount == 0 || state.PendingChoice ||
                revision == 0 || Save.moves[revision-1].kind != Kind.Activate ||
                state.BoardLink(state.ChainCount-1).player == state.ActivePlayer ||
                !CanInterrupt(1-state.ActivePlayer, false)) return false;
            Commit(new Move(Kind.Review) { boardRevision = revision });
            return true;
        }
        internal int BoardTurn => state.Turn;
        internal int StageIndex(Phase phase) => phase switch {
            Phase.Draw => 0, Phase.Standby => 1,
            Phase.Main => state.EraSecondMain || state.CurrentPhase == Phase.Battle ? 4 : 2,
            Phase.Battle => 3, Phase.End => 5, _ => -1
        };
        internal int CurrentStage => StageIndex(state.CurrentPhase);
        internal static string BoardText(string key) => Word(key);
        internal string BoardAbility(int slot, int index) => Ability(slot, index);
        internal IEnumerable<(int slot, string label)> ChainLinks()
        {
            for (int i = state.ChainCount - 1; i >= 0; i--)
            {
                var link = state.BoardLink(i);
                string label = $"{Word("Chain")} {i+1} · P{link.player+1} · {Display(link.source)} · {ChainEffectLabel(i)}";
                yield return (link.source, link.negated ? label + " · " + Word("Negated") : label);
            }
        }

        // The canvas can count private cards and point at a set card without
        // receiving its definition, actor, art ID or printed characteristics.
        internal struct BoardCard
        {
            internal int? ownerSeat, secondaryOwnerSeat;
            internal CardZone zone;
            internal int seat, column, attachedTo, equippedTo, materials, counters, actorId, order, portraitStatus;
            internal int artHost;
            internal bool set, defending, aroused;
            internal CardsDB.CardInfo card;
            internal string name, art;
            internal int? attack, defense;
        }

        internal BoardCard[] ReadBoard(IReadOnlyList<Move> offers)
        {
            var result = new BoardCard[state.Count];
            int viewer = Viewer;
            for (int i = 0; i < state.Count; i++)
            {
                ref var item = ref result[i];
                item.zone = state.Zone(i);
                if (item.zone == CardZone.None) continue;
                item.seat = state.Controller(i);
                item.column = item.zone == CardZone.Monster ? state.MonsterPosition(i) : state.Column(i);
                item.attachedTo = state.AttachedTo(i);
                if (item.zone == CardZone.Attached && item.attachedTo >= 0)
                {
                    result[item.attachedTo].materials++;
                    item.seat = state.Controller(item.attachedTo);
                }
                item.equippedTo = state.EquippedTo(i);
                item.counters = state.MachineCounters(i);
                item.set = (item.zone == CardZone.BackRow || item.zone == CardZone.Monster ||
                    item.zone == CardZone.Banished) && !state.FaceUp(i);
                // A hidden top card still covers the visible card beneath it.
                if (item.zone == CardZone.Graveyard || item.zone == CardZone.Banished)
                    item.order = state.BoardPileOrder(i);
                if (state.VisibleId(viewer, i) == 0) continue;
                Reveal(i);
                if (item.zone == CardZone.Monster)
                {
                    item.aroused = state.IsAroused(i);
                    item.defending = state.EraDefending(i);
                    item.attack = state.VisibleAttack(viewer, i);
                    if (item.card.linkRating == 0) item.defense = state.VisibleDefense(viewer, i);
                }
            }
            // A private search opens a preview only for actual candidates.
            // Choosing an unknown top card never opens a deck or portrait.
            foreach (var offer in offers)
            {
                if (offer.fusionPool != null)
                    foreach (int material in offer.fusionPool.options) RevealDeckCost(material);
                if (offer.kind == Kind.Accept && offer.slot >= 0 &&
                    state.ChoiceId(viewer, offer.slot) != 0)
                    Reveal(offer.slot);
                if (offer.kind == Kind.Activate && offer.materials == null) RevealDeckCost(offer.cost);
                if (offer.materials != null && (offer.kind == Kind.Activate || offer.kind == Kind.Accept || offer.kind == Kind.Attack ||
                    offer.kind == Kind.Summon || offer.kind == Kind.SummonDefense))
                    foreach (int slot in offer.materials)
                    {
                        if (offer.kind == Kind.Accept && offer.slot < 0)
                        {
                            if (state.ChoiceId(viewer, slot) != 0 || state.BoardGroupVisible(viewer, slot))
                                Reveal(slot);
                        }
                        else RevealDeckCost(slot);
                    }
            }
            return result;

            void RevealDeckCost(int slot)
            {
                if (slot >= 0 && (result[slot].zone == CardZone.Deck || result[slot].zone == CardZone.ExtraDeck) && result[slot].seat == viewer &&
                    result[slot].card == null) Reveal(slot);
            }

            void Reveal(int slot)
            {
                result[slot].card = state.EraCard(slot);
                result[slot].name = Display(slot);
                if (result[slot].zone == CardZone.Attached && result[slot].attachedTo >= 0)
                    result[slot].name += " → #" + (result[slot].attachedTo + 1);
                result[slot].actorId = state.BoardActorId(slot);
                result[slot].portraitStatus = state.SnapshotParticipant(slot).status;
                result[slot].art = slot < slotArt.Length ? slotArt[slot] : null;
            }
        }

        internal Character_Trainable BoardActor(BoardCard item) => item.card == null ? null : Actor(item.actorId);

        public IEnumerable<(string label,string tooltip)> Board()
        {
            int viewer = Viewer;
            for (int p=0;p<2;p++)
            {
                int hand=0, deck=0, extra=0;
                for (int i=0;i<state.Count;i++)
                {
                    if (state.Controller(i)!=p) continue;
                    var zone=state.Zone(i);
                    if (zone==CardZone.None) continue;
                    if (zone==CardZone.Deck) deck++;
                    if (zone==CardZone.Hand) hand++;
                    if (zone==CardZone.ExtraDeck) extra++;
                    bool visible=state.VisibleId(viewer,i)!=0;
                    if ((zone==CardZone.Deck || zone==CardZone.Hand || zone==CardZone.ExtraDeck) && !visible) continue;
                    string line=$"P{p+1} · {Word(zone.ToString())} · " + (visible ? $"#{i+1} " + Display(i) : Concealed(i));
                    if (zone==CardZone.Attached)
                    {
                        int host = state.AttachedTo(i);
                        line += " → " + (state.VisibleId(viewer,host) == 0 ? Concealed(host) : "#" + (host+1));
                    }
                    if (visible && zone==CardZone.Monster)
                        line+=$" · {state.VisibleAttack(viewer,i)}/{state.VisibleDefense(viewer,i)}" +
                            (state.EraDefending(i) ? " DEF" : " ATK");
                    if (state.MachineCounters(i)>0) line+=" · ×"+state.MachineCounters(i);
                    yield return (line,visible ? DuelNames.Description(state.EraCard(i)) : Word("Set"));
                }
                string counts=$"P{p+1} · {Word("Hand")} {hand} · {Word("Deck")} {deck} · {Word("Extra")} {extra}";
                yield return (counts,counts);
            }
        }
        public string Status => $"{Word("Turn")} {state.Turn} · P{state.ActivePlayer+1} · {Stage()} · LP {state.Life(0)} / {state.Life(1)}"
            + (Finished ? " · " + Result() : Busy ? " · " + Word("Event") : state.PendingChoice ? $" · P{state.ChoosingPlayer+1} {Word("choosing")}" :
              state.ChainCount > 0 ? $" · {Word("Chain")} {state.ChainCount}" : "");

        public EraDuelHost(CardsDB first, CardsDB second, EraDuelRoster roster,
            string firstModule, string secondModule, bool practice = false, bool reflect = true, int firstSeat = 0,
            string firstMetadata = null, string secondMetadata = null,
            DuelDecks.Ruleset ruleset = DuelDecks.Ruleset.MasterRule, string banlist = DuelDecks.DefaultBanlist)
            : this(first, second, new EraDuelSave {
                format = EraDuelSave.CurrentFormat, firstModule = firstModule, secondModule = secondModule,
                firstDeck = Snapshot(first, firstMetadata), secondDeck = Snapshot(second, secondMetadata),
                practice = practice, reflectExperience = reflect,
                ruleset = ruleset, banlist = DuelDecks.NormalizeBanlist(banlist),
                firstSeat = firstSeat,
                roster = roster, seed = unchecked((uint)Environment.TickCount), moves = new List<Move>()
            }, false) { }

        static string Snapshot(CardsDB db, string metadata)
        {
            var main = new List<object>();
            var extra = new List<object>();
            foreach (var card in db.data)
                if (card.copies > 0)
                    (card.recipe == null ? main : extra).Add(new { card.id, card.copies });
            if (!string.IsNullOrEmpty(metadata))
            {
                var snapshot = Newtonsoft.Json.Linq.JObject.FromObject(new { main, extra });
                var goals = DuelDecks.ReadGoals(metadata);
                if (goals.Count > 0) snapshot["goals"] = DuelDecks.WriteGoals(goals);
                var ruleset = Newtonsoft.Json.Linq.JObject.Parse(metadata)["ruleset"];
                if (ruleset != null) snapshot["ruleset"] = ruleset;
                return snapshot.ToString(Newtonsoft.Json.Formatting.None);
            }
            return Newtonsoft.Json.JsonConvert.SerializeObject(new { main, extra });
        }

        // Match snapshots stay independent of subsequent deck edits, including after restore.
        readonly List<DuelDecks.Goal>[] seatGoals = new List<DuelDecks.Goal>[2];
        internal List<DuelDecks.Goal> ViewerGoals => GoalsFor(Viewer);

        internal int ViewerDeckCopies(int id)
        {
            // Old presets can reference a removed definition. GetDefinition would throw for it.
            foreach (var card in plannerDecks[Viewer].data)
                if (card.id == id) return card.copies;
            return 0;
        }

        List<DuelDecks.Goal> GoalsFor(int seat)
        {
            if (seatGoals[seat] != null) return seatGoals[seat];
            string json = seat == 0 ? Save.firstDeck : Save.secondDeck;
            return seatGoals[seat] = json == null ? new List<DuelDecks.Goal>() : DuelDecks.ReadGoals(json);
        }

        readonly CardsDB[] plannerDecks;

        // Art chosen for each deck copy. AddDeck creates every copy of a card in a row, before any
        // shuffle, so the n-th slot with an ID is that card's n-th copy in the deck list.
        // Slots created later, such as tokens, keep the default art.
        readonly string[] slotArt;

        string[] CopyArt()
        {
            var result = new string[state.Count];
            DuelDecks.Draft[] decks = { ArtDraft(Save.firstDeck), ArtDraft(Save.secondDeck) };
            var copies = new Dictionary<(int owner, int id), int>();
            for (int i = 0; i < result.Length; i++)
            {
                int owner = state.Owner(i), id = state.EraCard(i).id;
                copies.TryGetValue((owner, id), out int copy);
                copies[(owner, id)] = copy + 1;
                result[i] = (uint)owner < 2u ? decks[owner]?.Art(id, copy, false) : null;
            }
            return result;

            static DuelDecks.Draft ArtDraft(string json)
            {
                if (json == null || DuelCatalog.Current == null) return null;
                try { return DuelCatalog.Current.Preview(json); }
                catch (Exception ex) when (IsSaveError(ex)) { return null; }
            }
        }

        EraDuelHost(CardsDB first, CardsDB second, EraDuelSave save, bool restore)
        {
            Save = save;
            plannerDecks = new[] { first, second };
            practiceDeck = second;
            roster.Configure(first.data);
            state = new DuelState(first);
            state.AddDeck(first, 0, save.seed, 5);
            state.AddDeck(second, 1, save.seed ^ 0x9e3779b9u, 5);
            slotArt = CopyArt();
            state.SetFirstSeat(save.firstSeat);
            bool rebuildLog = save.log == null || save.log.Count == 0;
            save.log ??= new List<DuelLogEntry>();
            if (rebuildLog) LogStage();
            bool firstValid = roster.IsValidDuelist(0);
            bool secondValid = roster.IsValidDuelist(1);
            int firstDuelistCard = roster.ResolveDuelist(0) is Character_Trainable d0 && roster.TryGetDuelistCard(d0.RefID, out int c0) ? c0 : 0;
            int secondDuelistCard = roster.ResolveDuelist(1) is Character_Trainable d1 && roster.TryGetDuelistCard(d1.RefID, out int c1) ? c1 : 0;
            bool HasEraCards(CardsDB db)
            {
                if (db?.data == null) return false;
                for (int i = 0; i < db.data.Count; i++)
                {
                    var card = db.data[i];
                    if (card.copies <= 0) continue;
                    if (DuelDecks.IsEraCard(card)) return true;
                }
                return false;
            }
            if (restore)
            {
                save.CheckDecks(state);
                // Campaign actors already include these actions. Rebuild only the rule state.
                state.BindEra(save.genders, null, save.firstGender, save.secondGender);
                state.BindEraExtended(save.genderStrings, firstValid, secondValid, save.darkDuel, firstDuelistCard, secondDuelistCard);
                if (save.darkDuelContinued && state.CanContinueDarkDuel) state.ContinueDarkDuel();
                var legal = new List<Move>();
                foreach (var move in save.moves)
                {
                    try
                    {
                        legal.Clear();
                        Collect(legal, validating: true);
                        if (move.kind == Kind.Invalid || !legal.Exists(move.MatchesOffer) ||
                            (move.column.HasValue || move.columns != null) && !CanChoosePlacement(move))
                            throw new InvalidDataException("Command no longer offered.");
                        if (rebuildLog) ApplyLogged(move); else Apply(move);
                        revision++;
                    }
                    catch (Exception ex) when (ex is InvalidDataException || IsSaveError(ex))
                    {
                        throw new InvalidDataException($"Move {revision + 1} ({move.kind}) failed. {ex.Message}", ex);
                    }
                }
            }
            else
            {
                save.initialCards = new int[state.Count];
                for (int i = 0; i < state.Count; i++) save.initialCards[i] = state.EraCard(i).id;
                save.genders = roster.SnapshotGenders();
                save.genderStrings = roster.SnapshotGenderStrings();
                save.firstGender = EraDuelRoster.ExactGender(roster.ResolveDuelist(0));
                save.secondGender = EraDuelRoster.ExactGender(roster.ResolveDuelist(1));
                // A BOT has no actor for duelist effects, but its deck still sets the rules.
                save.darkDuel = HasEraCards(first) || HasEraCards(second);
            }
            state.BindEra(save.genders, (actor, target, command) => pending.Enqueue((actor,target,command)),
                save.firstGender, save.secondGender);
            state.BindEraExtended(save.genderStrings, firstValid, secondValid, save.darkDuel, firstDuelistCard, secondDuelistCard);
            state.BindEraTriggers(trigger => pendingTriggers.Enqueue(trigger));
            state.BindDuelistResolvers(ResolveOrRegisterDuelistCard, ComputeSpiritSellerDraw);
            if (save.darkDuelContinued && state.CanContinueDarkDuel) state.ContinueDarkDuel();
            // Restore only the final state, after every replayed command has been validated.
            roster.SyncArousal(state, Save.reflectExperience);
        }

        static bool IsSaveError(Exception ex) =>
            ex is ArgumentException || ex is InvalidOperationException || ex is IOException ||
            ex is IndexOutOfRangeException || ex is KeyNotFoundException || ex is FormatException ||
            ex is OverflowException || ex is NullReferenceException || ex is Newtonsoft.Json.JsonException;

        public static EraDuelHost Restore(EraDuelSave saved)
        {
            if (saved == null || saved.format != EraDuelSave.CurrentFormat || saved.roster?.HasBindingTables != true ||
                saved.genders == null || saved.moves == null)
                throw new InvalidDataException("Incomplete or unsupported duel.");
            if (saved.log?.Exists(entry => string.IsNullOrEmpty(entry?.text)) == true)
                throw new InvalidDataException("Invalid duel log entry.");
            try
            {
                var catalog = DuelCatalog.Current ?? throw new InvalidDataException("Missing card catalog.");
                CardsDB Read(string json,string legacy) => json == null ? LoadDeck(legacy) : catalog.FromMatchSnapshot(json);
                return new EraDuelHost(Read(saved.firstDeck,saved.firstModule), Read(saved.secondDeck,saved.secondModule), saved, true);
            }
            catch (Exception ex) when (IsSaveError(ex))
            {
                throw new InvalidDataException("Could not restore the saved duel. " + ex.Message, ex);
            }
        }

        Move previewMove;
        DuelState.BoardPlacement preview;

        bool CanChoosePlacement(Move move)
        {
            switch (move.kind)
            {
                case Kind.Normal: case Kind.Summon: case Kind.SummonDefense:
                case Kind.Set: case Kind.Accept: case Kind.Decline: case Kind.Phase: case Kind.NextTurn: return true;
                case Kind.Resolve:
                    return state.ChainCount > 0;
                case Kind.Activate:
                    var ability = state.EraCard(move.slot).abilities[move.abilityIndex];
                    return ability.inherent || ability.play;
                default: return false;
            }
        }

        // Resolve only on a fork until every zone is known. No campaign
        // callbacks or history entries are created while choosing positions.
        DuelState.BoardPlacement Placements(Move move)
        {
            if (Busy || Finished || move.boardRevision != revision || !CanChoosePlacement(move)) return null;
            // NPC placements are journaled and checked on replay, but the
            // human should never be prompted to place an NPC's own summon.
            if (move.kind == Kind.Resolve && BotSeat &&
                state.BoardLink(state.ChainCount - 1).player != 0) return null;
            if (preview != null && previewMove.Equals(move)) return preview;
            var fork = state.Fork();
            var pick = NewPlacement(move, Viewer);
            Play(fork, move, Viewer, pick);
            previewMove = move;
            preview = pick;
            return pick;
        }

        DuelState.BoardPlacement NewPlacement(Move move, int viewer)
        {
            if (move.defenses != null && (move.columns == null || move.defenses.Length != move.columns.Length ||
                move.kind == Kind.SummonDefense))
                throw new InvalidDataException("Invalid duel battle positions.");
            return new DuelState.BoardPlacement
            {
                requested = move.columns ?? (move.column.HasValue ? new[] { move.column.Value } : null),
                defenses = move.defenses,
                toCenter = move.kind == Kind.Activate && state.EraCard(move.slot).abilities[move.abilityIndex].toCenter,
                viewer = viewer,
                humanReturnsOnly = BotSeat && (move.kind == Kind.Phase || move.kind == Kind.NextTurn)
            };
        }

        internal int[] BoardPlacements(Move move) => Placements(move)?.Next?.options ?? Array.Empty<int>();
        internal bool BoardBackRow(Move move) => Placements(move)?.Next?.backRow == true;
        internal int BoardSeat(Move move) => Placements(move)?.Next?.seat ?? Viewer;
        internal DuelState.BoardPlacement BoardPlan(Move move) => Placements(move);

        internal void CommitBoardChoice(Move move)
        {
            if (move.boardRevision != revision || Busy || Finished || move.kind == Kind.Invalid) return;
            if (BoardPlacements(move).Length == 0) Commit(move);
        }

        internal bool CommitPlacements(Move move)
        {
            if (move.columns == null || move.columns.Length == 0) return false;
            // Never trust a mutable prefix from the UI or commit a partial resolution.
            move.columns = (int[])move.columns.Clone();
            if (move.defenses != null) move.defenses = (bool[])move.defenses.Clone();
            try
            {
                if (Placements(move)?.steps.Count != move.columns.Length) return false;
            }
            catch (InvalidDataException) { return false; }
            Commit(move);
            return true;
        }

        internal void PlaceOnBoard(Move move, int column)
        {
            move.columns = new[] { column };
            CommitPlacements(move);
        }

        // Live input and restore share this path. Never persist button labels, ordering or closures.
        void Apply(Move move)
        {
            if (Finished) throw new InvalidDataException("Duel already ended.");
            int viewer = inspectingSeat ?? state.ActivePlayer;
            inspectingSeat = null;
            if (move.kind == Kind.Review) { inspectingSeat = 1-viewer; return; }
            var pick = move.columns != null || move.column.HasValue || move.defenses != null
                ? NewPlacement(move, viewer) : null;
            Play(state, move, viewer, pick);
            if (pick != null && (pick.Index == 0 || pick.steps.Count != pick.Index))
                throw new InvalidDataException("No duel placement for saved column.");
        }

#endif
        static void Play(DuelState state, Move move, int viewer, DuelState.BoardPlacement pick)
        {
            state.arrival = pick;
            try { Execute(state, move, viewer); }
            finally { state.arrival = null; }
        }

        static void Execute(DuelState state, Move move, int viewer)
        {
            void Require(bool legal)
            {
                if (!legal) throw new InvalidDataException($"Illegal duel command {move.kind}.");
            }
            int active = state.ActivePlayer;
            int s = move.slot;
            switch (move.kind)
            {
                case Kind.Activate:
                    int cost = move.materials == null ? move.cost : -1;
                    int target = move.targets == null ? move.target : -1;
                    int second = move.targets == null ? move.secondTarget : -1;
                    if (state.EraCard(s).abilities[move.abilityIndex].id != move.ability ||
                        !state.TryActivate(viewer, s, move.abilityIndex, cost, target, second, move.targets, move.materials))
                        throw new InvalidDataException("Duel activation changed.");
                    break;
                // Resolution and damage return false when they stop for a player choice.
                case Kind.Resolve:
                    if (move.choosePartners) state.ResolveBoardTop();
                    else state.ResolveTop();
                    break;
                case Kind.Accept:
                    if (s < 0 && move.materials != null) state.ResolveBoardGroup(move.materials);
                    else state.ResolveTop(s, !move.setSearch, move.materials);
                    break;
                case Kind.Decline: state.ResolveTop(-1, false); break;
                case Kind.Damage: state.AdvanceDamageStep(); break;
                case Kind.Normal: Require(state.TryNormalSummon(active, s, move.materials)); break;
                case Kind.Summon: Require(state.TrySummon(active, s, move.materials)); break;
                case Kind.SummonDefense: Require(state.TrySummon(active, s, move.materials, defense:true)); break;
                case Kind.Protect: Require(state.ChooseDestructionReplacement(state.Controller(s), s, move.target)); break;
                case Kind.Position: Require(state.EraCanChangePosition(s)); state.EraChangePosition(s); break;
                case Kind.Set: Require(state.TrySet(active, s)); break;
                case Kind.Attack:
                    Require((move.materials == null || move.materials.Length == 1) &&
                        state.DeclareAttack(s, move.target, move.materials?[0] ?? -1));
                    break;
                case Kind.Phase: state.BeginPhase((Phase)move.target); break;
                case Kind.NextTurn: state.EraNextTurn(); break;
                case Kind.ClimaxOutcome:
                    state.ApplyClimaxOutcome(move.slot, move.target, move.secondTarget, move.cost, move.abilityIndex, move.ability);
                    break;
                default: throw new InvalidDataException("Unknown duel command.");
            }
        }

#if !DUEL_BRIDGE
        string Concealed(int slot)
        {
            int column = state.Column(slot);
            return Word("Hidden") + (column < 0 ? "" : " · " + (column + 1));
        }

        Character_Trainable Actor(int id) => roster.EventActor(id, Save.reflectExperience);

        Character_Trainable EventBody(int id) => roster.UnnumberedActor(id, Actor(id));

        Character_Trainable Actor(EraParticipant p) => p.physicalId > 0
            ? roster.BodyActor(p.physicalId, Actor(p.actorId), p.gender, p.status, p.card, p.providers)
            : EventBody(p.actorId);

        List<Character_Trainable> ResolveActors(EraParticipant[] ids)
        {
            var list = new List<Character_Trainable>();
            if (ids == null) return list;
            for (int i = 0; i < ids.Length; i++)
            {
                var actor = Actor(ids[i]);
                if (actor != null && !list.Contains(actor)) list.Add(actor);
            }
            return list;
        }

        void Pump()
        {
            if (pumping) return;
            roster.SyncArousal(state, Save.reflectExperience);
            pumping = true;
            try
            {
                while (!Busy && (pendingTriggers.Count > 0 || pending.Count > 0))
                {
                    if (pendingTriggers.Count > 0)
                    {
                        var trigger = pendingTriggers.Dequeue();
                        var owner = EventBody(-1 - trigger.ownerSeat);
                        var opponent = EventBody(-1 - (1 - trigger.ownerSeat));
                        var source = Actor(trigger.source);
                        var targets = ResolveActors(trigger.targets);
                        if (trigger.cardId == 59740 && trigger.trigger == "reaction")
                            roster.AddLubellionSaints(plannerDecks[trigger.ownerSeat].data, targets);
                        var females = ResolveActors(trigger.fieldFemales);
                        var males = ResolveActors(trigger.fieldMales);
                        var selfActor = source ?? owner ?? opponent ?? (targets.Count > 0 ? targets[0] : null);
                        if (selfActor == null) continue;

                        var all = new List<Character_Trainable>();
                        void AddAll(IEnumerable<Character_Trainable> items)
                        {
                            if (items == null) return;
                            foreach (var a in items) if (a != null && !all.Contains(a)) all.Add(a);
                        }
                        if (source != null) all.Add(source);
                        AddAll(targets);
                        if (owner != null && !all.Contains(owner)) all.Add(owner);
                        if (opponent != null && !all.Contains(opponent)) all.Add(opponent);
                        AddAll(females);
                        AddAll(males);

                        var scopes = new Dictionary<string, List<Character_Trainable>>
                        {
                            ["duelSource"] = source != null ? new List<Character_Trainable> { source } : new List<Character_Trainable>(),
                            ["duelTargets"] = targets,
                            ["duelOwner"] = owner != null ? new List<Character_Trainable> { owner } : new List<Character_Trainable>(),
                            ["duelOpponent"] = opponent != null ? new List<Character_Trainable> { opponent } : new List<Character_Trainable>(),
                            ["duelFieldFemales"] = females,
                            ["duelFieldMales"] = males,
                            ["duelAll"] = all
                        };
                        // MASTER is seat zero even when the opposing boss captured the card.
                        if (trigger.cardId == 59567)
                            scopes["duelMaster"] = scopes[trigger.ownerSeat == 0 ? "duelOwner" : "duelOpponent"];
                        var cardName = DuelNames.Card(trigger.cardId, trigger.cardId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        var append = new Dictionary<string, List<string>>
                        {
                            ["duelCardId"] = new List<string> { trigger.cardId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                            ["duelTrigger"] = new List<string> { trigger.trigger },
                            ["duelCounters"] = new List<string> { trigger.counters.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                            ["duelCardName"] = new List<string> { cardName }
                        };

                        if (opponent != null && !shadowHistory.Prepare(trigger.cardId, trigger.trigger, trigger.ownerSeat,
                            trigger.counters, state.Turn, append)) continue;
                        var beforeClimax = new long[all.Count];
                        for (int i = 0; i < all.Count; i++)
                            beforeClimax[i] = all[i].Body != null ? all[i].Body.ClimaxOccurrenceCount : 0;

                        void RecordClimaxOutcome(int count, int parts, int strength)
                        {
                            var outcome = new Move
                            {
                                kind = Kind.ClimaxOutcome,
                                slot = trigger.ownerSeat,
                                target = trigger.cardId,
                                secondTarget = count,
                                cost = parts,
                                abilityIndex = strength,
                                ability = trigger.trigger
                            };
                            Save.moves.Add(outcome);
                            revision++;
                            preview = null;
                            state.ApplyClimaxOutcome(outcome.slot, outcome.target, outcome.secondTarget,
                                outcome.cost, outcome.abilityIndex, outcome.ability);
                            roster.SyncArousal(state, Save.reflectExperience);
                            Log($"[ClimaxOutcome] card={trigger.cardId} trig={trigger.trigger} count={count} parts={parts} strength={strength}", true);
                        }

                        Busy = true;
                        roster.SetSeatTags(owner, trigger.ownerTags, opponent, trigger.opponentTags);
                        HashSet<int> corruptedRefs = null;
                        void MarkCorrupted(EraParticipant p, Character_Trainable resolved)
                        {
                            if (resolved == null || p.actorId <= 0 || !Ocg.OcgLibrary.IsCorruptedVariant(p.actorId)) return;
                            (corruptedRefs ??= new HashSet<int>()).Add(resolved.RefID);
                        }
                        MarkCorrupted(trigger.source, source);
                        if (trigger.targets != null)
                            for (int i = 0; i < trigger.targets.Length; i++) MarkCorrupted(trigger.targets[i], Actor(trigger.targets[i]));
                        if (trigger.fieldFemales != null)
                            for (int i = 0; i < trigger.fieldFemales.Length; i++) MarkCorrupted(trigger.fieldFemales[i], Actor(trigger.fieldFemales[i]));
                        if (trigger.fieldMales != null)
                            for (int i = 0; i < trigger.fieldMales.Length; i++) MarkCorrupted(trigger.fieldMales[i], Actor(trigger.fieldMales[i]));
                        roster.CorruptedActorRefs = corruptedRefs;
                        if (!EraDuelEvents.TryStartTrigger(selfActor, scopes, append, () => {
                            roster.SetSeatTags();
                            roster.CorruptedActorRefs = null;
                            int climaxCount = 0, climaxParts = 0, climaxStrength = 0;
                            for (int i = 0; i < all.Count; i++)
                            {
                                var body = all[i].Body;
                                if (body == null) continue;
                                long delta = body.ClimaxOccurrenceCount - beforeClimax[i];
                                if (delta > 0)
                                {
                                    climaxCount += (int)delta;
                                    if (body.LastClimaxPartCount > climaxParts) climaxParts = body.LastClimaxPartCount;
                                    int strength = Mathf.RoundToInt(body.LastClimaxIntensity);
                                    if (strength > climaxStrength) climaxStrength = strength;
                                }
                            }
                            // These interactions affect the actor only. Their outcome has no
                            // board action to offer or replay in the duel command stream.
                            if (trigger.cardId is not (59791 or 59794 or 79693 or 99693) &&
                                (climaxCount > 0 || trigger.cardId == 79621 || trigger.cardId == 79620))
                                RecordClimaxOutcome(climaxCount, climaxParts, climaxStrength);
                            Busy = false;
                            Pump();
                        }, line => Log(line), reason => Log(reason, true), roster: roster))
                        {
                            roster.SetSeatTags();
                            roster.CorruptedActorRefs = null;
                            Busy = false;
                            if (trigger.cardId == 79621)
                                RecordClimaxOutcome(1, 1, 0);
                            else if (trigger.cardId == 79620)
                                RecordClimaxOutcome(0, 0, 0);
                            Log($"[DuelTrigger skipped] card={trigger.cardId} trigger={trigger.trigger} source={source?.FirstName ?? "none"} targets={targets.Count}", true);
                        }
                        continue;
                    }

                    var request = pending.Dequeue();
                    var actor = EventBody(request.actor);
                    var target = EventBody(request.target);
                    if (actor == null || target == null) { Log(Word("Missing participant"),true); continue; }
                    Busy = true;
                    if (!EraDuelEvents.TryStart(actor, target, request.command, () => {
                        Busy = false;
                        Pump();
                    }, line => Log(line), reason => Log(reason,true), roster: roster)) { Busy = false; Log(Word("Unavailable event"), true); }
                }
            }
            finally { pumping = false; }
            Changed?.Invoke();
        }

        // Two manual seats, like Duel Lab's Player/Player mode. Only offer complete legal groups.
        public List<(string label, string tooltip, Action run)> Options()
            => BotSeat ? PracticeOptions(false) : Collect(null);

        // Only pair the human-facing rows with their own legal moves. An automatic
        // step (including a bot search or private choice) has no selectable slots.
        internal List<(string label, string tooltip, Action run)> BoardOptions(out IReadOnlyList<Move> moves)
        {
            if (BotSeat)
            {
                var rows = PracticeOptions(false);
                moves = rows.Count == 0 ? Array.Empty<Move>() : (IReadOnlyList<Move>)humanMoves;
                return rows;
            }
            var commands = new List<Move>();
            moves = commands;
            return Collect(commands);
        }

        internal List<(string label, string tooltip, Action run)> LiveBoardOptions(out IReadOnlyList<Move> offers)
        {
            LiveTiming = true;
            var rows = BoardOptions(out offers);
            BoardResponding = BoardCanPass = false;
            BoardPass = BoardAuto = -1;
            if (Busy || Finished || state.PendingChoice || offers.Count == 0 ||
                RunningCombo != null && ComboStatus != "waiting") return rows;
            int review = -1, advance = -1;
            bool ask = false, forced = false;
            Kind last = LastAction;
            for (int i = 0; i < offers.Count; i++)
            {
                var move = offers[i];
                if (PhaseReturned && ResumePhase(move))
                {
                    BoardAuto = i;
                    return rows;
                }
                if (move.kind == Kind.Review) review = i;
                if (move.kind is Kind.Resolve or Kind.Damage) advance = i;
                if (move.kind != Kind.Activate) continue;
                forced |= state.EraCard(move.slot).abilities[move.abilityIndex].mandatory;
                ask |= AskFor(Viewer, move.slot, move.abilityIndex, last, ReviewingPhase);
            }
            bool active = Viewer == state.ActivePlayer;
            bool passed = revision > 0 && Save.moves[revision-1].kind == Kind.Review;
            if (!BotSeat && active && review >= 0 && !passed &&
                (offers.Count == 1 || last != Kind.Invalid && OtherSeatCanRespond(Viewer) && CanInterrupt(1-Viewer, false)))
            {
                BoardAuto = review;
                return rows;
            }
            BoardPass = active ? advance : review;
            BoardCanPass = !forced;
            bool extensionPassed = active && DoublePass && state.ChainCount > 0 &&
                state.BoardLink(state.ChainCount-1).player != Viewer;
            BoardResponding = forced || ask && !extensionPassed && passedEvent != revision &&
                (!active || advance >= 0 || last != Kind.Invalid && last != Kind.Protect);
            if (!BoardResponding)
                BoardAuto = BoardPass >= 0 ? BoardPass : BoardContinuation(offers);
            return rows;
        }

        internal bool VisibleBoardMove(Move move)
        {
            if (move.kind != Kind.Activate) return !BoardResponding;
            var card = state.EraCard(move.slot);
            var effect = card.abilities[move.abilityIndex];
            if (effect.mandatory) return true;
            if (BoardResponding) return effect.timing != Timing.Main && !effect.inherent &&
                (!ReviewingPhase || !PreviousEvent(move.slot, move.abilityIndex));
            if (BoardAuto >= 0) return false;
            return !PreviousEvent(move.slot, move.abilityIndex);
        }

        // Only the live board advances these commands. Replays, planners and the
        // practice worker still consume the original, individually validated moves.
        internal int BoardContinuation(IReadOnlyList<Move> offers)
        {
            if (Busy || Finished || state.PendingChoice || offers.Count == 0) return -1;
            int pass = -1, advance = -1;
            for (int i = 0; i < offers.Count; i++)
            {
                switch (offers[i].kind)
                {
                    case Kind.Review: pass = i; break;
                    case Kind.Resolve:
                    case Kind.Damage: advance = i; break;
                    default: return -1;
                }
            }
            if (pass >= 0 && (advance < 0 || !BotSeat && OtherSeatCanRespond(state.ActivePlayer)))
                return pass;
            return advance;
        }

        List<(string label, string tooltip, Action run)> Collect(List<Move> commands, bool validating = false)
        {
            var rows = new List<(string,string,Action)>();
            if (Busy || Finished) return rows;
            int version = revision;
            int active = state.ActivePlayer;
            int viewer = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? active;
            bool Visible(int slot) => state.VisibleId(viewer,slot)!=0 ||
                state.PendingChoice && state.ChoiceId(viewer,slot)!=0 ||
                state.Zone(slot)==CardZone.Deck && state.Controller(slot)==viewer && !state.PendingChoice;
            string Name(int slot)
            {
                if (slot < 0) return "";
                return Visible(slot) ? Display(slot) + " #" + (slot + 1) : Concealed(slot);
            }
            string Group(int[] group) => group == null || group.Length == 0 ? "" :
                " ← " + string.Join(" + ", Array.ConvertAll(group, Name));
            void Offer(string label, Move move, bool hidden = false)
            {
                int slot = hidden ? -1 : move.slot;
                move.boardRevision = version;
                commands?.Add(move);
                if (validating) return;
                string description = slot < 0 || !Visible(slot) ? null : DuelNames.Description(state.EraCard(slot));
                rows.Add((label, string.IsNullOrEmpty(description) ? label : description, () => {
                    if (Busy || revision != version || Finished) return;
                    Commit(move);
                }));
            }

            bool OfferGroups()
            {
                bool found = false;
                foreach (var group in state.BoardGroups())
                {
                    Offer(Word("Accept") + Group(group), new Move(Kind.Accept, materials:group));
                    found = true;
                }
                return found;
            }

            if (state.PendingChoice)
            {
                rows.Add((Prompt(),Prompt(),null));
                commands?.Add(default);
                int p = state.ChoosingPlayer;
                var slots = new List<int>();
                state.CollectChoices(p, slots);
                if (!state.PendingOpening && OfferGroups())
                {
                    if (state.MaySkip) Offer(Word("Decline"), new Move(Kind.Decline));
                    return rows;
                }
                if (!state.PendingOpening && state.PendingHallowed)
                {
                    foreach (int slot in slots)
                        foreach (var group in state.HallowedGroups(slot))
                            Offer(Name(slot) + Group(group), new Move(Kind.Accept, slot, materials:group));
                }
                else if (state.EraFusionChoice || !state.PendingOpening && state.PendingAction is StrikerAction { kind: StrikerKind.Link })
                {
                    var groups = new List<SummonOffer>();
                    state.CollectSummons(p, groups);
                    foreach (var g in groups)
                        if (slots.Contains(g.slot)) Offer(Name(g.slot) + Group(g.materials),
                            new Move(Kind.Accept, g));
                }
                else if (!state.PendingOpening && state.PendingSearchChoice)
                {
                    foreach (int s in slots)
                    {
                        Offer(Word("Add to hand") + " · " + Name(s), new Move(Kind.Accept, s));
                        Offer(Word("Set") + " · " + Name(s), new Move(Kind.Accept, s) { setSearch = true });
                    }
                }
                else foreach (int s in slots)
                    if (state.ChoiceId(p,s)==0 && state.Zone(s)==CardZone.Deck)
                        Offer(Word("Top of deck"), new Move(Kind.Accept, s), hidden:true);
                    else Offer(Name(s), new Move(Kind.Accept, s));
                if (state.MaySkip)
                {
                    if (slots.Count == 0) Offer(Word("Accept"), new Move(Kind.Accept));
                    Offer(Word("Decline"), new Move(Kind.Decline));
                }
                return rows;
            }

            int required = -1;
            var offers = new List<Activation>();
            for (int seat = 0; seat < 2; seat++)
            {
                int p = seat==0 ? active : 1-active;
                state.CollectActivations(p, offers);
                foreach (var a in offers)
                {
                    var ability = state.EraCard(a.source).abilities[a.abilityIndex];
                    if (ability.mandatory && required<0) { required=p; rows.Clear(); commands?.Clear(); }
                    if (required>=0 && (!ability.mandatory || required!=p) || p!=viewer) continue;
                    Offer($"P{p+1} · {Name(a.source)} · {Ability(a.source,a.abilityIndex)}" +
                        (a.costs != null ? Group(a.costs) : a.cost < 0 ? "" : " − " + Name(a.cost)) +
                        (a.targets != null ? " → " + string.Join(" + ", Array.ConvertAll(a.targets, Name)) :
                         a.target < 0 ? "" : " → " + Name(a.target)) +
                        (a.secondTarget < 0 ? "" : " + " + Name(a.secondTarget)),
                        new Move(a, ability.id) { boardCardId = state.EraCard(a.source).id });
                }
            }
            if (required!=viewer)
                Offer($"P{2-viewer} · {Word("Review responses")}", new Move(Kind.Review));
            if (required>=0 || viewer!=active) return rows;
            if (state.ChainCount > 0)
            {
                Offer(Word("Resolve") + " · " + Prompt(), new Move(Kind.Resolve) {
                    choosePartners = state.BoardZeroReady });
                return rows;
            }
            if (state.EraBattle)
            {
                Offer(Word("Continue battle") + " · " + Word("Damage " + state.CurrentDamageStep), new Move(Kind.Damage));
                return rows;
            }
            var summons = new List<SummonOffer>();
            state.CollectSummons(active, summons);
            foreach (var g in summons)
            {
                Offer(Word("Summon") + " " + Name(g.slot) + Group(g.materials),
                    new Move(g.normal ? Kind.Normal : Kind.Summon, g));
                if (!g.normal && state.EraCard(g.slot).linkRating==0)
                    Offer(Word("Summon DEF") + " " + Name(g.slot) + Group(g.materials),
                        new Move(Kind.SummonDefense, g));
            }
            for (int i = 0; i < state.Count; i++)
            {
                int s = i;
                if (state.Controller(s) != active) continue;
                if (state.EraCanChangePosition(s))
                    Offer(Word("Change position") + " · " + Name(s), new Move(Kind.Position, s));
                if (state.Zone(s) == CardZone.Hand && state.CurrentPhase == Phase.Main &&
                    state.EraCard(s).type.EndsWith(" Card", StringComparison.Ordinal) && state.Fork().TrySet(active,s))
                    Offer(Word("Set") + " " + Name(s), new Move(Kind.Set, s));
                if (state.CurrentPhase != Phase.Battle || state.Zone(s) != CardZone.Monster) continue;
                var payments = state.AttackPayments(s);
                for (int j = -1; j < state.Count; j++)
                {
                    int t = j;
                    if (t >= 0 && (state.Zone(t) != CardZone.Monster || state.Controller(t) == active)) continue;
                    for (int k = 0; k < (payments?.Count ?? 1); k++)
                    {
                        int payment = payments?[k] ?? -1;
                        if (!state.Fork().DeclareAttack(s, t, payment)) continue;
                        Offer(Name(s) + (payment < 0 ? "" : " − " + Name(payment)) +
                            " → " + (t < 0 ? Word("Direct attack") : Name(t)),
                            new Move(Kind.Attack, s, t, payment < 0 ? null : new[] { payment }));
                    }
                }
            }
            void PhaseOption(Phase phase) => Offer(Word("Proceed") + " · " + Word(phase == Phase.Main && state.CurrentPhase == Phase.Battle ? "Main 2" : phase.ToString()), new Move(Kind.Phase, target:(int)phase));
            switch (state.CurrentPhase)
            {
                case Phase.Draw: PhaseOption(Phase.Standby); break;
                case Phase.Standby: PhaseOption(Phase.Main); break;
                case Phase.Main:
                    if (state.Turn > 1 && !state.EraSecondMain) PhaseOption(Phase.Battle);
                    PhaseOption(Phase.End); break;
                case Phase.Battle:
                    if (!state.MachineMustAttack()) { PhaseOption(Phase.Main); PhaseOption(Phase.End); }
                    break;
                case Phase.End: Offer(Word("Next turn"), new Move(Kind.NextTurn)); break;
            }
            return rows;
        }

        int ResolveOrRegisterDuelistCard(int seat, int fallbackCardId)
        {
            var actor = roster.ResolveDuelist(seat);
            if (actor == null) return 0;
            if (roster.TryGetDuelistCard(actor.RefID, out int existing)) return existing;
            if (fallbackCardId > 0) roster.RegisterDuelistCard(actor.RefID, fallbackCardId);
            return fallbackCardId;
        }

        int ComputeSpiritSellerDraw(int actorId)
        {
            var target = Actor(actorId);
            var user = roster.ResolveDuelist(0);
            if (target == null || user == null || target == user) return 1;
            int permissions = 0;
            var defs = scr_System_Serializer.current?.MasterList?.PermissionDefinitions?.list;
            if (defs != null)
            {
                foreach (var def in defs)
                {
                    if (def == null || string.IsNullOrEmpty(def.ID)) continue;
                    var pq = PermissionService.Query(target, user, def.ID);
                    if (string.IsNullOrEmpty(pq.Error) && pq.Sources != PermissionEffectiveSource.None) permissions++;
                }
            }
            int obedience = 0;
            var rel = target.Relationships?.PeekRelationshipWith(user);
            if (rel != null)
            {
                obedience = (int)(rel.Trust / 50f) + (int)(rel.Fear / 50f);
                var attitude = target.GetCurrentAttitude();
                if (attitude != null)
                    obedience += Math.Max(0, attitude.GetObedienceMod(rel));
            }
            return Math.Max(0, (permissions + Math.Max(0, obedience)) / 3);
        }
#endif
    }
}
