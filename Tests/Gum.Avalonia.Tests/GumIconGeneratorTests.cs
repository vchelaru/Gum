using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using GumIconGenerator;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// <c>Gum/GumIconGenerator</c>, which turns the SVGs in <c>Gum/Content/Svg</c> into the GumIcon
/// geometry both heads draw.
/// </summary>
public class GumIconGeneratorTests
{
    [AvaloniaFact]
    public void CommittedFiles_AreWhatTheGeneratorMakes()
    {
        string gumDirectory = IconGenerator.FindGumDirectory();
        GeneratedIcons generated = IconGenerator.Generate(gumDirectory);

        // Compared by key and shape bounds, not text: PathOps output can differ in the last digit between CPUs.
        Dictionary<string, Rect> committed = GeometryBounds(File.ReadAllText(IconGenerator.XamlPath(gumDirectory)));
        Dictionary<string, Rect> expected = GeometryBounds(generated.Xaml);
        committed.Keys.Order().ShouldBe(expected.Keys.Order(), "GumIcons.xaml is stale; run: dotnet run --project Gum/GumIconGenerator");
        foreach ((string key, Rect bounds) in expected)
        {
            Rect actual = committed[key];
            (Math.Abs(actual.X - bounds.X) + Math.Abs(actual.Y - bounds.Y) + Math.Abs(actual.Width - bounds.Width) + Math.Abs(actual.Height - bounds.Height))
                .ShouldBeLessThan(0.05, $"{key} in GumIcons.xaml is stale; run: dotnet run --project Gum/GumIconGenerator");
        }
        Normalize(File.ReadAllText(IconGenerator.EnumPath(gumDirectory))).ShouldBe(generated.Enum,
            "GumIconKind.g.cs is stale; run: dotnet run --project Gum/GumIconGenerator");
    }

    [AvaloniaFact]
    public void StrokeIcon_IsWidenedIntoAFilledOutline_ScaledOntoTheBox()
    {
        // A Lucide-style 24x24 stroke: one horizontal line, width 2, round caps.
        IconGeometry icon = SvgIconConverter.Convert(
            "<svg viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\"><path d=\"M4 12h16\" /></svg>");

        icon.Secondary.ShouldBeNull();
        Rect bounds = Bounds(icon.Primary!);
        // 24 units map onto 1..31 (scale 1.25): the line 4..20 becomes 6..26, its caps add 1.25 each side.
        bounds.Left.ShouldBe(4.75, 0.01);
        bounds.Right.ShouldBe(27.25, 0.01);
        bounds.Top.ShouldBe(14.75, 0.01);
        bounds.Bottom.ShouldBe(17.25, 0.01);
    }

    [AvaloniaFact]
    public void LowOpacityFill_GoesToTheSecondaryTone_AndTheLiveAreaClipsEverything()
    {
        IconGeometry icon = SvgIconConverter.Convert(
            "<svg viewBox=\"0 0 32 32\"><rect x=\"0\" y=\"0\" width=\"32\" height=\"10\" fill=\"black\" />" +
            "<rect x=\"8\" y=\"16\" width=\"8\" height=\"8\" fill=\"black\" fill-opacity=\"0.3\" /></svg>");

        Rect primary = Bounds(icon.Primary!);
        primary.ShouldBe(new Rect(2, 2, 28, 8));
        Bounds(icon.Secondary!).ShouldBe(new Rect(8, 16, 8, 8));
    }

    private static Dictionary<string, Rect> GeometryBounds(string xaml) =>
        System.Text.RegularExpressions.Regex.Matches(xaml, "Figures=\"([^\"]*)\" x:Key=\"([^\"]+)\"")
            .ToDictionary(match => match.Groups[2].Value,
                match => match.Groups[1].Value.Length == 0 ? default : StreamGeometry.Parse(match.Groups[1].Value).Bounds);

    private static Rect Bounds(IconFigures figures) => StreamGeometry.Parse(figures.Figures).Bounds;

    private static string Normalize(string text) => text.Replace("\r\n", "\n");
}
