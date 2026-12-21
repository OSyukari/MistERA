using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;
using Z = MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public enum GenericEraEffect
    {
        // Batch 1 — Monsters
        AngyResolve,
        CopyLoveDollSummonDuelist,
        CopyLoveDollTransform,
        KaiserRevealSummon,
        KaiserBattleBoost,
        KaiserDestroyBoost,
        ParasidoteGenerate,
        BurbleDropperGenerateMC,
        BurbleDropperEndPhase,
        NightmareTrainerPlaceRoom,
        NightmareTrainerCopyAtk,
        // Batch 2 — Spells
        ContractIncubusApply,
        NightmareWhipBurn,
        BodyCheckInspect,
        CalledByAnusResolve,
        EdgeRaceAction,
        ForceFemaleGender,
        SoulSwapLock,
        LewdSentryInspect,
        SubmissiveHoneyPot,
        PotOfLust,
        HostageNegotiation,
        GirlsSlotSummon,
        SpiritSellerDraw,
        MiaConvertPowerCell,
        ClimaxCountdownStart,
        PornToonGenerate,
        // Batch 3 — Traps
        TimeStopLock,
        TimeStopRelease,
        DnaSurgeryApply,
        GenderSwapKarma,
        SuperZCycle,
        MothTrapFem,
        SensoryDeprivationTick,
        LabrynthHolePlace,
        LabrynthHoleDrain,
        // Shared generic token/card generation (param = token cardId)
        GenerateTokenToField,
        GenerateTokenToOppField,
        GenerateTokenToGY,
        GenerateTokenToOppBanished
    }

    [Serializable]
    public sealed class GenericEraAction : CardAction
    {
        public GenericEraEffect effect;
        public int param;
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ApplyGenericEra(effect, player, source, slot, param);
    }

    public sealed partial class DuelState
    {
        private bool CanActivateGenericEra(GenericEraEffect effect, int player, int source)
        {
            switch (effect)
            {
                case GenericEraEffect.CopyLoveDollSummonDuelist:
                case GenericEraEffect.CopyLoveDollTransform:
                    return IsValidDuelist(1 - player);
                case GenericEraEffect.NightmareTrainerPlaceRoom:
                    return HasBackRowSpace(player);
                case GenericEraEffect.PornToonGenerate:
                    return life[player] > 1000;
                default:
                    return true;
            }
        }

        private int NextEraRandom(int count)
        {
            if (count <= 1) return 0;
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return (int)(randomState % (uint)count);
        }

        internal bool ApplyGenericEra(GenericEraEffect effect, int player, int source, int target, int param)
        {
            int opp = 1 - player;
            switch (effect)
            {
                case GenericEraEffect.AngyResolve:
                {
                    // 39222 双成神 An=gy: All field monsters become Futanari for the rest of the duel;
                    // dice roll (RAND:2) during chain resolution; then both players Special Summon
                    // as many E.R.A or gendered monsters as possible from hand/Deck/EX (effects negated).
                    allFutanariDuel = true;
                    for (int seat = 0; seat < 2; seat++)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            var z = Zone(i);
                            if (Controller(i) != seat || (z != Z.Hand && z != Z.Deck && z != Z.ExtraDeck)) continue;
                            var c = cards[i].card;
                            if (!c.type.Contains("Monster")) continue;
                            bool eligible = c.tags?.Contains("E.R.A") == true || !string.IsNullOrEmpty(EraGender(i));
                            if (!eligible) continue;
                            if (Placement(seat, z == Z.ExtraDeck, c.linkRating != 0) < 0) break;
                            if (Move(i, Z.Monster, MoveReason.Summon, seat, byEffectFromExtra: z == Z.ExtraDeck, summonedBy: player))
                            {
                                var cp = cards[i];
                                cp.special = true;
                                cards[i] = cp;
                                Modify(i, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                            }
                        }
                    }
                    EmitEraTrigger(39222, "summon", player, source);
                    return true;
                }

                case GenericEraEffect.CopyLoveDollSummonDuelist:
                {
                    // 39612 复制•性爱玩偶 ①: Only if opponent is a valid non-dummy duelist.
                    // Check reverse registry for existing duelist card; otherwise spawn bound-duelist token.
                    if (!IsValidDuelist(opp) || Placement(opp, false, false) < 0) return false;
                    int existingId = DuelistCardId(opp);
                    if (existingId <= 0 && duelistCardResolver != null)
                    {
                        existingId = duelistCardResolver(opp, 0);
                        if (existingId > 0) SetDuelistCardId(opp, existingId);
                    }
                    Card def = existingId > 0 ? catalog.GetDefinition(existingId) : null;
                    if (def == null)
                    {
                        def = new Card
                        {
                            id = -1 - opp,
                            name = $"Duelist P{opp + 1}",
                            type = "Token",
                            race = "Spellcaster",
                            attribute = CardAttribute.DARK,
                            level = 1,
                            atk = 0,
                            def = 0,
                            eraGender = EraDuelistGender(opp)
                        };
                    }
                    int spawned = EraGenerate(def, opp);
                    if (!Move(spawned, Z.Monster, MoveReason.Summon, opp, summonedBy: player)) return false;
                    var cp = cards[spawned];
                    cp.special = true;
                    cards[spawned] = cp;
                    Modify(spawned, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                    EmitEraTrigger(39612, "summon_duelist", player, source, new[] { spawned });
                    return true;
                }

                case GenericEraEffect.CopyLoveDollTransform:
                {
                    // 39612 ②: Transform into opponent duelist (copy gender/identity) and grant 1 extra Normal Summon.
                    if (!IsValidDuelist(opp) || !Has(source)) return false;
                    var cp = cards[source];
                    string oppGender = EraDuelistGender(opp);
                    if (!string.IsNullOrEmpty(oppGender)) cp.eraGenderOverride = oppGender;
                    cards[source] = cp;
                    normalUsed = false;
                    EmitEraTrigger(39612, "transform", player, source);
                    return true;
                }

                case GenericEraEffect.KaiserRevealSummon:
                {
                    // 39613 双生子•放荡下流凯撒 ①: Both reveal top card of Deck, shuffle back.
                    // If own level >= opp level (S/T = 0), summon without tribute & draw 1; else send self to GY.
                    int myTop = TopDeck(player);
                    int oppTop = TopDeck(opp);
                    int myLvl = myTop >= 0 && cards[myTop].card.type.Contains("Monster") ? cards[myTop].card.level : 0;
                    int oppLvl = oppTop >= 0 && cards[oppTop].card.type.Contains("Monster") ? cards[oppTop].card.level : 0;
                    Shuffle(player);
                    Shuffle(opp);
                    if (myLvl >= oppLvl && Placement(player, false, false) >= 0)
                    {
                        Move(source, Z.Monster, MoveReason.Summon, player, summonedBy: player);
                        Draw(player, 1);
                    }
                    else
                    {
                        Move(source, Z.Graveyard, MoveReason.Move, player);
                    }
                    EmitEraTrigger(39613, "reveal", player, source);
                    return true;
                }

                case GenericEraEffect.KaiserBattleBoost:
                {
                    // 39613 ②: Gain half total ATK of other own monsters until end of turn; other monsters cannot attack.
                    int sum = 0;
                    for (int i = 0; i < Count; i++)
                    {
                        if (i == source || Controller(i) != player || Zone(i) != Z.Monster || !cards[i].up) continue;
                        sum += Attack(i);
                        var other = cards[i];
                        other.attackBlockedRevision = other.revision;
                        cards[i] = other;
                    }
                    if (sum > 0)
                        Modify(source, source, new ModifyAction { change = Change.Attack, amount = sum / 2, duration = Duration.Turn });
                    EmitEraTrigger(39613, "battle_boost", player, source);
                    return true;
                }

                case GenericEraEffect.KaiserDestroyBoost:
                {
                    // 39613 ③: Gain half of destroyed monster's original ATK; if 1st time this turn, can attack again.
                    int gain = Has(target) ? cards[target].originalAttack / 2 : 0;
                    if (gain > 0)
                        Modify(source, source, new ModifyAction { change = Change.Attack, amount = gain, duration = Duration.UntilLeaves });
                    var cp = cards[source];
                    if (cp.extraBattleAttackTurn != Turn)
                    {
                        cp.extraBattleAttackTurn = Turn;
                        cards[source] = cp;
                        attackers.Remove((source, cp.revision));
                    }
                    EmitEraTrigger(39613, "destroy_boost", player, source, Has(target) ? new[] { target } : null);
                    return true;
                }

                case GenericEraEffect.ParasidoteGenerate:
                {
                    // 39614 寄成蜂パラサイドート ①: Generate 139614 into opponent's Deck.
                    var tokenDef = catalog.GetDefinition(139614);
                    if (tokenDef != null)
                    {
                        int tok = EraGenerate(tokenDef, opp);
                        Move(tok, Z.Deck, MoveReason.Move, opp);
                        Shuffle(opp);
                    }
                    EmitEraTrigger(39614, "parasite", player, source);
                    return true;
                }

                case GenericEraEffect.BurbleDropperGenerateMC:
                {
                    // 59539 E.R.ANSOM 码丽丝＜兵卒＞泡沫木马 ②: Generate 1 random Mind Control (79840-79848) into opp Deck, draw 1.
                    int mcId = 79840 + NextEraRandom(9);
                    var mcDef = catalog.GetDefinition(mcId);
                    if (mcDef != null)
                    {
                        int tok = EraGenerate(mcDef, opp);
                        Move(tok, Z.Deck, MoveReason.Move, opp);
                        Shuffle(opp);
                    }
                    Draw(player, 1);
                    EmitEraTrigger(59539, "ransom", player, source);
                    return true;
                }

                case GenericEraEffect.BurbleDropperEndPhase:
                {
                    // 59539 ③: Opponent's monsters become 0 ATK & negated; if player controls a Maliss monster also banish opp S/T.
                    bool hasMaliss = false;
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) == player && Zone(i) == Z.Monster && cards[i].up && cards[i].card.tags?.Contains("Maliss") == true)
                            { hasMaliss = true; break; }
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) != opp) continue;
                        if (Zone(i) == Z.Monster && cards[i].up)
                        {
                            int curAtk = Attack(i);
                            if (curAtk > 0)
                                Modify(i, source, new ModifyAction { change = Change.Attack, amount = -curAtk, duration = Duration.UntilLeaves });
                            Modify(i, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                        }
                        else if (hasMaliss && Zone(i) == Z.BackRow)
                        {
                            Move(i, Z.Banished, MoveReason.Banish, opp);
                        }
                    }
                    EmitEraTrigger(59539, "end_phase", player, source);
                    return true;
                }

                case GenericEraEffect.NightmareTrainerPlaceRoom:
                {
                    // 59880 悪夢の調教師 ①: Place 79608 from hand/Deck; if none found, generate 79608 from outside Deck.
                    if (!HasBackRowSpace(player)) return false;
                    int found = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) == player && (Zone(i) == Z.Hand || Zone(i) == Z.Deck) && cards[i].card.id == 79608)
                        {
                            found = i;
                            break;
                        }
                    }
                    if (found < 0)
                    {
                        var roomDef = catalog.GetDefinition(79608);
                        if (roomDef == null) return false;
                        found = EraGenerate(roomDef, player);
                    }
                    Move(found, Z.BackRow, MoveReason.Move, player);
                    EmitEraTrigger(59880, "place_room", player, source);
                    return true;
                }

                case GenericEraEffect.NightmareTrainerCopyAtk:
                {
                    EmitEraTrigger(59880, "summon", player, source);
                    return true;
                }

                case GenericEraEffect.SpiritSellerDraw:
                {
                    int drawCount = spiritSellerDrawResolver != null && Has(target)
                        ? spiritSellerDrawResolver((cards[target].eraOriginal ?? cards[target].card).id)
                        : 1;
                    if (drawCount > 0) Draw(player, drawCount);
                    EmitEraTrigger(79667, "sell", player, source, Has(target) ? new[] { target } : null);
                    return true;
                }

                case GenericEraEffect.ContractIncubusApply:
                {
                    // 79490 契約の刻淫: Duel-long hand-monster lock, add duelist counter, summon 39490 or boost +500/+500
                    handMonsterLockMask |= (1 << player);
                    AddDuelistCounter(player, 1);
                    int incubus = -1;
                    bool hasMonster = false;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) == player && Zone(i) == Z.Monster)
                        {
                            hasMonster = true;
                            if (cards[i].card.id == 39490 && cards[i].up) incubus = i;
                        }
                    }
                    if (!hasMonster)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            var z = Zone(i);
                            if (Controller(i) == player && cards[i].card.id == 39490 &&
                                (z == Z.Hand || z == Z.Deck || z == Z.Graveyard))
                            {
                                Move(i, Z.Monster, MoveReason.Summon, player, summonedBy: player);
                                break;
                            }
                        }
                    }
                    else if (incubus >= 0)
                    {
                        Modify(incubus, source, new ModifyAction { change = Change.Attack, amount = 500, duration = Duration.UntilLeaves });
                        Modify(incubus, source, new ModifyAction { change = Change.Defense, amount = 500, duration = Duration.UntilLeaves });
                    }
                    EmitEraTrigger(79490, "contract", player, source);
                    return true;
                }

                case GenericEraEffect.NightmareWhipBurn:
                {
                    // 79491 悪夢の調教鞭: Narrate attack on target duelist (unimplemented AP stub) + 500 LP burn
                    Adjust(opp, -500);
                    EmitEraTrigger(79491, "whip", player, source);
                    return true;
                }

                case GenericEraEffect.BodyCheckInspect:
                {
                    // 79520 MAPPO.U 无良的身体检查: Send 1 opp EX monster if ERA in EX, 1 opp Deck card if ERA in Deck,
                    // then 1 opp Hand card (or service + draw 5).
                    bool exEra = false, deckEra = false;
                    int exVictim = -1, deckVictim = -1, handVictim = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) != opp) continue;
                        var z = Zone(i);
                        bool isEra = cards[i].card.tags?.Contains("E.R.A") == true;
                        if (z == Z.ExtraDeck) { if (isEra) exEra = true; if (exVictim < 0) exVictim = i; }
                        else if (z == Z.Deck) { if (isEra) deckEra = true; if (deckVictim < 0) deckVictim = i; }
                        else if (z == Z.Hand && handVictim < 0) handVictim = i;
                    }
                    if (exEra && exVictim >= 0) Move(exVictim, Z.Graveyard, MoveReason.Move, opp);
                    if (deckEra && deckVictim >= 0) Move(deckVictim, Z.Graveyard, MoveReason.Move, opp);
                    if (deckEra && handVictim >= 0) Move(handVictim, Z.Graveyard, MoveReason.Move, opp);
                    EmitEraTrigger(79520, "inspect", player, source);
                    return true;
                }

                case GenericEraEffect.CalledByAnusResolve:
                {
                    if (!Has(target)) return false;
                    int victimId = cards[target].card.id;
                    Move(target, Z.Banished, MoveReason.Banish);
                    for (int i = 0; i < Count; i++)
                        if (Zone(i) == Z.Monster && cards[i].card.id == victimId)
                            Modify(i, source, new ModifyAction { change = Change.Silence, duration = Duration.Turn });
                    EmitEraTrigger(79549, "called", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.EdgeRaceAction:
                {
                    // 79613 寸止竞速: +1 counter on self; param 0 = draw 1, param 1 = +2 counters on opp, param 2 = destroy self
                    AddDuelistCounter(player, 1);
                    if (param == 0) Draw(player, 1);
                    else if (param == 1) AddDuelistCounter(opp, 2);
                    else if (param == 2) Move(source, Z.Graveyard, MoveReason.Destroy);
                    if (DuelistCounters(player) >= 5)
                    {
                        ClearDuelistCounters(player);
                        Move(source, Z.Graveyard, MoveReason.Move);
                        EmitEraTrigger(79613, "climax", player, source);
                    }
                    else EmitEraTrigger(79613, "edge", player, source);
                    return true;
                }

                case GenericEraEffect.ForceFemaleGender:
                {
                    if (!Has(target)) return false;
                    var cp = cards[target];
                    cp.eraGenderOverride = "Female";
                    cp.attackBlockedRevision = cp.revision;
                    cards[target] = cp;
                    EmitEraTrigger(79614, "fem", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.SoulSwapLock:
                {
                    if (Has(target)) Modify(target, source, new ModifyAction { change = Change.Silence, duration = Duration.Turn });
                    EmitEraTrigger(79615, "swap", player, source, Has(target) ? new[] { target } : null);
                    return true;
                }

                case GenericEraEffect.LewdSentryInspect:
                {
                    int femHand = -1, otherHand = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) != opp || Zone(i) != Z.Hand) continue;
                        if (IsEraFemale(i)) { femHand = i; break; }
                        if (otherHand < 0) otherHand = i;
                    }
                    if (femHand >= 0)
                    {
                        Move(femHand, Z.Hand, MoveReason.Move, player);
                        EmitEraTrigger(79618, "steal_female", player, source, new[] { femHand });
                    }
                    else if (otherHand >= 0)
                    {
                        Move(otherHand, Z.Deck, MoveReason.Move, opp);
                        Draw(player, 1);
                        Draw(opp, 1);
                        EmitEraTrigger(79618, "inspect_other", player, source);
                    }
                    return true;
                }

                case GenericEraEffect.SubmissiveHoneyPot:
                {
                    if (!Has(target)) return false;
                    if (eraTriggerSink == null)
                    {
                        if (NextEraRandom(2) == 0)
                        {
                            Move(target, Z.Monster, MoveReason.Move, player);
                        }
                        else
                        {
                            int halfAtk = cards[target].originalAttack / 2;
                            Move(target, Z.Graveyard, MoveReason.Destroy);
                            for (int i = 0; i < Count; i++)
                            {
                                if (Controller(i) == player && Zone(i) == Z.Monster && cards[i].up && IsEraFemale(i))
                                {
                                    Modify(i, source, new ModifyAction { change = Change.Attack, amount = halfAtk, duration = Duration.UntilLeaves });
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        EmitEraTrigger(79620, "honeypot", player, source, new[] { target });
                    }
                    return true;
                }

                case GenericEraEffect.PotOfLust:
                {
                    // 79621 强欲的淫壶: Touch-only sex event; real climax outcome (via Kind.ClimaxOutcome)
                    // draws 2 if a climax occurred, otherwise banishes up to 3 from player's Extra Deck.
                    // In rule-only forks/bot search (eraTriggerSink == null), assume optimistic draw 2.
                    if (eraTriggerSink == null)
                        Draw(player, 2);
                    else
                        EmitEraTrigger(79621, "lust_pot", player, source);
                    return true;
                }

                case GenericEraEffect.HostageNegotiation:
                {
                    if (!Has(target)) return false;
                    var cp = cards[target];
                    cp.owner = player;
                    cards[target] = cp;
                    EmitEraTrigger(79623, "hostage", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.GirlsSlotSummon:
                {
                    // 79624 ガールズ・スロット: Random Female (param=0) or Male (param=1) monster from loaded catalog onto opp field
                    if (Placement(opp, false, false) < 0) return false;
                    string want = param == 1 ? "Male" : "Female";
                    var pool = new List<Card>();
                    for (int i = 0; i < catalog.data.Count; i++)
                    {
                        var c = catalog.data[i];
                        if (c.type.Contains("Monster") && c.type != "Token" && c.linkRating == 0 &&
                            CardFilter.MatchesEraGender(want, c.eraGender))
                            pool.Add(c);
                    }
                    if (pool.Count == 0) return false;
                    var picked = pool[NextEraRandom(pool.Count)];
                    int spawned = EraGenerate(picked, opp);
                    if (Move(spawned, Z.Monster, MoveReason.Summon, opp, summonedBy: player, forcedDefense: true))
                    {
                        var cp = cards[spawned];
                        cp.battleProof = true;
                        cards[spawned] = cp;
                        EmitEraTrigger(79624, "slot", player, source, new[] { spawned });
                    }
                    return true;
                }

                case GenericEraEffect.PornToonGenerate:
                {
                    // 79671 ポルノ・トゥーン・ワールド: Generate Comic Hand (33453260) or Bookmark (179671/279671/379671) to hand
                    int genId = param switch { 1 => 179671, 2 => 279671, 3 => 379671, _ => 33453260 };
                    var def = catalog.GetDefinition(genId);
                    if (def == null) return false;
                    int tok = EraGenerate(def, player);
                    Move(tok, Z.Hand, MoveReason.Move, player);
                    EmitEraTrigger(79671, "generate", player, source);
                    return true;
                }

                case GenericEraEffect.TimeStopLock:
                {
                    // 99602 时间停止开关: Lock female monster + generate 199602 Release Button to hand
                    if (!Has(target)) return false;
                    Modify(target, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                    Modify(target, source, new ModifyAction { change = Change.ProtectDestruction, duration = Duration.UntilLeaves });
                    var cp = cards[target];
                    cp.battleProof = true;
                    cp.eraTimeStopped = true;
                    cp.eraNoMaterial = true;
                    cards[target] = cp;
                    var btn = catalog.GetDefinition(199602);
                    if (btn != null) Move(EraGenerate(btn, player), Z.Hand, MoveReason.Move, player);
                    EmitEraTrigger(99602, "timestop", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.TimeStopRelease:
                {
                    if (!Has(target)) return false;
                    var cp = cards[target];
                    cp.battleProof = false;
                    cp.eraTimeStopped = false;
                    cp.eraNoMaterial = false;
                    cards[target] = cp;
                    Move(source, Z.None, MoveReason.Move);
                    EmitEraTrigger(199602, "release", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.DnaSurgeryApply:
                {
                    // 99603 DNA强化改造手术: Boost all own Female monsters (+1000 ATK & protection)
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) == player && Zone(i) == Z.Monster && cards[i].up && IsEraFemale(i))
                        {
                            if (param == 0) Modify(i, source, new ModifyAction { change = Change.Attack, amount = 1000, duration = Duration.WhileSource });
                            else if (param == 1) Modify(i, source, new ModifyAction { change = Change.PreventTarget, duration = Duration.WhileSource });
                            else Modify(i, source, new ModifyAction { change = Change.ProtectDestruction, duration = Duration.WhileSource });
                        }
                    }
                    EmitEraTrigger(99603, "surgery", player, source);
                    return true;
                }

                case GenericEraEffect.GenderSwapKarma:
                {
                    // 99606 性转换炮 达磨羯磨: Swap Male <-> Female; send unchanged (Genderless / Futanari) to GY
                    for (int i = 0; i < Count; i++)
                    {
                        if (Zone(i) != Z.Monster || !cards[i].up) continue;
                        string g = EraGender(i);
                        if (g == "Male") { var cp = cards[i]; cp.eraGenderOverride = "Female"; cards[i] = cp; }
                        else if (g == "Female") { var cp = cards[i]; cp.eraGenderOverride = "Male"; cards[i] = cp; }
                        else Move(i, Z.Graveyard, MoveReason.Move);
                    }
                    EmitEraTrigger(99606, "karma", player, source);
                    return true;
                }

                case GenericEraEffect.SuperZCycle:
                {
                    // 99607 精力增强剂 超级Z: Both players recycle up to 6 from opp GY, heal 500 per card, draw 1 per 2 cards
                    for (int seat = 0; seat < 2; seat++)
                    {
                        int other = 1 - seat;
                        int moved = 0;
                        for (int i = 0; i < Count && moved < 6; i++)
                        {
                            if (Controller(i) == other && Zone(i) == Z.Graveyard)
                            {
                                if (Move(i, Z.Deck, MoveReason.Move, other)) moved++;
                            }
                        }
                        if (moved > 0)
                        {
                            Shuffle(other);
                            Adjust(other, moved * 500);
                            if (moved >= 2) Draw(seat, moved / 2);
                        }
                    }
                    EmitEraTrigger(99607, "superz", player, source);
                    return true;
                }

                case GenericEraEffect.MothTrapFem:
                {
                    // 99620 誘蛾灯の罠－雌化誘導－: Turn non-Female target into Female, 0 ATK/DEF, negated until end of turn
                    if (!Has(target)) return false;
                    var cp = cards[target];
                    cp.eraGenderOverride = "Female";
                    cards[target] = cp;
                    int curAtk = Attack(target);
                    if (curAtk > 0) Modify(target, source, new ModifyAction { change = Change.Attack, amount = -curAtk, duration = Duration.Turn });
                    Modify(target, source, new ModifyAction { change = Change.Silence, duration = Duration.Turn });
                    EmitEraTrigger(99620, "fem_trap", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.SensoryDeprivationTick:
                {
                    // 99650 感觉遮断的落穴: Lock female monster (DEF, negated, no material) + heal 1000; destroy card after 5 ticks (keep character)
                    if (!Has(target)) return false;
                    var cp = cards[target];
                    cp.defending = true;
                    cp.eraNoMaterial = true;
                    cp.sensoryOwner = (sbyte)(player + 1);
                    cp.eraCounters++;
                    cards[target] = cp;
                    Modify(target, source, new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });
                    Adjust(player, 1000);
                    if (cp.eraCounters >= 5) Move(target, Z.Graveyard, MoveReason.Destroy);
                    EmitEraTrigger(99650, "sensory", player, -1, new[] { target }, cp.eraCounters);
                    return true;
                }

                case GenericEraEffect.LabrynthHolePlace:
                {
                    if (!Has(target) || !HasBackRowSpace(player)) return false;
                    Move(target, Z.BackRow, MoveReason.Move, player);
                    EmitEraTrigger(99655, "place_hole", player, source, new[] { target });
                    return true;
                }

                case GenericEraEffect.LabrynthHoleDrain:
                {
                    if (!Has(target)) return false;
                    int defVal = cards[target].originalDefense;
                    if (Has(attacking))
                    {
                        Modify(attacking, source, new ModifyAction { change = Change.Attack, amount = -defVal, duration = Duration.UntilLeaves });
                        if (Attack(attacking) <= 0)
                        {
                            int orig = cards[attacking].originalAttack;
                            Move(attacking, Z.Graveyard, MoveReason.Destroy);
                            if (orig > 0) Adjust(opp, -orig);
                        }
                    }
                    EmitEraTrigger(99655, "drain", player, source, Has(attacking) ? new[] { attacking } : null);
                    return true;
                }

                case GenericEraEffect.MiaConvertPowerCell:
                {
                    var cellDef = catalog.GetDefinition(39760);
                    if (cellDef == null) return false;
                    int victim = Has(target) && Zone(target) == Z.Banished ? target : -1;
                    if (victim < 0)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            if (Zone(i) == Z.Banished && Controller(i) == opp &&
                                cards[i].card.id != 39760 && EraGender(i) == "Female")
                            {
                                victim = i;
                                break;
                            }
                        }
                    }
                    if (victim < 0 || cards[victim].card.id == 39760) return true;
                    var converted = cards[victim];
                    converted.eraActorId = EraActorId(victim);
                    if (converted.eraOriginal == null) converted.eraOriginal = converted.card;
                    converted.card = cellDef;
                    converted.originalAttack = cellDef.atk;
                    converted.originalDefense = cellDef.def;
                    cards[victim] = converted;
                    return true;
                }

                case GenericEraEffect.ClimaxCountdownStart:
                {
                    // 79606 高潮的倒计时: After 20 turns, opponent LP becomes 0.
                    if (player == 0 && climaxCountdown0 == 0) climaxCountdown0 = 20;
                    else if (player == 1 && climaxCountdown1 == 0) climaxCountdown1 = 20;
                    return true;
                }

                case GenericEraEffect.GenerateTokenToField:
                case GenericEraEffect.GenerateTokenToOppField:
                {
                    int destSeat = effect == GenericEraEffect.GenerateTokenToOppField ? opp : player;
                    var tokDef = catalog.GetDefinition(param);
                    if (tokDef == null || Placement(destSeat, false, tokDef.linkRating != 0) < 0) return true;
                    int tok = EraGenerate(tokDef, destSeat);
                    if (Move(tok, Z.Monster, MoveReason.Summon, destSeat, summonedBy: player))
                    {
                        var cp = cards[tok];
                        cp.special = true;
                        cp.defending = false;
                        cards[tok] = cp;
                    }
                    return true;
                }

                case GenericEraEffect.GenerateTokenToGY:
                {
                    var tokDef = catalog.GetDefinition(param);
                    if (tokDef == null) return true;
                    int tok = EraGenerate(tokDef, player);
                    Move(tok, Z.Graveyard, MoveReason.Move, player);
                    return true;
                }

                case GenericEraEffect.GenerateTokenToOppBanished:
                {
                    var tokDef = catalog.GetDefinition(param);
                    if (tokDef == null) return true;
                    int tok = EraGenerate(tokDef, opp);
                    if (Has(target))
                    {
                        var cp = cards[tok];
                        cp.eraActorId = EraActorId(target);
                        cards[tok] = cp;
                    }
                    Move(tok, Z.Banished, MoveReason.Banish, opp);
                    return true;
                }

                default:
                    return true;
            }
        }

        internal void EraCrestsTick(Phase phase, bool nextTurn)
        {
            if (Finished) return;
            if (nextTurn)
            {
                if (climaxCountdown0 > 0 && --climaxCountdown0 == 0 && !Finished) Adjust(1, -life[1]);
                if (climaxCountdown1 > 0 && --climaxCountdown1 == 0 && !Finished) Adjust(0, -life[0]);
            }
            if (Finished) return;
            if (phase == Phase.Standby && (handMonsterLockMask & (1 << ActivePlayer)) != 0)
            {
                int p = ActivePlayer;
                AddDuelistCounter(p, 1);
                int incubus = -1;
                bool hasMonster = false;
                for (int i = 0; i < Count; i++)
                {
                    if (Controller(i) == p && Zone(i) == Z.Monster)
                    {
                        hasMonster = true;
                        if (cards[i].card.id == 39490 && cards[i].up) incubus = i;
                    }
                }
                if (!hasMonster)
                {
                    for (int i = 0; i < Count; i++)
                    {
                        var z = Zone(i);
                        if (Controller(i) == p && cards[i].card.id == 39490 &&
                            (z == Z.Deck || z == Z.Graveyard || z == Z.Hand) && CanSpecial(p, cards[i].card, z))
                        {
                            Move(i, Z.Monster, MoveReason.Summon, p);
                            if (z == Z.Deck) Shuffle(p);
                            break;
                        }
                    }
                }
                else if (incubus >= 0)
                {
                    Modify(incubus, incubus, new ModifyAction { change = Change.Attack, amount = 500, duration = Duration.UntilLeaves });
                    Modify(incubus, incubus, new ModifyAction { change = Change.Defense, amount = 500, duration = Duration.UntilLeaves });
                }
                EmitEraTrigger(79490, "contract", p, -1);
            }
            if (phase == Phase.Main && !secondMain)
            {
                for (int i = 0; i < Count; i++)
                {
                    var cp = cards[i];
                    if (cp.zone != Z.Monster || !cp.up || cp.sensoryOwner <= 0) continue;
                    int owner = cp.sensoryOwner - 1;
                    cp.eraCounters++;
                    cards[i] = cp;
                    Adjust(owner, 1000);
                    if (cp.eraCounters >= 5) Move(i, Z.Graveyard, MoveReason.Destroy);
                    EmitEraTrigger(99650, "sensory", owner, -1, new[] { i }, cp.eraCounters);
                }
            }
        }

        internal void ApplyClimaxOutcome(int player, int cardId, int count, int parts, int strength, string trigger)
        {
            lastClimaxCount = count;
            lastClimaxParts = parts;
            lastClimaxStrength = strength;
            if ((uint)player > 1) return;
            int opp = 1 - player;
            switch (cardId)
            {
                case 79621:
                {
                    // Pot of Lust: climax -> draw 2; no climax -> banish up to 3 from player's Extra Deck.
                    if (count > 0)
                    {
                        Draw(player, 2);
                    }
                    else
                    {
                        int banished = 0;
                        for (int i = 0; i < Count && banished < 3; i++)
                        {
                            if (Controller(i) == player && Zone(i) == Z.ExtraDeck)
                            {
                                Move(i, Z.Banished, MoveReason.Banish, player);
                                banished++;
                            }
                        }
                    }
                    break;
                }
                case 79620:
                {
                    // Submissive Honey Pot: strong/multi-climax -> destroy opp Male & boost own Female; else steal opp Male.
                    int oppMale = -1;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) == opp && Zone(i) == Z.Monster && cards[i].up && HasEraPenis(i))
                        {
                            oppMale = i;
                            break;
                        }
                    }
                    if (oppMale < 0) break;
                    bool strongClimax = count > 0 && (parts >= 2 || strength >= 120);
                    if (strongClimax)
                    {
                        int halfAtk = cards[oppMale].originalAttack / 2;
                        Move(oppMale, Z.Graveyard, MoveReason.Destroy);
                        for (int i = 0; i < Count; i++)
                        {
                            if (Controller(i) == player && Zone(i) == Z.Monster && cards[i].up && IsEraFemale(i))
                            {
                                Modify(i, i, new ModifyAction { change = Change.Attack, amount = halfAtk, duration = Duration.UntilLeaves });
                                break;
                            }
                        }
                    }
                    else
                    {
                        Move(oppMale, Z.Monster, MoveReason.Move, player);
                    }
                    break;
                }
                case 79613:
                {
                    // Edge Race: real climax breaks the edge streak -> send 79613 to GY and clear counters.
                    if (count > 0 && trigger == "edge")
                    {
                        ClearDuelistCounters(player);
                        for (int i = 0; i < Count; i++)
                        {
                            if (Controller(i) == player && Zone(i) == Z.BackRow && cards[i].up && cards[i].card.id == 79613)
                            {
                                Move(i, Z.Graveyard, MoveReason.Move);
                                break;
                            }
                        }
                    }
                    break;
                }
                case 79610:
                {
                    // Change of Heart: strong/multi-climax permanently rewrites stolen Female's owner to player.
                    if (count > 0 && (parts >= 2 || strength >= 100))
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            var cp = cards[i];
                            if (cp.player == player && cp.owner != player && cp.zone == Z.Monster && cp.up && IsEraFemale(i))
                            {
                                cp.owner = player;
                                cards[i] = cp;
                                break;
                            }
                        }
                    }
                    break;
                }
                case 79530:
                {
                    // E.R.A Shaddoll Shadow-Prison Pulsation: climax adds +1 counter (cap 30).
                    if (count > 0)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            var cp = cards[i];
                            if (cp.player == player && cp.zone == Z.BackRow && cp.up && cp.card.id == 79530)
                            {
                                if (cp.eraCounters < 30)
                                {
                                    cp.eraCounters++;
                                    cards[i] = cp;
                                }
                                break;
                            }
                        }
                    }
                    break;
                }
                case 39912:
                {
                    // Aphrodisiac Cultivation Box: climax adds +1 counter; at 3+ reset to 0 and draw 1.
                    if (count > 0)
                    {
                        for (int i = 0; i < Count; i++)
                        {
                            var cp = cards[i];
                            if (cp.player == player && cp.zone == Z.Monster && cp.up && cp.card.id == 39912)
                            {
                                cp.eraCounters++;
                                if (cp.eraCounters >= 3)
                                {
                                    cp.eraCounters = 0;
                                    cards[i] = cp;
                                    Draw(player, 1);
                                }
                                else
                                {
                                    cards[i] = cp;
                                }
                                break;
                            }
                        }
                    }
                    break;
                }
            }
        }

        private int TopDeck(int player)
        {
            for (int i = deck.Count - 1; i >= 0; i--)
            {
                int slot = deck[i];
                if (Has(slot) && Zone(slot) == Z.Deck && Controller(slot) == player) return slot;
            }
            return -1;
        }
    }
}
