using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The Windows color dialog (ChooseColor), without the Windows Forms assembly.
/// </summary>
internal static partial class ColorDialog
{
    /// <summary>
    /// The 16 custom colors of the dialog, kept while the application runs, as COLORREF (0x00BBGGRR).
    /// </summary>
    private static readonly int[] customColors_ = new int[16];

    /// <summary>
    /// Shows the dialog with <paramref name="initial"/> selected; null when it was cancelled.
    /// </summary>
    public static Color? Show(Window? owner, Color initial)
    {
        var handle = GCHandle.Alloc(customColors_, GCHandleType.Pinned);
        try
        {
            var chooseColor = new NativeMethods.CHOOSECOLOR
            {
                lStructSize = Marshal.SizeOf<NativeMethods.CHOOSECOLOR>(),
                hwndOwner = owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle,
                rgbResult = initial.R | initial.G << 8 | initial.B << 16,
                lpCustColors = handle.AddrOfPinnedObject(),
                Flags = NativeMethods.CC_RGBINIT | NativeMethods.CC_FULLOPEN,
            };

            if (!NativeMethods.ChooseColor(ref chooseColor))
                return null;

            int rgb = chooseColor.rgbResult;
            return Color.FromRgb((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16));
        }
        finally
        {
            handle.Free();
        }
    }

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
