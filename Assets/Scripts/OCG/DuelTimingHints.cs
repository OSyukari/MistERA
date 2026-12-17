namespace MistEra.Duels
{
    // Fast effects from Data/Cards/OCG, keyed by the saved ability id, not display order.
    // Source: https://github.com/Fluorohydride/ygopro-scripts/tree/032545d1b1911be036e1017202eba4fdca112fe7
    // c<cardId>.lua SetHintTiming and constant.lua. The two alternate-art Evil Twins
    // 9205574 and 36609519 use the scripts for 9205573 and 36609518 respectively.
    internal static class DuelTimingHints
    {
        private const uint DrawPhase = 0x1, MainEnd = 0x4, BattleStart = 0x8, BattleEnd = 0x10,
            EndPhase = 0x20, Monster = 0x1c0, Attack = 0x1000, DamageStep = 0x2000, ToHand = 0x200000;

        // These Fast abilities correspond to event-specific effects or scheduled
        // end-phase operations. Their legal offers already identify their event.
        internal static bool IsEventResponse(int cardId, string abilityId) => (cardId, abilityId) switch
        {
            (10065487, "summon") or
            (21522601, "reveal") or
            (29948294, "recover") or
            (33854624, "endSearch") or
            (34995106, "set") or
            (35487920, "return" or "retrieve") or
            (40251688, "search") or
            (41371602, "synchro") or
            (44146295, "endWipe") or
            (62022479, "set") or
            (94145021, "lock") => true,
            _ => false
        };

        // As in check_hint_timing, either controller-relative mask may match.
        // A one-argument SetHintTiming sets the same mask for both players.
        // The engine default for a free-chain effect without a hint is zero.
        internal static bool Matches(int cardId, string abilityId, uint ownTiming, uint opponentTiming)
        {
            return (cardId, abilityId) switch
            {
                (2463794, "summon") or
                (5800323, "synchro") or
                (10584050, "blast1" or "blast12" or "blast13" or "blast14" or "blast15" or "blast2" or
                           "blast23" or "blast24" or "blast25" or "blast3" or "blast34" or "blast35" or
                           "blast4" or "blast45" or "blast5") or
                (12375297, "tune") or
                (27204311, "tribute") or
                (30983281, "accelerate") or
                (32756828, "destroy") or
                (41165831, "extend") or
                (55273560, "callAlbaz") or
                (67680512, "link") or
                (69680031, "summon") or
                (73355772, "summon") or
                (73602965, "deploy") or
                (78397661, "summon") or
                (97268402, "silence") =>
                    (opponentTiming & (Monster | MainEnd)) != 0,

                (1041278, "split") or
                (3496543, "fuse" or "deploy") or
                (5380979, "activate") or
                (5431722, "negate") or
                (6195332, "shuffle") or
                (6637331, "summon") or
                (6763530, "revive") or
                (6855503, "revive") or
                (16693934, "revive") or
                (21848500, "banish") or
                (23151193, "destroy") or
                (28331069, "silence") or
                (29354228, "summon" or "recover") or
                (29601381, "destroy") or
                (30271097, "destroy" or "revive") or
                (33854624, "summon") or
                (34433770, "recycle") or
                (37629703, "setLabrynth") or
                (38811586, "revive") or
                (39491690, "bounce") or
                (42158279, "ritual") or
                (44146295, "banish") or
                (45675980, "quickSynchro") or
                (51409648, "revive") or
                (56588755, "negate") or
                (60242223, "summon") or
                (67100549, "revive") or
                (69932023, "bounce") or
                (72444406, "release") or
                (72554664, "return") or
                (74018812, "setLabrynth") or
                (76072561, "split") or
                (77765207, "placeMonster" or "setST") or
                (78888899, "swapIn") or
                (80801743, "summon") or
                (81497285, "summonHand") or
                (82956214, "punish") or
                (83199011, "revive" or "attach") or
                (84523092, "destroy") or
                (85065943, "summon") or
                (90179822, "revive") or
                (90448279, "clear") or
                (92714517, "activate" or "bounce") or
                (93595154, "destroy") or
                (93672138, "pair") =>
                    (opponentTiming & (Monster | EndPhase)) != 0,

                (48285768, "evade") =>
                    (opponentTiming & (MainEnd | BattleStart | BattleEnd)) != 0,

                (1498449, "fuse") or
                (4731783, "destroy" or "revive") or
                (7375867, "fuse") or
                (9205574, "revive") or
                (15005145, "deployFromBackRow") or
                (18666161, "steal") or
                (20938824, "summon") or
                (21744288, "summon") or
                (36609519, "revive") or
                (42302563, "chorus") or
                (42493140, "deployFromBackRow") or
                (58139997, "deploy") or
                (59851535, "summon") or
                (64756282, "summon") or
                (72272462, "zero") or
                (78888899, "deployFromBackRow") or
                (95245544, "summon") or
                (95515789, "fuse") or
                (96030710, "deployFromBackRow") or
                (97698279, "deployFromBackRow") =>
                    (opponentTiming & MainEnd) != 0,

                (19271881, "recover") or
                (24092792, "revive") or
                (32756828, "place") or
                (67100549, "set") or
                (93595154, "set") =>
                    ((ownTiming | opponentTiming) & EndPhase) != 0,

                (6417578, "quickFuse") or
                (17751597, "recover") or
                (26077387, "deploy") or
                (28803166, "revive") or
                (42158279, "recover") or
                (55072170, "copy") or
                (81767888, "tokens" or "recover") or
                (93453053, "negate") or
                (94553671, "activate" or "search" or "recover") =>
                    (opponentTiming & EndPhase) != 0,

                (13597785, "swap") or
                (56651978, "call") or
                (59581480, "swap") or
                (80208225, "banish") or
                (85976588, "swap") =>
                    (opponentTiming & (Monster | MainEnd | EndPhase)) != 0,

                (32991300, "equip") =>
                    (opponentTiming & (MainEnd | EndPhase)) != 0,

                (10045474, "set" or "hand") or
                (21522601, "negate") or
                (23434538, "draw") or
                (42141493, "draw") or
                (84192580, "draw") or
                (93723936, "negate") =>
                    (opponentTiming & Monster) != 0,

                (43262273, "banish") =>
                    (opponentTiming & ToHand) != 0,

                (24299458, "disable") =>
                    (ownTiming & DamageStep) != 0 ||
                    (opponentTiming & (Monster | DamageStep)) != 0,

                (20508881, "draw" or "search") =>
                    (ownTiming & DrawPhase) != 0 ||
                    (opponentTiming & (DrawPhase | EndPhase)) != 0,

                (70226289, "summon") =>
                    (opponentTiming & (Monster | Attack | EndPhase)) != 0,

                _ => false
            };
        }
    }
}
