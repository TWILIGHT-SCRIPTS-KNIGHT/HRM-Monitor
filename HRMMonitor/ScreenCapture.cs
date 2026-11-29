using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HRMMonitor;

/// <summary>
/// Grabs the pixels behind a window so the app can draw its own frosted backdrop.
///
/// DWM acrylic is only ever the dark material on a layered window (AllowsTransparency),
/// so an actually see-through window with real blur has to blur the desktop itself. The
/// window is excluded from captures while that is happening, otherwise the capture would
/// contain the previous frame of the window and the blur would smear our own content.
/// </summary>
internal static class ScreenCapture
{
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;
    private const int WdaNone = 0;
    private const int WdaExcludeFromCapture = 0x11;
    private const int BiRgb = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, int affinity);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint rop);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    /// <summary>Keeps this window out of screen captures, or puts it back.</summary>
    public static void ExcludeFromCapture(IntPtr hwnd, bool exclude)
    {
        try
        {
            SetWindowDisplayAffinity(hwnd, exclude ? WdaExcludeFromCapture : WdaNone);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Copies the screen behind <paramref name="window"/>, expanded by <paramref name="padding"/>
    /// device-independent pixels so a blur has real pixels to sample at the edges.
    /// </summary>
    public static BitmapSource? CaptureBehindWindow(Window window, int padding)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out Rect rect))
            {
                return null;
            }

            double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            int pad = (int)Math.Round(padding * scale);
            int width = rect.Right - rect.Left + pad * 2;
            int height = rect.Bottom - rect.Top + pad * 2;
            return Capture(rect.Left - pad, rect.Top - pad, width, height);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource? Capture(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
        {
            return null;
        }

        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            BitmapInfoHeader header = new BitmapInfoHeader
            {
                Size = Marshal.SizeOf<BitmapInfoHeader>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32,
                Compression = BiRgb
            };

            bitmap = CreateDIBSection(memory, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero)
            {
                return null;
            }

            previous = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, width, height, screen, x, y, SrcCopy | CaptureBlt))
            {
                return null;
            }

            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            BitmapSource frame = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Bgr32, null, pixels, stride);
            frame.Freeze();
            return frame;
        }
        finally
        {
            if (previous != IntPtr.Zero)
            {
                SelectObject(memory, previous);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }

            if (memory != IntPtr.Zero)
            {
                DeleteDC(memory);
            }

            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
