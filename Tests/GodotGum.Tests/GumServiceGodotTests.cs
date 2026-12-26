using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;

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
        int rollOns = 0;
        ((InteractiveGue)button.Visual).RollOn += (_, _) => rollOns++;

        GumService.Default.IsGumAt(110, 110).ShouldBeTrue();

        rollOns.ShouldBe(0);
        cursor.X.ShouldBe(300);
        cursor.VisualOver.ShouldBeNull();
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
