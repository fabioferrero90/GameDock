using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GameDock;

/// <summary>Nuvoletta mostrata nel punto in cui un elemento viene trascinato fuori dalla dock.</summary>
internal static class PoofEffect
{
    private static readonly Random Rng = new();

    public static void Show(Point centerDip, ImageSource? icon, double iconSize)
    {
        double size = iconSize * 2.6;
        var canvas = new Canvas { Width = size, Height = size, IsHitTestVisible = false };
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            IsHitTestVisible = false,
            Width = size,
            Height = size,
            Left = centerDip.X - size / 2,
            Top = centerDip.Y - size / 2,
            Content = canvas
        };

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (icon != null)
        {
            var scale = new ScaleTransform(1, 1);
            var image = new Image
            {
                Source = icon,
                Width = iconSize,
                Height = iconSize,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                Clip = new RectangleGeometry(new Rect(0, 0, iconSize, iconSize),
                    iconSize * MainWindow.IconCornerRatio, iconSize * MainWindow.IconCornerRatio)
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(image, (size - iconSize) / 2);
            Canvas.SetTop(image, (size - iconSize) / 2);
            canvas.Children.Add(image);

            var shrink = new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
            image.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260)));
        }

        const int puffs = 11;
        for (int i = 0; i < puffs; i++)
        {
            double d = iconSize * (0.22 + Rng.NextDouble() * 0.2);
            double angle = (i + Rng.NextDouble() * 0.6) / puffs * Math.PI * 2;
            double dist = size * (0.26 + Rng.NextDouble() * 0.12);

            var move = new TranslateTransform();
            var grow = new ScaleTransform(0.3, 0.3);
            var group = new TransformGroup();
            group.Children.Add(grow);
            group.Children.Add(move);

            var puff = new Border
            {
                Width = d,
                Height = d,
                CornerRadius = new CornerRadius(d / 2),
                Background = new RadialGradientBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x30, 0xE8, 0xE8, 0xF0)),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = group,
                Opacity = 0.95
            };
            Canvas.SetLeft(puff, size / 2 - d / 2);
            Canvas.SetTop(puff, size / 2 - d / 2);
            canvas.Children.Add(puff);

            var duration = TimeSpan.FromMilliseconds(420 + Rng.Next(120));
            move.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, Math.Cos(angle) * dist, duration) { EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, Math.Sin(angle) * dist, duration) { EasingFunction = ease });
            var scaleUp = new DoubleAnimation(0.3, 1.4, duration) { EasingFunction = ease };
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, scaleUp);
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, scaleUp);
            puff.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.95, 0, duration) { BeginTime = TimeSpan.FromMilliseconds(80) });
        }

        window.Show();
        var closer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        closer.Tick += (_, _) => { closer.Stop(); window.Close(); };
        closer.Start();
    }
}
