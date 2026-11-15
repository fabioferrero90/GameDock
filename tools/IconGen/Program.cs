using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconGen;

/// <summary>
/// Genera l'icona di GameDock (Assets\GameDock.ico + PNG) disegnandola in vettoriale a ogni dimensione.
/// Uso: dotnet run --project tools/IconGen -- &lt;cartella Assets&gt;
/// </summary>
internal static class Program
{
    private static readonly int[] IcoSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

    [STAThread]
    private static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "Assets";
        Directory.CreateDirectory(outDir);

        var pngs = new List<(int Size, byte[] Png)>();
        foreach (int size in IcoSizes) pngs.Add((size, RenderPng(size)));

        File.WriteAllBytes(Path.Combine(outDir, "GameDock.ico"), BuildIco(pngs));
        File.WriteAllBytes(Path.Combine(outDir, "GameDock-512.png"), RenderPng(512));
        File.WriteAllBytes(Path.Combine(outDir, "GameDock-256.png"), RenderPng(256));
        Console.WriteLine($"Icona generata in {Path.GetFullPath(outDir)}");
    }

    private static byte[] RenderPng(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 100.0, size / 100.0));
            Draw(dc, size);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Disegno su una griglia 100x100: sfondo viola, mensola della dock e tre tessere, quella centrale con un controller.</summary>
    private static void Draw(DrawingContext dc, int pixelSize)
    {
        bool tiny = pixelSize <= 24;

        // Sfondo: quadrato arrotondato con gradiente
        var bg = new LinearGradientBrush(Color.FromRgb(0x8B, 0x6C, 0xFF), Color.FromRgb(0x24, 0x1A, 0x6B), new Point(0.1, 0), new Point(0.9, 1));
        dc.DrawRoundedRectangle(bg, null, new Rect(2, 2, 96, 96), 22, 22);
        // Riflesso morbido in alto
        var gloss = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 0),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.55)
            }
        };
        dc.DrawRoundedRectangle(gloss, null, new Rect(2, 2, 96, 96), 22, 22);

        // Mensola della dock
        var shelfBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        var shelfPen = tiny ? null : new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), 0.8);
        dc.DrawRoundedRectangle(shelfBrush, shelfPen, new Rect(12, 66, 76, 18), 7, 7);

        // Tessere laterali
        DrawTile(dc, new Rect(17, 56, 18, 18), Color.FromRgb(0x2D, 0xD4, 0xBF), Color.FromRgb(0x0F, 0x9F, 0x8E), tiny);
        DrawTile(dc, new Rect(65, 56, 18, 18), Color.FromRgb(0xFB, 0xBF, 0x24), Color.FromRgb(0xEA, 0x8A, 0x0C), tiny);

        // Tessera centrale "ingrandita" con il controller
        var center = new Rect(33, 30, 34, 34);
        DrawTile(dc, center, Colors.White, Color.FromRgb(0xE4, 0xE0, 0xFF), tiny);
        DrawGamepad(dc, new Point(50, 47.5), 26, Color.FromRgb(0x4B, 0x2F, 0xD6), tiny);

        // Indicatore "in esecuzione" sotto la tessera centrale
        if (!tiny) dc.DrawEllipse(Brushes.White, null, new Point(50, 80.5), 1.6, 1.6);
    }

    private static void DrawTile(DrawingContext dc, Rect r, Color top, Color bottom, bool tiny)
    {
        if (!tiny)
        {
            var shadow = new SolidColorBrush(Color.FromArgb(0x40, 0x10, 0x08, 0x40));
            dc.DrawRoundedRectangle(shadow, null, new Rect(r.X, r.Y + 1.5, r.Width, r.Height), r.Width * 0.24, r.Width * 0.24);
        }
        var fill = new LinearGradientBrush(top, bottom, 90);
        dc.DrawRoundedRectangle(fill, null, r, r.Width * 0.24, r.Width * 0.24);
    }

    /// <summary>Controller stilizzato: corpo con due impugnature, croce direzionale e due pulsanti.</summary>
    private static void DrawGamepad(DrawingContext dc, Point c, double w, Color color, bool tiny)
    {
        var brush = new SolidColorBrush(color);
        double h = w * 0.52;

        var body = new GeometryGroup { FillRule = FillRule.Nonzero };
        body.Children.Add(new RectangleGeometry(new Rect(c.X - w / 2, c.Y - h / 2, w, h * 0.78), h * 0.36, h * 0.36));
        body.Children.Add(new EllipseGeometry(new Point(c.X - w * 0.3, c.Y + h * 0.18), w * 0.2, h * 0.34));
        body.Children.Add(new EllipseGeometry(new Point(c.X + w * 0.3, c.Y + h * 0.18), w * 0.2, h * 0.34));
        dc.DrawGeometry(brush, null, body);
        if (tiny) return;

        // Croce direzionale e pulsanti in bianco
        double dx = c.X - w * 0.27, dy = c.Y - h * 0.02, arm = w * 0.075, len = w * 0.21;
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(dx - len / 2, dy - arm / 2, len, arm), arm * 0.3, arm * 0.3);
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(dx - arm / 2, dy - len / 2, arm, len), arm * 0.3, arm * 0.3);
        double bx = c.X + w * 0.27, by = c.Y - h * 0.02, br = w * 0.052;
        dc.DrawEllipse(Brushes.White, null, new Point(bx - w * 0.07, by + h * 0.08), br, br);
        dc.DrawEllipse(Brushes.White, null, new Point(bx + w * 0.07, by - h * 0.08), br, br);
    }

    /// <summary>File .ico con un'immagine PNG per ogni dimensione (supportato da Windows Vista in poi).</summary>
    private static byte[] BuildIco(List<(int Size, byte[] Png)> images)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)0);
        w.Write((ushort)1);
        w.Write((ushort)images.Count);
        int offset = 6 + 16 * images.Count;
        foreach (var (size, png) in images)
        {
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((ushort)1);
            w.Write((ushort)32);
            w.Write(png.Length);
            w.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in images) w.Write(png);
        return ms.ToArray();
    }
}
