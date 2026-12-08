using System.Buffers;
using System.Globalization;
using GitForge.Core.Abstractions;
using GitForge.Git;
using GitForge.Hosting;
using GitForge.Platform.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using MudBlazor.Services;

namespace GitForge.UI.Services;

/// <summary>
/// One mode's colors, from the graph canvas up to inputs. In dark mode, text is at least 13:1 and dim text 7:1 on the
/// canvas, panel, and header colors (WCAG AAA); in light mode, at least 12:1 and 4.5:1 on every surface. ThemeTests checks this.
/// </summary>
/// <param name="Canvas">Graph and diff background (<c>--gf-bg-0</c>).</param>
/// <param name="Panel">Side panels (<c>--gf-bg-1</c>).</param>
/// <param name="Header">Toolbar and headers (<c>--gf-bg-2</c>).</param>
/// <param name="Input">Inputs, chips, and buttons (<c>--gf-bg-3</c>).</param>
/// <param name="Border">Borders and dividers.</param>
/// <param name="Text">Body text.</param>
/// <param name="Dim">Secondary text.</param>
public sealed record ThemeSurfaces(string Canvas, string Panel, string Header, string Input, string Border, string Text, string Dim);

/// <summary>A color theme: surfaces and an accent for dark mode and for light mode.</summary>
public sealed record ThemePreset(string Id, string Name, string DarkAccent, string LightAccent, ThemeSurfaces Dark, ThemeSurfaces Light)
{
    public string Accent(bool dark) => dark ? DarkAccent : LightAccent;

    public ThemeSurfaces Surfaces(bool dark) => dark ? Dark : Light;
}

/// <summary>
/// Dense, high-contrast developer themes. A color theme sets the surfaces and the accent together, so they always match;
/// a custom accent can replace the theme's own. The shell, menus, and dialogs read the surfaces as CSS variables from
/// <see cref="CssVariables"/>, and MudBlazor components read the same colors from <see cref="Create"/>.
/// </summary>
public static class GitForgeTheme
{
    /// <summary>Light-mode rendering of the default accent: the logo's deep green, 5.3:1 on white.</summary>
    public const string LightBrandAccent = "#1E7B34";

    public static readonly string[] LaneColors =
    [
        "#3B82F6", "#22C55E", "#F59E0B", "#EF4444", "#A855F7",
        "#06B6D4", "#EC4899", "#84CC16", "#F97316", "#14B8A6",
    ];

    /// <summary>
    /// The color themes, Forge (the default) first. Dark-mode accents are light enough for dark text on accent fills;
    /// light-mode accents are dark enough for white text on fills and for links on white.
    /// </summary>
    public static IReadOnlyList<ThemePreset> Presets { get; } =
    [
        new(AppSettings.DefaultColorTheme, "Forge", AppSettings.DefaultAccentColor, LightBrandAccent,
            Dark: new("#0A120E", "#0E1813", "#122019", "#192B21", "#22382B", "#EDF5EF", "#A8BDB0"),
            Light: new("#FFFFFF", "#F5F8F6", "#EDF2EE", "#E3EAE5", "#D3DDD6", "#18221C", "#55645B")),
        new("slate", "Slate", "#7CB6FF", "#0B5FCC",
            Dark: new("#0D1117", "#11161E", "#161D27", "#1D2632", "#29333F", "#E8EDF4", "#A6B3C4"),
            Light: new("#FFFFFF", "#F6F8FA", "#EEF1F5", "#E3E8EE", "#D0D7DE", "#1B2330", "#56606C")),
        new("graphite", "Graphite", "#2DD4BF", "#0F766E",
            Dark: new("#111111", "#161616", "#1C1C1C", "#242424", "#303030", "#EDEDED", "#B0B0B0"),
            Light: new("#FFFFFF", "#F7F7F7", "#EFEFEF", "#E6E6E6", "#D6D6D6", "#1C1C1C", "#5C5C5C")),
        new("ember", "Ember", "#FFA35C", "#B4470B",
            Dark: new("#14100D", "#1A1512", "#211A16", "#2A221C", "#3A2E26", "#F4ECE6", "#C4B2A4"),
            Light: new("#FFFFFF", "#FAF7F5", "#F4EFEB", "#EBE4DE", "#DED3CA", "#2A201A", "#6B5A4E")),
        new("dusk", "Dusk", "#BCA6FF", "#6D3FD0",
            Dark: new("#110E18", "#16121F", "#1C1727", "#251F33", "#322A44", "#EFEAF7", "#B9AECD"),
            Light: new("#FFFFFF", "#F8F7FB", "#F1EFF7", "#E7E3F0", "#DAD4E6", "#221C2E", "#625A73")),
    ];

