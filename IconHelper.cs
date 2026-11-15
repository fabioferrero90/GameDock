using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameDock;

/// <summary>Estrae l'icona originale (fino a 256 px) di file, eseguibili, collegamenti e cartelle.</summary>
internal static class IconHelper
{
    private const int RequestSize = 256;
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? GetIcon(string path)
    {
        if (Cache.TryGetValue(path, out var cached)) return cached;

        ImageSource? image = null;
        if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
        {
            // Loghi dei giochi (es. Xbox): l'immagine stessa è l'icona
            try { image = FromImageFile(path); } catch { }
        }
        if (image == null)
        {
            try { image = FromShellItem(path); } catch { }
        }
        if (image == null)
        {
            try { image = FromFileInfo(path); } catch { }
        }
        Cache[path] = image;
        return image;
    }

    private static BitmapSource? FromImageFile(string path)
    {
        if (!File.Exists(path)) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad; // non tiene il file aperto
        bmp.DecodePixelWidth = RequestSize;
        bmp.UriSource = new Uri(path);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static BitmapSource? FromShellItem(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return null;

        Guid iid = typeof(Native.IShellItemImageFactory).GUID;
        Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory);
        try
        {
            var size = new Native.SIZE { cx = RequestSize, cy = RequestSize };
            if (factory.GetImage(size, Native.SIIGBF_ICONONLY, out IntPtr hbmp) != 0 || hbmp == IntPtr.Zero)
                return null;
            return FromHBitmap(hbmp);
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static BitmapSource? FromHBitmap(IntPtr hbmp)
    {
        try
        {
            var ds = new Native.DIBSECTION();
            if (Native.GetObject(hbmp, Marshal.SizeOf<Native.DIBSECTION>(), ref ds) == 0 ||
                ds.dsBm.bmBits == IntPtr.Zero || ds.dsBm.bmBitsPixel != 32)
            {
                var fallback = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                fallback.Freeze();
                return fallback;
            }

            int w = ds.dsBm.bmWidth, h = ds.dsBm.bmHeight, stride = ds.dsBm.bmWidthBytes;
            var px = new byte[stride * h];
            Marshal.Copy(ds.dsBm.bmBits, px, 0, px.Length);

            // Le DIB con altezza positiva sono memorizzate dal basso verso l'alto.
            if (ds.dsBmih.biHeight > 0)
            {
                var row = new byte[stride];
                for (int y = 0; y < h / 2; y++)
                {
                    int a = y * stride, b = (h - 1 - y) * stride;
                    Buffer.BlockCopy(px, a, row, 0, stride);
                    Buffer.BlockCopy(px, b, px, a, stride);
                    Buffer.BlockCopy(row, 0, px, b, stride);
                }
            }

            bool hasAlpha = false;
            for (int i = 3; i < px.Length; i += 4)
                if (px[i] != 0) { hasAlpha = true; break; }
            if (!hasAlpha)
                for (int i = 3; i < px.Length; i += 4) px[i] = 255;

            BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
            bmp = TrimSmallIcon(bmp, px, w, h, stride);
            bmp.Freeze();
            return bmp;
        }
        finally
        {
            Native.DeleteObject(hbmp);
        }
    }

    /// <summary>
    /// Gli eseguibili che hanno solo icone piccole vengono restituiti centrati in un riquadro 256x256:
    /// in quel caso ritagliamo l'area utile, così l'icona riempie lo slot della dock.
    /// </summary>
    private static BitmapSource TrimSmallIcon(BitmapSource src, byte[] px, int w, int h, int stride)
    {
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                if (px[row + x * 4 + 3] <= 8) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return src;

        int side = Math.Max(maxX - minX + 1, maxY - minY + 1);
        if (side >= w * 0.6) return src;

        side = Math.Min(Math.Min(w, h), (int)(side * 1.08) + 2);
        int cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
        int x0 = Math.Clamp(cx - side / 2, 0, w - side);
        int y0 = Math.Clamp(cy - side / 2, 0, h - side);
        return new CroppedBitmap(src, new Int32Rect(x0, y0, side, side));
    }

    private static BitmapSource? FromFileInfo(string path)
    {
        var info = new Native.SHFILEINFO();
        uint flags = Native.SHGFI_ICON | Native.SHGFI_LARGEICON;
        if (!File.Exists(path) && !Directory.Exists(path)) flags |= Native.SHGFI_USEFILEATTRIBUTES;

        Native.SHGetFileInfo(path, Native.FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf(info), flags);
        if (info.hIcon == IntPtr.Zero) return null;
        try
        {
            var bmp = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        finally
        {
            Native.DestroyIcon(info.hIcon);
        }
    }
}
