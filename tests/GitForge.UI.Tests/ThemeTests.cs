using GitForge.Core.Abstractions;
using GitForge.Platform.Settings;
using GitForge.UI.Services;
using MudBlazor.Utilities;

namespace GitForge.UI.Tests;

public class ThemeTests
{
    private static string Hex(MudColor c) => c.ToString(MudColorOutputFormats.Hex);

    public static TheoryData<string> PresetIds() => new(GitForgeTheme.Presets.Select(p => p.Id));

    [Fact]
    public void DefaultTheme_IsForge_WithADarkerGreenInLightMode()
    {
        var theme = GitForgeTheme.Create(AppSettings.DefaultColorTheme, null);

        Assert.Equal(AppSettings.DefaultAccentColor, Hex(theme.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(GitForgeTheme.LightBrandAccent, Hex(theme.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal("forge", GitForgeTheme.Presets[0].Id);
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
        Assert.Equal(slate.LightAccent, Hex(theme.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(slate.Dark.Canvas, Hex(theme.PaletteDark.Background), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(slate.Light.Text, Hex(theme.PaletteLight.TextPrimary), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomAccent_IsUsedInBothModes_AndInvalidFallsBackToTheThemeAccent()
    {
        var custom = GitForgeTheme.Create("graphite", "#3366CC");
        Assert.Equal("#3366CC", Hex(custom.PaletteLight.Primary), StringComparer.OrdinalIgnoreCase);
        Assert.Equal("#3366CC", Hex(custom.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);

        var invalid = GitForgeTheme.Create("graphite", "green");
        Assert.Equal(GitForgeTheme.Preset("graphite").DarkAccent, Hex(invalid.PaletteDark.Primary), StringComparer.OrdinalIgnoreCase);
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

        var dark = GitForgeTheme.CssVariables("ember", dark: true);
        var light = GitForgeTheme.CssVariables("ember", dark: false);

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
        Assert.Contains($"--gf-menu:{darkMenu};", GitForgeTheme.CssVariables(id, dark: true), StringComparison.Ordinal);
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
    }

    [Theory]
    [InlineData("#86D24A", "#0A120E")] // GitForge green: dark text (10:1)
    [InlineData("#1E7B34", "#FFFFFF")] // light-mode green: white text (5.3:1)
    [InlineData("#3B82F6", "#FFFFFF")] // the old blue keeps white text
    public void ContrastText_PicksReadableTextForAccentFills(string accent, string expected) =>
        Assert.Equal(expected, GitForgeTheme.ContrastText(accent));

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
