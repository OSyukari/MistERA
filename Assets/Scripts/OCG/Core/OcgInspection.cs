using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MistEra.Duels.Ocg
{
    // Binary contract with Tools/OcgCore/core/inspection.cpp. Id is local to a live
    // effect, CountCode is the engine's usage key, Description is a hint, not an ordinal.
    [StructLayout(LayoutKind.Sequential)]
    public struct OcgEffectInfo
    {
        public ulong Category, Flags;
        public uint Source, Description, Type, Code, Range, CountCode, Maximum, Used, Reset, ResetCount;
        public uint OperationLine, TargetLine, CostLine, ConditionLine, Id, Script;
        uint traits;
        public int Value;

        public bool Action => (Type & 0x8) != 0;
        public bool Conditional => (traits & 1) != 0;
        public bool Granted => (traits & 2) != 0;
        public bool Shared => CountCode != 0 && (CountCode & 0x0fffffff) != 1;
        public bool PerDuel => (CountCode & 0x20000000) != 0;
        public bool PerChain => (CountCode & 0x40000000) != 0;
        public bool Aroused => Code == 0x2000e0e5 || Code == 0xe0eb;
        public bool Targets => (Flags & 0x10) != 0;
        public bool NoTurnReset => (Flags & 0x400000) != 0;
    }

    public static class OcgInspection
    {
        [DllImport("ocgcore", CallingConvention = CallingConvention.Cdecl)]
        static extern int inspect_effects_v1(IntPtr handle, int mode, int player, int location,
            int index, int viewer, [Out] OcgEffectInfo[] output, int capacity);

        [ThreadStatic] static OcgEffectInfo[] buffer;
        static bool missing;
        public static bool PluginMissing => missing;

        // Seat arguments are table seats, not core player numbers. Without an explicit
        // viewer, only public cards and the current player's offered options are available.
        public static bool Card(OcgDuelHost host, int seat, int location, int sequence,
            List<OcgEffectInfo> output, int viewer = -1)
        {
            output.Clear();
            if (host == null || (uint)seat > 1 || (uint)sequence > 255) return false;
            int count = Read(host, 0, host.SeatToCore(seat), location, sequence, viewer);
            for (int i = 0; i < count; i++) output.Add(buffer[i]);
            return count >= 0;
        }

        public static bool Prompt(OcgDuelHost host, int index, out OcgEffectInfo info, int viewer = -1)
        {
            info = default;
            if (host == null || !host.HasPrompt || Read(host, 1, 0, 0, index, viewer) != 1) return false;
            info = buffer[0];
            return true;
        }

        public static bool Chain(OcgDuelHost host, int index, out OcgEffectInfo info, int viewer = -1)
        {
            info = default;
            if (Read(host, 2, 0, 0, index, viewer) != 1) return false;
            info = buffer[0];
            return true;
        }

        // For bot searches on a bare duel: `player` and `viewer` are core player numbers here.
        internal static bool Card(OcgDuel duel, int player, int location, int sequence, List<OcgEffectInfo> output, int viewer)
            => Copy(Read(duel, 0, player, location, sequence, viewer), output);

        // Continuous effects of a card on the field that reach its owner's opponent. Empty with older plugins.
        internal static bool Locks(OcgDuel duel, int player, int location, int sequence, List<OcgEffectInfo> output, int viewer)
            => Copy(Read(duel, 3, player, location, sequence, viewer), output);

        // The effect behind an option of the prompt the duel is waiting at.
        internal static bool Option(OcgDuel duel, int index, int viewer, out OcgEffectInfo info)
        {
            bool found = Read(duel, 1, 0, 0, index, viewer) == 1;
            info = found ? buffer[0] : default;
            return found;
        }

        static bool Copy(int count, List<OcgEffectInfo> output)
        {
            output.Clear();
            for (int i = 0; i < count; i++) output.Add(buffer[i]);
            return count >= 0;
        }

        static int Read(OcgDuelHost host, int mode, int player, int location, int index, int viewer)
            => host == null || viewer > 1 ? -1
                : Read(host.Duel, mode, player, location, index, viewer >= 0 ? host.SeatToCore(viewer) : viewer);

        static int Read(OcgDuel duel, int mode, int player, int location, int index, int viewer)
        {
            if (missing || duel == null || duel.Handle == IntPtr.Zero ||
                index < 0 || viewer < -1 || viewer > 1) return -1;
            buffer ??= new OcgEffectInfo[32];
            try
            {
                int count = inspect_effects_v1(duel.Handle, mode, player, location, index, viewer, buffer, buffer.Length);
                if (count <= buffer.Length) return count;
                buffer = new OcgEffectInfo[count];
                count = inspect_effects_v1(duel.Handle, mode, player, location, index, viewer, buffer, buffer.Length);
                return count <= buffer.Length ? count : -1;
            }
            catch (EntryPointNotFoundException)
            {
                // Older plugins can still service the standard query and card hints.
                missing = true;
                return -1;
            }
        }
    }
}
