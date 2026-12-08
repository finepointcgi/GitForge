using GitForge.Core.Abstractions;
using GitForge.Platform.Settings;
using GitForge.UI.Services;
using MudBlazor.Utilities;

namespace GitForge.UI.Tests;

public class ThemeTests
{
    private static string Hex(MudColor c) => c.ToString(MudColorOutputFormats.Hex);

    public static TheoryData<string> PresetIds() => new(GitForgeTheme.Presets.Select(p => p.Id));

    public static TheoryData<string, bool> PresetModes()
    {
        var data = new TheoryData<string, bool>();
        foreach (var p in GitForgeTheme.Presets)
        {
            data.Add(p.Id, true);
            data.Add(p.Id, false);
        }

        return data;
    }

    /// <summary>Accents a person might pick that are hard to read somewhere: very light, very dark, and mid-tones.</summary>
    private static readonly string[] AwkwardAccents =
        ["#FFFFFF", "#000000", "#FFD700", "#FFF59D", "#84CC16", "#3B82F6", "#3366CC", "#808080", "#1E3A8A", "#7F1D1D", "#FF00FF", "#00FFFF"];

    private static string? CssVar(string css, string name)
    {
        var start = css.IndexOf($"{name}:", StringComparison.Ordinal);
        if (start < 0) return null;
        start += name.Length + 1;
        return css[start..css.IndexOf(';', start)];
    }

