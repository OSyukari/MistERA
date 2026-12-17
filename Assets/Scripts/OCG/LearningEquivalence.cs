#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        // Local to one hand and slice. Visit only publishes completed lines, whose
        // positions and draw lists are read-only afterwards (children use forks).
        // A collision can evict a hit, but the hash alone never closes a branch.
        internal sealed class LearningEquivalence
        {
            private readonly (int hash, ComboLine line)[] entries = new (int, ComboLine)[256];

            private static bool Eligible(ComboLine line) =>
                line.progress == null && line.journal == null && line.position.LearningSettled;

            internal bool Contains(ComboLine line)
            {
                if (!Eligible(line)) return false;
                int hash = line.position.LearningHash();
                var entry = entries[hash & (entries.Length - 1)];
                var other = entry.line;
                if (other == null || hash != entry.hash || line.plays.Count != other.plays.Count ||
                    line.firstDraw != other.firstDraw || line.firstGain != other.firstGain ||
                    line.unknown.Count != other.unknown.Count) return false;
                for (int i = 0; i < line.unknown.Count; ++i)
                    if (line.unknown[i] != other.unknown[i]) return false;
                return line.position.SameLearningState(other.position);
            }

            internal void Remember(ComboLine line)
            {
                if (!Eligible(line)) return;
                int hash = line.position.LearningHash();
                entries[hash & (entries.Length - 1)] = (hash, line);
            }

#if UNITY_EDITOR
            internal static void Check(CardsDB deck) => DuelState.CheckLearningEquivalence(deck);
#endif
        }
    }

    public sealed partial class DuelState
    {
        internal bool LearningSettled =>
            chain.Count == 0 && cleanup.Count == 0 && !PendingChoice && !PendingOpening && !probingOpening &&
            !resolving && !attackLive && CurrentDamageStep == DamageStep.None && batchDepth == 0 &&
            groupChoice == null && firstMaterialSource == -1 && boardPartners == null && arrival == null &&
            eraSink == null && eraTriggerSink == null && duelistCardResolver == null &&
            spiritSellerDrawResolver == null && HandCardConfirmed == null;

        internal int LearningHash()
        {
            unchecked
            {
                int h = ((stamp * 397 + used.Count) * 397 + life[0]) * 397 + life[1];
                for (int i = 0; i < Count; ++i)
                {
                    ref readonly var c = ref cards.Read(i);
                    h = (h * 397 ^ c.card.id) * 397 ^ ((int)c.zone + (c.revision << 8) + (c.movedAt << 16));
                }
                return h ^ (int)((uint)h >> 16);
            }
        }

        // Keep in sync with the fork constructor and Copy. Physical slots and
        // sequence order matter even for two copies of the same named card.
        internal bool SameLearningState(DuelState b)
        {
            if (Count != b.Count || catalog != b.catalog || ActivePlayer != b.ActivePlayer ||
                CurrentPhase != b.CurrentPhase || Turn != b.Turn ||
                OpeningProjection != b.OpeningProjection || stamp != b.stamp || moveBatch != b.moveBatch ||
                summonGroupStamp != b.summonGroupStamp || randomState != b.randomState ||
                normalUsed != b.normalUsed || extraKindsUsed != b.extraKindsUsed || darkDuel != b.darkDuel ||
                darkDuelContinued != b.darkDuelContinued || allFutanariDuel != b.allFutanariDuel ||
                hasEra != b.hasEra || eraSeats != b.eraSeats || eraGenders != b.eraGenders ||
                eraGenderStrings != b.eraGenderStrings || handMonsterLockMask != b.handMonsterLockMask ||
                climaxCountdown0 != b.climaxCountdown0 || climaxCountdown1 != b.climaxCountdown1 ||
                lastClimaxCount != b.lastClimaxCount || lastClimaxParts != b.lastClimaxParts ||
                lastClimaxStrength != b.lastClimaxStrength ||
                goblinBattleEnd != b.goblinBattleEnd || machineDamageMask != b.machineDamageMask ||
                materialRedirectionPresent != b.materialRedirectionPresent ||
                negateZeroStatPresent != b.negateZeroStatPresent ||
                activationCostPresent != b.activationCostPresent ||
                negateAuraPresent != b.negateAuraPresent || patronAttackOnly != b.patronAttackOnly ||
                patronBoost != b.patronBoost || forestLock != b.forestLock || triLinkLock != b.triLinkLock ||
                dogmaLock != b.dogmaLock || dogmaPresent != b.dogmaPresent ||
                openingVictim != b.openingVictim || openingDecided != b.openingDecided ||
                openingProtected != b.openingProtected || substituteProtected != b.substituteProtected ||
                castleProtected != b.castleProtected || kingdomProtected != b.kingdomProtected ||
                detachDecided != b.detachDecided || detachProtected != b.detachProtected ||
                kingdomPayment != b.kingdomPayment || kingdomProbePlayer != b.kingdomProbePlayer ||
                bookmarkProtected != b.bookmarkProtected || interruptedChoice != b.interruptedChoice ||
                interruptedAccept != b.interruptedAccept || secondMain != b.secondMain ||
                xyzBattled != b.xyzBattled || boostedXyz != b.boostedXyz ||
                monsterActions != b.monsterActions || mainMonsterActions != b.mainMonsterActions ||
                mutedColumns != b.mutedColumns || directBlocks != b.directBlocks ||
                disabledZones != b.disabledZones || attacking != b.attacking || defending != b.defending ||
                attackRevision != b.attackRevision || defendRevision != b.defendRevision ||
                trimmingComplete != b.trimmingComplete || deckToHandBlocked != b.deckToHandBlocked ||
                events.Count != b.events.Count || triggerWindow.Count != b.triggerWindow.Count ||
                modifiers.Count != b.modifiers.Count ||
#if DUEL_DIAGNOSTICS
                InSecondMain != b.InSecondMain ||
#endif
                !SameBattleResult(battleResult, b.battleResult)) return false;

            if (!SameLearningList(life, b.life) ||
                !SameLearningList(deck, b.deck) ||
                !SameLearningList(summoned, b.summoned) ||
                !SameLearningList(delayedDraws, b.delayedDraws) ||
                !SameLearningList(duelistValid, b.duelistValid) ||
                !SameLearningList(duelistCardIds, b.duelistCardIds) ||
                !SameLearningList(duelistCounters, b.duelistCounters) ||
                !SameLearningList(columns, b.columns) ||
                !SameLearningList(restrictions, b.restrictions) ||
                !SameLearningList(equipment, b.equipment) ||
                !SameLearningList(returning, b.returning) ||
                !SameLearningList(watches, b.watches) ||
                !SameLearningList(watchedUses, b.watchedUses) ||
                !SameLearningList(attackers, b.attackers) ||
                !SameLearningList(attackPairs, b.attackPairs) ||
                !SameLearningList(banishAtEnd, b.banishAtEnd) ||
                !SameLearningList(batches, b.batches) ||
                !used.SetEquals(b.used) || !specialUsed.SetEquals(b.specialUsed) ||
                !procedureUsed.SetEquals(b.procedureUsed)) return false;

            for (int i = 0; i < events.Count; ++i)
                if (!SameOccurrence(events[i], b.events[i])) return false;
            for (int i = 0; i < triggerWindow.Count; ++i)
                if (!SameOccurrence(triggerWindow[i], b.triggerWindow[i])) return false;
            for (int i = 0; i < modifiers.Count; ++i)
            {
                var x = modifiers[i];
                var y = b.modifiers[i];
                if (x.slot != y.slot || x.source != y.source || x.amount != y.amount ||
                    x.expires != y.expires || x.action != y.action) return false;
            }
            if (strikerReturns?.Count != b.strikerReturns?.Count) return false;
            if (strikerReturns != null)
                for (int i = 0; i < strikerReturns.Count; ++i)
                {
                    var x = strikerReturns[i];
                    var y = b.strikerReturns[i];
                    if (x.slot != y.slot || x.revision != y.revision || x.player != y.player ||
                        x.end != y.end || x.banished != y.banished || x.special != y.special) return false;
                }
            for (int i = 0; i < Count; ++i)
                if (!SameLearningCard(cards.Read(i), b.cards.Read(i))) return false;
            return true;
        }

        private static bool SameLearningList<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < a.Count; ++i)
                if (!comparer.Equals(a[i], b[i])) return false;
            return true;
        }

        private static bool SameOccurrence(Occurrence a, Occurrence b) =>
            a.slot == b.slot && a.player == b.player && a.revision == b.revision && a.kind == b.kind &&
            a.to == b.to && a.from == b.from && a.amount == b.amount && a.stamp == b.stamp &&
            a.batch == b.batch && a.summonGroup == b.summonGroup && a.wasSet == b.wasSet &&
            a.lostDestroyedHost == b.lostDestroyedHost && a.previousPosition == b.previousPosition &&
            a.effectPlayer == b.effectPlayer && a.effectId == b.effectId && a.battle == b.battle &&
            a.synchroMaterial == b.synchroMaterial && a.fusionMaterial == b.fusionMaterial;

        private static bool SameBattleResult(BattleResult a, BattleResult b) =>
            a.flipped == b.flipped && a.defense == b.defense && a.piercing == b.piercing &&
            a.loseAttacker == b.loseAttacker && a.loseDefender == b.loseDefender &&
            a.destroyedAttacker == b.destroyedAttacker && a.destroyedDefender == b.destroyedDefender &&
            a.interrupted == b.interrupted && a.attack == b.attack && a.opposing == b.opposing &&
            a.amount == b.amount && a.recipient == b.recipient && a.attackerGain == b.attackerGain &&
            a.defenderGain == b.defenderGain;

        private static bool SameLearningCard(in Copy a, in Copy b) =>
