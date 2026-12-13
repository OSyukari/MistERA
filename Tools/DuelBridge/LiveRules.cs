using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // Consumed immediately by the live turn controller. Deck-out does not
        // alter life points or the semantics of effect draws in the planner.
        internal bool LiveDeckOut { get; private set; }
        internal void LiveDraw()
        {
            if (CurrentPhase != Phase.Draw || Finished || ChainCount != 0)
                throw new InvalidOperationException("Expected the start of Draw Phase.");
            LiveDeckOut = !Draw(ActivePlayer, 1);
        }

        internal bool LiveSpecial(int slot) => Zone(slot) == CardZone.Monster && cards[slot].special &&
            cards[slot].up && cards[slot].entered == Turn;

        // Effect resolution already applied the summon, costs, watches and
        // movement events. Only its provisional placement remains to commit.
        // A revived Link is a main-zone summon, even though it has a recipe.
        internal bool ArrivalZone(int slot, int column)
        {
            var c = cards[slot];
            return (uint)column < 7 && LiveSpecial(slot) &&
                Placement(c.player, c.procedure, c.card.linkRating > 0, [slot], column) == column;
        }

        internal bool ArrivalPosition(int slot, bool defense, int column = -1)
        {
            if (!LiveSpecial(slot)) return false;
            var c = cards[slot];
            if (defense && c.card.linkRating > 0) return false;
            if (column != -1)
            {
                if (!ArrivalZone(slot,column)) return false;
                c.position = column;
            }
            c.defending = defense;
            cards[slot] = c;
            return true;
        }

        internal IEnumerable<int> LivePlacements(int player, int slot, CardZone zone, int[] leaving = null)
        {
            if (zone == CardZone.BackRow)
            {
                for (int col = 0; col < 5; col++)
                    if (ColumnFree(player, col)) yield return col;
                yield break;
            }
            bool extra = Zone(slot) == CardZone.ExtraDeck, link = cards[slot].card.linkRating > 0;
            int first = Placement(player, extra, link, leaving);
            if (first < 0) yield break;
            // Keep the planner's default placement first so the bot can replay its line.
            yield return first;
            for (int col = 0; col < 7; col++)
                if (first != col && Placement(player, extra, link, leaving, col) >= 0) yield return col;
        }

        // The engine picked a default free slot. The caller may instead choose
        // another legal one as part of this same activation or normal summon.
        internal bool LivePlace(int slot, int column)
        {
            if (column == -1) return true;
            var c = cards[slot];
            if (c.zone == CardZone.BackRow && (uint)column < 5 && ColumnFree(c.player, column, slot))
                columns[slot] = column;
            else if (c.zone == CardZone.Monster && (uint)column < 5 &&
                Placement(c.player, false, false, [slot], column) == column)
            {
                c.position = column;
                cards[slot] = c;
            }
            else return false;
            return true;
        }

        // Debug positions are edits to a settled checkpoint, never activations
        // or summon events. Keep the normal movement cleanup for equipped cards,
        // stale references, modifiers and attached materials.
        internal bool DebugReady => ChainCount == 0 && !attackLive && !Finished;
        internal bool FreeDebugSlot(int slot, CardZone zone, int pos) =>
            zone == CardZone.Monster
                ? Placement(Controller(slot), cards[slot].card.recipe != null, false, [slot], pos) == pos
                : ColumnFree(Controller(slot), pos, slot);

        internal bool DebugPlace(int slot, CardZone zone, int pos, bool defense, bool set, bool top, int host)
        {
            if (!DebugReady || !Has(slot) || (Field(zone) && !FreeDebugSlot(slot, zone, pos))) return false;
            if (Zone(slot) != zone)
            {
                if (zone == CardZone.Banished)
                    modifiers.RemoveAll(m => m.slot == slot && m.action.change == Change.PreventBanish);
                if (!Move(slot, zone, MoveReason.Move, parent:zone == CardZone.Attached ? host : -1,
                        position:zone == CardZone.Monster ? pos : -1)) return false;
            }
            var c = cards[slot];
            if (zone == CardZone.Deck)
            {
                deck.Remove(slot);
                if (top) deck.Insert(0, slot);
                else deck.Add(slot);
            }
            if (zone == CardZone.Monster)
            {
                c.position = pos;
                c.defending = defense;
                c.changed = c.entered = 0;
                c.special = c.proper = c.card.recipe != null;
            }
            if (zone == CardZone.BackRow)
            {
                columns[slot] = pos;
                equipment.RemoveAll(e => e.equip == slot);
                if (host >= 0) equipment.Add((slot, host));
            }
            if (zone == CardZone.Attached) c.parent = host;
            c.up = Public(zone) && !set;
            c.setTurn = 0;
            c.revealed = 0;
            cards[slot] = c;
            returning.RemoveAll(r => r.slot == slot);
            attackers.RemoveAll(a => a.slot == slot);
            events.Clear();
            return true;
        }

        internal bool DebugUsed(int slot, string id, bool toggle)
        {
            var c = cards[slot];
            bool Flip<T>(HashSet<T> flags, T key)
            {
                bool used = flags.Contains(key);
                if (toggle)
                {
                    if (used) flags.Remove(key);
                    else flags.Add(key);
                }
                return used;
            }
            if (id == "procedure") return Flip(procedureUsed, (c.player, c.card.id));
            if (id == "special") return Flip(specialUsed, (c.player, c.card.id));
            var ability = c.card.abilities.First(a => a.id == id);
            return Flip(used, Key(slot, c.player, ability));
        }
    }
}

