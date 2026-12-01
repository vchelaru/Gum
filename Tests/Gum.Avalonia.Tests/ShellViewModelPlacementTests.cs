using System.Drawing;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Shell;
using Gum.Settings;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The main window's saved size is in whole pixels, the units of its saved position, at any display
/// scale (#8671).
/// </summary>
public class ShellViewModelPlacementTests
{
    [Fact]
    public void LoadWindowSettings_FractionalSavedSize_RoundsToWholePixels()
    {
        ShellViewModel shell = CreateShell();
        Rectangle workingArea = new Rectangle(0, 0, 1920, 1040);

        shell.LoadWindowSettings(new WindowSettings(Width: 712.8, Height: 633.6, Top: 150, Left: 300), workingArea);

        shell.Width.ShouldBe(713);
        shell.Height.ShouldBe(634);
    }

    [Fact]
    public void RecordSize_AtOneAndAQuarterScale_SavesWholePixels()
    {
        ShellViewModel shell = CreateShell();
        shell.Left = 300;
        shell.Top = 150;

        shell.RecordSize(width: 946.4, height: 633.6, scaling: 1.25);

        shell.ToWindowSettings().ShouldBe(new WindowSettings(Width: 1183, Height: 792, Top: 150, Left: 300, IsMaximized: false));
    }

    [Fact]
    public void SizeInDips_AtOneAndAQuarterScale_DividesThePixelsByTheScale()
    {
        ShellViewModel shell = CreateShell();
        shell.LoadWindowSettings(new WindowSettings(Width: 1000, Height: 700, Top: 200, Left: 400), new Rectangle(0, 0, 1920, 1040));

        (double width, double height) = shell.SizeInDips(1.25);

        width.ShouldBe(800);
        height.ShouldBe(560);
    }

    private static ShellViewModel CreateShell() =>
        new ShellViewModel(new WeakReferenceMessenger(), Mock.Of<IWritableOptions<LayoutSettings>>());
}
