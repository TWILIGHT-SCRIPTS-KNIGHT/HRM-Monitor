using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HRMMonitor;

/// <summary>
/// Gives a WPF window a real, blurred acrylic backdrop.
///
/// A WPF window cannot draw a blur of what is behind it: DWM composites the desktop,
/// and <c>AllowsTransparency="True"</c> disables that composition entirely. The working
/// route is to keep the window non-layered and ask DWM for the accent blur through
/// <c>SetWindowCompositionAttribute</c>, which is what Windows Terminal and the Start
/// menu themselves use. The XAML then paints translucent surfaces on top of it.
///
/// Everything here fails soft: on a Windows build without the API the calls return
/// non-zero and the window simply keeps its own opaque background.
/// </summary>
internal static class GlassWindow
{
    private const int WcaAccentPolicy = 19;
    private const int AccentDisabled = 0;

    // 0xAABBGGRR: near-zero white, enough to keep acrylic blurring without tinting.
    private const int ClearTint = 0x01FFFFFF;
    private const int AccentEnableAcrylicBlurBehind = 4;
    private const int AccentEnableBlurBehind = 3;

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public enum Backdrop
    {
        /// <summary>Dark tinted blur: the normal window material.</summary>
        Tinted,
        /// <summary>Blur with a clear tint, for a see-through window that still frosts what is behind it.</summary>
        Clear,
        /// <summary>No backdrop at all; the desktop shows through untouched.</summary>
        Off
    }

    /// <summary>
    /// Sets the backdrop for an existing window. Clear keeps the acrylic blur but drops its
    /// tint, so the desktop is frosted rather than the raw pixels; Off removes the accent
    /// entirely, which is what previously made the window look opaque no matter how clear
    /// its own paint was.
    /// </summary>
    public static void SetBackdrop(Window window, Backdrop mode)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        switch (mode)
        {
            case Backdrop.Tinted:
                Apply(window);
                break;
            case Backdrop.Clear:
                SetDwmFrame(hwnd);
                // A little alpha is needed: acrylic with a fully zero tint stops showing blur.
                if (!TryAccent(hwnd, AccentEnableAcrylicBlurBehind, ClearTint))
                {
                    TryAccent(hwnd, AccentEnableBlurBehind, ClearTint);
                }
                break;
            default:
                TryAccent(hwnd, AccentDisabled, 0);
                break;
        }
    }

    /// <summary>Applies dark mode, rounded corners and an acrylic backdrop to <paramref name="window"/>.</summary>
    public static void Apply(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        SetDwmFrame(hwnd);

        // Tint the blur toward the app's own background so 11px hint text stays legible
        // over a bright wallpaper. GradientColor is 0xAABBGGRR.
        int tint = unchecked((int)0xB4121218);
        if (!TryAccent(hwnd, AccentEnableAcrylicBlurBehind, tint))
        {
            // Windows 10 1803-1809 has no acrylic state; plain blur is still better than none.
            TryAccent(hwnd, AccentEnableBlurBehind, tint);
        }
    }

    /// <summary>Dark titlebar treatment and rounded corners; independent of the backdrop.</summary>
    private static void SetDwmFrame(IntPtr hwnd)
    {
        int dark = 1;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        // Windows 11 only; on Windows 10 this is ignored and the corners stay square.
        int round = DwmwcpRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));
    }

    private static bool TryAccent(IntPtr hwnd, int state, int tint)
    {
        var policy = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = 2,
            GradientColor = tint
        };

        int size = Marshal.SizeOf(policy);
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, buffer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = buffer,
                SizeOfData = size
            };

            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