internal sealed partial class Program
{
    private static void StartDraw(DuelState s) => s.LiveDraw();
    private static string CompleteAttack(DuelState s, int source, int target) => s.LiveDamage(source, target);

    private static IEnumerable<int> LiveArrivals(DuelState before, DuelState after)
    {
        for (int i = 0; i < after.Count; i++)
            if (after.LiveSpecial(i) && before.Revision(i) != after.Revision(i)) yield return i;
    }

    private static List<LiveMove> LivePositions(DuelState s, int slot, bool fixedZone = false, bool legacy = false)
    {
        if (!s.LiveSpecial(slot)) return [];
        string name = s.BoardName(s.VisibleId(s.Controller(slot), slot));
        bool link = s.ScenarioCard(slot).linkRating > 0;
        var positions = new List<LiveMove>();
        void Offer(int column)
        {
            string label = legacy ? name : $"{name} · Monster {column+1}";
            string zone = legacy ? null : "Monster";
            if (!link) positions.Add(new("position", label + " · Defense", slot, zone:zone, position:column,
                apply:t => t.ArrivalPosition(slot,true,column), stance:"Defense"));
            positions.Add(new("position", label + " · Attack", slot, zone:zone, position:column,
                apply:t => t.ArrivalPosition(slot,false,column), stance:"Attack"));
        }
        // The bot and Idle retain the original engine destination first.
        int first = s.MonsterPosition(slot);
        Offer(legacy ? -1 : first);
        if (!legacy && !fixedZone)
            for (int i = 0; i < 7; i++)
                if (i != first && s.ArrivalZone(slot,i)) Offer(i);
        return positions;
    }