#if DUEL_DIAGNOSTICS
            a.stopAttack == b.stopAttack && a.attackLimit == b.attackLimit && a.battleDraw == b.battleDraw &&
#endif
            a.card == b.card && a.owner == b.owner && a.player == b.player && a.revision == b.revision &&
            a.parent == b.parent && a.revealed == b.revealed && a.zone == b.zone && a.up == b.up &&
            a.originalAttack == b.originalAttack && a.originalDefense == b.originalDefense &&
            a.movedAt == b.movedAt && a.setTurn == b.setTurn && a.sentTurn == b.sentTurn &&
            a.setLock == b.setLock && a.crownedTurn == b.crownedTurn && a.reducedTurn == b.reducedTurn &&
            a.reducedAttack == b.reducedAttack && a.returnHandTurn == b.returnHandTurn &&
            a.position == b.position && a.banishOnLeave == b.banishOnLeave &&
            a.summonedTurn == b.summonedTurn && a.attackBlockedRevision == b.attackBlockedRevision &&
            a.paidForName == b.paidForName && a.defending == b.defending && a.battleProof == b.battleProof &&
            a.entered == b.entered && a.changed == b.changed && a.special == b.special &&
            a.proper == b.proper && a.extraMaterial == b.extraMaterial && a.procedure == b.procedure &&
            a.summonedFromExtra == b.summonedFromExtra && a.setTurnRequirement == b.setTurnRequirement &&
            a.centralAttackTurn == b.centralAttackTurn && a.usedFaceUp == b.usedFaceUp &&
            a.revivalTurn == b.revivalTurn && a.synchroShieldTurn == b.synchroShieldTurn &&
            a.extraBattleAttackTurn == b.extraBattleAttackTurn && a.searchTurn == b.searchTurn &&
            a.searchPlayer == b.searchPlayer && a.activatedTurn == b.activatedTurn &&
            a.replacement == b.replacement && a.replacementRevision == b.replacementRevision &&
            a.replacementTurn == b.replacementTurn && a.continuousTrap == b.continuousTrap &&
            a.summonMaterialCount == b.summonMaterialCount && a.materialLevels == b.materialLevels &&
            a.preventAttackTurn == b.preventAttackTurn && a.preventDirectTurn == b.preventDirectTurn &&
            a.mirrorCooldown == b.mirrorCooldown && a.mirrorTrigger == b.mirrorTrigger &&
            a.handMaterials == b.handMaterials && a.tunerTurn == b.tunerTurn && a.tbLock == b.tbLock &&
            a.continuousSpell == b.continuousSpell && a.dogmarraFemale == b.dogmarraFemale &&
            a.eraNoMaterial == b.eraNoMaterial && a.seedSack == b.seedSack &&
            a.eraGenderOverride == b.eraGenderOverride && a.eraCounters == b.eraCounters &&
            a.endBanishTurn == b.endBanishTurn && a.hostageTurn == b.hostageTurn &&
            a.copiedName == b.copiedName && a.eraOriginal == b.eraOriginal && a.eraActorId == b.eraActorId && a.sensoryOwner == b.sensoryOwner &&
            a.machine.attacks == b.machine.attacks && a.machine.attackTurn == b.machine.attackTurn &&
            a.machine.shieldTurn == b.machine.shieldTurn &&
            a.machine.attractionTurn == b.machine.attractionTurn &&
            a.machine.noMaterialTurn == b.machine.noMaterialTurn &&
            a.machine.forcedTurn == b.machine.forcedTurn && a.machine.converted == b.machine.converted &&
            a.machine.protection == b.machine.protection && a.machine.onceShield == b.machine.onceShield;