    [Fact]
    public void DefaultTheme_IsForge_WithADarkerGreenInLightMode()
    {
        var theme = GitForgeTheme.Create(AppSettings.DefaultColorTheme, null);
        var forge = GitForgeTheme.Presets[0];

        Assert.Equal("forge", forge.Id);
        Assert.Equal(AppSettings.DefaultAccentColor, Hex(theme.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);
        // Fills keep the logo's deep green; text and marks use it darkened just enough for inputs and selected rows.
        Assert.Equal(GitForgeTheme.LightBrandAccent, CssVar(GitForgeTheme.CssVariables(forge.Id, null, dark: false), "--gf-accent"));
        Assert.Equal(GitForgeTheme.AccentText(GitForgeTheme.LightBrandAccent, forge.Light, dark: false), Hex(theme.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnknownTheme_FallsBackToForge()
    {
        Assert.Same(GitForgeTheme.Presets[0], GitForgeTheme.Preset("no-such-theme"));
        Assert.Same(GitForgeTheme.Presets[0], GitForgeTheme.Preset(null));
        Assert.Equal("slate", GitForgeTheme.Preset("SLATE").Id);
    }

    [Fact]
    public void ThemeAccent_FollowsTheTheme_InBothModes()
    {
        var slate = GitForgeTheme.Preset("slate");
        var theme = GitForgeTheme.Create("slate", null);

        Assert.Equal(slate.DarkAccent, Hex(theme.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(GitForgeTheme.AccentText(slate.LightAccent, slate.Light, dark: false), Hex(theme.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(slate.LightAccent, CssVar(GitForgeTheme.CssVariables("slate", null, dark: false), "--gf-accent"));
        Assert.Equal(slate.Dark.Canvas, Hex(theme.PaletteDark.Background), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(slate.Light.Text, Hex(theme.PaletteLight.TextPrimary), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomAccent_IsUsedInBothModes_AndInvalidFallsBackToTheThemeAccent()
    {
        var graphite = GitForgeTheme.Preset("graphite");
        Assert.Equal("#3366CC", CssVar(GitForgeTheme.CssVariables("graphite", "#3366CC", dark: false), "--gf-accent"));
        Assert.Equal("#3366CC", CssVar(GitForgeTheme.CssVariables("graphite", "#3366CC", dark: true), "--gf-accent"));
        var custom = GitForgeTheme.Create("graphite", "#3366CC");
        Assert.Equal(GitForgeTheme.AccentText("#3366CC", graphite.Light, dark: false), Hex(custom.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(GitForgeTheme.AccentText("#3366CC", graphite.Dark, dark: true), Hex(custom.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);

        var invalid = GitForgeTheme.Create("graphite", "green");
        Assert.Equal(graphite.DarkAccent, Hex(invalid.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomAccent_ThatIsAThemesDarkAccent_UsesThatThemesLightAccentInLightMode()
    {
        Assert.Equal(GitForgeTheme.LightBrandAccent, GitForgeTheme.Accent("slate", AppSettings.DefaultAccentColor, dark: false));
        Assert.Equal(AppSettings.DefaultAccentColor, GitForgeTheme.Accent("slate", AppSettings.DefaultAccentColor, dark: true));
    }

    [Fact]
    public void CssVariables_CarryTheThemeSurfacesForTheMode()
    {
        var ember = GitForgeTheme.Preset("ember");

        var dark = GitForgeTheme.CssVariables("ember", null, dark: true);
        var light = GitForgeTheme.CssVariables("ember", null, dark: false);

        Assert.Contains($"--gf-bg-0:{ember.Dark.Canvas};", dark, StringComparison.Ordinal);
        Assert.Contains($"--gf-text:{ember.Dark.Text};", dark, StringComparison.Ordinal);
        Assert.Contains($"--gf-bg-1:{ember.Light.Panel};", light, StringComparison.Ordinal);
        Assert.Contains($"--gf-dim:{ember.Light.Dim};", light, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeIds_AreUnique()
    {
        var ids = GitForgeTheme.Presets.Select(p => p.Id.ToLowerInvariant()).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(PresetIds))]
    public void DarkText_MeetsAaaContrastOnEverySurface(string id)
    {
        var dark = GitForgeTheme.Preset(id).Dark;
        foreach (var surface in new[] { dark.Canvas, dark.Panel, dark.Header })
        {
            Assert.True(GitForgeTheme.ContrastRatio(dark.Text, surface) >= 13, $"{id}: text on {surface}");
            Assert.True(GitForgeTheme.ContrastRatio(dark.Dim, surface) >= 7, $"{id}: secondary text on {surface}");
        }
    }

    [Theory]
    [MemberData(nameof(PresetIds))]
    public void MenuSurface_KeepsTheModesTextContrast(string id)
    {
        var preset = GitForgeTheme.Preset(id);
        var (dark, light) = (preset.Dark, preset.Light);
        var darkMenu = GitForgeTheme.MenuSurface(dark, dark: true);
        var lightMenu = GitForgeTheme.MenuSurface(light, dark: false);

        Assert.True(GitForgeTheme.ContrastRatio(dark.Text, darkMenu) >= 13, $"{id}: text on dark menu {darkMenu}");
        Assert.True(GitForgeTheme.ContrastRatio(dark.Dim, darkMenu) >= 7, $"{id}: secondary text on dark menu {darkMenu}");
        Assert.True(GitForgeTheme.ContrastRatio(light.Text, lightMenu) >= 12, $"{id}: text on light menu {lightMenu}");
        Assert.True(GitForgeTheme.ContrastRatio(light.Dim, lightMenu) >= 4.5, $"{id}: secondary text on light menu {lightMenu}");
        Assert.Contains($"--gf-menu:{darkMenu};", GitForgeTheme.CssVariables(id, null, dark: true), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(PresetIds))]
    public void LightText_MeetsContrastOnEverySurface(string id)
    {
        var light = GitForgeTheme.Preset(id).Light;
        foreach (var surface in new[] { light.Canvas, light.Panel, light.Header, light.Input })
        {
            Assert.True(GitForgeTheme.ContrastRatio(light.Text, surface) >= 12, $"{id}: text on {surface}");
            Assert.True(GitForgeTheme.ContrastRatio(light.Dim, surface) >= 4.5, $"{id}: secondary text on {surface}");
        }
    }

    [Theory]
    [MemberData(nameof(PresetIds))]
    public void ThemeAccents_AreReadableAsText_AndUnderTextOnFills(string id)
    {
        var preset = GitForgeTheme.Preset(id);
        foreach (var dark in new[] { true, false })
        {
            var accent = preset.Accent(dark);
            var s = preset.Surfaces(dark);
            foreach (var surface in new[] { s.Canvas, s.Panel, s.Header })
            {
                Assert.True(GitForgeTheme.ContrastRatio(accent, surface) >= 4.5, $"{id} {(dark ? "dark" : "light")}: accent on {surface}");
            }

            Assert.True(GitForgeTheme.ContrastRatio(GitForgeTheme.ContrastText(accent), accent) >= 4.5, $"{id} {(dark ? "dark" : "light")}: text on accent");
        }

        // Dark-mode theme accents are readable everywhere as they are, so dark mode shows them unchanged.
        Assert.Equal(preset.DarkAccent, GitForgeTheme.AccentText(preset.DarkAccent, preset.Dark, dark: true));
    }

    [Theory]
    [InlineData("#86D24A", "#000000")] // GitForge green: dark text
    [InlineData("#1E7B34", "#FFFFFF")] // light-mode green: white text (5.3:1)
    [InlineData("#3B82F6", "#000000")] // mid blue: dark text (5.6:1), not white (3.7:1)
    [InlineData("#F59E0B", "#000000")] // amber: dark text, not white (2.2:1)
    [InlineData("#22C55E", "#000000")] // green: dark text, not white (2.3:1)
    [InlineData("#1E3A8A", "#FFFFFF")] // navy: white text
    public void ContrastText_PicksReadableTextForAccentFills(string accent, string expected) =>
        Assert.Equal(expected, GitForgeTheme.ContrastText(accent));

    [Fact]
    public void ContrastText_IsAtLeastAA_OnAnyFill()
    {
        for (var r = 0; r <= 255; r += 15)
        {
            for (var g = 0; g <= 255; g += 15)
            {
                for (var b = 0; b <= 255; b += 15)
                {
                    var fill = $"#{r:X2}{g:X2}{b:X2}";
                    var ink = GitForgeTheme.ContrastText(fill);
                    var other = ink == GitForgeTheme.DarkInk ? GitForgeTheme.LightInk : GitForgeTheme.DarkInk;
                    Assert.True(GitForgeTheme.ContrastRatio(ink, fill) >= 4.5, $"text on {fill}");
                    Assert.True(GitForgeTheme.ContrastRatio(ink, fill) >= GitForgeTheme.ContrastRatio(other, fill), $"better ink on {fill}");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void AccentText_IsReadable_ForTheThemeAccentAndAnyCustomAccent(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        foreach (var chosen in AwkwardAccents.Append(GitForgeTheme.Preset(id).Accent(dark)))
        {
            var accent = GitForgeTheme.Accent(id, chosen, dark);
            var css = GitForgeTheme.CssVariables(id, chosen, dark);
            var text = CssVar(css, "--gf-accent-text")!;
            foreach (var surface in GitForgeTheme.AccentBackgrounds(accent, s, dark))
            {
                Assert.True(GitForgeTheme.ContrastRatio(text, surface) >= 4.5, $"{id} {(dark ? "dark" : "light")}: accent {chosen} as {text} on {surface}");
            }

            Assert.Equal(accent, CssVar(css, "--gf-accent")); // fills keep the chosen color...
            Assert.True(GitForgeTheme.ContrastRatio(CssVar(css, "--gf-on-accent")!, accent) >= 4.5, $"{id}: text on {accent} fill"); // ...under readable text
        }
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void StatusColors_AreReadableAsText_AndUnderTextOnFills(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        var css = GitForgeTheme.CssVariables(id, null, dark);
        var status = GitForgeTheme.Status(dark);
        foreach (var color in status.All)
        {
            foreach (var surface in new[] { s.Canvas, s.Panel, s.Header, s.Input, GitForgeTheme.MenuSurface(s, dark) })
            {
                Assert.True(GitForgeTheme.ContrastRatio(color, surface) >= 4.5, $"{id} {(dark ? "dark" : "light")}: {color} on {surface}");
            }

            Assert.Equal(GitForgeTheme.StatusInk(dark), GitForgeTheme.ContrastText(color));
            Assert.True(GitForgeTheme.ContrastRatio(GitForgeTheme.StatusInk(dark), color) >= 4.5, $"{(dark ? "dark" : "light")}: text on {color}");
        }

        Assert.Equal(status.Add, CssVar(css, "--gf-add"));
        Assert.Equal(status.Conflict, CssVar(css, "--gf-conflict"));
        Assert.Equal(GitForgeTheme.StatusInk(dark), CssVar(css, "--gf-on-status"));
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void LaneColors_ShowAsLines_AndUnderInitials(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        Assert.Equal(GitForgeTheme.LaneColors.Length, GitForgeTheme.Lanes(dark).Count);
        foreach (var lane in GitForgeTheme.Lanes(dark))
        {
            foreach (var surface in new[] { s.Canvas, s.Panel, s.Header })
            {
                Assert.True(GitForgeTheme.ContrastRatio(lane, surface) >= 3, $"{id} {(dark ? "dark" : "light")}: lane {lane} on {surface}");
            }

            Assert.Equal(GitForgeTheme.LaneInk(dark), GitForgeTheme.ContrastText(lane));
            Assert.True(GitForgeTheme.ContrastRatio(GitForgeTheme.LaneInk(dark), lane) >= 4.5, $"{(dark ? "dark" : "light")}: initials on {lane}");
        }

        Assert.Equal(GitForgeTheme.LaneInk(dark), CssVar(GitForgeTheme.CssVariables(id, null, dark), "--gf-on-lane"));
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void SelectedGraphRows_KeepSecondaryAndStatusTextReadable(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        var (tint, focusTint) = GitForgeTheme.LaneTint(dark);
        Assert.True(focusTint > tint, "a focused graph shows its selection more strongly");
        foreach (var lane in GitForgeTheme.Lanes(dark))
        {
            var row = GitForgeTheme.Mix(s.Canvas, lane, focusTint / 100.0);
            foreach (var fg in GitForgeTheme.Status(dark).All.Append(s.Dim))
            {
                Assert.True(GitForgeTheme.ContrastRatio(fg, row) >= 4.5, $"{id} {(dark ? "dark" : "light")}: {fg} on row {row} selected in lane {lane}");
            }
        }

        var css = GitForgeTheme.CssVariables(id, null, dark);
        Assert.Equal($"{tint}%", CssVar(css, "--gf-lane-tint"));
        Assert.Equal($"{focusTint}%", CssVar(css, "--gf-lane-tint-focus"));
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void SelectedRows_KeepSecondaryTextReadable_ForAnyAccent(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        foreach (var chosen in AwkwardAccents.Append(GitForgeTheme.Preset(id).Accent(dark)))
        {
            var accent = GitForgeTheme.Accent(id, chosen, dark);
            var percent = GitForgeTheme.SelectedStrength(accent, s, dark);
            foreach (var surface in new[] { s.Canvas, s.Panel, s.Header, GitForgeTheme.MenuSurface(s, dark) })
            {
                var selected = GitForgeTheme.Mix(surface, accent, percent / 100.0);
                Assert.True(GitForgeTheme.ContrastRatio(s.Dim, selected) >= 4.5, $"{id} {(dark ? "dark" : "light")}: secondary text on {selected} ({accent} at {percent}%)");
            }

            Assert.Equal($"{percent}%", CssVar(GitForgeTheme.CssVariables(id, chosen, dark), "--gf-selected-mix"));
        }

        // The theme accents keep the full tint: 20% in dark mode, 14% in light mode.
        Assert.Equal(dark ? 20 : 14, GitForgeTheme.SelectedStrength(GitForgeTheme.Preset(id).Accent(dark), s, dark));
    }

    [Theory]
    [MemberData(nameof(PresetModes))]
    public void InputBorder_StandsOutFromEverySurface(string id, bool dark)
    {
        var s = GitForgeTheme.Preset(id).Surfaces(dark);
        var border = GitForgeTheme.InputBorder(s);
        foreach (var surface in new[] { s.Canvas, s.Panel, s.Header })
        {
            Assert.True(GitForgeTheme.ContrastRatio(border, surface) >= 3, $"{id} {(dark ? "dark" : "light")}: field border {border} on {surface}");
        }

        Assert.Equal(border, CssVar(GitForgeTheme.CssVariables(id, null, dark), "--gf-input-border"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avatars_UseTheModesLaneColors(bool dark)
    {
        Assert.Contains(Avatars.ColorFor("someone@example.com", dark), GitForgeTheme.Lanes(dark));
        Assert.Equal(GitForgeTheme.Lanes(dark)[1], Avatars.LaneColor(1, dark));
        Assert.Equal(GitForgeTheme.Lanes(dark)[^1], Avatars.LaneColor(-1, dark));
    }

    [Theory]
    [InlineData(null, "#3B82F6", null)] // settings from before color themes: the old blue default follows the theme
    [InlineData(null, "#86D24A", null)] // ... and so does GitForge green
    [InlineData("forge", "#3b82f6", null)]
    [InlineData("forge", "#AA5500", "#AA5500")] // a chosen accent is kept
    [InlineData("slate", "#86D24A", "#86D24A")] // green with another theme is a choice
    public async Task SettingsLoad_MovesOnlyDefaultAccentsToTheThemeAccent(string? colorTheme, string stored, string? expected)
    {
        var path = Path.Combine(Path.GetTempPath(), $"gitforge-settings-{Guid.NewGuid():N}.json");
        try
        {
            var themeJson = colorTheme is null ? string.Empty : $$""", "colorTheme": "{{colorTheme}}" """;
            await File.WriteAllTextAsync(path, $$"""{ "theme": "Dark", "accentColor": "{{stored}}"{{themeJson}} }""");
            using var store = new JsonSettingsStore(path);

            var settings = await store.LoadAsync();

            Assert.Equal(expected, settings.AccentColor);
            Assert.Equal(colorTheme ?? AppSettings.DefaultColorTheme, settings.ColorTheme);
            Assert.Equal(ThemePreference.Dark, settings.Theme);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
