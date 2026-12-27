using System.Reflection;
using Gum.Themes.Bubblegum;
using Gum.Themes.DarkPro;
using Gum.Themes.Editor;
using Gum.Themes.ForestGlade;
using Gum.Themes.Hazard;
using Gum.Themes.Mainframe;
using Gum.Themes.Meadow;
using Gum.Themes.Neon;
using Gum.Themes.Retro95;
using Gum.Themes.Template;
using Microsoft.Xna.Framework;
using Shouldly;
using V3Styling = Gum.Forms.DefaultVisuals.V3.Styling;

namespace Gum.Themes.Tests;

/// <summary>
/// Every shipped theme's <c>XyzColors</c> must expose TextPrimary/TextMuted/Primary/Accent,
/// because every theme's Apply()/ConfigureStyling() pushes exactly these 4 tokens into
/// <see cref="V3Styling.ActiveStyle"/>'s Colors for the stock, un-subclassed V3 visuals
/// (e.g. Label) a theme leaves in place. This is the one shared contract across themes —
/// see the "4-token guardrail" section of the theme styling design.
/// </summary>
public class FourTokenGuardrailTests : IDisposable
{
    // The tests below overwrite each theme's static palette and V3Styling's colors. xUnit
    // creates one instance per test, so the constructor snapshots every settable Color and
    // Dispose puts it back; otherwise later tests in the process see the test colors.
    private readonly List<(object Owner, PropertyInfo Property, object? Value)> _savedColors = new();

