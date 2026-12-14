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
            return DeclareWithLimit(attacker, defender);
        }

        internal bool CanStopAttack(Activation a) => attackLive && ActiveEquipment(a.source) &&
            ReactionAbility(a) is { on: DuelEvent.Attack, steps: [RuleAction { kind: RuleKind.StopAttack }] };

        internal bool Fight(int attacker, int defender, out string detail, out bool verified)
            => Fight(attacker, defender, out detail, out verified, out _);

        internal bool Fight(int attacker, int defender, out string detail, out bool verified, out int inflicted,
            DamageStep pauseAt = DamageStep.None)
        {
            inflicted = 0;
            verified = false;
            int player = ActivePlayer, opponent = 1 - player;
            int start = Life(player), opposingStart = Life(opponent);
            // A planner cannot project the identity or DEF of a hidden monster.
            if (Has(defender) && !cards[defender].up)
            {
                detail = "Unrevealed defender";
                return false;
            }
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

            return DamageAfterDeclaration(adjustments, uncertainty, pauseAt,
                out detail, out verified, out inflicted);
        }

        internal string DamageLabel => CurrentDamageStep switch
        {
            DamageStep.Start => "Start of the Damage Step",
            DamageStep.BeforeCalculation => "Before damage calculation",
            DamageStep.Calculation => "Damage calculation",
            DamageStep.AfterCalculation => "After damage calculation",
            DamageStep.End => "End of the Damage Step",
            _ => "Battle Phase"
        };

        // The live flow returns priority to both players between advances.
        internal string NextBattleWindow(int attacker, int defender)
        {
            if (chain.Count != 0 || attacker != attacking || defender != defending)
                throw new InvalidOperationException("Attack is not ready to resolve.");
            if (!attackLive) return "Attack negated";
            var prior = CurrentDamageStep;
            if (!AdvanceDamageStep()) throw new InvalidOperationException("Outstanding Damage Step decision.");
            if (battleResult.interrupted) return "Attack stopped · combatants changed";
            if (prior == DamageStep.Calculation)
            {
                string text = DamageSummary();
                if (!BattleReward(ref text)) throw new InvalidOperationException(text);
                return text;
            }
            if (CurrentDamageStep == DamageStep.End) return DamageLabel + DestructionSummary();
            return CurrentDamageStep == DamageStep.None ? "Battle complete" : DamageLabel;
        }

        private string DamageSummary()
        {
            var b = battleResult;
            string text = defending < 0 ? $"Direct · {b.attack} ATK" :
                $"{b.attack} ATK vs {b.opposing} {(b.defense ? "DEF" : "ATK")}";
            return text + $" · {b.amount} damage to {(b.recipient != ActivePlayer ? "opponent" : "self")}" +
                (b.piercing ? " (piercing)" : "");
        }

        private string DestructionSummary()
        {
            string text = "";
            if (battleResult.destroyedDefender) text += " · Destroyed " + cards[defending].card.name;
            if (battleResult.destroyedAttacker) text += " · Destroyed " + cards[attacking].card.name;
            return text;
        }

        private bool BattleReward(ref string detail)
        {
            if (Finished || battleResult.amount == 0 || battleResult.recipient == ActivePlayer ||
                !BattleParticipant(attacking)) return true;
            int count = BattleDraw(attacking);
            if (count <= 0 || HasChange(attacking, Change.Silence) ||
                !used.Add((ActivePlayer, attacking, "lab.drawOnHit", Limit.CopyTurn))) return true;
            if (!Draw(ActivePlayer, count))
            {
                detail += " · Insufficient cards for battle draw";
                return false;
            }
            detail += $" · Drew {count}";
            return true;
        }

        // Offline projections pass optional effects and resolve forced triggers on the
        // same chain as live play. Any available opposing response makes the line conditional.
        internal bool ProjectMandatory(ref string uncertainty)
        {
            int first = MandatoryBattleEffect(attacking), second = MandatoryBattleEffect(defending);
            if (first < 0 && second < 0) return true;
            if (first >= 0 && !TryActivate(Controller(attacking), attacking, first)) return false;
            if (second >= 0 && !TryActivate(Controller(defending), defending, second)) return false;
            uncertainty ??= BattleUncertainty(1 - ActivePlayer);
            while (ChainCount > 0) if (!ResolveTop()) return false;
            return true;
        }

        internal bool FinishProjectedBattle()
        {
            string uncertainty = null;
            while (attackLive)
            {
                var prior = CurrentDamageStep;
                if (!ProjectMandatory(ref uncertainty) || !AdvanceDamageStep()) return false;
                if (prior == DamageStep.Calculation)
                {
                    string detail = "";
                    if (!BattleReward(ref detail)) return false;
                }
            }
            return true;
        }

        internal string LiveDamage(int attacker, int defender)
        {
            string detail = NextBattleWindow(attacker, defender), uncertainty = null;
            while (attackLive)
            {
                if (!ProjectMandatory(ref uncertainty)) throw new InvalidOperationException("Unresolved battle trigger");
                detail += " · " + NextBattleWindow(attacker, defender);
            }
            return detail;
        }

        private bool DamageAfterDeclaration(string adjustments, string uncertainty, DamageStep pauseAt,
            out string detail, out bool verified, out int inflicted)
        {
            verified = false;
            inflicted = 0;
            detail = "";
            while (attackLive)
            {
                var prior = CurrentDamageStep;
                if (!AdvanceDamageStep()) return false;
                if (battleResult.interrupted) { detail = "Attack stopped · combatants changed"; break; }
                if (prior == DamageStep.Calculation)
                {
                    detail = DamageSummary() + adjustments;
                    if (battleResult.recipient != ActivePlayer) inflicted = battleResult.amount;
                    if (!BattleReward(ref detail)) return false;
                }
                if (!attackLive) break;
                if (CurrentDamageStep == DamageStep.End) detail += DestructionSummary();
                uncertainty ??= BattleUncertainty(1 - ActivePlayer);
                if (!ProjectMandatory(ref uncertainty)) return false;
                if (CurrentDamageStep == pauseAt) break;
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
                    if (effect.timing is not (Timing.Fast or Timing.Trigger or Timing.Response) ||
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
