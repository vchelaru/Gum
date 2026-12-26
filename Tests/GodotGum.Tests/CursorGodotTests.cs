using Gum.Input;
using Gum.Wireframe;
using Shouldly;

namespace GodotGum.Tests;

/// <summary>The Godot cursor reads position, buttons and wheel from Godot's mouse events.</summary>
public class CursorGodotTests : SkiaHostTests.CursorTestsBase
{
    private sealed class GodotCursorRig : SkiaHostTests.IHostCursorRig
    {
        private readonly Cursor _cursor = new Cursor();

        public Gum.Wireframe.ICursor Cursor => _cursor;

        public void SetPositionMapper(Func<System.Numerics.Vector2, System.Numerics.Vector2?>? mapper) => _cursor.PositionMapper = mapper;

        public void SetPosition(int x, int y) => _cursor.HandleMove(x, y, isCovered: false);

        public void SetPrimaryDown(bool isDown) => _cursor.HandleButton(Godot.MouseButton.Left, isDown);

        public void Scroll(int notches) => _cursor.HandleScroll(notches);
    }

    protected override SkiaHostTests.IHostCursorRig CreateRig() => new GodotCursorRig();

    [Fact]
    public void PressAndReleaseBetweenFrames_StillClicks()
    {
        Cursor cursor = new Cursor();
        cursor.Activity(0);

        cursor.HandleButton(Godot.MouseButton.Left, true);
        cursor.HandleButton(Godot.MouseButton.Left, false);

        cursor.Activity(0.016);
        cursor.PrimaryPush.ShouldBeTrue();
        cursor.Activity(0.032);
        cursor.PrimaryClick.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseAll_ReleasesHeldAndQueuedButtons()
    {
        Cursor cursor = new Cursor();
        cursor.Activity(0);
        cursor.HandleButton(Godot.MouseButton.Left, true);

        cursor.ReleaseAll();
        cursor.Activity(0.016);

        cursor.PrimaryDown.ShouldBeFalse();
        cursor.PrimaryPush.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Godot.MouseButton.Left, true, false, false)]
    [InlineData(Godot.MouseButton.Right, false, true, false)]
    [InlineData(Godot.MouseButton.Middle, false, false, true)]
    [InlineData(Godot.MouseButton.Xbutton1, false, false, false)]
    public void HandleButton_MapsGodotButtons(Godot.MouseButton button, bool primary, bool secondary, bool middle)
    {
        Cursor cursor = new Cursor();
        cursor.HandleButton(button, true);

        cursor.Activity(0);

        cursor.PrimaryDown.ShouldBe(primary);
        cursor.SecondaryDown.ShouldBe(secondary);
        cursor.MiddleDown.ShouldBe(middle);
    }

    [Fact]
    public void HandleMove_CoveredByAGodotControl_IsOffTheUi()
    {
        Cursor cursor = new Cursor();
        cursor.HandleMove(40, 30, isCovered: true);

        cursor.Activity(0);

        cursor.X.ShouldBeLessThan(-10_000);
        cursor.Y.ShouldBeLessThan(-10_000);
    }

    [Fact]
    public void HandleMove_OntoAndOffAGodotControl_ReportsNoMovement()
    {
        Cursor cursor = new Cursor();
        cursor.HandleMove(40, 30, isCovered: false);
        cursor.Activity(0);

        foreach (bool isCovered in new[] { true, false })
        {
            cursor.HandleMove(50, 35, isCovered);
            cursor.Activity(0.016);

            cursor.XChange.ShouldBe(0);
            cursor.YChange.ShouldBe(0);
        }
        cursor.X.ShouldBe(50);
    }

    [Theory]
    [InlineData(Cursors.SizeNS, Godot.Control.CursorShape.Vsize)]
    [InlineData(Cursors.SizeWE, Godot.Control.CursorShape.Hsize)]
    [InlineData(Cursors.SizeNWSE, Godot.Control.CursorShape.Fdiagsize)]
    [InlineData(Cursors.SizeNESW, Godot.Control.CursorShape.Bdiagsize)]
    [InlineData(Cursors.Arrow, Godot.Control.CursorShape.Arrow)]
    public void CustomCursor_SetsGodotsCursorShape(Cursors cursorShape, Godot.Control.CursorShape expected)
    {
        Godot.Control.CursorShape? shape = null;
        Cursor cursor = new Cursor { SetCursorShape = value => shape = value };

        cursor.CustomCursor = cursorShape;

        shape.ShouldBe(expected);
    }
}
