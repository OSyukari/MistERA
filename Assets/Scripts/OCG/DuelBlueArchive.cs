using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;
using Z = MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public enum BlueArchiveKind
    {
        None,
        // Millennium
        AbiEshuhToggle,
        KarinLock,
        AkaneDestroyOrBurn,
        TokiPlaceOrSummon,
        NeruBoostAndNegate,
        NeruDestroyUpToCC,
        KoyukiSummonToOpponent,
        RioSwap,
        RapidActionPlace,
        // Trinity
        IchikaSummonToken,
        HasumiSpecial,
        TsurugiDeckDestroy,
        TsurugiPopChain,
        HanaeReviveBounce,
        MineRevive,
        MariSummonLv3,
        HinataSearchLock,
        SakurakoReduceAndSearch,
        SakurakoSteal,
        SeiaNegateOrDestroy,
        SeiaRecycleDraw,
        NagisaSchedule,
        NagisaPeekHand,
        MikaDeployAndSend,
        GladiolusMillHeal,
        GladiolusAttach,
        DressCodeSearchRevive,
        DressCodeReset,
        NoblesseFusion,
        BenedictioPlace,
        BenedictioJudgment,
        // Gehenna
        GourmetSelfReviveZero,
        HarunaXyzPop,
        HarunaNegateDestroyRevive,
        MeguSetLocked,
        KasumiPopHotSpring,
        KasumiNegateHotSpring,
        ChinatsuRevivePair,
        AkoAwaken,
        AkoLockSummon,
        HinaXyzPowerUp,
        HinaFloat,
        HotSpringOpen,
        HotSpringDestroyed,
        WingsResolve,
        DestroyerSummonHina,
        DestroyerReset
    }

    [Serializable]
    public sealed class BlueArchiveAction : DuelAction
    {
        public BlueArchiveKind kind;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            if (kind == BlueArchiveKind.None)
                throw new JsonSerializationException("Invalid BlueArchive action in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Resolve via ResolveBlueArchive.");
    }

    public sealed partial class DuelState
    {
        // Millennium IDs
        private const int BaAsuna = 6000, BaKarin = 6001, BaAkane = 6002, BaToki = 6003, BaNeru = 6004;
        private const int BaKoyuki = 6005, BaNoa = 6006, BaYuuka = 6007, BaRio = 6008, BaAbiEshuhToki = 16003;
        private const int BaRapidAction = 65900, BaLiberalist = 65901, BaRationalist = 85900;

        // Trinity IDs
        private const int BaIchika = 6010, BaMashiro = 6011, BaHasumi = 6012, BaTsurugi = 6013;
        private const int BaSerina = 6014, BaHanae = 6015, BaMine = 6016;
        private const int BaMari = 6017, BaHinata = 6018, BaSakurako = 6019;
        private const int BaSeia = 6020, BaNagisa = 6021, BaMika = 6022;
        private const int BaGladiolus = 65906, BaDressCode = 65907, BaFaithFruit = 65908;
        private const int BaNoblesse = 65909, BaBenedictio = 65910;
        private const int BaJtfToken = 106010, BaAccusersToken = 106022;

        // Gehenna IDs
        private const int BaAkari = 6025, BaJunko = 6026, BaIzumi = 6027, BaHaruna = 6028;
        private const int BaMegu = 6029, BaKasumi = 6030;
        private const int BaChinatsu = 6031, BaIori = 6032, BaAko = 6033, BaHina = 6034;
        private const int BaEatOrDie = 65915, BaHotSpringBlast = 65916, BaWingsOfEffort = 65917, BaDestroyer = 85905;
        private const int BaHotSpringToken = 106030;

        // Blue Archive Tags
        private const string BaTag = "BlueArchive";
        private const string BaMillennium = "Millennium";
        private const string BaCC = "CC";
        private const string BaSeminar = "Seminar";
        private const string BaTrinity = "Trinity";
        private const string BaJtf = "JusticeTaskForce";
        private const string BaRemedial = "RemedialKnights";
        private const string BaSisterhood = "Sisterhood";
        private const string BaTeaParty = "TeaParty";
        private const string BaGehenna = "Gehenna";
        private const string BaGourmet = "GourmetResearch";
        private const string BaHotSprings = "HotSpringsDept";
        private const string BaPrefect = "PrefectTeam";

        private struct BlueArchiveCardState
        {
            internal bool fromBackRow;
            internal bool fromGrave;
            internal bool awakened;
            internal bool noMaterial;
            internal bool trinityTag;
            internal bool noSummonTrigger;
            internal bool cannotActivate;
            internal bool linkMaterialUsed;
            internal sbyte costDelta;     // -1 from Rio
            internal byte costFixed;      // 3 from Sakurako
            internal byte endAction;      // 1=Deck, 2=Banish, 3=Destroy, 4=VanishOppEnd
            internal int pierceTurn;
        }

        private int turnDestroyedCount;
        private int baSummonsTurn0, baSummonsTurn1;
        private int baNagisaPendingMask;
        private int baBenedictioShieldTurn0, baBenedictioShieldTurn1;
        private int baOncePerDuelMask; // bit0=p0 Benedictio2, bit1=p1 Benedictio2, bit2=p0 Destroyer2, bit3=p1 Destroyer2
        private int baCost369LockMask;
        private int baFairyExLockMask;
        private int baXyzExLockMask;
        private int baNoSummonLockMask;
        private int baMillenniumLockMask;
        private int baKasumiAltTurn0, baKasumiAltTurn1;
        private int baHinaAltTurn0, baHinaAltTurn1;
        private bool baBypassImmunity;

        public int TurnDestroyedCount => turnDestroyedCount;

        private void CopyBlueArchive(DuelState other)
        {
            turnDestroyedCount = other.turnDestroyedCount;
            baSummonsTurn0 = other.baSummonsTurn0;
            baSummonsTurn1 = other.baSummonsTurn1;
            baNagisaPendingMask = other.baNagisaPendingMask;
            baBenedictioShieldTurn0 = other.baBenedictioShieldTurn0;
            baBenedictioShieldTurn1 = other.baBenedictioShieldTurn1;
            baOncePerDuelMask = other.baOncePerDuelMask;
            baCost369LockMask = other.baCost369LockMask;
            baFairyExLockMask = other.baFairyExLockMask;
            baXyzExLockMask = other.baXyzExLockMask;
            baNoSummonLockMask = other.baNoSummonLockMask;
            baMillenniumLockMask = other.baMillenniumLockMask;
            baKasumiAltTurn0 = other.baKasumiAltTurn0;
            baKasumiAltTurn1 = other.baKasumiAltTurn1;
            baHinaAltTurn0 = other.baHinaAltTurn0;
            baHinaAltTurn1 = other.baHinaAltTurn1;
            baBypassImmunity = other.baBypassImmunity;
        }

        private static bool HasBaTag(Card card, string tag)
            => card?.tags != null && card.tags.Contains(tag);

        private bool IsBaTag(int slot, string tag)
        {
            if (!Has(slot)) return false;
            if (tag == BaTrinity && cards[slot].ba.trinityTag) return true;
            return HasBaTag(cards[slot].card, tag);
        }

        private int CardCost(int slot)
        {
            if (!Has(slot)) return 0;
            var c = cards[slot];
            if (c.ba.costFixed > 0 && Zone(slot) == Z.Monster) return c.ba.costFixed;
            int raw = c.card.linkRating > 0 ? c.card.linkRating :
                c.card.recipe?.kind == MaterialKind.Xyz ? c.card.level : Level(slot);
            if (raw <= 0) return 0;
            return Math.Max(1, raw + (Zone(slot) == Z.Monster ? c.ba.costDelta : 0));
        }

        private static int CardBaseCost(Card card)
            => card == null ? 0 : card.linkRating > 0 ? card.linkRating : card.level;

        private bool BlueArchiveLevelAdjust(int slot, ref int level)
        {
            if (!Has(slot) || Zone(slot) != Z.Monster) return false;
            var c = cards[slot];
            if (c.ba.costFixed > 0)
            {
                level = c.ba.costFixed;
                return true;
            }
            int delta = c.ba.costDelta;
            if (c.card.id == BaMegu && c.up && !HasChange(slot, Change.Silence) &&
                ControlsBaSpellTrap(c.player, BaHotSprings))
                delta += 2;
            if (delta != 0)
            {
                level = Math.Max(1, level + delta);
                return true;
            }
            return false;
        }

        private bool ControlsBaSpellTrap(int player, string tag)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.BackRow && c.up &&
                    (c.card.type == "Spell Card" || c.card.type == "Trap Card") && HasBaTag(c.card, tag))
                    return true;
            }
            return false;
        }

        private bool AnyFieldBaSpellTrap(string tag)
            => ControlsBaSpellTrap(0, tag) || ControlsBaSpellTrap(1, tag);

        private int CountBaMonsterCards(int player, string tag, int exclude = -1)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
            {
                if (i == exclude) continue;
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && Field(c.zone) && c.up &&
                    c.card.type.Contains("Monster") && IsBaTag(i, tag))
                    count++;
            }
            return count;
        }

        private int BlueArchiveAttackBonus(int slot)
        {
            if (!Has(slot) || Zone(slot) != Z.Monster || !cards[slot].up) return 0;
            ref readonly var c = ref cards.Read(slot);
            int bonus = 0;
            // 16003 Abi-Eshuh Toki (2): +400 per other Millennium monster card you control (Monster + BackRow)
            if (c.card.id == BaAbiEshuhToki && !HasChange(slot, Change.Silence))
                bonus += CountBaMonsterCards(c.player, BaMillennium, slot) * 400;

            // 6016 Mine (2): +500 per non-Remedial-Knights monster on field Special Summoned from GY
            if (c.card.id == BaMine && !HasChange(slot, Change.Silence))
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var m = ref cards.Read(i);
                    if (m.zone == Z.Monster && m.up && m.ba.fromGrave && !HasBaTag(m.card, BaRemedial))
                        bonus += 500;
                }
            }

            // 6022 Mika (1): +500 per distinct Extra Deck type (Synchro/Xyz/Link) in either Field or GY
            if (c.card.id == BaMika && !HasChange(slot, Change.Silence))
            {
                bool hasS = false, hasX = false, hasL = false;
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var m = ref cards.Read(i);
                    if (m.zone != Z.Monster && m.zone != Z.Graveyard) continue;
                    if (m.zone == Z.Monster && !m.up) continue;
                    var rk = m.card.recipe?.kind;
                    if (rk == MaterialKind.Synchro) hasS = true;
                    else if (rk == MaterialKind.Xyz) hasX = true;
                    else if (rk == MaterialKind.Link) hasL = true;
                }
                bonus += ((hasS ? 1 : 0) + (hasX ? 1 : 0) + (hasL ? 1 : 0)) * 500;
            }

            // 65916 Starting a Hot Spring (2): +200 per card destroyed this turn to all Hot Springs Dept monsters
            if (HasBaTag(c.card, BaHotSprings) && turnDestroyedCount > 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var s = ref cards.Read(i);
                    if (s.zone == Z.BackRow && s.up && s.card.id == BaHotSpringBlast && !HasChange(i, Change.Silence))
                        bonus += turnDestroyedCount * 200;
                }
            }

            // 106030 Hot Spring Token (1): +100 ATK to controller's monsters
            for (int i = 0; i < Count; i++)
            {
                ref readonly var t = ref cards.Read(i);
                if (t.player == c.player && t.zone == Z.BackRow && t.up && t.card.id == BaHotSpringToken && !HasChange(i, Change.Silence))
                    bonus += 100;
            }

            return bonus;
        }

        private int BlueArchiveDefenseBonus(int slot)
        {
            if (!Has(slot) || Zone(slot) != Z.Monster || !cards[slot].up) return 0;
            ref readonly var c = ref cards.Read(slot);
            int bonus = 0;
            if (HasBaTag(c.card, BaHotSprings) && turnDestroyedCount > 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var s = ref cards.Read(i);
                    if (s.zone == Z.BackRow && s.up && s.card.id == BaHotSpringBlast && !HasChange(i, Change.Silence))
                        bonus += turnDestroyedCount * 200;
                }
            }
            return bonus;
        }

        private bool BlueArchivePierces(int slot)
        {
            if (!Has(slot) || Zone(slot) != Z.Monster || !cards[slot].up) return false;
            ref readonly var c = ref cards.Read(slot);
            if (c.ba.pierceTurn == Turn) return true;
            if (c.card.id == BaHina && !HasChange(slot, Change.Silence)) return true;
            return false;
        }

        private bool BlueArchiveBattleIndestructible(int slot)
            => Has(slot) && Zone(slot) == Z.Monster && cards[slot].up &&
               cards[slot].card.id == BaHina && !HasChange(slot, Change.Silence);

        private bool BlueArchiveCannotTarget(int player, int slot)
        {
            if (!Has(slot) || !Field(Zone(slot)) || !cards[slot].up) return false;
            // 16003 Abi-Eshuh Toki (1): untargetable while face-up in Monster/BackRow
            if (cards[slot].card.id == BaAbiEshuhToki && !HasChange(slot, Change.Silence)) return true;
            return false;
        }

        private bool BlueArchiveCannotDestroy(int slot, bool battle)
        {
            if (!Has(slot) || !Field(Zone(slot)) || !cards[slot].up) return false;
            ref readonly var c = ref cards.Read(slot);
            // 6034 Hina (2): cannot be destroyed by battle or card effects
            if (c.card.id == BaHina && !HasChange(slot, Change.Silence)) return true;
            // 16003 Abi-Eshuh Toki (1): your BackRow monster cards cannot be destroyed
            if (c.zone == Z.BackRow && c.card.type.Contains("Monster"))
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var tok = ref cards.Read(i);
                    if (tok.player == c.player && Field(tok.zone) && tok.up &&
                        tok.card.id == BaAbiEshuhToki && !HasChange(i, Change.Silence))
                        return true;
                }
            }
            // 65910 Benedictio (1): Tea Party cards you control cannot be destroyed by card effects this turn
            if (!battle && HasBaTag(c.card, BaTeaParty))
            {
                int shieldTurn = c.player == 0 ? baBenedictioShieldTurn0 : baBenedictioShieldTurn1;
                if (shieldTurn == Turn) return true;
            }
            return false;
        }

        private bool BlueArchiveReplacesDestruction(int slot)
        {
            if (!Has(slot) || !Field(Zone(slot)) || !cards[slot].up) return false;
            ref readonly var c = ref cards.Read(slot);
            if (!c.card.type.Contains("Monster") || !HasBaTag(c.card, BaTeaParty)) return false;
            int owner = c.player;
            if (used.Contains((owner, BaNoblesse, "replaceDestruction", Limit.NameTurn))) return false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var g = ref cards.Read(i);
                if (g.player == owner && g.zone == Z.Graveyard && g.card.id == BaNoblesse &&
                    CanMove(i, Z.Banished, MoveReason.Banish))
                {
                    used.Add((owner, BaNoblesse, "replaceDestruction", Limit.NameTurn));
                    Move(i, Z.Banished, MoveReason.Banish);
                    return true;
                }
            }
            return false;
        }

        private bool BlueArchiveImmune(int slot, int source)
        {
            if (baBypassImmunity || !Has(slot) || Zone(slot) != Z.Monster || !cards[slot].up || !Has(source)) return false;
            ref readonly var target = ref cards.Read(slot);
            ref readonly var src = ref cards.Read(source);
            bool srcMonster = src.card.type.Contains("Monster") && Zone(source) != Z.BackRow;
            bool srcSpell = src.card.type == "Spell Card";
            bool srcTrap = src.card.type == "Trap Card";

            // 6022 Mika (1): immune to monster effects
            if (target.card.id == BaMika && !HasChange(slot, Change.Silence) && srcMonster)
                return true;

            // 6021 Nagisa (2): Trinity monsters in Monster Zone are immune to Spell effects if you have S+X+L in Field/GY
            if (srcSpell && IsBaTag(slot, BaTrinity) && ControlsActiveNagisa(target.player) && PlayerHasSXL(target.player))
                return true;

            // 65915 EAT OR DIE (2): Gourmet Research monsters with modified ATK/DEF/Level are immune to Spell/Trap effects
            if ((srcSpell || srcTrap) && HasBaTag(target.card, BaGourmet) && IsStatOrCostModified(slot))
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var s = ref cards.Read(i);
                    if (s.player == target.player && s.zone == Z.BackRow && s.up &&
                        s.card.id == BaEatOrDie && !HasChange(i, Change.Silence))
                        return true;
                }
            }
            return false;
        }

        private bool ControlsActiveNagisa(int player)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && Field(c.zone) && c.up && c.card.id == BaNagisa && !HasChange(i, Change.Silence))
                    return true;
            }
            return false;
        }

        private bool PlayerHasSXL(int player)
        {
            bool s = false, x = false, l = false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || (c.zone != Z.Monster && c.zone != Z.Graveyard)) continue;
                if (c.zone == Z.Monster && !c.up) continue;
                var rk = c.card.recipe?.kind;
                if (rk == MaterialKind.Synchro) s = true;
                else if (rk == MaterialKind.Xyz) x = true;
                else if (rk == MaterialKind.Link) l = true;
            }
            return s && x && l;
        }

        private bool IsStatOrCostModified(int slot)
        {
            if (!Has(slot) || Zone(slot) != Z.Monster) return false;
            ref readonly var c = ref cards.Read(slot);
            if (Attack(slot) != c.card.atk) return true;
            if (c.card.linkRating == 0 && Defense(slot) != c.card.def) return true;
            if (CardCost(slot) != CardBaseCost(c.card)) return true;
            return false;
        }

        private bool BlueArchiveAttackAllowed(int attacker, int defender)
        {
            int atkPlayer = Controller(attacker);
            int defPlayer = 1 - atkPlayer;
            // 6016 Mine (2): attack redirection — opponent must attack face-up Mine if present
            if (defender < 0 || cards[defender].card.id != BaMine)
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var m = ref cards.Read(i);
                    if (m.player == defPlayer && m.zone == Z.Monster && m.up &&
                        m.card.id == BaMine && !HasChange(i, Change.Silence))
                        return false;
                }
            }
            // 6034 Hina (2): Single Attack (単体攻撃) — while you control face-up Hina, only Hina can attack
            if (cards[attacker].card.id != BaHina)
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var h = ref cards.Read(i);
                    if (h.player == atkPlayer && h.zone == Z.Monster && h.up &&
                        h.card.id == BaHina && !HasChange(i, Change.Silence))
                        return false;
                }
            }
            return true;
        }

        private bool BlueArchiveCanSpecial(int player, Card card, Z from)
        {
            if ((baNoSummonLockMask & (1 << player)) != 0) return false;
            if ((baMillenniumLockMask & (1 << player)) != 0 && !HasBaTag(card, BaMillennium)) return false;
            if (from == Z.ExtraDeck)
            {
                if ((baFairyExLockMask & (1 << player)) != 0 && card.race != "Fairy") return false;
                if ((baXyzExLockMask & (1 << player)) != 0 && card.recipe?.kind != MaterialKind.Xyz) return false;
                if ((baCost369LockMask & (1 << player)) != 0)
                {
                    int cost = CardBaseCost(card);
                    if (cost != 3 && cost != 6 && cost != 9) return false;
                }
            }
            return true;
        }

        private bool BlueArchiveCanNormal(int player)
            => (baNoSummonLockMask & (1 << player)) == 0;

        private bool BlueArchiveMaterialAllowed(int slot)
            => !Has(slot) || !cards[slot].ba.noMaterial;

        private bool BlueArchiveRecipeGroupValid(int summon, IReadOnlyList<int> slots)
        {
            if (!Has(summon)) return true;
            int id = cards[summon].card.id;
            // 16003 Abi-Eshuh Toki: must include 6003 Toki Special Summoned from BackRow
            if (id == BaAbiEshuhToki)
            {
                bool hasBackRowToki = false;
                for (int i = 0; i < slots.Count; i++)
                    if (cards[slots[i]].card.id == BaToki && cards[slots[i]].ba.fromBackRow)
                    { hasBackRowToki = true; break; }
                if (!hasBackRowToki) return false;
            }
            // 6013 Tsurugi: non-Extra Level 3 monsters x3
            if (id == BaTsurugi)
            {
                for (int i = 0; i < slots.Count; i++)
                    if (cards[slots[i]].card.recipe != null) return false;
            }
            // 6016 Mine: non-Extra monsters x3 including Remedial Knights
            if (id == BaMine)
            {
                for (int i = 0; i < slots.Count; i++)
                    if (cards[slots[i]].card.recipe != null) return false;
            }
            // 6019 Sakurako: Sisterhood Tuner + non-Extra Level 3 monsters
            if (id == BaSakurako)
            {
                for (int i = 0; i < slots.Count; i++)
                    if (!IsTuner(slots[i]) && (cards[slots[i]].card.recipe != null || Level(slots[i]) != 3))
                        return false;
            }
            return true;
        }

        private bool BlueArchiveSetTurnAllowed(int player, int source)
        {
            if (!Has(source) || cards[source].card.id != BaDressCode) return false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == 1 - player && c.zone == Z.Graveyard && c.card.type.Contains("Monster"))
                    return true;
            }
            return false;
        }

        private bool BlueArchiveBlockedActivation(int source, DuelAbility a)
        {
            if (!Has(source)) return false;
            ref readonly var c = ref cards.Read(source);
            if (c.ba.cannotActivate && Zone(source) == Z.BackRow && !c.up) return true;
            if (c.ba.noSummonTrigger && a.timing == Timing.Trigger &&
                (a.on == DuelEvent.Summoned || a.on == DuelEvent.Special) && a.eventSelf)
                return true;
            return false;
        }

        private bool BlueArchiveHandTrapAllowed(int player, int source)
        {
            if (!Has(source) || cards[source].card.id != BaRationalist) return false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.BackRow && c.up &&
                    c.card.linkRating > 0 && HasBaTag(c.card, BaSeminar))
                    return true;
            }
            return false;
        }

        private bool BlueArchiveCanOverlay(int player, int summon, int host)
        {
            if (!Has(summon) || !Has(host)) return false;
            // 6030 Kasumi: once per turn, if Hot Springs Dept S/T is on either field, overlay on 1 Level 6 Fiend
            if (cards[summon].card.id == BaKasumi)
            {
                int usedTurn = player == 0 ? baKasumiAltTurn0 : baKasumiAltTurn1;
                if (usedTurn == Turn || !AnyFieldBaSpellTrap(BaHotSprings)) return false;
                ref readonly var h = ref cards.Read(host);
                return h.player == player && h.zone == Z.Monster && h.up &&
                    h.card.race == "Fiend" && Level(host) == 6 && BlueArchiveMaterialAllowed(host);
            }
            return false;
        }

        private void BlueArchiveOnOverlay(int player, int summon)
        {
            if (Has(summon) && cards[summon].card.id == BaKasumi)
            {
                if (player == 0) baKasumiAltTurn0 = Turn;
                else baKasumiAltTurn1 = Turn;
            }
        }

        private void CollectBlueArchiveProcedures(int player, List<SummonOffer> result)
        {
            if (chain.Count != 0 || CurrentPhase != Phase.Main || player != ActivePlayer) return;
            // 6034 Hina alt Xyz: once per turn, if 5+ cards destroyed this turn, destroy 1+ non-Prefect Gehenna cards you control
            if (turnDestroyedCount >= 5)
            {
                int usedTurn = player == 0 ? baHinaAltTurn0 : baHinaAltTurn1;
                if (usedTurn != Turn)
                {
                    for (int s = 0; s < Count; s++)
                    {
                        ref readonly var c = ref cards.Read(s);
                        if (c.player != player || c.zone != Z.ExtraDeck || c.card.id != BaHina) continue;
                        if (!CanSpecial(player, c.card, Z.ExtraDeck)) continue;
                        var candidates = new List<int>();
                        for (int k = 0; k < Count; k++)
                        {
                            ref readonly var f = ref cards.Read(k);
                            if (f.player == player && Field(f.zone) && f.up &&
                                HasBaTag(f.card, BaGehenna) && !HasBaTag(f.card, BaPrefect) &&
                                CanMove(k, Z.Graveyard, MoveReason.Destroy))
                                candidates.Add(k);
                        }
                        if (candidates.Count > 0 && Placement(player, true, false, candidates) >= 0)
                        {
                            // Offer destroying 1 card (each single candidate) plus all candidates as a fast option
                            for (int i = 0; i < candidates.Count; i++)
                                result.Add(new SummonOffer(s, false, new[] { candidates[i] }));
                            if (candidates.Count > 1)
                                result.Add(new SummonOffer(s, false, candidates.ToArray()));
                        }
                        break;
                    }
                }
            }
        }

        private bool TryBlueArchiveProcedure(int player, int summon, IReadOnlyList<int> slots, int position)
        {
            if (!Has(summon) || cards[summon].card.id != BaHina || Zone(summon) != Z.ExtraDeck ||
                Controller(summon) != player || slots == null || slots.Count == 0) return false;
            if (turnDestroyedCount < 5 || (player == 0 ? baHinaAltTurn0 : baHinaAltTurn1) == Turn) return false;
            if (!CanSpecial(player, cards[summon].card, Z.ExtraDeck)) return false;
            for (int i = 0; i < slots.Count; i++)
            {
                int k = slots[i];
                if (!Has(k) || Controller(k) != player || !Field(Zone(k)) || !cards[k].up ||
                    !HasBaTag(cards[k].card, BaGehenna) || HasBaTag(cards[k].card, BaPrefect) ||
                    !CanMove(k, Z.Graveyard, MoveReason.Destroy))
                    return false;
            }
            if (Placement(player, true, false, slots, position) < 0) return false;
            if (player == 0) baHinaAltTurn0 = Turn;
            else baHinaAltTurn1 = Turn;
            events.Clear();
            moveBatch++;
            for (int i = 0; i < slots.Count; i++)
                Move(slots[i], Z.Graveyard, MoveReason.Destroy);
            return Move(summon, Z.Monster, MoveReason.Summon, player, procedure: true, position: position);
        }

        private void BlueArchiveMove(int slot, Z from, Z to, MoveReason reason, bool battle, bool extraMaterial)
        {
            if (reason == MoveReason.Destroy)
            {
                turnDestroyedCount++;
                // 6013 Tsurugi (3): whenever a card is destroyed, gain 300 LP and +300 ATK
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var t = ref cards.Read(i);
                    if (t.zone == Z.Monster && t.up && t.card.id == BaTsurugi && !HasChange(i, Change.Silence))
                    {
                        Adjust(t.player, 300);
                        modifiers.Add(new Modifier
                        {
                            slot = i,
                            source = i,
                            action = new ModifyAction { change = Change.Attack, amount = 300, duration = Duration.UntilLeaves },
                            amount = 300,
                            expires = int.MaxValue
                        });
                    }
                }
            }
            if (reason == MoveReason.Summon || reason == MoveReason.Normal)
            {
                int p = Controller(slot);
                if (p == 0) baSummonsTurn0++;
                else baSummonsTurn1++;
            }
            var c = cards[slot];
            if (to == Z.Monster && reason == MoveReason.Summon)
            {
                c.ba.fromBackRow = from == Z.BackRow;
                c.ba.fromGrave = from == Z.Graveyard;
            }
            else if (!Field(to))
            {
                bool linkMat = extraMaterial && from == Z.Monster && to == Z.Graveyard;
                c.ba = default;
                c.ba.linkMaterialUsed = linkMat;
            }
            cards[slot] = c;
        }

        private void BlueArchivePhase(Phase phase, bool nextTurn)
        {
            if (nextTurn)
            {
                turnDestroyedCount = 0;
                baSummonsTurn0 = baSummonsTurn1 = 0;
                baCost369LockMask = baFairyExLockMask = baXyzExLockMask = 0;
                baNoSummonLockMask = baMillenniumLockMask = 0;
            }
            if (phase == Phase.Standby && baNagisaPendingMask != 0)
            {
                for (int p = 0; p < 2; p++)
                {
                    if ((baNagisaPendingMask & (1 << p)) == 0) continue;
                    baNagisaPendingMask &= ~(1 << p);
                    // 6021 Nagisa (1) delayed Standby resolution:
                    // 1. Special Summon 1 monster from GY
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var g = ref cards.Read(i);
                        if (g.player == p && g.zone == Z.Graveyard && g.card.type.Contains("Monster") &&
                            CanMove(i, Z.Monster, MoveReason.Summon) && CanSpecial(p, g.card, Z.Graveyard))
                        {
                            Move(i, Z.Monster, MoveReason.Summon, p);
                            break;
                        }
                    }
                    // 2. Draw 1
                    Draw(p, 1);
                    // 3. Fusion Summon 1 Tea Party Fusion using Deck/Field monsters
                    ExecuteNagisaStandbyFusion(p);
                }
            }
            if (phase == Phase.End)
            {
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var c = ref cards.Read(i);
                    if (!Field(c.zone) || c.ba.endAction == 0) continue;
                    byte act = c.ba.endAction;
                    if (act == 1) Move(i, Z.Deck, MoveReason.Move);
                    else if (act == 2) Move(i, Z.Banished, MoveReason.Banish);
                    else if (act == 3) Move(i, Z.Graveyard, MoveReason.Destroy);
                    else if (act == 4 && ActivePlayer != c.player) Move(i, Z.None, MoveReason.Move);
                }
            }
        }

        private void ExecuteNagisaStandbyFusion(int player)
        {
            for (int f = 0; f < Count; f++)
            {
                ref readonly var fc = ref cards.Read(f);
                if (fc.player != player || fc.zone != Z.ExtraDeck || !HasBaTag(fc.card, BaTeaParty) ||
                    fc.card.recipe?.kind != MaterialKind.Fusion || !CanSpecial(player, fc.card, Z.ExtraDeck))
                    continue;
                int exMat = -1, m1 = -1, m2 = -1;
                for (int k = 0; k < Count; k++)
                {
                    ref readonly var m = ref cards.Read(k);
                    if (m.player != player || (m.zone != Z.Monster && m.zone != Z.Deck) ||
                        !m.card.type.Contains("Monster") || !IsBaTag(k, BaTrinity)) continue;
                    if (m.zone == Z.Monster && !m.up) continue;
                    if (exMat < 0 && m.card.recipe != null) exMat = k;
                    else if (m1 < 0) m1 = k;
                    else if (m2 < 0) { m2 = k; break; }
                }
                if (exMat >= 0 && m1 >= 0 && m2 >= 0)
                {
                    Move(exMat, Z.Graveyard, MoveReason.Move, fusionMaterial: true);
                    Move(m1, Z.Graveyard, MoveReason.Move, fusionMaterial: true);
                    Move(m2, Z.Graveyard, MoveReason.Move, fusionMaterial: true);
                    Move(f, Z.Monster, MoveReason.Summon, player, procedure: true);
                    Shuffle(player);
                    return;
                }
            }
        }

        private int SpawnBlueArchiveToken(int tokenId, int owner, int controller, Z zone, bool faceUp = true, byte endAction = 0)
        {
            if (zone == Z.Monster && Placement(controller, false, false) < 0) return -1;
            if (zone == Z.BackRow && FreeBackRow(controller) <= 0) return -1;
            var def = catalog.GetDefinition(tokenId);
            int slot = EraGenerate(def, owner);
            if (!Move(slot, zone, zone == Z.Monster ? MoveReason.Summon : MoveReason.Move, controller))
                return -1;
            var c = cards[slot];
            c.up = faceUp;
            if (endAction != 0) c.ba.endAction = endAction;
            cards[slot] = c;
            return slot;
        }

        private int FreeBackRow(int player)
        {
            int usedSlots = 0;
            for (int i = 0; i < Count; i++)
                if (cards.Read(i).player == player && cards.Read(i).zone == Z.BackRow && !IsFieldSpell(i))
                    usedSlots++;
            return Math.Max(0, 5 - usedSlots);
        }

        private bool AttachTopDeckToXyz(int player, int xyzSlot)
        {
            if (!Has(xyzSlot) || Zone(xyzSlot) != Z.Monster) return false;
            for (int i = 0; i < deck.Count; i++)
            {
                int slot = deck[i];
                if (Controller(slot) == player)
                    return Move(slot, Z.Attached, MoveReason.Move, parent: xyzSlot);
            }
            return false;
        }

        private int CountAttachedMaterials(int xyzSlot)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
                if (cards.Read(i).zone == Z.Attached && cards.Read(i).parent == xyzSlot) count++;
            return count;
        }

        private bool BlueArchiveAvailable(int player, int source, DuelAbility a)
        {
            if (Has(source))
            {
                int cid = cards[source].card.id;
                if (cid == BaRationalist && Zone(source) == Z.Hand && !BlueArchiveHandTrapAllowed(player, source))
                    return false;
                if (cid is BaKoyuki or BaNoa or BaYuuka or BaRio && a.id == "linkMaterialPlace" &&
                    !cards[source].ba.linkMaterialUsed)
                    return false;
                if (cid == BaIchika && a.id == "revive")
                {
                    bool hasMonster = false;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var m = ref cards.Read(i);
                        if (m.player != player || m.zone != Z.Monster) continue;
                        if (!m.up || CardCost(i) != 3) return false;
                        hasMonster = true;
                    }
                    if (!hasMonster) return false;
                }
                if (cid == BaNeru && a.id == "summonFromFive")
                {
                    if (FreeBackRow(player) > 0) return false;
                }
            }
            if (a.steps == null || a.steps.Count == 0 || a.steps[0] is not BlueArchiveAction ba) return true;
            switch (ba.kind)
            {
                case BlueArchiveKind.HasumiSpecial:
                    return CanSpecial(player, cards[source].card, Zone(source)) && HasHasumiCost(player, source);
                case BlueArchiveKind.IchikaSummonToken:
                    return Zone(source) == Z.Monster && !cards[source].defending && cards[source].up &&
                           ExistsDeckFilter(player, c => HasBaTag(c, BaJtf) && c.type.Contains("Monster") && c.id != BaIchika);
                case BlueArchiveKind.GladiolusAttach:
                    return CountGraveCost3(player) >= 2;
                case BlueArchiveKind.BenedictioPlace:
                    return ExistsGrave(player, BaJtf) && ExistsGrave(player, BaRemedial) && ExistsGrave(player, BaSisterhood) &&
                           FreeBackRow(player) > 0 && FindUncontrolledTeaPartyExtra(player) >= 0;
                case BlueArchiveKind.BenedictioJudgment:
                {
                    int bit = 1 << player;
                    if ((baOncePerDuelMask & bit) != 0) return false;
                    int turnSummons = ActivePlayer == 0 ? baSummonsTurn0 : baSummonsTurn1;
                    if (turnSummons < 3 || FreeBackRow(player) <= 0) return false;
                    bool has4kFairy = false, hasFairyFusion = false;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != player || c.zone != Z.Monster || !c.up || c.card.race != "Fairy") continue;
                        if (Attack(i) >= 4000) has4kFairy = true;
                        if (c.card.recipe?.kind == MaterialKind.Fusion) hasFairyFusion = true;
                    }
                    return has4kFairy && hasFairyFusion;
                }
                case BlueArchiveKind.DestroyerReset:
                {
                    int bit = 1 << (2 + player);
                    if ((baOncePerDuelMask & bit) != 0) return false;
                    int count = 0;
                    for (int i = 0; i < Count; i++)
                        if (i != source && cards.Read(i).player == player && cards.Read(i).zone == Z.Graveyard &&
                            HasBaTag(cards.Read(i).card, BaGehenna)) count++;
                    return count >= 5 && FreeBackRow(player) > 0;
                }
                case BlueArchiveKind.DestroyerSummonHina:
                    return FindExtraById(player, BaHina) >= 0 && ExistsFieldBaMonster(player, BaGehenna);
                case BlueArchiveKind.HinaFloat:
                    return FindGraveOrBanishedById(player, BaHina) >= 0;
                case BlueArchiveKind.NoblesseFusion:
                    return CanNoblesseFusion(player);
                case BlueArchiveKind.NagisaPeekHand:
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).player == 1 - player && cards.Read(i).zone == Z.Hand) return true;
                    return false;
                default:
                    return true;
            }
        }

        private bool HasHasumiCost(int player, int source)
        {
            int total = 0, fairies = 0;
            for (int i = 0; i < Count; i++)
            {
                if (i == source) continue;
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.Hand)
                {
                    total++;
                    if (c.card.type.Contains("Monster") && c.card.race == "Fairy") fairies++;
                }
            }
            return total >= 2 && fairies >= 1;
        }

        private bool ExistsDeckFilter(int player, Func<Card, bool> pred)
        {
            foreach (int s in deck)
                if (Controller(s) == player && pred(cards[s].card)) return true;
            return false;
        }

        private int CountGraveCost3(int player)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.Graveyard && c.card.type.Contains("Monster") &&
                    CardBaseCost(c.card) == 3) count++;
            }
            return count;
        }

        private bool ExistsGrave(int player, string tag)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.Graveyard && c.card.type.Contains("Monster") && HasBaTag(c.card, tag))
                    return true;
            }
            return false;
        }

        private int FindUncontrolledTeaPartyExtra(int player)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.ExtraDeck && HasBaTag(c.card, BaTeaParty) &&
                    !ControlsCardIdAnyZone(player, c.card.id))
                    return i;
            }
            return -1;
        }

        private bool ControlsCardIdAnyZone(int player, int id)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && Field(c.zone) && c.up && c.card.id == id) return true;
            }
            return false;
        }

        private int FindExtraById(int player, int id)
        {
            for (int i = 0; i < Count; i++)
                if (cards.Read(i).player == player && cards.Read(i).zone == Z.ExtraDeck && cards.Read(i).card.id == id)
                    return i;
            return -1;
        }

        private int FindGraveOrBanishedById(int player, int id)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && (c.zone == Z.Graveyard || c.zone == Z.Banished) && c.card.id == id)
                    return i;
            }
            return -1;
        }

        private bool ExistsFieldBaMonster(int player, string tag)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.Monster && c.up && IsBaTag(i, tag)) return true;
            }
            return false;
        }

        private bool CanNoblesseFusion(int player)
        {
            bool hasFusion = false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player == player && c.zone == Z.ExtraDeck && HasBaTag(c.card, BaTeaParty) &&
                    c.card.recipe?.kind == MaterialKind.Fusion && CanSpecial(player, c.card, Z.ExtraDeck))
                { hasFusion = true; break; }
            }
            if (!hasFusion) return false;
            int ex = 0, nonEx = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || (c.zone != Z.Hand && c.zone != Z.Monster) ||
                    !c.card.type.Contains("Monster") || !IsBaTag(i, BaTrinity)) continue;
                if (c.zone == Z.Monster && !c.up) continue;
                if (c.card.recipe != null) ex++;
                else nonEx++;
            }
            return ex >= 1 && (ex + nonEx) >= 3;
        }

        private bool ResolveBlueArchive(ref Link link, BlueArchiveAction ba, int choice, bool? accept)
        {
            int p = link.player;
            int src = link.source;
            switch (ba.kind)
            {
                case BlueArchiveKind.AbiEshuhToggle:
                {
                    if (Zone(src) == Z.Monster)
                        link.previous = Move(src, Z.BackRow, MoveReason.Move);
                    else if (Zone(src) == Z.BackRow && Move(src, Z.Monster, MoveReason.Summon, p))
                    {
                        var c = cards[src];
                        c.ba.pierceTurn = Turn;
                        cards[src] = c;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.KarinLock:
                    baMillenniumLockMask |= 1 << p;
                    link.previous = true;
                    return true;
                case BlueArchiveKind.AkaneDestroyOrBurn:
                {
                    int oppBack = -1;
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).player == 1 - p && cards.Read(i).zone == Z.BackRow &&
                            CanMove(i, Z.Graveyard, MoveReason.Destroy))
                        { oppBack = i; break; }
                    if (oppBack >= 0) link.previous = Move(oppBack, Z.Graveyard, MoveReason.Destroy);
                    else link.previous = Adjust(1 - p, -800);
                    return true;
                }
                case BlueArchiveKind.TokiPlaceOrSummon:
                {
                    if (Zone(src) == Z.Graveyard && Move(src, Z.BackRow, MoveReason.Move))
                    {
                        link.previous = true;
                        bool hasLink4 = false;
                        for (int i = 0; i < Count; i++)
                            if (cards.Read(i).player == p && cards.Read(i).zone == Z.Monster && cards.Read(i).up &&
                                cards.Read(i).card.linkRating >= 4) { hasLink4 = true; break; }
                        if (hasLink4 && CanSpecial(p, cards[src].card, Z.BackRow))
                            Move(src, Z.Monster, MoveReason.Summon, p);
                    }
                    return true;
                }
                case BlueArchiveKind.NeruBoostAndNegate:
                {
                    if (Zone(src) == Z.Monster && cards[src].up)
                    {
                        modifiers.Add(new Modifier
                        {
                            slot = src,
                            source = src,
                            action = new ModifyAction { change = Change.Attack, amount = 1000, duration = Duration.Turn },
                            amount = 1000,
                            expires = Turn
                        });
                        link.previous = true;
                        if (cards[src].ba.fromBackRow)
                        {
                            for (int i = 0; i < Count; i++)
                            {
                                ref readonly var opp = ref cards.Read(i);
                                if (opp.player == 1 - p && opp.zone == Z.Monster && opp.up && !HasChange(i, Change.Silence))
                                {
                                    baBypassImmunity = true;
                                    Modify(i, src, new ModifyAction { change = Change.Silence, duration = Duration.Turn });
                                    baBypassImmunity = false;
                                    break;
                                }
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.NeruDestroyUpToCC:
                {
                    int limit = CountBaMonsterCards(p, BaCC);
                    int destroyed = 0;
                    for (int i = 0; i < Count && destroyed < limit; i++)
                    {
                        ref readonly var opp = ref cards.Read(i);
                        if (opp.player == 1 - p && Field(opp.zone) && CanMove(i, Z.Graveyard, MoveReason.Destroy))
                            if (Move(i, Z.Graveyard, MoveReason.Destroy)) destroyed++;
                    }
                    link.previous = destroyed > 0;
                    return true;
                }
                case BlueArchiveKind.KoyukiSummonToOpponent:
                {
                    if (Zone(src) == Z.BackRow && Move(src, Z.Monster, MoveReason.Summon, 1 - p, summonedBy: p))
                    {
                        Modify(src, src, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                        var c = cards[src];
                        c.ba.noMaterial = true;
                        cards[src] = c;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.RioSwap:
                {
                    int t = link.target;
                    if (Has(t) && StillHere(t, link.targetVersion) && Zone(t) == Z.BackRow &&
                        Move(t, Z.Monster, MoveReason.Summon, p))
                    {
                        var sc = cards[t];
                        sc.ba.costDelta = -1;
                        cards[t] = sc;
                        link.previous = true;
                        for (int i = 0; i < Count; i++)
                        {
                            if (i == t) continue;
                            ref readonly var m = ref cards.Read(i);
                            if (m.player == p && m.zone == Z.Monster && m.up && FreeBackRow(p) > 0)
                            { Move(i, Z.BackRow, MoveReason.Move); break; }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.RapidActionPlace:
                {
                    bool oppHasCard = false;
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).player == 1 - p && Field(cards.Read(i).zone)) { oppHasCard = true; break; }
                    int maxPlace = oppHasCard ? 2 : 1;
                    int placed = 0;
                    for (int i = 0; i < Count && placed < maxPlace && FreeBackRow(p) > 0; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != p || !c.card.type.Contains("Monster") || !HasBaTag(c.card, BaMillennium)) continue;
                        if (c.zone != Z.Deck && c.zone != Z.Graveyard && !(c.zone == Z.Monster && c.up)) continue;
                        bool fromDeck = c.zone == Z.Deck;
                        if (Move(i, Z.BackRow, MoveReason.Move))
                        {
                            placed++;
                            if (fromDeck) Shuffle(p);
                        }
                    }
                    link.previous = placed > 0;
                    return true;
                }
                case BlueArchiveKind.IchikaSummonToken:
                {
                    if (Zone(src) == Z.Monster && !cards[src].defending)
                    {
                        var c = cards[src];
                        c.defending = true;
                        cards[src] = c;
                        foreach (int s in deck)
                        {
                            if (Controller(s) == p && HasBaTag(cards[s].card, BaJtf) &&
                                cards[s].card.type.Contains("Monster") && cards[s].card.id != BaIchika)
                            {
                                Move(s, Z.Graveyard, MoveReason.Move);
                                Shuffle(p);
                                SpawnBlueArchiveToken(BaJtfToken, p, p, Z.Monster);
                                link.previous = true;
                                break;
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.HasumiSpecial:
                {
                    int fairy = -1, other = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        if (i == src) continue;
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != p || c.zone != Z.Hand) continue;
                        if (fairy < 0 && c.card.type.Contains("Monster") && c.card.race == "Fairy") fairy = i;
                        else if (other < 0) other = i;
                    }
                    if (fairy < 0 || other < 0) return true;
                    bool discardedHasumi = cards[fairy].card.id == BaHasumi || cards[other].card.id == BaHasumi;
                    Move(fairy, Z.Graveyard, MoveReason.Move);
                    Move(other, Z.Graveyard, MoveReason.Move);
                    if (discardedHasumi) Adjust(p, -(Life(p) / 2));
                    if (Move(src, Z.Monster, MoveReason.Summon, p))
                    {
                        baFairyExLockMask |= 1 << p;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.TsurugiDeckDestroy:
                {
                    for (int side = 0; side < 2; side++)
                    {
                        int targetPlayer = side == 0 ? p : 1 - p;
                        for (int i = 0; i < deck.Count; i++)
                        {
                            int s = deck[i];
                            if (Controller(s) == targetPlayer && cards[s].card.type.Contains("Monster"))
                            {
                                Move(s, Z.Graveyard, MoveReason.Destroy);
                                Shuffle(targetPlayer);
                                break;
                            }
                        }
                    }
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.TsurugiPopChain:
                {
                    int t = link.target;
                    if (Has(t) && StillHere(t, link.targetVersion) && Move(t, Z.Graveyard, MoveReason.Destroy))
                    {
                        link.previous = true;
                        // Optional: detach 1 more Xyz material to destroy 1 opponent BackRow card
                        int mat = -1, oppBack = -1;
                        for (int i = 0; i < Count; i++)
                            if (cards.Read(i).zone == Z.Attached && cards.Read(i).parent == src) { mat = i; break; }
                        for (int i = 0; i < Count; i++)
                            if (cards.Read(i).player == 1 - p && cards.Read(i).zone == Z.BackRow &&
                                CanMove(i, Z.Graveyard, MoveReason.Destroy)) { oppBack = i; break; }
                        if (mat >= 0 && oppBack >= 0 && Move(mat, Z.Graveyard, MoveReason.Move))
                            Move(oppBack, Z.Graveyard, MoveReason.Destroy);
                    }
                    return true;
                }
                case BlueArchiveKind.HanaeReviveBounce:
                {
                    if (Move(src, Z.Monster, MoveReason.Summon, p))
                    {
                        link.previous = true;
                        for (int i = 0; i < Count; i++)
                        {
                            ref readonly var m = ref cards.Read(i);
                            if (m.zone == Z.Monster && m.up && m.ba.fromGrave && CanMove(i, Z.Deck, MoveReason.Move))
                            {
                                Move(i, Z.Deck, MoveReason.Move);
                                Shuffle(m.owner);
                                break;
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.MineRevive:
                {
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var g = ref cards.Read(i);
                        if (g.zone != Z.Graveyard || !g.card.type.Contains("Monster") || g.card.id == BaMine) continue;
                        if (!CanSpecial(p, g.card, Z.Graveyard)) continue;
                        bool nonLight = g.card.attribute != CardAttribute.LIGHT;
                        if (Move(i, Z.Monster, MoveReason.Summon, p, forcedDefense: true))
                        {
                            var c = cards[i];
                            c.preventAttackTurn = Turn;
                            c.ba.endAction = 1; // return to Deck at End Phase
                            cards[i] = c;
                            if (nonLight)
                                Modify(i, src, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                            link.previous = true;
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.MariSummonLv3:
                {
                    baCost369LockMask |= 1 << p;
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && cards[s].card.type.Contains("Monster") &&
                            cards[s].card.level == 3 && CanSpecial(p, cards[s].card, Z.Deck))
                        {
                            if (Move(s, Z.Monster, MoveReason.Summon, p))
                            {
                                var c = cards[s];
                                c.ba.noSummonTrigger = true;
                                c.ba.endAction = 1;
                                cards[s] = c;
                                Shuffle(p);
                                link.previous = true;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.HinataSearchLock:
                {
                    baCost369LockMask |= 1 << p;
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && cards[s].card.type == "Spell Card" && HasBaTag(cards[s].card, BaTrinity))
                        {
                            if (Move(s, Z.Hand, MoveReason.Move)) { Shuffle(p); link.previous = true; }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.SakurakoReduceAndSearch:
                {
                    baCost369LockMask |= 1 << p;
                    if (Zone(src) == Z.Monster)
                    {
                        var c = cards[src];
                        c.ba.costFixed = 3;
                        cards[src] = c;
                    }
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && HasBaTag(cards[s].card, BaTrinity))
                        {
                            if (Move(s, Z.Hand, MoveReason.Move)) { Shuffle(p); link.previous = true; }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.SakurakoSteal:
                {
                    int t = link.target;
                    if (Has(t) && StillHere(t, link.targetVersion) && Zone(t) == Z.Monster && Controller(t) != p &&
                        Placement(p, false, false) >= 0)
                    {
                        var c = cards[t];
                        c.player = p;
                        c.position = Placement(p, false, false);
                        c.originalAttack = 0;
                        c.originalDefense = 0;
                        c.ba.costFixed = 3;
                        c.ba.trinityTag = true;
                        cards[t] = c;
                        Modify(t, src, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.SeiaNegateOrDestroy:
                {
                    bool hasOtherTea = false;
                    for (int i = 0; i < Count; i++)
                        if (i != src && cards.Read(i).player == p && Field(cards.Read(i).zone) &&
                            cards.Read(i).up && cards.Read(i).card.type.Contains("Monster") &&
                            HasBaTag(cards.Read(i).card, BaTeaParty) && cards.Read(i).card.id != BaSeia)
                        { hasOtherTea = true; break; }
                    link.previous = Negate(false, hasOtherTea, false, false);
                    return true;
                }
                case BlueArchiveKind.SeiaRecycleDraw:
                {
                    int returned = 0;
                    for (int i = 0; i < Count && returned < 3; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player == p && (c.zone == Z.Graveyard || c.zone == Z.Banished) &&
                            HasBaTag(c.card, BaTrinity))
                        {
                            if (Move(i, Z.Deck, MoveReason.Move))
                            {
                                // Move to top of Deck (index 0)
                                deck.Remove(i);
                                deck.Insert(0, i);
                                returned++;
                            }
                        }
                    }
                    if (returned > 0) link.previous = Draw(p, 1);
                    return true;
                }
                case BlueArchiveKind.NagisaSchedule:
                {
                    if (Zone(src) == Z.Monster && Move(src, Z.BackRow, MoveReason.Move))
                    {
                        baNagisaPendingMask |= 1 << p;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.NagisaPeekHand:
                {
                    for (int i = 0; i < Count; i++)
                    {
                        if (cards.Read(i).player == 1 - p && cards.Read(i).zone == Z.Hand)
                        {
                            var c = cards[i];
                            c.revealed = Turn;
                            cards[i] = c;
                        }
                    }
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.MikaDeployAndSend:
                {
                    if (Zone(src) == Z.BackRow && Move(src, Z.Monster, MoveReason.Summon, p))
                    {
                        link.previous = true;
                        for (int i = 0; i < Count; i++)
                        {
                            if (i == src) continue;
                            ref readonly var f = ref cards.Read(i);
                            if (f.player == 1 - p && Field(f.zone))
                            {
                                baBypassImmunity = true;
                                Move(i, Z.Graveyard, MoveReason.Move, ruleMove: true);
                                baBypassImmunity = false;
                                break;
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.GladiolusMillHeal:
                {
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && cards[s].card.type.Contains("Monster") && HasBaTag(cards[s].card, BaTrinity))
                        {
                            int heal = Math.Max(cards[s].card.atk, cards[s].card.def);
                            if (Move(s, Z.Graveyard, MoveReason.Move))
                            {
                                Shuffle(p);
                                if (heal > 0) Adjust(p, heal);
                                link.previous = true;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.GladiolusAttach:
                {
                    int t = link.target;
                    if (!Has(t) || !StillHere(t, link.targetVersion) || Zone(t) != Z.Monster) return true;
                    // Real Xyz material adaptation: attach self + 2 Cost-3 monsters from GY as real Xyz materials
                    int attached = 0;
                    if (Zone(src) == Z.Graveyard && Move(src, Z.Attached, MoveReason.Move, parent: t)) attached++;
                    for (int i = 0; i < Count && attached < 3; i++)
                    {
                        if (i == src) continue;
                        ref readonly var g = ref cards.Read(i);
                        if (g.player == p && g.zone == Z.Graveyard && g.card.type.Contains("Monster") &&
                            CardBaseCost(g.card) == 3)
                            if (Move(i, Z.Attached, MoveReason.Move, parent: t)) attached++;
                    }
                    link.previous = attached > 0;
                    return true;
                }
                case BlueArchiveKind.DressCodeSearchRevive:
                {
                    baFairyExLockMask |= 1 << p;
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && cards[s].card.type.Contains("Monster") && HasBaTag(cards[s].card, BaRemedial))
                        {
                            if (Move(s, Z.Hand, MoveReason.Move)) { Shuffle(p); link.previous = true; }
                            break;
                        }
                    }
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var g = ref cards.Read(i);
                        if (g.player == 1 - p && g.zone == Z.Graveyard && g.card.type.Contains("Monster") &&
                            CanSpecial(p, g.card, Z.Graveyard))
                        {
                            if (Move(i, Z.Monster, MoveReason.Summon, p, forcedDefense: true))
                            {
                                Modify(i, src, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                                var c = cards[i];
                                c.ba.endAction = 1;
                                cards[i] = c;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.DressCodeReset:
                {
                    if (Zone(src) == Z.Graveyard && Move(src, Z.BackRow, MoveReason.Set))
                    {
                        var c = cards[src];
                        c.banishOnLeave = true;
                        cards[src] = c;
                        link.previous = true;
                        for (int i = 0; i < deck.Count; i++)
                        {
                            int s = deck[i];
                            if (Controller(s) == 1 - p && cards[s].card.type.Contains("Monster"))
                            {
                                Move(s, Z.Graveyard, MoveReason.Move);
                                Shuffle(1 - p);
                                break;
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.NoblesseFusion:
                {
                    int exSlot = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player == p && c.zone == Z.ExtraDeck && HasBaTag(c.card, BaTeaParty) &&
                            c.card.recipe?.kind == MaterialKind.Fusion && CanSpecial(p, c.card, Z.ExtraDeck))
                        { exSlot = i; break; }
                    }
                    if (exSlot < 0) return true;
                    // Prefer S + X + L if all three exist on field
                    int matS = -1, matX = -1, matL = -1;
                    var mats = new List<int>(3);
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != p || (c.zone != Z.Monster && c.zone != Z.Hand) ||
                            !c.card.type.Contains("Monster") || !IsBaTag(i, BaTrinity)) continue;
                        if (c.zone == Z.Monster && !c.up) continue;
                        var rk = c.card.recipe?.kind;
                        if (rk == MaterialKind.Synchro && matS < 0) matS = i;
                        else if (rk == MaterialKind.Xyz && matX < 0) matX = i;
                        else if (rk == MaterialKind.Link && matL < 0) matL = i;
                    }
                    bool usedAllSXL = matS >= 0 && matX >= 0 && matL >= 0;
                    if (usedAllSXL) { mats.Add(matS); mats.Add(matX); mats.Add(matL); }
                    else
                    {
                        int exMat = matS >= 0 ? matS : matX >= 0 ? matX : matL;
                        if (exMat < 0)
                        {
                            for (int i = 0; i < Count; i++)
                                if (cards.Read(i).player == p && cards.Read(i).zone == Z.Monster && cards.Read(i).up &&
                                    cards.Read(i).card.recipe != null && IsBaTag(i, BaTrinity)) { exMat = i; break; }
                        }
                        if (exMat < 0) return true;
                        mats.Add(exMat);
                        for (int i = 0; i < Count && mats.Count < 3; i++)
                        {
                            if (i == exMat) continue;
                            ref readonly var c = ref cards.Read(i);
                            if (c.player == p && (c.zone == Z.Hand || (c.zone == Z.Monster && c.up)) &&
                                c.card.type.Contains("Monster") && IsBaTag(i, BaTrinity))
                                mats.Add(i);
                        }
                    }
                    if (mats.Count < 3) return true;
                    for (int i = 0; i < 3; i++) Move(mats[i], Z.Graveyard, MoveReason.Move, fusionMaterial: true);
                    if (Move(exSlot, Z.Monster, MoveReason.Summon, p, procedure: true))
                    {
                        link.previous = true;
                        if (usedAllSXL && FreeBackRow(p) > 0)
                        {
                            for (int i = 0; i < Count; i++)
                            {
                                ref readonly var b = ref cards.Read(i);
                                if (b.player == p && (b.zone == Z.Deck || b.zone == Z.Graveyard) && b.card.id == BaBenedictio)
                                {
                                    bool fromDeck = b.zone == Z.Deck;
                                    if (Move(i, Z.BackRow, MoveReason.Set) && fromDeck) Shuffle(p);
                                    break;
                                }
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.BenedictioPlace:
                {
                    int jtf = -1, rem = -1, sis = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != p || c.zone != Z.Graveyard || !c.card.type.Contains("Monster")) continue;
                        if (jtf < 0 && HasBaTag(c.card, BaJtf)) jtf = i;
                        else if (rem < 0 && HasBaTag(c.card, BaRemedial)) rem = i;
                        else if (sis < 0 && HasBaTag(c.card, BaSisterhood)) sis = i;
                    }
                    int tea = FindUncontrolledTeaPartyExtra(p);
                    if (jtf < 0 || rem < 0 || sis < 0 || tea < 0 || FreeBackRow(p) <= 0) return true;
                    Move(jtf, Z.Deck, MoveReason.Move);
                    Move(rem, Z.Deck, MoveReason.Move);
                    Move(sis, Z.Deck, MoveReason.Move);
                    Shuffle(p);
                    if (Move(tea, Z.BackRow, MoveReason.Move))
                    {
                        if (p == 0) baBenedictioShieldTurn0 = Turn;
                        else baBenedictioShieldTurn1 = Turn;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.BenedictioJudgment:
                {
                    baOncePerDuelMask |= 1 << p;
                    baNoSummonLockMask |= 1 << p;
                    int fairyFus = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player == p && c.zone == Z.Monster && c.up &&
                            c.card.race == "Fairy" && c.card.recipe?.kind == MaterialKind.Fusion)
                        { fairyFus = i; break; }
                    }
                    if (fairyFus < 0 || !Move(fairyFus, Z.BackRow, MoveReason.Move)) return true;
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).zone == Z.Monster)
                            Move(i, Z.Graveyard, MoveReason.Move);
                    SpawnBlueArchiveToken(BaAccusersToken, p, 1 - p, Z.Monster);
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.GourmetSelfReviveZero:
                {
                    int targetId = cards[src].card.id;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var g = ref cards.Read(i);
                        if (g.player == p && g.zone == Z.Graveyard && g.card.id == targetId &&
                            CanSpecial(p, g.card, Z.Graveyard))
                        {
                            if (Move(i, Z.Monster, MoveReason.Summon, p))
                            {
                                var c = cards[i];
                                c.originalAttack = 0;
                                c.originalDefense = 0;
                                cards[i] = c;
                                link.previous = true;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.HarunaXyzPop:
                {
                    // Destroy 1 card from own Hand/Field
                    for (int i = 0; i < Count; i++)
                    {
                        if (i == src) continue;
                        ref readonly var c = ref cards.Read(i);
                        if (c.player == p && (c.zone == Z.Hand || Field(c.zone)) && CanMove(i, Z.Graveyard, MoveReason.Destroy))
                        { Move(i, Z.Graveyard, MoveReason.Destroy); break; }
                    }
                    // Opponent destroys highest-ATK monster in their Hand/Field
                    int best = -1, bestAtk = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != 1 - p || !c.card.type.Contains("Monster")) continue;
                        if (c.zone != Z.Hand && c.zone != Z.Monster) continue;
                        int atk = c.zone == Z.Monster && c.up ? Attack(i) : c.card.atk;
                        if (atk > bestAtk && CanMove(i, Z.Graveyard, MoveReason.Destroy)) { best = i; bestAtk = atk; }
                    }
                    if (best >= 0) Move(best, Z.Graveyard, MoveReason.Destroy);
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.HarunaNegateDestroyRevive:
                {
                    Negate(true, false, false, false);
                    int t = link.target;
                    if (Has(t) && StillHere(t, link.targetVersion))
                    {
                        bool wasMonster = Zone(t) == Z.Monster;
                        bool modified = wasMonster && IsStatOrCostModified(t);
                        int atkGain = wasMonster ? Attack(t) : 0;
                        if (Move(t, Z.Graveyard, MoveReason.Destroy))
                        {
                            link.previous = true;
                            if (modified)
                            {
                                for (int i = 0; i < Count; i++)
                                {
                                    ref readonly var g = ref cards.Read(i);
                                    if (g.player == p && g.zone == Z.Graveyard && g.card.type.Contains("Monster") &&
                                        HasBaTag(g.card, BaGourmet) && CanSpecial(p, g.card, Z.Graveyard))
                                    {
                                        if (Move(i, Z.Monster, MoveReason.Summon, p) && atkGain > 0)
                                        {
                                            modifiers.Add(new Modifier
                                            {
                                                slot = i,
                                                source = src,
                                                action = new ModifyAction { change = Change.Attack, amount = atkGain, duration = Duration.UntilLeaves },
                                                amount = atkGain,
                                                expires = int.MaxValue
                                            });
                                        }
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.MeguSetLocked:
                {
                    if (FreeBackRow(p) <= 0) return true;
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && (cards[s].card.type == "Spell Card" || cards[s].card.type == "Trap Card") &&
                            HasBaTag(cards[s].card, BaGehenna))
                        {
                            if (Move(s, Z.BackRow, MoveReason.Set))
                            {
                                var c = cards[s];
                                c.ba.cannotActivate = true;
                                cards[s] = c;
                                Shuffle(p);
                                link.previous = true;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.KasumiPopHotSpring:
                {
                    int t = link.target;
                    if (Has(t) && StillHere(t, link.targetVersion))
                    {
                        int targetController = Controller(t);
                        if (Move(t, Z.Graveyard, MoveReason.Destroy))
                        {
                            SpawnBlueArchiveToken(BaHotSpringToken, p, targetController, Z.BackRow, faceUp: true, endAction: 4);
                            link.previous = true;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.KasumiNegateHotSpring:
                {
                    int prevIdx = chain.Count - 2;
                    int targetController = prevIdx >= 0 ? chain[prevIdx].player : 1 - p;
                    if (Negate(true, true, false, false))
                    {
                        SpawnBlueArchiveToken(BaHotSpringToken, p, targetController, Z.BackRow, faceUp: true, endAction: 4);
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.ChinatsuRevivePair:
                {
                    baXyzExLockMask |= 1 << p;
                    int destroyedId = link.eventCard >= 0 && Has(link.eventCard) ? cards[link.eventCard].card.id : 0;
                    if (Zone(src) == Z.Graveyard && Move(src, Z.Monster, MoveReason.Summon, p))
                    {
                        ApplyChinatsuDebuff(src, src);
                        link.previous = true;
                    }
                    if (destroyedId > 0)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            if (i == src) continue;
                            ref readonly var g = ref cards.Read(i);
                            if (g.player == p && g.zone == Z.Graveyard && g.card.id == destroyedId &&
                                CanSpecial(p, g.card, Z.Graveyard))
                            {
                                if (Move(i, Z.Monster, MoveReason.Summon, p))
                                    ApplyChinatsuDebuff(i, src);
                                break;
                            }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.AkoAwaken:
                {
                    if (Zone(src) == Z.Monster)
                    {
                        AttachTopDeckToXyz(p, src);
                        var c = cards[src];
                        c.ba.awakened = true;
                        cards[src] = c;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.AkoLockSummon:
                {
                    int t = link.eventCard;
                    if (Has(t) && Zone(t) == Z.Monster && Controller(t) != p)
                    {
                        var c = cards[t];
                        c.ba.noMaterial = true;
                        cards[t] = c;
                        if (Has(src) && cards[src].ba.awakened)
                            Modify(t, src, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.HinaXyzPowerUp:
                {
                    if (Zone(src) == Z.Monster && cards[src].up)
                    {
                        int want = turnDestroyedCount;
                        int attached = 0;
                        // Attach from GY first, then top of Deck to match turnDestroyedCount real Xyz materials
                        for (int i = 0; i < Count && attached < want; i++)
                        {
                            ref readonly var g = ref cards.Read(i);
                            if (g.player == p && g.zone == Z.Graveyard)
                                if (Move(i, Z.Attached, MoveReason.Move, parent: src)) attached++;
                        }
                        while (attached < want && AttachTopDeckToXyz(p, src)) attached++;
                        int totalMats = CountAttachedMaterials(src);
                        if (totalMats > 0)
                        {
                            modifiers.Add(new Modifier
                            {
                                slot = src,
                                source = src,
                                action = new ModifyAction { change = Change.Attack, amount = totalMats * 500, duration = Duration.UntilLeaves },
                                amount = totalMats * 500,
                                expires = int.MaxValue
                            });
                        }
                        var c = cards[src];
                        c.ba.endAction = 2; // banish at End Phase
                        cards[src] = c;
                        link.previous = true;
                    }
                    return true;
                }
                case BlueArchiveKind.HinaFloat:
                {
                    int hina = FindGraveOrBanishedById(p, BaHina);
                    if (hina < 0 || !Move(hina, Z.ExtraDeck, MoveReason.Move)) return true;
                    int summoned = 0, firstId = 0;
                    for (int i = 0; i < Count && summoned < 2; i++)
                    {
                        ref readonly var x = ref cards.Read(i);
                        if (x.player != p || (x.zone != Z.ExtraDeck && x.zone != Z.Graveyard)) continue;
                        if (x.card.recipe?.kind != MaterialKind.Xyz || x.card.level > 6 || x.card.id == BaHina) continue;
                        if (!HasBaTag(x.card, BaGehenna) || x.card.id == firstId || ControlsCardIdAnyZone(p, x.card.id)) continue;
                        if (Move(i, Z.Monster, MoveReason.Summon, p, byEffectFromExtra: true))
                        {
                            AttachTopDeckToXyz(p, i);
                            firstId = x.card.id;
                            summoned++;
                        }
                    }
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.HotSpringOpen:
                {
                    bool hasToken = false;
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).zone == Z.BackRow && cards.Read(i).up && cards.Read(i).card.id == BaHotSpringToken)
                        { hasToken = true; break; }
                    string reqTag = hasToken ? BaGehenna : BaHotSprings;
                    for (int i = 0; i < deck.Count; i++)
                    {
                        int s = deck[i];
                        if (Controller(s) == p && cards[s].card.type.Contains("Monster") &&
                            HasBaTag(cards[s].card, reqTag) && CanSpecial(p, cards[s].card, Z.Deck))
                        {
                            if (Move(s, Z.Monster, MoveReason.Summon, p))
                            {
                                var c = cards[s];
                                c.originalAttack = 0;
                                c.originalDefense = 0;
                                cards[s] = c;
                                Shuffle(p);
                                link.previous = true;
                            }
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.HotSpringDestroyed:
                {
                    SpawnBlueArchiveToken(BaHotSpringToken, p, p, Z.BackRow, faceUp: true, endAction: 4);
                    if (FreeBackRow(1 - p) > 0)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            ref readonly var g = ref cards.Read(i);
                            if (g.zone == Z.Graveyard && g.card.id == BaHotSpringBlast)
                            {
                                if (Move(i, Z.BackRow, MoveReason.Move, player: 1 - p))
                                {
                                    var c = cards[i];
                                    c.owner = 1 - p;
                                    cards[i] = c;
                                }
                                break;
                            }
                        }
                    }
                    link.previous = true;
                    return true;
                }
                case BlueArchiveKind.WingsResolve:
                {
                    for (int i = 0; i < Count; i++)
                    {
                        ref readonly var c = ref cards.Read(i);
                        if (c.player != p || (c.zone != Z.Deck && c.zone != Z.Graveyard)) continue;
                        if (!c.card.type.Contains("Monster") || !HasBaTag(c.card, BaPrefect)) continue;
                        bool fromDeck = c.zone == Z.Deck;
                        if (turnDestroyedCount > 0 && CanSpecial(p, c.card, c.zone) &&
                            Move(i, Z.Monster, MoveReason.Summon, p))
                        {
                            var sc = cards[i];
                            sc.ba.endAction = 3; // destroy at End Phase
                            cards[i] = sc;
                            if (fromDeck) Shuffle(p);
                            link.previous = true;
                            break;
                        }
                        if (Move(i, Z.Hand, MoveReason.Move))
                        {
                            if (fromDeck) Shuffle(p);
                            link.previous = true;
                            break;
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.DestroyerSummonHina:
                {
                    int hina = FindExtraById(p, BaHina);
                    int host = -1;
                    for (int i = 0; i < Count; i++)
                        if (cards.Read(i).player == p && cards.Read(i).zone == Z.Monster && cards.Read(i).up &&
                            IsBaTag(i, BaGehenna)) { host = i; break; }
                    if (hina < 0 || host < 0) return true;
                    if (Move(hina, Z.Monster, MoveReason.Summon, p, procedure: true))
                    {
                        Move(host, Z.Attached, MoveReason.Move, parent: hina);
                        var c = cards[hina];
                        c.ba.endAction = 2; // banish at End Phase
                        cards[hina] = c;
                        link.previous = true;
                        if (ActivePlayer != p)
                        {
                            for (int i = 0; i < Count; i++)
                                if (cards.Read(i).player == 1 - p && Field(cards.Read(i).zone) &&
                                    CanMove(i, Z.Graveyard, MoveReason.Destroy))
                                { Move(i, Z.Graveyard, MoveReason.Destroy); break; }
                        }
                    }
                    return true;
                }
                case BlueArchiveKind.DestroyerReset:
                {
                    baOncePerDuelMask |= 1 << (2 + p);
                    int returned = 0;
                    for (int i = 0; i < Count && returned < 5; i++)
                    {
                        if (i == src) continue;
                        ref readonly var g = ref cards.Read(i);
                        if (g.player == p && g.zone == Z.Graveyard && HasBaTag(g.card, BaGehenna))
                            if (Move(i, Z.Deck, MoveReason.Move)) returned++;
                    }
                    if (returned == 5)
                    {
                        Shuffle(p);
                        link.previous = Move(src, Z.BackRow, MoveReason.Set);
                    }
                    return true;
                }
            }
            return true;
        }

        private void ApplyChinatsuDebuff(int slot, int source)
        {
            var c = cards[slot];
            c.ba.costFixed = 6;
            c.originalAttack = 0;
            c.originalDefense = 0;
            cards[slot] = c;
            Modify(slot, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
        }
    }
}
