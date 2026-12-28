using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // Snapshotted by seat so rebuilding a duel does not depend on later training.
    [Serializable]
    public struct McDuelistStats
    {
        public int maxStamina, technique, sizeAttack;
    }

    public enum OcgDebugOpKind
    {
        MoveCard,
        SetPosition,
        ResetUses,
        SetLP,
        AddCounter,
        DetachAll,
        ShuffleDeck
    }

    [Serializable]
    public struct OcgDebugOp
    {
        public int atReply;
        public OcgDebugOpKind kind;
        public byte srcPlayer, srcLoc, srcSeq;
        public byte dstPlayer, dstLoc, dstSeq, dstPos;
        public uint flags;
        public int value;
    }

    // A core duel in the campaign save: the starting config plus every reply, enough to rebuild the duel by replay.
    // The fingerprint checks that the rebuild arrived at the saved board; on a mismatch (core, scripts, card data or
    // mods changed) the duel is restarted from the config (Docs/OCG/Plan_OcgCoreMigration.md, "Saving a paused duel").
    [Serializable]
    public sealed class OcgDuelSave
    {
        public const int CurrentFormat = 1;
        public int format = CurrentFormat;

        // Starting config
        public uint seed;
        public uint[][] mains, extras;      // by seat
        public int firstSeat;
        public bool[] bots = new bool[2];
        public OcgBotLevel[] levels;        // bot strength per seat (null in saves without it: Easy)
        public int lp = 8000, startHand = 5, drawCount = 1;
        public int[] startHands;            // optional starting hand size by seat (null: startHand for both)
        public uint[][] topCards;           // optional cards stacked on top of each seat's shuffled deck
        public bool dark;
        public Dictionary<int, int> genders;    // card code -> gender at duel start (OcgDuelHost.Genders)
        public Dictionary<int, int> opponentGenders;
        public Dictionary<int, string> characterBaseIds;
        public int[] duelistCodes;              // duelist card/avatar code per seat (0 = dummy)
        public OcgLibrary.CardRow[] duelistRows;
        public bool[] duelistHasPenis;
        public McDuelistStats[] mcStats;
#if UNITY_5_3_OR_NEWER
        public Dictionary<int, CardInstance> variants;
#endif

        // Replay
        public List<OcgReply> replies = new List<OcgReply>();
        public List<OcgDebugOp> debugOps;       // optional debug manipulations recorded at reply boundaries
        public List<int> eraLog = new List<int>();
        public int firstWinner = -1;         // first intercepted victory, verified against replay
        public bool nephilimFightBack;        // player choice outside the native reply stream
        public bool victoryPending;         // no core reply is sent for the choice to continue
        public ulong fingerprint;
        public string coreBuild;            // diagnostic only, never blocks loading

        // Table metadata (UI)
        public OcgResponseMode? responseMode; // absent in older saves
        public bool practice;
        public int opponentRefId = -1;
        public string opponentName;
        public string firstModule, secondModule;
        public Dictionary<int, string> art;
        public string[] seatGoalsJson;      // optional serialized OcgGoal[] JSON per seat
    }
}
