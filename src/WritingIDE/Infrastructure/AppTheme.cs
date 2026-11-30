using System.Windows;
using System.Windows.Media;

using Microsoft.Win32;

using Muzzle.Theme;

namespace WritingIDE.Infrastructure;

public enum ThemePreference {
    /// <summary>Follow the Windows app mode (Settings > Personalization > Colors).</summary>
    System,
    Light,
    Dark
}

/// <summary>
/// Switches the look at runtime. Muzzle supplies the palette (Light or Dark) and the accent; the application's own
/// brush keys are filled from Muzzle's tokens, so everything written against them follows Muzzle. The colours Muzzle
/// has no token for (story element kinds, editor details) come from Themes/Light.xaml or Themes/Dark.xaml.
/// Everything uses DynamicResource, and the shared brushes in <see cref="Visuals"/> are recoloured too.
/// </summary>
public static class AppTheme {
    private const string PaletteKey = "PaletteName";

    /// <summary>The application's brush keys and the Muzzle token (Muzzle.Brush.*) each one takes its colour from.</summary>
    private static readonly (string Key, string Token)[] TokenMap = [
        ("AccentBrush", "Primary"),
        ("AccentHoverBrush", "PrimaryHover"),
        ("AccentTextBrush", "PrimaryText"),
        ("OnAccentBrush", "OnPrimary"),
        ("ChromeBrush", "Canvas"),
        ("PanelBrush", "CanvasAlt"),
        ("SurfaceBrush", "Surface"),
        ("SurfaceAltBrush", "SurfaceRaised"),
        ("TextBrush", "TextPrimary"),
        ("LabelBrush", "TextPrimary"),
        ("SubtleTextBrush", "TextSecondary"),
        ("IconGreyBrush", "TextSecondary"),
        ("BorderBrush", "ControlBorder"),
        ("DividerBrush", "SurfaceBorder"),
        ("BadgeBrush", "SecondarySoft"),
        ("BadgeTextBrush", "SecondaryText"),
        ("HoverBrush", "HoverTint"),
        ("PressedBrush", "PressTint"),
        ("HoverBorderBrush", "Primary"),
        ("CheckedBrush", "PrimarySoft"),
        ("TileHoverBrush", "PrimaryWash"),
        ("ListSelectionBrush", "PrimarySoft"),
        ("InfoPanelBrush", "InfoSoft"),
        ("InfoBorderBrush", "Info"),
        ("WarningPanelBrush", "WarningSoft"),
        ("WarningPanelBorderBrush", "Warning"),
        ("WarningTextBrush", "WarningText"),
        ("ErrorBrush", "ErrorText"),
        ("WarningBrush", "WarningText"),
        ("MessageBrush", "InfoText"),
        ("SuccessBrush", "SuccessText"),
        ("BrandBrush", "PrimaryText"),
        ("EditorBackgroundBrush", "Surface"),
        ("EditorForegroundBrush", "TextPrimary"),
        ("EditorLineNumberBrush", "TextTertiary"),
        ("EditorSelectionBrush", "PrimarySoftHover"),
        ("CommentCardBrush", "WarningSoft"),
        ("CommentCardBorderBrush", "Warning"),
        ("CommentMarginBrush", "CanvasAlt"),
        ("LensBrush", "TextTertiary"),
        ("FocusBackgroundBrush", "Canvas")
    ];

    static AppTheme() {
        SystemEvents.UserPreferenceChanged += (_, e) => {
            if ((Preference == ThemePreference.System) && (e.Category == UserPreferenceCategory.General)) {
                Application.Current?.Dispatcher.BeginInvoke(() => Apply(ThemePreference.System, Accent));
            }
        };
        // A Muzzle accent swatch applies its accent itself; follow it, so our own brushes and the saved setting match.
        MuzzleThemeManager.AccentChanged += (_, e) => {
            if (!_applying && (e.Accent != Accent)) {
                Apply(Preference, ParseAccent(e.Accent.ToString()));
            }
        };
    }

    private static bool _applying;

    private static bool _started;

    /// <summary>Raised on the UI thread after the theme or the accent changed.</summary>
    public static event Action? Changed;

    public static ThemePreference Preference { get; private set; } = ThemePreference.System;

    public static MuzzleAccent Accent { get; private set; } = MuzzleAccent.Lavender;

    public static bool IsDark { get; private set; }

    public static ThemePreference Parse(string? value) {
        return Enum.TryParse(value, ignoreCase: true, out ThemePreference preference) ? preference : ThemePreference.System;
    }

    /// <summary>Coral, Lavender, Mint or Peach; anything else gives Lavender.</summary>
    public static MuzzleAccent ParseAccent(string? value) {
        return Enum.TryParse(value, ignoreCase: true, out MuzzleAccent accent)
            && (accent is MuzzleAccent.Coral or MuzzleAccent.Lavender or MuzzleAccent.Mint or MuzzleAccent.Peach)
            ? accent
            : MuzzleAccent.Lavender;
    }

    public static void Apply(ThemePreference preference) {
        Apply(preference, Accent);
    }

    public static void Apply(ThemePreference preference, MuzzleAccent accent) {
        Preference = preference;
        Accent = accent;
        bool dark = preference switch {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => SystemUsesDarkTheme()
        };
        Application application = Application.Current;
        // Cross-fade when the user switches while the app is open; at startup there is nothing to fade from.
        bool animate = application.MainWindow is { IsLoaded: true };
        _applying = true;
        try {
            MuzzleTheme theme = dark ? MuzzleTheme.Dark : MuzzleTheme.Light;
            if (!_started || (MuzzleThemeManager.CurrentTheme != theme)) {
                MuzzleThemeManager.ApplyTheme(theme, animate);
            }
            if (!_started || (MuzzleThemeManager.CurrentAccent != accent)) {
                MuzzleThemeManager.ApplyAccent(accent, animate);
            }
            _started = true;
        }
        finally {
            _applying = false;
        }

        ResourceDictionary palette = new() { Source = new Uri($"pack://application:,,,/WritingIDE;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
        foreach ((string key, string token) in TokenMap) {
            if (application.TryFindResource($"Muzzle.Brush.{token}") is SolidColorBrush source) {
                SolidColorBrush brush = new(source.Color);
                brush.Freeze();
                palette[key] = brush;
            }
        }
        IList<ResourceDictionary> merged = application.Resources.MergedDictionaries;
        int index = merged.ToList().FindIndex(static dictionary => dictionary.Contains(PaletteKey));
        if (index >= 0) {
            merged[index] = palette;
        }
        else {
            merged.Add(palette);
        }
        Visuals.ApplyTheme(palette);
        IsDark = dark;
        Changed?.Invoke();
    }

    /// <summary>Windows stores "AppsUseLightTheme" = 0 when apps should be dark.</summary>
    public static bool SystemUsesDarkTheme() {
        try {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && (value == 0);
        }
        catch (System.Security.SecurityException) {
            return false;
        }
    }
}