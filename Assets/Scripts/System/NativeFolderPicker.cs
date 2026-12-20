using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

/// <summary>
/// Opens a native folder selection dialog (EditorUtility in Unity Editor, Windows Vista+ IFileOpenDialog on Windows standalone).
/// Returns null if the user cancels or the platform is unsupported.
/// </summary>
public static class NativeFolderPicker
{
    public static string PickFolder(string title, string initialDirectory = "")
    {
#if UNITY_EDITOR
        string picked = UnityEditor.EditorUtility.OpenFolderPanel(title ?? "Select Folder", initialDirectory ?? "", "");
        return string.IsNullOrWhiteSpace(picked) ? null : picked;
#elif UNITY_STANDALONE_WIN
        return PickFolderWindows(title ?? "Select Folder", initialDirectory ?? "");
#else
        return null;
#endif
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    static readonly Guid ClsidFileOpenDialog = new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    static readonly Guid IidIFileDialog = new Guid("42F85136-DB7E-439C-85F1-E4075D135FC8");
    static readonly Guid IidIShellItem = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    const uint ClsctxInprocServer = 0x1;
    const uint CoInitApartmentThreaded = 0x2;
    const uint CoInitDisableOle1Dde = 0x4;
    const int HResultOk = 0;
    const int HResultFalse = 1;
    const int HResultRpcChangedMode = unchecked((int)0x80010106);
    const int HResultErrorCancelled = unchecked((int)0x800704C7);

    const uint FosNoChangeDir = 0x00000008;
    const uint FosPickFolders = 0x00000020;
    const uint FosForceFileSystem = 0x00000040;
    const uint FosPathMustExist = 0x00000800;
    const uint RequiredFolderOptions = FosPickFolders | FosForceFileSystem | FosNoChangeDir | FosPathMustExist;
    const uint SigdnFileSysPath = 0x80058000;

    const int VTableSlotRelease = 2;
    const int VTableSlotShow = 3;
    const int VTableSlotSetOptions = 9;
    const int VTableSlotGetOptions = 10;
    const int VTableSlotSetFolder = 12;
    const int VTableSlotSetTitle = 17;
    const int VTableSlotGetResult = 20;
    const int VTableSlotShellItemGetDisplayName = 5;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate uint ReleaseDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int ShowDelegate(IntPtr self, IntPtr hwndOwner);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetOptionsDelegate(IntPtr self, uint fos);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetOptionsDelegate(IntPtr self, out uint pfos);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetFolderDelegate(IntPtr self, IntPtr psi);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetTitleDelegate(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string pszTitle);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetResultDelegate(IntPtr self, out IntPtr ppsi);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDisplayNameDelegate(IntPtr self, uint sigdnName, out IntPtr ppszName);

    const uint BifReturnOnlyFsDirs = 0x00000001;
    const uint BifNewDialogStyle = 0x00000040;
    const uint BifNoneNewFolderButton = 0x00000200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BrowseInfoW
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszTitle;
        public uint ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetActiveWindow();

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

    [DllImport("ole32.dll")]
    static extern void CoTaskMemFree(IntPtr pv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string pszPath, IntPtr pbc, ref Guid riid, out IntPtr ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHBrowseForFolderW(ref BrowseInfoW lpbi);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder pszPath);

    static T GetVTableDelegate<T>(IntPtr comPtr, int slotIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }

    static void ReleaseCom(ref IntPtr comPtr)
    {
        if (comPtr == IntPtr.Zero) return;
        GetVTableDelegate<ReleaseDelegate>(comPtr, VTableSlotRelease)(comPtr);
        comPtr = IntPtr.Zero;
    }

    static string PickFolderWindows(string title, string initialDirectory)
    {
        if (TryPickFolderModern(title, initialDirectory, showDialog: true, out string picked, out _))
            return picked;
        return PickFolderLegacy(title);
    }

#if UNITY_EDITOR_WIN
    public static bool VerifyModernDialogSetup(string title, string initialDirectory, out string error)
    {
        return TryPickFolderModern(title ?? "Select Folder", initialDirectory ?? "", showDialog: false, out _, out error);
    }
#endif

    static bool TryPickFolderModern(string title, string initialDirectory, bool showDialog, out string picked, out string error)
    {
        IntPtr owner = showDialog ? GetActiveWindow() : IntPtr.Zero;
        int coInit = CoInitializeEx(IntPtr.Zero, CoInitApartmentThreaded | CoInitDisableOle1Dde);
        if (coInit == HResultRpcChangedMode)
        {
            string threadPicked = null;
            string threadError = null;
            bool threadOk = false;
            var staThread = new Thread(() =>
            {
                int staInit = CoInitializeEx(IntPtr.Zero, CoInitApartmentThreaded | CoInitDisableOle1Dde);
                bool shouldUninitSta = staInit == HResultOk || staInit == HResultFalse;
                if (!shouldUninitSta)
                {
                    threadError = $"CoInitializeEx failed on STA thread: 0x{staInit:X8}";
                    return;
                }
                try
                {
                    threadOk = TryPickFolderModernCore(owner, title, initialDirectory, showDialog, out threadPicked, out threadError);
                }
                finally
                {
                    CoUninitialize();
                }
            });
            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            staThread.Join();
            picked = threadPicked;
            error = threadError;
            return threadOk;
        }

        bool shouldUninit = coInit == HResultOk || coInit == HResultFalse;
        if (!shouldUninit)
        {
            picked = null;
            error = $"CoInitializeEx failed: 0x{coInit:X8}";
            return false;
        }

        try
        {
            return TryPickFolderModernCore(owner, title, initialDirectory, showDialog, out picked, out error);
        }
        finally
        {
            CoUninitialize();
        }
    }

    static bool TryPickFolderModernCore(IntPtr owner, string title, string initialDirectory, bool showDialog, out string picked, out string error)
    {
        picked = null;
        error = null;
        IntPtr dialog = IntPtr.Zero;
        IntPtr folderItem = IntPtr.Zero;
        IntPtr resultItem = IntPtr.Zero;
        IntPtr pathPtr = IntPtr.Zero;

        try
        {
            Guid clsid = ClsidFileOpenDialog;
            Guid iidDialog = IidIFileDialog;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iidDialog, out dialog);
            if (hr < 0 || dialog == IntPtr.Zero)
            {
                error = $"CoCreateInstance(FileOpenDialog) failed: 0x{hr:X8}";
                return false;
            }

            var getOptions = GetVTableDelegate<GetOptionsDelegate>(dialog, VTableSlotGetOptions);
            var setOptions = GetVTableDelegate<SetOptionsDelegate>(dialog, VTableSlotSetOptions);
            hr = getOptions(dialog, out uint options);
            if (hr < 0)
            {
                error = $"IFileDialog.GetOptions failed: 0x{hr:X8}";
                return false;
            }

            hr = setOptions(dialog, options | RequiredFolderOptions);
            if (hr < 0)
            {
                error = $"IFileDialog.SetOptions failed: 0x{hr:X8}";
                return false;
            }

            if (!string.IsNullOrEmpty(title))
            {
                var setTitle = GetVTableDelegate<SetTitleDelegate>(dialog, VTableSlotSetTitle);
                hr = setTitle(dialog, title);
                if (hr < 0)
                {
                    error = $"IFileDialog.SetTitle failed: 0x{hr:X8}";
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                string fullInitial = Path.GetFullPath(initialDirectory);
                Guid iidShellItem = IidIShellItem;
                hr = SHCreateItemFromParsingName(fullInitial, IntPtr.Zero, ref iidShellItem, out folderItem);
                if (hr >= 0 && folderItem != IntPtr.Zero)
                {
                    var setFolder = GetVTableDelegate<SetFolderDelegate>(dialog, VTableSlotSetFolder);
                    setFolder(dialog, folderItem);
                }
            }

            if (!showDialog)
            {
                hr = getOptions(dialog, out uint appliedOptions);
                if (hr < 0 || (appliedOptions & RequiredFolderOptions) != RequiredFolderOptions)
                {
                    error = $"IFileDialog options verification failed: hr=0x{hr:X8}, applied=0x{appliedOptions:X8}";
                    return false;
                }
                return true;
            }

            var show = GetVTableDelegate<ShowDelegate>(dialog, VTableSlotShow);
            hr = show(dialog, owner);
            if (hr == HResultErrorCancelled)
            {
                picked = null;
                return true;
            }
            if (hr < 0)
            {
                error = $"IFileDialog.Show failed: 0x{hr:X8}";
                return false;
            }

            var getResult = GetVTableDelegate<GetResultDelegate>(dialog, VTableSlotGetResult);
            hr = getResult(dialog, out resultItem);
            if (hr < 0 || resultItem == IntPtr.Zero)
            {
                error = $"IFileDialog.GetResult failed: 0x{hr:X8}";
                return false;
            }

            var getDisplayName = GetVTableDelegate<GetDisplayNameDelegate>(resultItem, VTableSlotShellItemGetDisplayName);
            hr = getDisplayName(resultItem, SigdnFileSysPath, out pathPtr);
            if (hr < 0 || pathPtr == IntPtr.Zero)
            {
                error = $"IShellItem.GetDisplayName failed: 0x{hr:X8}";
                return false;
            }

            string path = Marshal.PtrToStringUni(pathPtr);
            picked = string.IsNullOrWhiteSpace(path) ? null : path;
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
        finally
        {
            if (pathPtr != IntPtr.Zero) CoTaskMemFree(pathPtr);
            ReleaseCom(ref resultItem);
            ReleaseCom(ref folderItem);
            ReleaseCom(ref dialog);
        }
    }

    static string PickFolderLegacy(string title)
    {
        var bi = new BrowseInfoW
        {
            hwndOwner = GetActiveWindow(),
            lpszTitle = title,
            ulFlags = BifReturnOnlyFsDirs | BifNewDialogStyle | BifNoneNewFolderButton
        };
        IntPtr pidl = SHBrowseForFolderW(ref bi);
        if (pidl == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(260);
            return SHGetPathFromIDListW(pidl, sb) ? sb.ToString() : null;
        }
        finally
        {
            CoTaskMemFree(pidl);
        }
    }
#endif
}