#if UNITY_EDITOR
        // Exercise two independent once-per-name effects in opposite orders.
        // Replace only the fixture's copies, leaving the shared catalog untouched.
        internal static void CheckLearningEquivalence(CardsDB deck)
        {
            var root = new DuelState(deck);
            DeckAnalysis.ComboPlay Gain(int id)
            {
                int slot = root.Add(id, 0, CardZone.Monster);
                var copy = root.cards[slot];
                copy.card = new CardsDB.CardInfo { id = id, name = "Gain" + id, type = "Effect Monster" };
                copy.card.abilities.Add(new DuelAbility
                {
                    id = "gain", from = CardZone.Monster, timing = Timing.Main, limit = Limit.NameTurn,
                    steps = new List<DuelAction> { new LifeAction { amount = 100 } }
                });
                root.cards[slot] = copy;
                return new DeckAnalysis.ComboPlay
                {
                    kind = DeckAnalysis.PlayKind.Activate, source = slot, cardId = id,
                    activation = new Activation(slot, 0, -1, -1, 0)
                };
            }

            DeckAnalysis.ComboLine Run(DeckAnalysis.ComboPlay first, DeckAnalysis.ComboPlay second)
            {
                var state = root.Fork();
                if (!first.Replay(state) || !second.Replay(state) || state.Life(0) != 8200 || state.used.Count != 2)
                    throw new InvalidOperationException("Learning equivalence fixture did not resolve both effects.");
                return new DeckAnalysis.ComboLine { plays = new[] { first, second }, position = state };
            }

            var a = Gain(36326160);
            var b = Gain(73810864);
            var left = Run(a, b);
            var right = Run(b, a);
            var cache = new DeckAnalysis.LearningEquivalence();
            cache.Remember(left);
            if (!cache.Contains(right))
                throw new InvalidOperationException("Learning missed equivalent activation orders.");

            void Distinct(string change, Action<DeckAnalysis.ComboLine> alter)
            {
                var test = new DeckAnalysis.ComboLine { plays = right.plays, position = right.position.Fork() };
                alter(test);
                if (cache.Contains(test))
                    throw new InvalidOperationException("Learning ignored " + change);
            }
            Distinct("remaining depth", line => line.plays = new[] { a });
            Distinct("draw timing", line => line.firstDraw = 1);
            Distinct("unknown slot", line => line.unknown.Add(0));
            Distinct("pending choice", line => line.position.PendingChoice = true);
            Distinct("random state", line => line.position.randomState ^= 1);
            Distinct("event window", line => line.position.events.Add(default));
            Distinct("trigger window", line => line.position.triggerWindow.Add(default));
            Distinct("once per turn", line => line.position.used.Clear());
            Distinct("physical card history", line =>
            {
                var copy = line.position.cards[0];
                copy.usedFaceUp = !copy.usedFaceUp;
                line.position.cards[0] = copy;
            });
        }
#endif
    }
}
#endif