    public FourTokenGuardrailTests()
    {
        foreach (object palette in AllPalettes())
        {
            foreach (PropertyInfo property in palette.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.PropertyType == typeof(Color) && property.CanRead && property.CanWrite)
                {
                    _savedColors.Add((palette, property, property.GetValue(palette)));
                }
            }
        }
    }

    public void Dispose()
    {
        foreach ((object owner, PropertyInfo property, object? value) in _savedColors)
        {
            property.SetValue(owner, value);
        }
    }

    internal static IEnumerable<object> AllPalettes()
    {
        yield return DarkProStyling.ActiveStyle.Colors;
        yield return BubblegumStyling.ActiveStyle.Colors;
        yield return EditorStyling.ActiveStyle.Colors;
        yield return Retro95Styling.ActiveStyle.Colors;
        yield return ForestGladeStyling.ActiveStyle.Colors;
        yield return MeadowStyling.ActiveStyle.Colors;
        yield return NeonStyling.ActiveStyle.Colors;
        yield return HazardStyling.ActiveStyle.Colors;
        yield return MainframeStyling.ActiveStyle.Colors;
        yield return TemplateStyling.ActiveStyle.Colors;
        yield return V3Styling.ActiveStyle.Colors;
    }

    [Fact]
    public void Dispose_RestoresEveryPaletteColorChangedByTheSyncTests()
    {
        List<(object, PropertyInfo, object?)> before = SnapshotPalettes();
        MethodInfo[] syncTests = typeof(FourTokenGuardrailTests).GetMethods()
            .Where(m => m.Name.EndsWith("_SyncsFourGuardrailTokensIntoV3Styling", StringComparison.Ordinal))
            .ToArray();
        syncTests.Length.ShouldBe(10);

        foreach (MethodInfo syncTest in syncTests)
        {
            FourTokenGuardrailTests instance = new();
            syncTest.Invoke(instance, null);
            instance.Dispose();
        }

        List<(object, PropertyInfo, object?)> after = SnapshotPalettes();
        after.Select(x => x.Item3).ShouldBe(before.Select(x => x.Item3));
    }

    private static List<(object, PropertyInfo, object?)> SnapshotPalettes() =>
        AllPalettes()
            .SelectMany(p => p.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(prop => prop.PropertyType == typeof(Color))
                .Select(prop => (p, prop, prop.GetValue(p))))
            .ToList();

    public static IEnumerable<object[]> ThemeColorsTypes()
    {
        yield return new object[] { typeof(DarkProColors), "DarkProColors" };
        yield return new object[] { typeof(BubblegumColors), "BubblegumColors" };
        yield return new object[] { typeof(EditorColors), "EditorColors" };
        yield return new object[] { typeof(Retro95Colors), "Retro95Colors" };
        yield return new object[] { typeof(ForestGladeColors), "ForestGladeColors" };
        yield return new object[] { typeof(MeadowColors), "MeadowColors" };
        yield return new object[] { typeof(NeonColors), "NeonColors" };
        yield return new object[] { typeof(HazardColors), "HazardColors" };
        yield return new object[] { typeof(MainframeColors), "MainframeColors" };
        yield return new object[] { typeof(TemplateColors), "TemplateColors" };
    }

    [Theory]
    [MemberData(nameof(ThemeColorsTypes))]
    public void ColorsType_ExposesFourGuardrailTokensAsColorProperties(Type colorsType, string themeName)
    {
        string[] requiredTokenNames = { "TextPrimary", "TextMuted", "Primary", "Accent" };

        foreach (string tokenName in requiredTokenNames)
        {
            PropertyInfo? property = colorsType.GetProperty(tokenName, BindingFlags.Public | BindingFlags.Instance);

            property.ShouldNotBeNull($"{themeName} is missing the guardrail token '{tokenName}'.");
            property!.PropertyType.ShouldBe(typeof(Color),
                $"{themeName}.{tokenName} should be a Color-typed property.");
        }
    }

    [Fact]
    public void DarkProTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(11, 22, 33);
        Color textMuted = new Color(44, 55, 66);
        Color primary = new Color(77, 88, 99);
        Color accent = new Color(100, 110, 120);

        DarkProStyling.ActiveStyle.Colors.Text = textPrimary;
        DarkProStyling.ActiveStyle.Colors.Muted = textMuted;
        DarkProStyling.ActiveStyle.Colors.Surface1 = primary;
        DarkProStyling.ActiveStyle.Colors.Accent = accent;

        DarkProTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void BubblegumTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(12, 23, 34);
        Color textMuted = new Color(45, 56, 67);
        Color primary = new Color(78, 89, 100);
        Color accent = new Color(101, 111, 121);

        BubblegumStyling.ActiveStyle.Colors.Text = textPrimary;
        BubblegumStyling.ActiveStyle.Colors.Muted = textMuted;
        BubblegumStyling.ActiveStyle.Colors.Surface1 = primary;
        BubblegumStyling.ActiveStyle.Colors.Accent = accent;

        BubblegumTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void EditorTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(13, 24, 35);
        Color textMuted = new Color(46, 57, 68);
        Color primary = new Color(79, 90, 101);
        Color accent = new Color(102, 112, 122);

        EditorStyling.ActiveStyle.Colors.TextPrimary = textPrimary;
        EditorStyling.ActiveStyle.Colors.TextMuted = textMuted;
        EditorStyling.ActiveStyle.Colors.Primary = primary;
        EditorStyling.ActiveStyle.Colors.Accent = accent;

        EditorTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void Retro95Theme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(14, 25, 36);
        Color textMuted = new Color(47, 58, 69);
        Color primary = new Color(80, 91, 102);
        Color accent = new Color(103, 113, 123);

        Retro95Styling.ActiveStyle.Colors.Text = textPrimary;
        Retro95Styling.ActiveStyle.Colors.DisabledText = textMuted;
        Retro95Styling.ActiveStyle.Colors.Surface = primary;
        Retro95Styling.ActiveStyle.Colors.Selection = accent;

        Retro95Theme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void ForestGladeTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(15, 26, 37);
        Color textMuted = new Color(48, 59, 70);
        Color primary = new Color(81, 92, 103);
        Color accent = new Color(104, 114, 124);

        ForestGladeStyling.ActiveStyle.Colors.Text = textPrimary;
        ForestGladeStyling.ActiveStyle.Colors.Muted = textMuted;
        ForestGladeStyling.ActiveStyle.Colors.CanopyDeep = primary;
        ForestGladeStyling.ActiveStyle.Colors.LeafBright = accent;

        ForestGladeTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void MeadowTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(16, 27, 38);
        Color textMuted = new Color(49, 60, 71);
        Color primary = new Color(82, 93, 104);
        Color accent = new Color(105, 115, 125);

        MeadowStyling.ActiveStyle.Colors.TealDark = textPrimary;
        MeadowStyling.ActiveStyle.Colors.Muted = textMuted;
        MeadowStyling.ActiveStyle.Colors.Cream2 = primary;
        MeadowStyling.ActiveStyle.Colors.Blue = accent;

        MeadowTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void NeonTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(17, 28, 39);
        Color textMuted = new Color(50, 61, 72);
        Color primary = new Color(83, 94, 105);
        Color accent = new Color(106, 116, 126);

        NeonStyling.ActiveStyle.Colors.Text = textPrimary;
        NeonStyling.ActiveStyle.Colors.Muted = textMuted;
        NeonStyling.ActiveStyle.Colors.Surface1 = primary;
        NeonStyling.ActiveStyle.Colors.Accent = accent;

        NeonTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void MainframeTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(17, 28, 39);
        Color textMuted = new Color(50, 61, 72);
        Color primary = new Color(83, 94, 105);
        Color accent = new Color(106, 116, 126);

        MainframeStyling.ActiveStyle.Colors.Text = textPrimary;
        MainframeStyling.ActiveStyle.Colors.Muted = textMuted;
        MainframeStyling.ActiveStyle.Colors.Surface1 = primary;
        MainframeStyling.ActiveStyle.Colors.Accent = accent;

        MainframeTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void HazardTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(18, 29, 40);
        Color textMuted = new Color(51, 62, 73);
        Color primary = new Color(84, 95, 106);
        Color accent = new Color(107, 117, 127);

        HazardStyling.ActiveStyle.Colors.Text = textPrimary;
        HazardStyling.ActiveStyle.Colors.Muted = textMuted;
        HazardStyling.ActiveStyle.Colors.Raised = primary;
        HazardStyling.ActiveStyle.Colors.Accent = accent;

        HazardTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }

    [Fact]
    public void TemplateTheme_ConfigureStyling_SyncsFourGuardrailTokensIntoV3Styling()
    {
        Color textPrimary = new Color(19, 30, 41);
        Color textMuted = new Color(52, 63, 74);
        Color primary = new Color(85, 96, 107);
        Color accent = new Color(108, 118, 128);

        TemplateStyling.ActiveStyle.Colors.Text = textPrimary;
        TemplateStyling.ActiveStyle.Colors.Muted = textMuted;
        TemplateStyling.ActiveStyle.Colors.Surface1 = primary;
        TemplateStyling.ActiveStyle.Colors.Accent = accent;

        TemplateTheme.ConfigureStyling();

        V3Styling.ActiveStyle.Colors.TextPrimary.ShouldBe(textPrimary);
        V3Styling.ActiveStyle.Colors.TextMuted.ShouldBe(textMuted);
        V3Styling.ActiveStyle.Colors.Primary.ShouldBe(primary);
        V3Styling.ActiveStyle.Colors.Accent.ShouldBe(accent);
    }
}
