using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GameDock;

/// <summary>Elementi grafici condivisi dalle finestre di GameDock (tema scuro).</summary>
internal static class UiKit
{
    public const string Accent = "#FF0A84FF", Neutral = "#FF3A3A40", Pill = "#FF2C2C32", Card = "#FF242428";

    private static readonly Dictionary<string, SolidColorBrush> Brushes = new();

    /// <summary>Pennello da "#AARRGGBB", congelato e riusato.</summary>
    public static SolidColorBrush Brush(string hex)
    {
        if (!Brushes.TryGetValue(hex, out var brush))
        {
            brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            Brushes[hex] = brush;
        }
        return brush;
    }

    /// <summary>Impostazioni comuni delle finestre di dialogo: senza bordi, trasparenti, sopra la dock.</summary>
    public static void SetupDialog(Window window, string title, bool showInTaskbar = false)
    {
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = System.Windows.Media.Brushes.Transparent;
        window.ResizeMode = ResizeMode.NoResize;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowInTaskbar = showInTaskbar;
        window.Topmost = true;
        window.Title = title;
        window.Icon = App.AppIcon;
        window.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        window.Loaded += (_, _) => window.Activate();
    }

    /// <summary>Cornice scura arrotondata con ombra; trascinandola si sposta la finestra.</summary>
    public static Border Frame(Window window, UIElement content, double padding = 18, double radius = 12)
    {
        var frame = new Border
        {
            Child = content,
            Padding = new Thickness(padding),
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(radius),
            Background = Brush("#F51E1E22"),
            BorderBrush = Brush("#40FFFFFF"),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.5, Color = Colors.Black }
        };
        frame.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is Border or StackPanel or TextBlock) window.DragMove();
        };
        return frame;
    }

    /// <summary>Pillola cliccabile (selezione di lingua, schermo, dimensione...).</summary>
    public static Border PillButton(string text, bool selected, Action onClick)
    {
        var pill = new Border
        {
            Padding = new Thickness(14, 6, 14, 7),
            Margin = new Thickness(0, 0, 8, 8),
            CornerRadius = new CornerRadius(8),
            Cursor = Cursors.Hand,
            Background = Brush(selected ? Accent : Pill),
            Child = new TextBlock { Text = text, Foreground = System.Windows.Media.Brushes.White, FontSize = 13 }
        };
        pill.MouseLeftButtonUp += (_, _) => onClick();
        return pill;
    }

    public static bool IsInside(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    private static readonly Dictionary<string, Style> ButtonStyles = new();

    public static Style ButtonStyle(string background)
    {
        if (ButtonStyles.TryGetValue(background, out var cached)) return cached;
        var style = (Style)XamlReader.Parse($@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
  <Setter Property='Foreground' Value='White' />
  <Setter Property='Background' Value='{background}' />
  <Setter Property='FontSize' Value='13' />
  <Setter Property='Padding' Value='16,6' />
  <Setter Property='Cursor' Value='Hand' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border Background='{{TemplateBinding Background}}' CornerRadius='7' Padding='{{TemplateBinding Padding}}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' />
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Style.Triggers>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter Property='Opacity' Value='0.85' />
    </Trigger>
  </Style.Triggers>
</Style>");
        ButtonStyles[background] = style;
        return style;
    }

    private static Style? _checkStyle;

    public static Style CheckStyle() => _checkStyle ??= (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>
  <Setter Property='Foreground' Value='White' />
  <Setter Property='FontSize' Value='13' />
  <Setter Property='Cursor' Value='Hand' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <Border x:Name='Box' Width='18' Height='18' CornerRadius='5' BorderThickness='1.5'
                  BorderBrush='#80FFFFFF' Background='Transparent' VerticalAlignment='Center'>
            <Path x:Name='Mark' Data='M 3.5 9 L 7.5 13 L 14.5 5' Stroke='White' StrokeThickness='2'
                  StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed' />
          </Border>
          <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center' />
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Box' Property='Background' Value='#FF0A84FF' />
            <Setter TargetName='Box' Property='BorderBrush' Value='#FF0A84FF' />
            <Setter TargetName='Mark' Property='Visibility' Value='Visible' />
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter Property='Opacity' Value='0.35' />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");
}