    /// <summary>The color theme with <paramref name="id"/>, or Forge when there is none.</summary>
    public static ThemePreset Preset(string? id) =>
        Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];

    /// <summary>
    /// The accent a mode shows: a valid custom accent, else the theme's own. A custom accent that is a theme's dark-mode
    /// accent shows as that theme's light-mode accent in light mode, because the bright dark-mode accents are hard to read on white.
    /// </summary>
    public static string Accent(string? colorTheme, string? customAccent, bool dark)
    {
        if (!IsHexColor(customAccent)) return Preset(colorTheme).Accent(dark);
        if (dark) return customAccent!;
        return Presets.FirstOrDefault(p => string.Equals(p.DarkAccent, customAccent, StringComparison.OrdinalIgnoreCase))?.LightAccent ?? customAccent!;
    }

    public static MudTheme Create(string? colorTheme, string? customAccent)
    {
        var preset = Preset(colorTheme);
        return Create(preset, Accent(preset.Id, customAccent, dark: false), Accent(preset.Id, customAccent, dark: true));
    }

    /// <summary>The theme's surface colors as CSS custom properties; gitforge.css derives hover and selection colors from them.</summary>
    public static string CssVariables(string? colorTheme, bool dark)
    {
        var s = Preset(colorTheme).Surfaces(dark);
        return $"--gf-bg-0:{s.Canvas};--gf-bg-1:{s.Panel};--gf-bg-2:{s.Header};--gf-bg-3:{s.Input};--gf-border:{s.Border};--gf-text:{s.Text};--gf-dim:{s.Dim};--gf-menu:{MenuSurface(s, dark)};";
    }

    /// <summary>
    /// Menus and dropdown lists: in dark mode, halfway from the header color to the input color, a step above the dialogs and
    /// panels they open over; in light mode, the canvas (set off by a ring and a shadow).
    /// </summary>
    public static string MenuSurface(ThemeSurfaces s, bool dark) => dark ? Mix(s.Header, s.Input, 0.5) : s.Canvas;

    /// <summary>Text color for content drawn on <paramref name="hex"/>: near-black on light colors, white otherwise.</summary>
    public static string ContrastText(string hex) => RelativeLuminance(hex) > 0.4 ? "#0A120E" : "#FFFFFF";

    /// <summary>WCAG relative luminance of a #RRGGBB color.</summary>
    public static double RelativeLuminance(string hex)
    {
        if (!IsHexColor(hex)) throw new ArgumentException($"Expected #RRGGBB, got '{hex}'.", nameof(hex));
        static double Channel(string hex, int at)
        {
            var c = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(hex, 1)) + (0.7152 * Channel(hex, 3)) + (0.0722 * Channel(hex, 5));
    }

    /// <summary>WCAG contrast ratio of two #RRGGBB colors, from 1 to 21.</summary>
    public static double ContrastRatio(string a, string b)
    {
        var (x, y) = (RelativeLuminance(a), RelativeLuminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>True for a #RRGGBB color, the only form settings store.</summary>
    public static bool IsHexColor(string? s) =>
        s is { Length: 7 } && s[0] == '#' && !s.AsSpan(1).ContainsAnyExcept(HexDigits);

    /// <summary><paramref name="from"/> moved <paramref name="amount"/> (0 to 1) of the way to <paramref name="to"/>.</summary>
    private static string Mix(string from, string to, double amount)
    {
        static int Channel(string hex, int at) => int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int Blend(int at) => (int)Math.Round(Channel(from, at) + ((Channel(to, at) - Channel(from, at)) * amount));
        return $"#{Blend(1):X2}{Blend(3):X2}{Blend(5):X2}";
    }

    private static MudTheme Create(ThemePreset preset, string lightAccent, string darkAccent)
    {
        var (light, dark) = (preset.Light, preset.Dark);
        return new MudTheme
        {
            PaletteLight = new PaletteLight
            {
                Primary = lightAccent,
                PrimaryContrastText = ContrastText(lightAccent),
                Secondary = light.Dim,
                Background = light.Canvas,
                Surface = light.Canvas,
                AppbarBackground = light.Panel,
                AppbarText = light.Text,
                DrawerBackground = light.Panel,
                DrawerText = light.Text,
                TextPrimary = light.Text,
                TextSecondary = light.Dim,
                LinesDefault = light.Border,
                Divider = light.Border,
                Success = "#1A7F37",
                Error = "#CF222E",
                Warning = "#9A6700",
            },
            PaletteDark = new PaletteDark
            {
                Primary = darkAccent,
                PrimaryContrastText = ContrastText(darkAccent),
                Secondary = dark.Dim,
                Background = dark.Canvas,
                Surface = dark.Panel,
                BackgroundGray = dark.Header,
                AppbarBackground = dark.Header,
                AppbarText = dark.Text,
                DrawerBackground = dark.Canvas,
                DrawerText = dark.Text,
                TextPrimary = dark.Text,
                TextSecondary = dark.Dim,
                ActionDefault = dark.Dim,
                LinesDefault = dark.Border,
                LinesInputs = Mix(dark.Border, dark.Text, 0.12),
                Divider = dark.Border,
                TableLines = dark.Border,
                Success = "#3FB950",
                Error = "#F85149",
                Warning = "#D29922",
            },
            Typography = new Typography
            {
                Default = new DefaultTypography
                {
                    FontFamily = ["Segoe UI Variable Text", "Segoe UI", "Inter", "system-ui", "sans-serif"],
                    FontSize = "0.8125rem",
                },
            },
            LayoutProperties = new LayoutProperties { DefaultBorderRadius = "6px" },
        };
    }
}

public static class UiServiceCollectionExtensions
{
    /// <summary>Registers every GitForge service a host needs. Hosts may override <see cref="IPlatformShell"/> and <see cref="IAppUpdater"/>.</summary>
    public static IServiceCollection AddGitForge(this IServiceCollection services)
    {
        services.AddMudServices(c =>
        {
            c.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
            c.SnackbarConfiguration.VisibleStateDuration = 4000;
            c.SnackbarConfiguration.PreventDuplicates = true;
        });
        services.AddGitForgeGit();
        services.AddGitForgePlatform();
        services.AddGitForgeHosting();

        // Log files beside the settings file, for bug reports; hosts add their own providers too.
        services.AddLogging();
        services.AddSingleton(sp => new FileLoggerProvider(FileLoggerProvider.DefaultFolder(sp.GetRequiredService<ISettingsStore>())));
        services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<FileLoggerProvider>());
        services.AddScoped<RepoWorkspace>();
        services.AddScoped<ShortcutService>();
        services.AddSingleton<IPlatformShell, DefaultPlatformShell>();
        services.AddSingleton<IAppUpdater, NoAppUpdater>(); // the desktop app replaces this with Velopack
        services.AddScoped<UpdateService>();
        services.AddSingleton(new StartupOptions(null));
        services.AddSingleton<SyntaxHighlighter>();
        return services;
    }
}
