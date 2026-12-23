using System;
using System.Globalization;
using System.Windows;

namespace WorldExplorer.Infrastructure;

/// <summary>
/// Opens a window at the size it was last given, and never bigger than the screen: on a high-resolution screen with
/// large text there can be less room than a window asks for, and its buttons would be off the edge.
/// </summary>
internal static class WindowSize
{
    /// <summary>Call after InitializeComponent, for a window that can be resized.</summary>
    public static void Remember(Window window)
    {
        var key = "WindowSize." + window.GetType().Name;
        var parts = (App.Settings.Get(key, "") ?? "").Split('x');
        if (parts.Length == 2 && Read(parts[0]) is { } width && Read(parts[1]) is { } height)
        {
            window.Width = Math.Max(width, window.MinWidth);
            window.Height = Math.Max(height, window.MinHeight);
        }

        var room = SystemParameters.WorkArea;
        window.MinWidth = Math.Min(window.MinWidth, room.Width);
        window.MinHeight = Math.Min(window.MinHeight, room.Height);
        window.Width = Math.Min(window.Width, room.Width);
        window.Height = Math.Min(window.Height, room.Height);

        window.Closed += (_, _) =>
        {
            // a maximized window's own size is the one it goes back to
            var size = window.WindowState == WindowState.Normal ? new Size(window.ActualWidth, window.ActualHeight) : window.RestoreBounds.Size;
            if (size.Width < 100 || size.Height < 100 || double.IsInfinity(size.Width) || double.IsInfinity(size.Height)) return;
            App.Settings[key] = string.Create(CultureInfo.InvariantCulture, $"{size.Width:0}x{size.Height:0}");
            App.SaveSettings();
        };
    }

    private static double? Read(string text) =>
        double.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 100 and < 20000 ? value : null;
}
