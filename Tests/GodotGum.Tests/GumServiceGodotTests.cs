using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace GodotGum.Tests;

/// <summary>What is Godot's own in GumService: time as a delta, and the hit test that decides who gets the mouse.</summary>
public class GumServiceGodotTests : BaseTestClass
{
    private static Button AddButton()
    {
        Button button = new Button { X = 100, Y = 100, Width = 80, Height = 40 };
        button.AddToRoot();
        return button;
    }

    [Fact]
    public void Update_AddsUpGodotsDeltas()
    {
        Mock<ICursor> cursor = new Mock<ICursor>();
        List<double> times = new List<double>();
        cursor.Setup(c => c.Activity(It.IsAny<double>())).Callback<double>(times.Add);
        FormsUtilities.SetCursor(cursor.Object);
        ((RenderingLibrary.IGumService)GumService.Default).Update(10);

        GumService.Default.Update(0.5);
        GumService.Default.Update(0.25, GumService.Default.Root);
        GumService.Default.Update(0.25, new GraphicalUiElement[] { GumService.Default.Root });

        times.ShouldBe(new[] { 10, 10.5, 10.75, 11 });
    }

    [Theory]
    [InlineData(110, 110, true)]
    [InlineData(300, 300, false)]
    public void IsGumAt_IsTrueOnlyOverAnElement(int x, int y, bool expected)
    {
        FormsUtilities.SetCursor(GumService.Default.HostCursor!);
        AddButton();
        GumService.Default.Update(0.016);

        GumService.Default.IsGumAt(x, y).ShouldBe(expected);
    }

    [Fact]
    public void IsGumAt_RaisesNoEventsAndMovesNoCursor()
    {
        Cursor cursor = GumService.Default.HostCursor!;
        FormsUtilities.SetCursor(cursor);
        Button button = AddButton();
        cursor.HandleMove(300, 300, isCovered: false);
        GumService.Default.Update(0.016);
        int events = 0;
        button.Visual.RollOn += (_, _) => events++;
        button.Visual.RollOver += (_, _) => events++;
        button.Visual.RollOverBubbling += (_, _) => events++;

        GumService.Default.IsGumAt(110, 110).ShouldBeTrue();
        GumService.Default.IsGumAt(115, 112).ShouldBeTrue();

        events.ShouldBe(0);
        cursor.X.ShouldBe(300);
        cursor.VisualOver.ShouldBeNull();
    }

    [Fact]
    public void PressOnAGodotControlInFrontOfGum_ClosesTheDropDown()
    {
        Cursor cursor = GumService.Default.HostCursor!;
        FormsUtilities.SetCursor(cursor);
        ComboBox comboBox = new ComboBox();
        comboBox.AddToRoot();
        comboBox.IsDropDownOpen = true;
        cursor.HandleMove(300, 300, isCovered: true);
        GumService.Default.Update(0.016);
        comboBox.IsDropDownOpen.ShouldBeTrue();

        cursor.HandleButton(Godot.MouseButton.Left, true);
        GumService.Default.Update(0.016);

        comboBox.IsDropDownOpen.ShouldBeFalse();
        cursor.ReleaseAll();
    }

    [Fact]
    public void Draw_BeforeInitialize_SaysToInitialize() =>
        Should.Throw<InvalidOperationException>(() => new GumService().Draw()).Message.ShouldContain("Initialize");

    [Fact]
    public void Draw_AfterTheNodeIsFreed_LeavesTheReleasedCanvasAlone()
    {
        SKCanvas? sharedCanvas = SystemManagers.Default.CanvasOrNull;
        using SKBitmap bitmap = new SKBitmap(800, 600);
        using SKCanvas canvas = new SKCanvas(bitmap);
        try
        {
            SystemManagers.Default.Canvas = canvas;
            AddButton();
            GumService.Default.Update(0.016);
            GumService.Default.Draw();
            bitmap.GetPixel(105, 120).Alpha.ShouldBe((byte)255);
            bitmap.Erase(SKColors.Transparent);

            GumService.Default.HandleNodeFreed();
            GumService.Default.Update(0.016);
            GumService.Default.Draw();

            bitmap.GetPixel(105, 120).Alpha.ShouldBe((byte)0);
        }
        finally
        {
            SystemManagers.Default.CanvasOrNull = sharedCanvas;
        }
    }

    [Fact]
    public void RestoreIme_TurnsItOnOnlyWhileATextBoxUsesIt()
    {
        Action<bool> original = GumService.Default.SetImeActive;
        List<bool> calls = new List<bool>();
        GumService.Default.SetImeActive = calls.Add;
        try
        {
            SharedTextInput textInput = GumService.Default.CreateTextInput();
            GumService.Default.RestoreIme();
            calls.ShouldBeEmpty();

            textInput.StartTextInput();
            GumService.Default.RestoreIme();
            textInput.StopTextInput();
            GumService.Default.RestoreIme();

            calls.ShouldBe(new[] { true, true, false });
        }
        finally
        {
            GumService.Default.SetImeActive = original;
        }
    }

    [Fact]
    public void ClickOutside_ClearsFocusOfATextBoxOnly()
    {
        Cursor cursor = new Cursor();
        FormsUtilities.SetCursor(cursor);
        CheckBox checkBox = new CheckBox();
        TextBox textBox = new TextBox { Y = 100 };
        checkBox.AddToRoot();
        textBox.AddToRoot();

        ClickOutside(checkBox, cursor);
        checkBox.IsFocused.ShouldBeTrue();

        ClickOutside(textBox, cursor);
        textBox.IsFocused.ShouldBeFalse();
    }

    private static void ClickOutside(FrameworkElement control, Cursor cursor)
    {
        control.IsFocused = true;
        GumService.Default.Update(0.016);
        cursor.HandleMove(600, 500, isCovered: false);
        cursor.HandleButton(Godot.MouseButton.Left, true);
        GumService.Default.Update(0.016);
        cursor.HandleButton(Godot.MouseButton.Left, false);
        GumService.Default.Update(0.016);
    }

    [Theory]
    [InlineData("res://Gum/Game.gumx", "Gum/Game.gumx")]
    [InlineData("Gum/Game.gumx", "Gum/Game.gumx")]
    [InlineData(null, null)]
    public void ToGumPath_DropsGodotsPrefix(string? path, string? expected) =>
        GodotProjectFiles.ToGumPath(path).ShouldBe(expected);
}
