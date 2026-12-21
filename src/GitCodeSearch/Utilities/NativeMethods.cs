using Microsoft.Win32.SafeHandles;
using System;
using System.Runtime.InteropServices;

namespace GitCodeSearch.Utilities;

internal static partial class NativeMethods
{
    private const string Comdlg32 = "comdlg32.dll";
    private const string Kernel32 = "kernel32.dll";
    private const string User32 = "user32.dll";
    private const string DwmApi = "dwmapi.dll";
    private const string Shell32 = "shell32.dll";

    internal const int ASFW_ANY = -1;

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllowSetForegroundWindow(int processId);

    internal const int WM_NCHITTEST = 0x0084;
    internal const int WM_NCLBUTTONDOWN = 0x00A1;
    internal const int WM_NCLBUTTONUP = 0x00A2;
    internal const int WM_NCMOUSELEAVE = 0x02A2;
    internal const int HTMAXBUTTON = 9;
    internal const int SM_CXSIZEFRAME = 32;
    internal const int SM_CXPADDEDBORDER = 92;

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(User32)]
    internal static partial int GetSystemMetrics(int index);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(User32)]
    internal static partial IntPtr GetFocus();

    internal const int WM_HOTKEY = 0x0312;
    internal const uint MOD_ALT = 0x1;
    internal const uint MOD_CONTROL = 0x2;
    internal const uint MOD_SHIFT = 0x4;
    internal const uint MOD_WIN = 0x8;
    // holding the keys does not repeat the message
    internal const uint MOD_NOREPEAT = 0x4000;

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(IntPtr hWnd, int id);

    internal const int CC_RGBINIT = 0x1;
    internal const int CC_FULLOPEN = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct CHOOSECOLOR
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public int rgbResult;
        public IntPtr lpCustColors;
        public int Flags;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public IntPtr lpTemplateName;

        public CHOOSECOLOR()
        {
            lStructSize = Marshal.SizeOf<CHOOSECOLOR>();
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Comdlg32, EntryPoint = "ChooseColorW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ChooseColor(ref CHOOSECOLOR chooseColor);

    internal const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    internal const int DWMWCP_ROUND = 2;

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(DwmApi)]
    internal static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);


    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Kernel32, EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial SafeJobHandle CreateJobObject(nint jobAttributes, string? name);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AssignProcessToJobObject(SafeJobHandle job, SafeProcessHandle process);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool TerminateJobObject(SafeJobHandle job, uint exitCode);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint handle);

    internal sealed class SafeJobHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Shell32, SetLastError = true)]
    public static partial int SHOpenFolderAndSelectItems(nint pidlFolder, uint cidl, [In] nint[] apidl, uint dwFlags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(Shell32, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial void SHParseDisplayName(string name, nint bindingContext, out nint pidl, uint sfgaoIn, out uint psfgaoOut);

}