    private static List<LiveMove> Legal(DuelState s, int player, bool full)
    {
        if ((uint)player > 1 || s.Finished) return [];
        if (s.PendingChoice) return player == s.ChoosingPlayer ? LiveChoices(s, player) : [];

        var moves = new List<LiveMove>();
        string Name(int slot) => s.BoardName(s.VisibleId(player, slot));
        string Identify(int slot) => $"{Name(slot)} ({s.Zone(slot)} #{slot})";
        var offers = new List<Activation>();
        s.CollectActivations(player, offers);
        foreach (var a in offers)
        {
            int source = a.source;
            var ability = s.ReactionAbility(a);
            var play = new ComboPlay { kind = PlayKind.Activate, source = source,
                cardId = s.VisibleId(player, source), activation = a };
            string label = (ability.inherent ? "Special summon " : "Activate ") + Name(source) + " · " + ability.id;
            if (a.cost >= 0) label += " · Pay " + Identify(a.cost);
            if (a.target >= 0) label += " → " + Identify(a.target);
            if (a.secondTarget >= 0) label += " + " + Identify(a.secondTarget);
            CardZone zone = ability.inherent ? CardZone.Monster :
                ability.play && s.Zone(source) == CardZone.Hand ? CardZone.BackRow : CardZone.None;
            IEnumerable<int> positions = zone == CardZone.None ? [-1] : s.LivePlacements(player, source, zone);
            foreach (int pos in positions)
            {
                string title = label + (pos < 0 ? "" : $" · {zone} {pos + 1}");
                // Responses need the actual responding player, not ActivePlayer.
                moves.Add(new("activate", title, source, a.target, pos < 0 ? null : zone.ToString(), pos, play,
                    apply: t => t.TryActivate(player, source, a.abilityIndex, a.cost, a.target, a.secondTarget)
                        && t.LivePlace(source, pos)));
            }
        }
        if (!full || player != s.ActivePlayer || s.ChainCount != 0) return moves;
        if (s.CurrentPhase == Phase.Main)
        {
            var summons = new List<SummonOffer>();
            s.CollectSummons(player, summons);
            foreach (var offer in summons)
            {
                int source = offer.slot;
                var play = new ComboPlay { kind = offer.normal ? PlayKind.Normal : PlayKind.Summon,
                    source = source, cardId = s.VisibleId(player, source), materials = offer.materials };
                string title = (offer.normal ? "Normal summon " : "Special summon ") + Name(source);
                if (offer.materials.Length > 0)
                    title += " · " + (offer.normal ? "Tribute " : "Use ") + string.Join(" + ", offer.materials.Select(Identify));
                bool canDefend = !offer.normal && s.ScenarioCard(source).linkRating == 0;
                foreach (int pos in s.LivePlacements(player, source, CardZone.Monster, offer.materials))
                {
                    string label = title + $" · Monster {pos + 1}";
                    if (offer.normal)
                        moves.Add(new("normal", label, source, zone:"Monster", position:pos, play:play,
                            apply: t => t.TryNormalSummon(player, source, offer.materials) && t.LivePlace(source, pos), stance:"Attack"));
                    else
                    {
                        moves.Add(new("summon", label + (canDefend ? " · Defense" : " · Attack"), source,
                            zone:"Monster", position:pos, play:play, apply:t => t.TrySummon(player, source, offer.materials, pos),
                            stance:canDefend ? "Defense" : "Attack"));
                        if (canDefend)
                            moves.Add(new("summon", label + " · Attack", source, zone:"Monster", position:pos, play:play,
                                apply:t => t.TrySummon(player, source, offer.materials, pos) && t.ArrivalPosition(source, false), stance:"Attack"));
                    }
                }
            }
            for (int i = 0; i < s.Count; i++)
            {
                int slot = i;
                if (s.Controller(slot) != player) continue;
                if (s.Zone(slot) == CardZone.Hand && s.ScenarioCard(slot).type is "Spell Card" or "Trap Card")
                {
                    var play = new ComboPlay { kind = PlayKind.Set, source = slot, cardId = s.VisibleId(player, slot) };
                    foreach (int pos in s.LivePlacements(player, slot, CardZone.BackRow))
                        moves.Add(new("set", $"Set {Name(slot)} · Back row {pos + 1}", slot, zone:"BackRow",
                            position:pos, play:play, apply:t => t.TrySet(player, slot) && t.PlaceColumn(slot, pos)));
                }
                if (s.Zone(slot) != CardZone.Monster) continue;
                bool defense = !s.InDefense(slot);
                if (s.Fork().ChangeStance(slot, defense))
                    moves.Add(new("stance", Name(slot) + (defense ? " · Defense" : " · Attack"),
                        slot, apply:t => t.ChangeStance(slot, defense), stance:defense ? "Defense" : "Attack"));
            }
        }
        if (s.CurrentPhase == Phase.Battle)
        {
            var targets = Enumerable.Range(0, s.Count).Where(i => s.Controller(i) != player &&
                s.Zone(i) == CardZone.Monster).DefaultIfEmpty(-1).ToArray();
            for (int i = 0; i < s.Count; i++)
            {
                int source = i;
                if (s.Controller(source) != player || s.Zone(source) != CardZone.Monster || s.InDefense(source)) continue;
                foreach (int target in targets)
                    if (s.Fork().StartAttack(source, target, out _))
                        moves.Add(new("attack", Name(source) + (target < 0 ? " attacks directly" : " attacks " + Identify(target)),
                            source, target, apply: t => t.StartAttack(source, target, out _)));
            }
        }
        return moves;
    }

    private static List<LiveMove> LiveChoices(DuelState s, int player)
    {
        var choices = new List<LiveMove>();
        int source = s.BoardChainSource;
        var picks = new List<int>();
        s.CollectChoices(player, picks);
        string Identify(int i) => $"{s.BoardName(s.ChoiceId(player, i))} ({s.Zone(i)} #{i})";
        void Offer(string text, Decision pick, string zone = null)
        {
            int selected = pick.slot >= 0 ? pick.slot : pick.group?.FirstOrDefault() ?? source;
            choices.Add(new("choice", text, selected, source, zone, pick:pick,
                apply:t => t.ResolveTop(pick.slot, pick.accept, pick.group) || t.PendingChoice));
        }
        if (s.PendingAction is FusionAction)
        {
            var groups = new List<SummonOffer>();
            s.CollectSummons(player, groups);
            foreach (var summon in groups)
            {
                string materials = string.Join(" + ", summon.materials.Select(i =>
                    $"{s.BoardName(s.VisibleId(player, i))} ({s.Zone(i)} #{i})"));
                Offer($"Fusion summon {Identify(summon.slot)} · Use {materials}",
                    new Decision(summon.slot, group:summon.materials, selectedId:s.ChoiceId(player, summon.slot)), "Monster");
            }
        }
        else if (s.PendingAction is SilenceGroupAction)
        {
            var group = new List<int>();
            int capacity = s.SilenceCapacity;
            void Add(int start)
            {
                for (int i = start; i < picks.Count; i++)
                {
                    group.Add(picks[i]);
                    Offer("Negate " + string.Join(" + ", group.Select(Identify)), new Decision(-1, group:group.ToArray()));
                    if (group.Count < capacity) Add(i + 1);
                    group.RemoveAt(group.Count - 1);
                }
            }
            Add(0);
        }
        else
        {
            string zone = s.PendingAction switch {
                ZoneAction move => move.to.ToString(), ExchangeAction => "Deck", LinkWithTargetAction => "Monster", _ => null
            };
            foreach (int pick in picks)
                Offer("Choose " + Identify(pick) + (zone == null ? "" : " → " + zone),
                    new Decision(pick, selectedId:s.ChoiceId(player, pick)), zone);
            if (s.MaySkip && picks.Count == 0) Offer("Accept", new Decision(-1));
        }
        if (s.MaySkip) Offer("Decline", new Decision(-1, false));
        return choices;
    }

