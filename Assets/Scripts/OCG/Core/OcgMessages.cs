namespace MistEra.Duels.Ocg
{
    // Message ids written by the core (common.h). Values are the wire bytes.
    public static class OcgMsg
    {
        public const byte Retry = 1, Hint = 2, Win = 5;
        public const byte SelectBattleCmd = 10, SelectIdleCmd = 11, SelectEffectYn = 12, SelectYesNo = 13, SelectOption = 14,
            SelectCard = 15, SelectChain = 16, SelectPlace = 18, SelectPosition = 19, SelectTribute = 20, SelectCounter = 22,
            SelectSum = 23, SelectDisfield = 24, SortCard = 25, SelectUnselectCard = 26;
        public const byte ConfirmDecktop = 30, ConfirmCards = 31, ShuffleDeck = 32, ShuffleHand = 33, SwapGraveDeck = 35,
            ShuffleSetCard = 36, ReverseDeck = 37, DeckTop = 38, ShuffleExtra = 39, NewTurn = 40, NewPhase = 41, ConfirmExtratop = 42;
        public const byte Move = 50, PosChange = 53, Set = 54, Swap = 55, FieldDisabled = 56;
        public const byte Summoning = 60, Summoned = 61, SpSummoning = 62, SpSummoned = 63, FlipSummoning = 64, FlipSummoned = 65;
        public const byte Chaining = 70, Chained = 71, ChainSolving = 72, ChainSolved = 73, ChainEnd = 74, ChainNegated = 75, ChainDisabled = 76;
        public const byte RandomSelected = 81, BecomeTarget = 83;
        public const byte Draw = 90, Damage = 91, Recover = 92, Equip = 93, LpUpdate = 94, CardTarget = 96, CancelTarget = 97;
        public const byte PayLpCost = 100, AddCounter = 101, RemoveCounter = 102;
        public const byte Attack = 110, Battle = 111, AttackDisabled = 112, DamageStepStart = 113, DamageStepEnd = 114, MissedEffect = 120;
        public const byte TossCoin = 130, TossDice = 131, RockPaperScissors = 132, HandResult = 133;
        public const byte AnnounceRace = 140, AnnounceAttrib = 141, AnnounceCard = 142, AnnounceNumber = 143;
        public const byte CardHint = 160, TagSwap = 161, ReloadField = 162, AiName = 163, ShowHint = 164, PlayerHint = 165, MatchKill = 170;
        public const byte WinIntercepted = 181;   // Mist Era: Duel.SetWinIntercept
        public const byte StageNotify = 182;      // Mist Era: Stage.Notify
        public const byte StageAsk = 183;         // Mist Era: Stage.Ask (prompt)

        // Prompts that wait for a response (Retry re-asks the previous prompt).
        public static bool IsPrompt(byte id)
        {
            switch (id)
            {
                case SelectBattleCmd: case SelectIdleCmd: case SelectEffectYn: case SelectYesNo: case SelectOption:
                case SelectCard: case SelectChain: case SelectPlace: case SelectPosition: case SelectTribute:
                case SelectCounter: case SelectSum: case SelectDisfield: case SortCard: case SelectUnselectCard:
                case RockPaperScissors: case AnnounceRace: case AnnounceAttrib: case AnnounceCard: case AnnounceNumber:
                case StageAsk:
                    return true;
            }
            return false;
        }

        // Total length (id byte included) of the message starting at offset, or -1 for an unknown id.
        // Layouts follow the core's write_buffer sites (Tools/OcgCore/core).
        public static int Length(byte[] b, int offset)
        {
            int o = offset + 1, n;
            switch (b[offset])
            {
                case Retry: case Summoned: case SpSummoned: case FlipSummoned: case ChainEnd: case ReverseDeck:
                case AttackDisabled: case DamageStepStart: case DamageStepEnd:
                    break;
                case Hint: o += 6; break;
                case Win: case WinIntercepted: o += 2; break;
                case SelectBattleCmd: o += 1; n = b[o++]; o += n * 11; n = b[o++]; o += n * 8 + 2; break;
                case SelectIdleCmd:
                    o += 1;
                    for (int k = 0; k < 5; k++) { n = b[o++]; o += n * 7; }
                    n = b[o++]; o += n * 11 + 3;
                    break;
                case SelectEffectYn: o += 13; break;
                case SelectYesNo: o += 5; break;
                case SelectOption: o += 1; n = b[o++]; o += n * 4; break;
                case SelectCard: case SelectTribute: o += 4; n = b[o++]; o += n * 8; break;
                case SelectUnselectCard: o += 5; n = b[o++]; o += n * 8; n = b[o++]; o += n * 8; break;
                case SelectChain: o += 1; n = b[o++]; o += 9 + n * 14; break;
                case SelectPlace: case SelectDisfield: case SelectPosition: o += 6; break;
                case SelectCounter: o += 5; n = b[o++]; o += n * 9; break;
                case SelectSum: o += 8; n = b[o++]; o += n * 11; n = b[o++]; o += n * 11; break;
                case SortCard: case ConfirmDecktop: case ConfirmExtratop: o += 1; n = b[o++]; o += n * 7; break;
                case ConfirmCards: o += 2; n = b[o++]; o += n * 7; break;
                case ShuffleDeck: case SwapGraveDeck: case NewTurn: case Chained: case ChainSolving: case ChainSolved:
                case ChainNegated: case ChainDisabled: case HandResult: case RockPaperScissors:
                    o += 1; break;
                case ShuffleHand: case ShuffleExtra: case RandomSelected: case Draw: o += 1; n = b[o++]; o += n * 4; break;
                case DeckTop: case PlayerHint: o += 6; break;
                case ShuffleSetCard: o += 1; n = b[o++]; o += n * 8; break;
                case NewPhase: o += 2; break;
                case Move: case Swap: case Chaining: o += 16; break;
                case PosChange: o += 9; break;
                case Set: case Summoning: case SpSummoning: case FlipSummoning: case Equip: case CardTarget: case CancelTarget:
                case Attack: case MissedEffect:
                    o += 8; break;
                case FieldDisabled: case MatchKill: o += 4; break;
                case BecomeTarget: n = b[o++]; o += n * 4; break;
                case Damage: case Recover: case LpUpdate: case PayLpCost: o += 5; break;
                case AddCounter: case RemoveCounter: o += 7; break;
                case Battle: o += 26; break;
                case TossCoin: case TossDice: o += 1; n = b[o++]; o += n; break;
                case AnnounceRace: case AnnounceAttrib: o += 6; break;
                case AnnounceCard: case AnnounceNumber: o += 1; n = b[o++]; o += n * 4; break;
                case CardHint: o += 9; break;
                case AiName: case ShowHint: n = b[o] | (b[o + 1] << 8); o += 2 + n + 1; break;
                case StageNotify:
                    o += 1; n = b[o] | (b[o + 1] << 8); o += 2 + n;
                    n = b[o++]; o += n * 4;
                    break;
                case StageAsk:
                    o += 1; n = b[o] | (b[o + 1] << 8); o += 2 + n;
                    o += 1; n = b[o++]; o += n * 4 + 4;
                    break;
                case ReloadField:
                    o += 1;
                    for (int p = 0; p < 2; p++)
                    {
                        o += 4;
                        for (int k = 0; k < 7; k++) o += b[o] != 0 ? 3 : 1;
                        for (int k = 0; k < 8; k++) o += b[o] != 0 ? 2 : 1;
                        o += 6;
                    }
                    n = b[o++]; o += n * 15;
                    break;
                default:
                    return -1;
            }
            return o - offset;
        }
    }

    public static class OcgLocation
    {
        public const byte Deck = 0x01, Hand = 0x02, MZone = 0x04, SZone = 0x08, Grave = 0x10, Removed = 0x20,
            Extra = 0x40, Overlay = 0x80, OnField = MZone | SZone;
    }

    public static class OcgPosition
    {
        public const byte FaceUpAttack = 0x1, FaceDownAttack = 0x2, FaceUpDefense = 0x4, FaceDownDefense = 0x8;
        public const byte FaceUp = FaceUpAttack | FaceUpDefense, FaceDown = FaceDownAttack | FaceDownDefense;
    }

    public static class OcgCardHintType
    {
        public const byte Turn = 1, Card = 2, Race = 3, Attribute = 4, Number = 5, DescAdd = 6, DescRemove = 7;
    }
}
