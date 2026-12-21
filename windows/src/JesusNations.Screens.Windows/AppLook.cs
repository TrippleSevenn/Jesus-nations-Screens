using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;

namespace JesusNations.Screens.Windows;

/// Words in capitals, for the Mac's small-caps labels (tabs, eyebrows).
public sealed class Upper : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s ? s.ToUpper(culture) : value;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
}

/// What every window shares, as the Mac app's windows do: the dark theme's font, ink and ground, and a dark title bar.
internal static class AppLook
{
    public static void Apply()
    {
        // Window defaults, inherited by every window and dialog built in code.
        var sans = (FontFamily)Application.Current.FindResource("Sans");
        TryOverride(TextElement.FontFamilyProperty, sans);
        TryOverride(TextElement.FontSizeProperty, 13.0);
        TryOverride(TextElement.ForegroundProperty, Application.Current.FindResource("Ink"));
        // The title bar follows the dark theme on every window that has one (outputs have none).
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Dress((Window)s)));
    }

    private static void TryOverride(DependencyProperty property, object value)
    {
        try { property.OverrideMetadata(typeof(Window), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.Inherits)); }
        catch (ArgumentException) { }   // already set for windows: keep what's there
    }

    // DWMWA_USE_IMMERSIVE_DARK_MODE is 20 from Windows 10 20H1, and was 19 before it (1809 to 1909).
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// The system's window style sets its own text colour, which beats the default above; so each window with a
    /// title bar (the operator's windows, never an output) gets the theme's ink and font unless it set its own.
    private static void Dress(Window w)
    {
        if (w.WindowStyle == WindowStyle.None) return;
        DarkTitleBar(w);
        if (w is OutputWindow) return;   // a slide draws its own colours
        if (w.ReadLocalValue(Control.ForegroundProperty) == DependencyProperty.UnsetValue)
            w.Foreground = (Brush)Application.Current.FindResource("Ink");
        if (w.ReadLocalValue(Control.FontFamilyProperty) == DependencyProperty.UnsetValue)
            w.FontFamily = (FontFamily)Application.Current.FindResource("Sans");
    }

    private static void DarkTitleBar(Window w)
    {
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var on = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
}
