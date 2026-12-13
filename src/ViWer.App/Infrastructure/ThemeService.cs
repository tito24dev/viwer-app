using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ViWer.App.Infrastructure;

/// <summary>Follows the system theme with app-owned brushes, so a WPF-UI resource rename cannot break the palette.</summary>
public sealed class ThemeService
{
    private readonly ILogger<ThemeService> _logger;
    private bool _initialized;

    public ThemeService(ILogger<ThemeService> logger)
    {
        _logger = logger;
    }

    public ApplicationTheme CurrentTheme { get; private set; } = ApplicationTheme.Light;

    public void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        try
        {
            var systemTheme = ApplicationThemeManager.GetSystemTheme();
            CurrentTheme = systemTheme == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(CurrentTheme, WindowBackdropType.Mica, true);
            ApplicationThemeManager.Changed += OnThemeChanged;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not apply the system theme; the light fallback stays active.");
            CurrentTheme = ApplicationTheme.Light;
        }

        ApplyPalette(CurrentTheme);
    }

    private void OnThemeChanged(ApplicationTheme currentTheme, Color systemAccent)
    {
        CurrentTheme = currentTheme;
        ApplyPalette(currentTheme);
    }

    /// <summary>Writes the app brushes. DynamicResource references pick up the new objects.</summary>
    private void ApplyPalette(ApplicationTheme theme)
    {
        var dark = theme == ApplicationTheme.Dark;
        var resources = Application.Current.Resources;
        var accent = ResolveAccent(dark);

        resources["ViwerTextBrush"] = Frozen(dark ? "#F5F5F5" : "#1B1B1B");
        resources["ViwerTextSecondaryBrush"] = Frozen(dark ? "#B8B8B8" : "#5A5A5A");
        resources["ViwerTextTertiaryBrush"] = Frozen(dark ? "#8C8C8C" : "#7A7A7A");
        resources["ViwerAccentBrush"] = Frozen(accent);
        resources["ViwerAccentTextBrush"] = Frozen(ContrastOn(accent));
        resources["ViwerCardBrush"] = Frozen(dark ? "#B32B2B2B" : "#CCFFFFFF");
        resources["ViwerCardStrokeBrush"] = Frozen(dark ? "#24FFFFFF" : "#16000000");
        resources["ViwerHoverBrush"] = Frozen(dark ? "#14FFFFFF" : "#0D000000");
        resources["ViwerSelectedBrush"] = Frozen(WithAlpha(accent, dark ? (byte)46 : (byte)30));
        resources["ViwerWindowBrush"] = Frozen(dark ? "#202020" : "#F3F3F3");
        resources["ViwerDangerBrush"] = Frozen(dark ? "#FF99A4" : "#C42B1C");
    }

    private Color ResolveAccent(bool dark)
    {
        try
        {
            if (Application.Current.TryFindResource("SystemAccentColor") is Color color)
            {
                return color;
            }
        }
        catch (Exception)
        {
            // The accent resource is optional; keep the Fluent blue fallback.
        }

        return (Color)ColorConverter.ConvertFromString(dark ? "#4CC2FF" : "#0067C0");
    }

    private static SolidColorBrush Frozen(string hex) => Frozen((Color)ColorConverter.ConvertFromString(hex));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Color ContrastOn(Color background)
    {
        // Relative luminance, sRGB approximation. Enough to choose black or white text.
        var luminance = (0.2126 * background.R) + (0.7152 * background.G) + (0.0722 * background.B);
        return luminance > 150 ? Color.FromRgb(20, 20, 20) : Colors.White;
    }

    public static bool IsMicaSupported() => WindowBackdrop.IsSupported(WindowBackdropType.Mica);
}
