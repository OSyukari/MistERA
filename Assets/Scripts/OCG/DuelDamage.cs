namespace MistEra.Duels
{
    public enum DamageStep { None, Start, BeforeCalculation, Calculation, AfterCalculation, End }

    public sealed partial class DuelState
    {
        // A value snapshot travels with the declaration on planner forks and live undo.
        // The calculation result is fixed before either player gets another response.
        private struct BattleResult
        {
            internal bool flipped, defense, piercing, loseAttacker, loseDefender;
            internal bool destroyedAttacker, destroyedDefender, interrupted;
            internal int attack, opposing, amount, recipient, attackerGain, defenderGain;
        }
        private BattleResult battleResult;
        public DamageStep CurrentDamageStep { get; private set; }

        private bool BattleParticipant(int slot) => Has(slot) && Zone(slot) == CardZone.Monster &&
            (slot == attacking && StillHere(slot, attackRevision) ||
             slot == defending && StillHere(slot, defendRevision));

        private bool Doomed(int slot) => CurrentDamageStep == DamageStep.AfterCalculation &&
            BattleParticipant(slot) && (slot == attacking ? battleResult.loseAttacker : battleResult.loseDefender);

        private bool CombatantsPresent()
        {
            if (!BattleParticipant(attacking) || !cards[attacking].up || cards[attacking].defending && !MachineDefends(attacking) ||
                Controller(attacking) != ActivePlayer) return false;
            if (defending >= 0)
                return BattleParticipant(defending) && Controller(defending) != ActivePlayer &&
                    (CurrentDamageStep <= DamageStep.Start || cards[defending].up);
            if (!CanAttackDirectly(ActivePlayer)) return false;
            if (cards[attacking].card.id == 8491308 && !HasChange(attacking, Change.Silence)) return true;
            if (ToonAttackAllowed(attacking, -1, out bool toonDirect, out _) && toonDirect) return true;
            foreach (var c in cards)
                if (c.player != ActivePlayer && c.zone == CardZone.Monster) return false;
            return true;
        }

        private void BattleEvent(DuelEvent kind, int slot)
        {
            events.Add(new Occurrence { kind = kind, slot = slot, revision = cards[slot].revision,
                player = Controller(slot), stamp = ++stamp });
        }

        // Call after both players pass. Resolving a chain never advances the window.
        public bool AdvanceDamageStep()
        {
            if (!attackLive || chain.Count != 0 || resolving || Finished || PendingChoice) return false;
            if (MandatoryBattleEffect(attacking) >= 0 || MandatoryBattleEffect(defending) >= 0) return false;
            events.Clear();
            triggerWindow.Clear();
            if (CurrentDamageStep < DamageStep.AfterCalculation && !CombatantsPresent())
            {
                battleResult.interrupted = true;
                FinishBattle();
                return true;
            }
            switch (CurrentDamageStep)
            {
                case DamageStep.None:
                    CurrentDamageStep = DamageStep.Start;
                    BattleEvent(DuelEvent.DamageStepStart, attacking);
                    break;
                case DamageStep.Start:
                    CurrentDamageStep = DamageStep.BeforeCalculation;
                    if (Has(defending) && !cards[defending].up)
                    {
                        var c = cards[defending];
                        c.up = c.defending = true;
                        cards[defending] = c;
                        battleResult.flipped = true;
                    }
                    BattleEvent(DuelEvent.BeforeCalculation, attacking);
                    break;
                case DamageStep.BeforeCalculation:
                    CurrentDamageStep = DamageStep.Calculation;
                    BattleEvent(DuelEvent.Calculation, attacking);
                    break;
                case DamageStep.Calculation:
                    CalculateBattle();
                    CurrentDamageStep = DamageStep.AfterCalculation;
                    RecordDamage(battleResult.recipient, battleResult.amount);
                    if (Finished) { FinishBattle(); break; }
                    BattleEvent(DuelEvent.AfterCalculation, attacking);
                    if (battleResult.flipped) BattleEvent(DuelEvent.Flipped, defending);
                    break;
                case DamageStep.AfterCalculation:
                    if (battleResult.loseDefender && PauseForCastleBattle(defending) ||
                        battleResult.loseAttacker && PauseForCastleBattle(attacking)) return false;
                    CurrentDamageStep = DamageStep.End;
                    moveBatch++;
                    if (battleResult.loseDefender && BattleParticipant(defending) &&
                        ((castleProtected | substituteProtected | kingdomProtected) & 1 << Controller(defending)) == 0)
                        battleResult.destroyedDefender = Move(defending, CardZone.Graveyard, MoveReason.Destroy, battle: true);
                    if (battleResult.loseAttacker && BattleParticipant(attacking) &&
                        ((castleProtected | substituteProtected | kingdomProtected) & 1 << Controller(attacking)) == 0)
                        battleResult.destroyedAttacker = Move(attacking, CardZone.Graveyard, MoveReason.Destroy, battle: true);
                    substituteProtected = castleProtected = openingDecided = 0;
                    ClearToonProtection();
                    BattleEvent(DuelEvent.DamageStepEnd, attacking);
                    break;
                case DamageStep.End:
                    FinishBattle();
                    break;
            }
            return true;
        }

        private int MandatoryBattleEffect(int slot)
        {
            if (CurrentDamageStep != DamageStep.Calculation && CurrentDamageStep != DamageStep.End &&
                CurrentDamageStep != DamageStep.Start ||
                !BattleParticipant(slot)) return -1;
            var abilities = cards[slot].card.abilities;
            for (int i = 0; i < abilities.Count; i++)
                if (abilities[i].mandatory && abilities[i].timing == Timing.Trigger &&
                    Available(Controller(slot), slot, i, out _, out _)) return i;
            return -1;
        }

        private void FinishBattle()
        {
            if (BattleParticipant(attacking) && cards[attacking].card.id==39653 && !HasChange(attacking,Change.Silence))
            {
                var thief=cards[attacking]; thief.defending=true; cards[attacking]=thief;
            }
            CurrentDamageStep = DamageStep.None;
            attackLive = false;
            events.Clear();
            triggerWindow.Clear();
        }

        private bool BattleLoss(int slot) => !cards[slot].battleProof && !BattleIndestructible(slot) &&
            !DogmaBattleProof(slot) &&
            CanMove(slot, CardZone.Graveyard, MoveReason.Destroy, battle: true);

        private void CalculateBattle()
        {
            bool direct = defending < 0;
            ref var b = ref battleResult;
            b.defense = !direct && cards[defending].defending;
            b.attack = MachineDefends(attacking) ? Defense(attacking) : Attack(attacking);
            b.opposing = direct ? 0 : b.defense ? Defense(defending) : Attack(defending);
            int margin = b.attack - b.opposing;
            b.piercing = b.defense && margin > 0 && Pierces(attacking);
            b.recipient = margin < 0 ? ActivePlayer : 1 - ActivePlayer;
            b.amount = b.defense && margin > 0 && !b.piercing ? 0 : System.Math.Abs(margin);
            if (b.piercing && HasAura(attacking, AuraKind.DoublePiercing)) b.amount *= 2;
            if (!direct && b.amount > 0 && ActiveId(1 - b.recipient, 39775) &&
                cards[b.recipient == ActivePlayer ? defending : attacking].card.archetype == Dogmarra)
                b.amount *= 2;
            if (HasAura(attacking, AuraKind.ZeroBattleDamage, b.recipient) ||
                HasAura(defending, AuraKind.ZeroBattleDamage, b.recipient))
                b.amount = 0;
            if (ActiveId(b.recipient, 85065943)) b.recipient = 1 - b.recipient;
            bool tie = !b.defense && margin == 0 && b.attack > 0;
            b.loseDefender = !direct && (margin > 0 || tie) && BattleLoss(defending);
            b.loseAttacker = !direct && !b.defense && (margin < 0 || tie) && BattleLoss(attacking);
        }

        private int CalculationGain(int slot) => CurrentDamageStep != DamageStep.Calculation ? 0 :
            slot == attacking && StillHere(slot, attackRevision) ? battleResult.attackerGain :
            slot == defending && StillHere(slot, defendRevision) ? battleResult.defenderGain : 0;

        private bool CrystalBattle(int source) => CurrentDamageStep == DamageStep.Calculation &&
            BattleParticipant(source) && BattleParticipant(defending) && BattleParticipant(attacking) &&
            Level(source == attacking ? defending : attacking) >= 5;

        private bool BoostCrystal(int source)
        {
            if (!CrystalBattle(source)) return false;
            if (source == attacking) battleResult.attackerGain = Attack(defending);
            else battleResult.defenderGain = Attack(attacking);
            return true;
        }

        private bool BerserkerBattle(int source) =>
            CurrentDamageStep == DamageStep.End && source == attacking && BattleParticipant(source) &&
            battleResult.destroyedDefender && Zone(defending) == CardZone.Graveyard &&
            cards[defending].revision == defendRevision + 1 && cards[defending].card.type != "Normal Monster";

        private bool BerserkerReward(int source)
        {
            if (!BattleParticipant(source)) return false;
            Modify(source, source, new ModifyAction { change = Change.Attack,
                duration = Duration.UntilLeaves, amount = cards[defending].originalAttack });
            var c = cards[source];
            c.extraBattleAttackTurn = Turn;
            cards[source] = c;
            return true;
        }
    }
}
