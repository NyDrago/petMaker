using System.Runtime.InteropServices;
using Avalonia.Controls;
using SkiaSharp;

namespace PetMaker;

public sealed record AlphaMap(int Width, int Height, byte[] Alpha);

public static class InputShape
{
    const int ShapeInput = 2;
    const int ShapeSet = 0;
    const byte Threshold = 10;

    static IntPtr _display;
    static bool _disabled;

    public static bool Enabled { get; } = ShapeAllowed();

    static bool ShapeAllowed()
    {
        if (Environment.GetEnvironmentVariable("PETMAKER_SHAPE") == "1") return true;
        var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        return session != "wayland" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
    }

    [DllImport("libX11.so.6")]
    static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport("libX11.so.6")]
    static extern IntPtr XCreateBitmapFromData(IntPtr display, IntPtr drawable, byte[] data, uint width, uint height);

    [DllImport("libX11.so.6")]
    static extern int XFreePixmap(IntPtr display, IntPtr pixmap);

    [DllImport("libX11.so.6")]
    static extern int XFlush(IntPtr display);

    [DllImport("libXext.so.6")]
    static extern void XShapeCombineMask(IntPtr display, IntPtr dest, int destKind, int xOffset, int yOffset, IntPtr source, int op);

    public static IntPtr WindowId(Window window)
    {
        if (_disabled || !Enabled || !OperatingSystem.IsLinux()) return IntPtr.Zero;
        var handle = window.TryGetPlatformHandle();
        return handle is not null && handle.HandleDescriptor == "XID" ? handle.Handle : IntPtr.Zero;
    }

    public static AlphaMap? LoadAlpha(string path)
    {
        try
        {
            using var source = SKBitmap.Decode(path);
            if (source is null) return null;
            using var rgba = source.Copy(SKColorType.Rgba8888);
            if (rgba is null) return null;

            var width = rgba.Width;
            var height = rgba.Height;
            var stride = rgba.RowBytes;
            var pixels = rgba.GetPixelSpan();
            var alpha = new byte[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    alpha[y * width + x] = pixels[y * stride + x * 4 + 3];
            return new AlphaMap(width, height, alpha);
        }
        catch
        {
            return null;
        }
    }

    public static byte[] BuildMask(AlphaMap map, int width, int height, bool flip)
    {
        var stride = (width + 7) / 8;
        var bits = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Min(map.Height - 1, (int)((y + 0.5) * map.Height / height));
            for (var x = 0; x < width; x++)
            {
                var fx = flip ? width - 1 - x : x;
                var sx = Math.Min(map.Width - 1, (int)((fx + 0.5) * map.Width / width));
                if (map.Alpha[sy * map.Width + sx] > Threshold)
                    bits[y * stride + (x >> 3)] |= (byte)(1 << (x & 7));
            }
        }
        return bits;
    }

    public static void Apply(IntPtr windowId, byte[] bits, int width, int height, int offsetX, int offsetY)
    {
        if (_disabled || windowId == IntPtr.Zero || width <= 0 || height <= 0) return;
        try
        {
            if (_display == IntPtr.Zero) _display = XOpenDisplay(IntPtr.Zero);
            if (_display == IntPtr.Zero)
            {
                _disabled = true;
                return;
            }

            var pixmap = XCreateBitmapFromData(_display, windowId, bits, (uint)width, (uint)height);
            if (pixmap == IntPtr.Zero) return;
            XShapeCombineMask(_display, windowId, ShapeInput, offsetX, offsetY, pixmap, ShapeSet);
            XFreePixmap(_display, pixmap);
            XFlush(_display);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _disabled = true;
        }
    }

    public static void Clear(IntPtr windowId)
    {
        if (_disabled || windowId == IntPtr.Zero) return;
        try
        {
            if (_display == IntPtr.Zero) _display = XOpenDisplay(IntPtr.Zero);
            if (_display == IntPtr.Zero)
            {
                _disabled = true;
                return;
            }

            XShapeCombineMask(_display, windowId, ShapeInput, 0, 0, IntPtr.Zero, ShapeSet);
            XFlush(_display);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _disabled = true;
        }
    }
}
