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

/// <summary>
/// Change and state colors for one mode. Each is at least 4.5:1 as text on the mode's canvas, panel, header, and input
/// colors, and takes <see cref="GitForgeTheme.StatusInk"/> text at 4.5:1 or better when used as a fill. ThemeTests checks this.
/// </summary>
/// <param name="Add">Added lines and files (<c>--gf-add</c>).</param>
/// <param name="Del">Deleted lines and files, and destructive actions (<c>--gf-del</c>).</param>
/// <param name="Mod">Modified files and warnings (<c>--gf-mod</c>).</param>
/// <param name="Info">Renamed files and notices (<c>--gf-info</c>).</param>
/// <param name="Conflict">Merge conflicts (<c>--gf-conflict</c>).</param>
/// <param name="Lfs">Git LFS markers (<c>--gf-lfs</c>).</param>
public sealed record StatusColors(string Add, string Del, string Mod, string Info, string Conflict, string Lfs)
{
    public IEnumerable<string> All => [Add, Del, Mod, Info, Conflict, Lfs];
}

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

    /// <summary>
    /// Black text for light fills (<see cref="ContrastText"/>). Pure black, so that every fill color gets 4.5:1 or better
    /// from one of the two inks; with a lighter near-black, some mid-tone fills fall short with both.
    /// </summary>
    public const string DarkInk = "#000000";

    /// <summary>White text for dark fills (<see cref="ContrastText"/>).</summary>
    public const string LightInk = "#FFFFFF";

    /// <summary>
    /// Graph lane and avatar colors in dark mode: bright enough for lines on the dark canvas and for <see cref="DarkInk"/> initials.
    /// </summary>
    public static readonly string[] LaneColors =
    [
        "#3B82F6", "#22C55E", "#F59E0B", "#EF4444", "#A855F7",
        "#06B6D4", "#EC4899", "#84CC16", "#F97316", "#14B8A6",
    ];

    /// <summary>
    /// The same hues for light mode, deep enough for lines on white (4:1 or better) and for white initials (4.5:1 or better).
    /// </summary>
    public static readonly string[] LightLaneColors =
    [
        "#2563EB", "#15803D", "#B45309", "#DC2626", "#9333EA",
        "#0E7490", "#DB2777", "#4D7C0F", "#C2410C", "#0F766E",
    ];

    /// <summary>The lane colors for a mode; both lists have the same length and hue order.</summary>
    public static IReadOnlyList<string> Lanes(bool dark) => dark ? LaneColors : LightLaneColors;

    /// <summary>Text on lane fills (current-branch pills, avatar initials): one ink fits every lane of a mode.</summary>
    public static string LaneInk(bool dark) => dark ? DarkInk : LightInk;

    private static readonly StatusColors DarkStatus = new("#3FB950", "#FF6A61", "#D29922", "#58A6FF", "#C084FC", "#0EA5E9");
    private static readonly StatusColors LightStatus = new("#1A7230", "#B91C1C", "#8A5A00", "#0A5FC2", "#7444CC", "#0369A1");

    /// <summary>The change and state colors for a mode.</summary>
    public static StatusColors Status(bool dark) => dark ? DarkStatus : LightStatus;

    /// <summary>Text on status fills (file glyphs): one ink fits every status color of a mode.</summary>
    public static string StatusInk(bool dark) => dark ? DarkInk : LightInk;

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

    /// <summary>
    /// The theme's colors for a mode as CSS custom properties; gitforge.css derives hover and selection colors from them.
    /// <c>--gf-accent</c> is the accent as chosen, for fills under <c>--gf-on-accent</c> text; <c>--gf-accent-text</c> is the
    /// same accent made readable as text, icons, and focus or selection marks on every surface (<see cref="AccentText"/>).
    /// </summary>
    public static string CssVariables(string? colorTheme, string? customAccent, bool dark)
    {
        var preset = Preset(colorTheme);
        var s = preset.Surfaces(dark);
        var accent = Accent(preset.Id, customAccent, dark);
        var st = Status(dark);
        var (tint, focusTint) = LaneTint(dark);
        return $"--gf-bg-0:{s.Canvas};--gf-bg-1:{s.Panel};--gf-bg-2:{s.Header};--gf-bg-3:{s.Input};--gf-border:{s.Border};--gf-text:{s.Text};--gf-dim:{s.Dim};--gf-menu:{MenuSurface(s, dark)};" +
               $"--gf-input-border:{InputBorder(s)};--gf-accent:{accent};--gf-accent-text:{AccentText(accent, s, dark)};--gf-on-accent:{ContrastText(accent)};" +
               $"--gf-selected-mix:{SelectedStrength(accent, s, dark)}%;--gf-lane-tint:{tint}%;--gf-lane-tint-focus:{focusTint}%;" +
               $"--gf-add:{st.Add};--gf-del:{st.Del};--gf-mod:{st.Mod};--gf-info:{st.Info};--gf-conflict:{st.Conflict};--gf-lfs:{st.Lfs};--gf-on-status:{StatusInk(dark)};--gf-on-lane:{LaneInk(dark)};";
    }

    /// <summary>
    /// Menus and dropdown lists: in dark mode, halfway from the header color to the input color, a step above the dialogs and
    /// panels they open over; in light mode, the canvas (set off by a ring and a shadow).
    /// </summary>
    public static string MenuSurface(ThemeSurfaces s, bool dark) => dark ? Mix(s.Header, s.Input, 0.5) : s.Canvas;

    /// <summary>
    /// Percent of the lane color in a selected graph row's background (<c>--gf-lane-tint</c>), and in one while the graph has
    /// focus (<c>--gf-lane-tint-focus</c>). Light enough that secondary text and status colors keep 4.5:1 on every lane.
    /// </summary>
    public static (int Selected, int Focused) LaneTint(bool dark) => dark ? (14, 20) : (10, 14);

    /// <summary>
    /// Percent of the accent in selected rows, active buttons, and chosen menu items (<c>--gf-selected-mix</c>): 20 in dark mode
    /// and 14 in light mode, less for an accent that would otherwise take secondary text below 4.5:1 on a surface.
    /// </summary>
    public static int SelectedStrength(string accent, ThemeSurfaces s, bool dark)
    {
        var surfaces = new[] { s.Canvas, s.Panel, s.Header, MenuSurface(s, dark) };
        var percent = dark ? 20 : 14;
        while (percent > 0 && !surfaces.All(b => ContrastRatio(s.Dim, Mix(b, accent, percent / 100.0)) >= 4.5)) percent -= 2;
        return percent;
    }

    /// <summary>A selected row or active button on the header color (<c>--gf-selected</c> in gitforge.css).</summary>
    public static string SelectedSurface(ThemeSurfaces s, string accent, bool dark) => Mix(s.Header, accent, SelectedStrength(accent, s, dark) / 100.0);

    /// <summary>
    /// The surfaces accent text and marks are drawn on: the canvas, panel, header, input, and menu colors, and the selected tint.
    /// </summary>
    public static IEnumerable<string> AccentBackgrounds(string accent, ThemeSurfaces s, bool dark) =>
        [s.Canvas, s.Panel, s.Header, s.Input, MenuSurface(s, dark), SelectedSurface(s, accent, dark)];

    /// <summary>
    /// <paramref name="accent"/> as text: unchanged when it is already 4.5:1 on every surface it is drawn on
    /// (<see cref="AccentBackgrounds"/>), else moved toward the mode's text color only as far as it takes. A light custom
    /// accent in light mode darkens, a dark one in dark mode lightens, and every theme accent in dark mode stays as it is.
    /// </summary>
    public static string AccentText(string accent, ThemeSurfaces s, bool dark)
    {
        var backgrounds = AccentBackgrounds(accent, s, dark).ToArray();
        for (var step = 0; step <= 20; step++)
        {
            var candidate = step == 0 ? accent : Mix(accent, s.Text, step / 20.0);
            if (backgrounds.All(b => ContrastRatio(candidate, b) >= 4.5)) return candidate;
        }

        return s.Text;
    }

    /// <summary>
    /// Borders of text fields: the border color moved toward the secondary text color until it is 3:1 against the canvas,
    /// panel, and header colors (WCAG 1.4.11), so a field's edge shows wherever it sits.
    /// </summary>
    public static string InputBorder(ThemeSurfaces s)
    {
        for (var step = 0; step <= 20; step++)
        {
            var candidate = Mix(s.Border, s.Dim, step / 20.0);
            if (new[] { s.Canvas, s.Panel, s.Header }.All(b => ContrastRatio(candidate, b) >= 3)) return candidate;
        }

        return s.Dim;
    }

    /// <summary>
    /// Text color for content drawn on <paramref name="hex"/>: whichever of <see cref="DarkInk"/> and white has the higher
    /// contrast. Light and mid-tone fills (about 18% luminance and up) get dark text, darker fills get white.
    /// </summary>
    public static string ContrastText(string hex) =>
        ContrastRatio(DarkInk, hex) >= ContrastRatio(LightInk, hex) ? DarkInk : LightInk;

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

    /// <summary><paramref name="from"/> moved <paramref name="amount"/> (0 to 1) of the way to <paramref name="to"/>, as CSS <c>color-mix</c> does in sRGB.</summary>
    public static string Mix(string from, string to, double amount)
    {
        static int Channel(string hex, int at) => int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int Blend(int at) => (int)Math.Round(Channel(from, at) + ((Channel(to, at) - Channel(from, at)) * amount));
        return $"#{Blend(1):X2}{Blend(3):X2}{Blend(5):X2}";
    }

    /// <summary>
    /// MudBlazor draws Primary mostly as text, icons, and focus lines (text buttons, checkboxes, switches, focused fields), so
    /// it gets the readable accent; filled status colors (snackbars, alerts) get the text color that reads best on them.
    /// </summary>
    private static MudTheme Create(ThemePreset preset, string lightAccent, string darkAccent)
    {
        var (light, dark) = (preset.Light, preset.Dark);
        var (lightPrimary, darkPrimary) = (AccentText(lightAccent, light, dark: false), AccentText(darkAccent, dark, dark: true));
        var (ls, ds) = (Status(dark: false), Status(dark: true));
        return new MudTheme
        {
            PaletteLight = new PaletteLight
            {
                Primary = lightPrimary,
                PrimaryContrastText = ContrastText(lightPrimary),
                Secondary = light.Dim,
                SecondaryContrastText = ContrastText(light.Dim),
                Background = light.Canvas,
                Surface = light.Canvas,
                AppbarBackground = light.Panel,
                AppbarText = light.Text,
                DrawerBackground = light.Panel,
                DrawerText = light.Text,
                TextPrimary = light.Text,
                TextSecondary = light.Dim,
                LinesDefault = light.Border,
                LinesInputs = InputBorder(light),
                Divider = light.Border,
                Success = ls.Add,
                SuccessContrastText = StatusInk(dark: false),
                Error = ls.Del,
                ErrorContrastText = StatusInk(dark: false),
                Warning = ls.Mod,
                WarningContrastText = StatusInk(dark: false),
                Info = ls.Info,
                InfoContrastText = StatusInk(dark: false),
            },
            PaletteDark = new PaletteDark
            {
                Primary = darkPrimary,
                PrimaryContrastText = ContrastText(darkPrimary),
                Secondary = dark.Dim,
                SecondaryContrastText = ContrastText(dark.Dim),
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
                LinesInputs = InputBorder(dark),
                Divider = dark.Border,
                TableLines = dark.Border,
                Success = ds.Add,
                SuccessContrastText = StatusInk(dark: true),
                Error = ds.Del,
                ErrorContrastText = StatusInk(dark: true),
                Warning = ds.Mod,
                WarningContrastText = StatusInk(dark: true),
                Info = ds.Info,
                InfoContrastText = StatusInk(dark: true),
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
