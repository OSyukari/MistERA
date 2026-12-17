using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    [Flags]
    public enum PieceRole
    {
        None = 0, Search = 1, Summon = 2, Send = 4, Recover = 8, Draw = 16,
        Remove = 32, Negate = 64, Silence = 128, TemporaryRemoval = 256,
        Equip = 512, Protection = 1024, Damage = 2048, Battle = 4096,
        DrawOnEvent = 8192, Restriction = 16384, SendAsCost = 32768
    }

    // One catalog describes one deck. Build outside the simulation loop and reuse across positions.
    public sealed partial class DeckAnalysis
    {
        public sealed class Piece
        {
            public readonly Card card;
            public readonly List<Ability> abilities = new List<Ability>();
            public readonly List<int> materialFor = new List<int>();
            public PieceRole roles { get; internal set; }
            public PieceRole missingTargets { get; internal set; }
            internal Piece(Card card) { this.card = card; }
        }

        public sealed class Ability
        {
            public readonly Card source;
            public readonly int index;
            public DuelAbility definition => source.abilities[index];
            public readonly List<Feed> feeds = new List<Feed>();
            public PieceRole roles { get; internal set; }
            public PieceRole missingTargets { get; internal set; }
            // Number of activations including this one. A lower bound, not a legal play.
            public int removalDistance { get; internal set; } = -1;
            internal Ability(Card source, int index) { this.source = source; this.index = index; }
        }

        public sealed class Feed
        {
            public readonly Ability next;
            public readonly CardZone from, to;
            public readonly int step; // -1 denotes payment.
            internal Feed(Ability next, CardZone from, CardZone to, int step)
            {
                this.next = next;
                this.from = from;
                this.to = to;
                this.step = step;
            }
        }

        private readonly Dictionary<int, Piece> pieces = new Dictionary<int, Piece>();
        private readonly CardsDB catalog;
        public IEnumerable<Piece> Pieces => pieces.Values;
        public Piece this[int cardId] => pieces[cardId];
        public int Count => pieces.Count;

        public DeckAnalysis(CardsDB db)
        {
            catalog = db ?? throw new ArgumentNullException(nameof(db));
            foreach (var card in db.data)
            {
                if (card.copies <= 0) continue;
                var piece = new Piece(card);
                pieces.Add(card.id, piece);
                for (int i = 0; i < card.abilities.Count; i++) piece.abilities.Add(new Ability(card, i));
                if (card.passive?.summonDrain > 0) piece.roles |= PieceRole.Damage;
                if (card.passive?.attackGain > 0 || card.passive?.attackTax > 0 ||
                    card.equipment?.piercing == true || card.equipment != null && card.equipment.opponentAttack != 0)
                    piece.roles |= PieceRole.Battle;
                if (card.equipment?.protectTarget == true) piece.roles |= PieceRole.Protection;
            }
            foreach (var piece in Pieces)
            {
                if (piece.card.recipe != null)
                    foreach (int id in piece.card.recipe.CandidateIds)
                        if (pieces.TryGetValue(id, out var material) && (id != piece.card.id || material.card.copies > 1))
                            material.materialFor.Add(piece.card.id);
                foreach (var node in piece.abilities)
                {
                    var a = node.definition;
                    if (a.cost != null)
                    {
                        if (a.payTo == CardZone.Graveyard &&
                            (a.cost.Includes(CardZone.Deck) || a.cost.Includes(CardZone.ExtraDeck)))
                            node.roles |= PieceRole.SendAsCost;
                        Connect(node, a.cost, a.payTo, a.payAs, -1);
                    }
                    for (int i = 0; i < a.steps.Count; i++) Inspect(node, a.steps[i], i);
                    piece.roles |= node.roles;
                    piece.missingTargets |= node.missingTargets;
                    if ((node.roles & (PieceRole.Remove | PieceRole.TemporaryRemoval)) != 0)
                        node.removalDistance = 1;
                }
            }

            // Propagate backwards through cycles until no shortest path changes.
            bool changed;
            do
            {
                changed = false;
                foreach (var piece in Pieces)
                    foreach (var node in piece.abilities)
                        foreach (var edge in node.feeds)
                        {
                            int d = edge.next.removalDistance;
                            if (d < 0 || node.removalDistance > 0 && node.removalDistance <= d + 1) continue;
                            node.removalDistance = d + 1;
                            changed = true;
                        }
            } while (changed);
        }

        private static bool Field(CardZone z) => z == CardZone.Monster || z == CardZone.BackRow;
        private static bool EnemyField(CardQuery q) => q != null && q.side != Side.Mine &&
            (q.Includes(CardZone.Monster) || q.Includes(CardZone.BackRow));

        private static CardQuery Input(DuelAbility a, CardAction action)
        {
            switch (action.use)
            {
                case Use.Target: return a.target;
                case Use.SecondTarget: return a.secondTarget;
                case Use.Choose: return action.choice;
                default: return null;
            }
        }

        private bool HasCandidate(Ability node, CardQuery query, CardZone from)
        {
            foreach (int id in query.CandidateIds)
            {
                if (!pieces.TryGetValue(id, out var candidate)) continue;
                if (from == CardZone.Deck && candidate.card.recipe != null ||
                    from == CardZone.ExtraDeck && candidate.card.recipe == null) continue;
                if (id == node.source.id && candidate.card.copies < 2 &&
                    (query.excludeSelf || node.definition.from != from)) continue;
                return true;
            }
            return false;
        }

        private void Inspect(Ability node, DuelAction step, int index)
        {
            var a = node.definition;
            if (step is ZoneAction move)
            {
                var q = Input(a, move);
                if (move.reason == MoveReason.Summon) node.roles |= PieceRole.Summon;
                if (EnemyField(q) && !Field(move.to)) node.roles |= PieceRole.Remove;
                if (q != null && q.side != Side.Opponent)
                {
                    if (q.Includes(CardZone.Deck) && move.to == CardZone.Hand)
                    {
                        if (HasCandidate(node, q, CardZone.Deck)) node.roles |= PieceRole.Search;
                        else node.missingTargets |= PieceRole.Search;
                    }
                    if ((q.Includes(CardZone.Graveyard) || q.Includes(CardZone.Banished)) &&
                        (move.to == CardZone.Hand || move.to == CardZone.Monster)) node.roles |= PieceRole.Recover;
                    if ((q.Includes(CardZone.Deck) || q.Includes(CardZone.ExtraDeck)) && move.to == CardZone.Graveyard)
                        node.roles |= PieceRole.Send;
                    Connect(node, q, move.to, move.reason, index);
                }
                else if (move.use == Use.Source && a.from != move.to)
                    ConnectCopy(node, pieces[node.source.id], a.from, move.to, move.reason, index);
            }
            else if (step is NegateAction) node.roles |= PieceRole.Negate;
            else if (step is SilenceGroupAction || step is ColumnAction ||
                step is ModifyAction { change: Change.Silence } mute && EnemyField(Input(a, mute)))
                node.roles |= PieceRole.Silence;
            else if (step is TemporaryAction temp && (EnemyField(Input(a, temp)) || temp.pair && EnemyField(a.secondTarget)))
                node.roles |= PieceRole.TemporaryRemoval;
            else if (step is EquipAction) node.roles |= PieceRole.Equip;
            else if (step is DrawAction || step is ExchangeAction) node.roles |= PieceRole.Draw;
            else if (step is WatchAction) node.roles |= PieceRole.DrawOnEvent;
            else if (step is FusionAction) node.roles |= PieceRole.Summon;
            else if (step is TributeTokenAction || step is LinkWithTargetAction)
                node.roles |= PieceRole.Summon | PieceRole.Remove;
            else if (step is TokenAction) node.roles |= PieceRole.Summon;
            else if (step is LifeAction { opponent: true, amount: < 0 }) node.roles |= PieceRole.Damage;
            else if (step is RuleAction rule)
            {
                if (rule.kind == RuleKind.SendOthers) node.roles |= PieceRole.Remove;
                if (rule.kind == RuleKind.Restrict) node.roles |= PieceRole.Restriction;
                if (rule.kind == RuleKind.StopAttack || rule.kind == RuleKind.BattleLoss ||
                    rule.kind == RuleKind.PairBoost) node.roles |= PieceRole.Battle;
            }
        }

        private void Connect(Ability node, CardQuery q, CardZone to, MoveReason reason, int step)
        {
            foreach (var id in q.CandidateIds)
            {
                if (!pieces.TryGetValue(id, out var candidate) || q.self && id != node.source.id ||
                    q.excludeSelf && id == node.source.id && node.source.copies == 1) continue;
                ConnectCopy(node, candidate, q.zone, to, reason, step);
                if (q.also != null)
                    foreach (var from in q.also) ConnectCopy(node, candidate, from, to, reason, step);
            }
        }

        private static void ConnectCopy(Ability node, Piece piece, CardZone from, CardZone to,
            MoveReason reason, int step)
        {
            bool extra = piece.card.recipe != null;
            if (from == to || extra && (from == CardZone.Deck || from == CardZone.Hand) ||
                !extra && from == CardZone.ExtraDeck) return;
            if (extra && (to == CardZone.Deck || to == CardZone.Hand)) to = CardZone.ExtraDeck;
            foreach (var next in piece.abilities)
            {
                var a = next.definition;
                if (a.from != to && a.alternateFrom != to) continue;
                if (a.eventSelf && !Produced(a.on, from, to, reason)) continue;
                if (a.onFieldBefore && !Field(from) || a.wasSet && from != CardZone.BackRow) continue;
                if (a.requireProcedure || a.requireExtraMaterial) continue;
                node.feeds.Add(new Feed(next, from, to, step));
            }
        }

        private static bool Produced(DuelEvent trigger, CardZone from, CardZone to, MoveReason reason)
        {
            switch (trigger)
            {
                case DuelEvent.Moved: return true;
                case DuelEvent.SentToGrave: return to == CardZone.Graveyard;
                case DuelEvent.Discarded: return reason == MoveReason.Discard;
                case DuelEvent.Destroyed: return reason == MoveReason.Destroy;
                case DuelEvent.Special: return reason == MoveReason.Summon;
                case DuelEvent.Summoned: return reason == MoveReason.Summon || reason == MoveReason.Normal;
                case DuelEvent.Added: return from == CardZone.Deck && to == CardZone.Hand;
                case DuelEvent.Banished: return to == CardZone.Banished;
                default: return false;
            }
        }
    }
}
