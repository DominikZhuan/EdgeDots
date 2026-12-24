using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

// Keep the texture anchored to the screen. Moving the circles reveals different
// pixels of the same strip, even between desktop captures.
sealed class InverseStrip {
    const uint ExcludeFromCapture = 0x11;
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint value);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool GetWindowDisplayAffinity(IntPtr window, out uint value);

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct OsVersion {
        public int Size, Major, Minor, Build, Platform;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string ServicePack;
    }
    [DllImport("ntdll.dll",ExactSpelling=true)]
    static extern int RtlGetVersion(ref OsVersion version);
    static bool SupportsExclusion() {
        // Older builds treat 0x11 as WDA_MONITOR and return a black rectangle.
        // Ask Windows directly: .NET Framework can see compatibility versions.
        var os = new OsVersion { Size = Marshal.SizeOf(typeof(OsVersion)) };
        return RtlGetVersion(ref os)==0 && os.Build>=19041;
    }
    public static bool Exclude(IntPtr window, bool enabled) {
        uint effective;
        if (enabled && !SupportsExclusion()) return false;
        uint requested = enabled ? ExcludeFromCapture : 0;
        return SetWindowDisplayAffinity(window, requested) &&
            GetWindowDisplayAffinity(window, out effective) && effective == requested;
    }
    public static ImageBrush BrushFor(BitmapSource image, Rect viewport) {
        return new ImageBrush(image) {
            ViewportUnits = BrushMappingMode.Absolute, Viewport = viewport,
            Stretch = Stretch.Fill, TileMode = TileMode.None
        };
    }
    // The preview uses the static landscape, never a capture of the user's desktop.
    public static BitmapSource InvertPreview(byte[] bgra, int width, int height) {
        var pixels = new byte[bgra.Length];
        for (int i = 0; i < pixels.Length; i += 4) {
            pixels[i] = (byte)(255 - bgra[i]);
            pixels[i+1] = (byte)(255 - bgra[i+1]);
            pixels[i+2] = (byte)(255 - bgra[i+2]);
        }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width*4);
        image.Freeze();
        return image;
    }

    readonly int x, y, width, height;
    readonly byte[] pixels;
    readonly WriteableBitmap image;
    public readonly ImageBrush Fill;
    public InverseStrip(Dots row) {
        var origin = row.PointToScreen(new Point());
        var end = row.PointToScreen(new Point(row.Width, row.Height));
        x = (int)Math.Round(origin.X);
        y = (int)Math.Round(origin.Y);
        width = Math.Max(1, (int)Math.Round(end.X) - x);
        height = Math.Max(1, (int)Math.Round(end.Y) - y);
        pixels = new byte[width*height*4];
        image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
        Fill = BrushFor(image, new Rect(0, 0, row.Width, row.Height));
    }
    // One request is in flight at a time. Only the worker touches the capture
    // buffer during Read. The UI thread copies it to the reusable WPF surface.
    public bool Read() {
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try {
            using (var strip = new Drawing.Bitmap(width, height, width*4,
                Drawing.Imaging.PixelFormat.Format32bppRgb, pinned.AddrOfPinnedObject()))
            using (var g = Drawing.Graphics.FromImage(strip)) {
                // NOTSRCCOPY performs (255-R, 255-G, 255-B) for each pixel.
                g.CopyFromScreen(x, y, 0, 0, strip.Size, Drawing.CopyPixelOperation.NotSourceCopy);
            }
            return true;
        } catch (Win32Exception) { return false; }
          catch (ExternalException) { return false; }
          catch (ArgumentException) { return false; }
          catch (InvalidOperationException) { return false; }
        finally { pinned.Free(); }
    }
    public void Present() {
        image.WritePixels(new Int32Rect(0, 0, width, height), pixels, width*4, 0);
    }
}
