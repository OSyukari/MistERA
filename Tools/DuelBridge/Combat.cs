using System;

namespace MistEra.Duels
{
    // Duel Lab resolves a single attack on a fork. The caller discards a failed
    // fork and carries uncertainty across the entire route, including later hits.
    public sealed partial class DuelState
    {
        // Manual and passive playback project a pass. BattleUncertainty still
        // sees the declaration trigger before damage, so lethal is conditional.
        [ThreadStatic] internal static bool OptionalAttackStops;

        internal bool StartAttack(int attacker, int defender, out string detail)
        {
            detail = "Illegal attack declaration.";
            if (Turn < 2 || CurrentPhase != Phase.Battle || !Has(attacker) ||
                Zone(attacker) != CardZone.Monster || InDefense(attacker)) return false;
            if (Has(defender) && !cards[defender].up)
            {
                detail = "Face-down defender needs a flip and a new damage calculation.";
                return false;
            }
            return DeclareWithLimit(attacker, defender);
        }

        internal bool CanStopAttack(Activation a) => attackLive && ActiveEquipment(a.source) &&
            ReactionAbility(a) is { on: DuelEvent.Attack, steps: [RuleAction { kind: RuleKind.StopAttack }] };

        internal bool Fight(int attacker, int defender, out string detail, out bool verified)
            => Fight(attacker, defender, out detail, out verified, out _);

        internal bool Fight(int attacker, int defender, out string detail, out bool verified, out int inflicted)
        {
            inflicted = 0;
            verified = false;
            int player = ActivePlayer, opponent = 1 - player;
            int start = Life(player), opposingStart = Life(opponent);
            if (!StartAttack(attacker, defender, out detail)) return false;
            string adjustments = "";
            if (Life(player) != start) adjustments += $" · Paid {start - Life(player)} LP";
            if (Life(opponent) != opposingStart) adjustments += $" · Opponent gained {Life(opponent) - opposingStart} LP";
            if (Finished)
            {
                NegateAttack();
                detail = "Attack cost exhausted LP" + adjustments;
                return true;
            }
            string uncertainty = BattleUncertainty(opponent);
            if (StopDeclaredAttack(opponent, out string stop))
            {
                verified = uncertainty == null;
                detail = stop + adjustments + uncertainty;
                return true;
            }
            if (PendingChoice || ChainCount != 0)
            {
                detail = "An attack response needs another choice.";
                return false;
            }

            return DamageAfterDeclaration(attacker, defender, adjustments, uncertainty, false,
                out detail, out verified, out inflicted);
        }

        // A live response window has already charged attack costs and spent
        // the declaration. Resume damage without declaring a second time.
        internal string LiveDamage(int attacker, int defender)
        {
            if (chain.Count != 0 || attacker != attacking || defender != defending)
                throw new InvalidOperationException("Attack is not ready to resolve.");
            if (!attackLive) return "Attack negated";
            if (Finished || !StillHere(attacker, attackRevision) || InDefense(attacker) ||
                (defender >= 0 && !StillHere(defender, defendRevision)) ||
                (defender < 0 && HasCards(1 - ActivePlayer, CardZone.Monster)))
            {
                NegateAttack();
                return "Attack stopped · combatants changed";
            }
            if (!DamageAfterDeclaration(attacker, defender, "", null, true, out var detail, out _, out _))
                throw new InvalidOperationException(detail);
            return detail;
        }

        private bool DamageAfterDeclaration(int attacker, int defender, string adjustments, string uncertainty,
            bool live, out string detail, out bool verified, out int inflicted)
        {
            verified = false;
            inflicted = 0;
            int player = ActivePlayer, opponent = 1 - player;
            bool direct = defender == -1;
            bool defendingInDefense = !direct && InDefense(defender);
            int attack = Attack(attacker);
            int opposing = direct ? 0 : defendingInDefense ? Defense(defender) : Attack(defender);
            int margin = attack - opposing;
            bool piercing = defendingInDefense && margin > 0 && Pierces(attacker);
            int damage = defendingInDefense && margin > 0 && !piercing ? 0 : Math.Abs(margin);
            int recipient = margin < 0 ? player : opponent;
            if (!ApplyBattleDamage(recipient, damage))
            {
                detail = "Combatants changed before damage calculation.";
                return false;
            }
            if (recipient == opponent) inflicted = damage;
            detail = direct ? $"Direct · {attack} ATK" :
                $"{attack} ATK vs {opposing} {(defendingInDefense ? "DEF" : "ATK")}";
            detail += $" · {damage} damage to {(recipient == opponent ? "opponent" : "self")}" +
                (piercing ? " (piercing)" : "") + adjustments;
            if (!Finished)
            {
                // An ATK tie destroys both except at zero. Against DEF, the
                // attacking monster survives even when its controller takes damage.
                bool tie = !defendingInDefense && margin == 0 && attack > 0;
                if (!direct && (margin > 0 || tie)) detail += BattleDestruction(defender);
                if (!direct && !defendingInDefense && (margin < 0 || tie)) detail += BattleDestruction(attacker);

                if (damage > 0 && recipient == opponent && StillHere(attacker, attackRevision))
                {
                    int count = BattleDraw(attacker);
                    if (count > 0 && !HasChange(attacker, Change.Silence) &&
                        used.Add((player, attacker, "lab.drawOnHit", Limit.CopyTurn)))
                    {
                        if (!Draw(player, count))
                        {
                            detail += " · Insufficient cards for battle draw";
                            return false;
                        }
                        detail += $" · Drew {count}";
                    }
                }
                if (!live) uncertainty ??= BattleUncertainty(opponent);
            }
            verified = uncertainty == null;
            detail += uncertainty;
            return true;
        }

