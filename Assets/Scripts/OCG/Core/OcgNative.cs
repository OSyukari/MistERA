using System;
using System.Runtime.InteropServices;

namespace MistEra.Duels.Ocg
{
    // P/Invoke surface of ocgcore.dll (Tools/OcgCore: ygopro-core + Mist Era arena / win-intercept / build-id patch).
    public static class OcgNative
    {
        const string Dll = "ocgcore";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate IntPtr ScriptReader(IntPtr name, IntPtr len);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint CardReader(uint code, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint MessageHandler(IntPtr pduel, uint type);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int EraReader(IntPtr pduel, IntPtr key, int player, uint code);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_script_reader(ScriptReader f);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_card_reader(CardReader f);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_message_handler(MessageHandler f);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr create_duel(uint seed);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void start_duel(IntPtr pduel, uint options);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void end_duel(IntPtr pduel);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_player_info(IntPtr pduel, int playerid, int lp, int startcount, int drawcount);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void get_log_message(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int get_message(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern uint process(IntPtr pduel);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void new_card(IntPtr pduel, uint code, byte owner, byte playerid, byte location, byte sequence, byte position);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int query_card(IntPtr pduel, byte playerid, byte location, byte sequence, uint queryFlag, byte[] buf, int useCache);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int query_field_count(IntPtr pduel, byte playerid, byte location);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int query_field_card(IntPtr pduel, byte playerid, byte location, uint queryFlag, byte[] buf, int useCache);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int query_field_info(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_responsei(IntPtr pduel, int value);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_responseb(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int preload_script(IntPtr pduel, string scriptName);

        // Mist Era additions
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_era_reader(EraReader f);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr get_core_build_id();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void mask_hidden(IntPtr pduel, byte viewer, uint seed);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int snapshot_size(IntPtr pduel);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void snapshot_save(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void snapshot_load(IntPtr pduel, byte[] buf);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr state_save(IntPtr pduel);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void state_load(IntPtr pduel, IntPtr state);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void state_free(IntPtr pduel, IntPtr state);

        // Mist Era live board debug manipulation
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_move_card(
            IntPtr pduel, byte srcPlayer, byte srcLoc, byte srcSeq, byte dstPlayer, byte dstLoc, byte dstSeq, byte dstPos, uint flags);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_set_position(
            IntPtr pduel, byte playerid, byte loc, byte seq, byte pos);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_reset_uses(
            IntPtr pduel, byte mode, byte playerid, byte loc, byte seq);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_set_lp(
            IntPtr pduel, byte playerid, int lp);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_add_counter(
            IntPtr pduel, byte playerid, byte loc, byte seq, ushort counterType, int delta);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_detach_all(
            IntPtr pduel, byte playerid, byte loc, byte seq);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_shuffle_deck(
            IntPtr pduel, byte playerid);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int debug_refresh_prompt(
            IntPtr pduel);

        public const uint ProcessorBufferLen = 0x0fffffff;
        public const uint ProcessorWaiting = 0x10000000;
        public const uint ProcessorEnd = 0x20000000;
        public const int ResponseSize = 256;

        public static string BuildId => Marshal.PtrToStringAnsi(get_core_build_id());
    }
}