    private static List<LiveMove> DebugMoves(DuelState s, int slot)
    {
        var moves = new List<LiveMove>();
        if (!s.DebugReady || (uint)slot >= s.Count || s.Zone(slot) == CardZone.None) return moves;
        var card = s.ScenarioCard(slot);
        void Move(string text, CardZone zone, int pos = -1, bool defense = false,
            bool set = false, bool top = false, int host = -1)
        {
            moves.Add(new("debug", text, slot, host, zone.ToString(), pos,
                apply:t => t.DebugPlace(slot, zone, pos, defense, set, top, host)));
        }
        void Toggle(string id)
        {
            string verb = s.DebugUsed(slot, id, false) ? "Reset " : "Mark used · ";
            moves.Add(new("debug", verb + id, slot, apply:t => {
                if (!t.DebugReady) return false;
                t.DebugUsed(slot, id, true);
                return true;
            }));
        }
        if (card.type == "Token")
            moves.Add(new("debug", "Remove token", slot, apply:t => t.Move(slot, CardZone.Graveyard, MoveReason.Move)));
        else
        {
            if (card.recipe == null)
            {
                if (s.Zone(slot) != CardZone.Hand) Move("To hand", CardZone.Hand);
                Move("Top of deck", CardZone.Deck, top:true);
                Move("Bottom of deck", CardZone.Deck);
            }
            else if (s.Zone(slot) != CardZone.ExtraDeck) Move("To Extra Deck", CardZone.ExtraDeck);
            if (s.Zone(slot) != CardZone.Graveyard) Move("To graveyard", CardZone.Graveyard);
            if (s.Zone(slot) != CardZone.Banished) Move("Banish", CardZone.Banished);
            if (card.onceProcedure) Toggle("procedure");
            if (card.onceSpecial) Toggle("special");
            foreach (var ability in card.abilities.Where(a => a.limit is Limit.NameTurn or Limit.CopyTurn))
                Toggle(ability.id);
        }
        if (card.type.Contains("Monster") || card.type == "Token")
        {
            for (int pos = 0; pos < 7; pos++)
            {
                if (!s.FreeDebugSlot(slot, CardZone.Monster, pos)) continue;
                Move($"Monster {pos + 1} · Attack", CardZone.Monster, pos);
                if (card.linkRating == 0) Move($"Monster {pos + 1} · Defense", CardZone.Monster, pos, defense:true);
            }
            if (card.type != "Token")
                for (int host = 0; host < s.Count; host++)
                {
                    if (host == slot || s.Controller(slot) != s.Controller(host) || s.Zone(host) != CardZone.Monster) continue;
                    string name = s.ScenarioCard(host).name + " #" + host;
                    if (s.ScenarioCard(host).recipe?.kind == MaterialKind.Xyz && s.AttachedTo(slot) != host)
                        Move("Attach to " + name, CardZone.Attached, host:host);
                    if (card.equipment != null)
                        for (int pos = 0; pos < 5; pos++)
                            if (s.FreeDebugSlot(slot, CardZone.BackRow, pos))
                                Move($"Equip to {name} · Back row {pos + 1}", CardZone.BackRow, pos, host:host);
                }
        }
        else
        {
            for (int pos = 0; pos < 5; pos++)
            {
                if (!s.FreeDebugSlot(slot, CardZone.BackRow, pos)) continue;
                Move($"Back row {pos + 1} · Set", CardZone.BackRow, pos, set:true);
                Move($"Back row {pos + 1} · Face up", CardZone.BackRow, pos);
            }
        }
        return moves;
    }
}