        private bool DeclareWithLimit(int attacker, int defender)
        {
            // DeclareAttack records one declaration per physical revision. For a
            // multi-attack fixture, preserve the full declaration count on forks.
            var key = (attacker, cards[attacker].revision);
            int limit = HasChange(attacker, Change.Silence) ? 1 : AttackLimit(attacker);
            if (limit == 1) return DeclareAttack(attacker, defender);
            int prior = 0;
            foreach (var entry in attackers) if (entry == key) prior++;
            if (prior >= limit) return false;
            for (int i = 0; i < attackers.Count; i++)
                if (attackers[i] == key) attackers[i] = (-1, key.revision);
            bool result = DeclareAttack(attacker, defender);
            for (int i = 0; i < attackers.Count; i++)
                if (attackers[i].slot == -1) attackers[i] = key;
            return result;
        }

        private string BattleDestruction(int slot)
        {
            string name = cards[slot].card.name;
            if (BattleProtected(slot) || !CanMove(slot, CardZone.Graveyard, MoveReason.Destroy))
                return $" · {name} protected";
            Move(slot, CardZone.Graveyard, MoveReason.Destroy);
            return $" · Destroyed {name}";
        }

        internal string BattleUncertainty(int opponent)
        {
            for (int i = 0; i < Count; i++)
            {
                if (Controller(i) != opponent) continue;
                var zone = Zone(i);
                if (zone == CardZone.None || zone == CardZone.Deck || zone == CardZone.ExtraDeck) continue;
                if (VisibleId(ActivePlayer, i) == 0)
                {
                    if (zone == CardZone.Hand || Field(zone))
                        return " · Unverified due to hidden opposing cards";
                    continue;
                }
                for (int k = 0; k < cards[i].card.abilities.Count; k++)
                {
                    var effect = cards[i].card.abilities[k];
                    if (effect.timing is not (Timing.Fast or Timing.Trigger) ||
                        !Available(opponent, i, k, out _, out _)) continue;
                    if (effect.cost != null && !Exists(effect.cost, opponent, i)) continue;
                    if (effect.target != null && !Exists(effect.target, opponent, i)) continue;
                    return $" · Unverified opposing effect window for {cards[i].card.name}";
                }
            }
            return null;
        }

        private bool StopDeclaredAttack(int opponent, out string detail)
        {
            detail = null;
            for (int i = 0; i < Count; i++)
            {
                if (Controller(i) != opponent || Zone(i) != CardZone.BackRow || !ActiveEquipment(i)) continue;
                if (StopsAttack(i) && used.Add((opponent, i, "lab.stopAttack", Limit.CopyTurn)))
                {
                    detail = "Attack negated by " + cards[i].card.name;
                    return NegateAttack();
                }
                // A public attack-triggered negation can pay a visible tribute.
                // Other responses stay unverified, including possible chains.
                if (OptionalAttackStops) continue;
                for (int k = 0; k < cards[i].card.abilities.Count; k++)
                {
                    var effect = cards[i].card.abilities[k];
                    if (effect.on != DuelEvent.Attack || effect.steps.Count != 1 ||
                        effect.steps[0] is not RuleAction { kind: RuleKind.StopAttack } ||
                        effect.cost?.zone != CardZone.Monster) continue;
                    for (int cost = 0; cost < Count; cost++)
                    {
                        if (Zone(cost) != CardZone.Monster || Controller(cost) != opponent ||
                            !cards[cost].up || !TryActivate(opponent, i, k, cost)) continue;
                        detail = $"Attack negated by {cards[i].card.name} · Tributed {cards[cost].card.name}";
                        return ResolveTop() && !attackLive;
                    }
                }
            }
            return false;
        }
    }
}
