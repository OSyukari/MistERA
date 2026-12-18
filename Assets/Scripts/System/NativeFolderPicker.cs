using System;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Opens a native folder selection dialog (EditorUtility in Unity Editor, shell32 SHBrowseForFolderW on Windows standalone).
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
        return PickFolderWindows(title ?? "Select Folder");
#else
        return null;
#endif
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHBrowseForFolderW(ref BrowseInfoW lpbi);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder pszPath);

    [DllImport("ole32.dll")]
    static extern void CoTaskMemFree(IntPtr pv);

    static string PickFolderWindows(string title)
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
