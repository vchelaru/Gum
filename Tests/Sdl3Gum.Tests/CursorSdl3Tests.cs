using Gum.Input;
using SDL3;
using Shouldly;

namespace Sdl3Gum.Tests;

/// <summary>The SDL3 cursor reads position, buttons and wheel from forwarded SDL events.</summary>
public class CursorSdl3Tests : SkiaHostTests.CursorTestsBase
{
    private sealed class SdlCursorRig : SkiaHostTests.IHostCursorRig
    {
        private readonly Cursor _cursor = new Cursor();
        private float _x;
        private float _y;

        public Gum.Wireframe.ICursor Cursor => _cursor;

        public void SetPositionMapper(Func<System.Numerics.Vector2, System.Numerics.Vector2?>? mapper) => _cursor.PositionMapper = mapper;

        public void SetPosition(int x, int y)
        {
            (_x, _y) = (x, y);
            _cursor.HandleSdlEvent(SdlEvents.Motion(x, y));
        }

        public void SetPrimaryDown(bool isDown) => _cursor.HandleSdlEvent(SdlEvents.Button(1, isDown, _x, _y));

        public void Scroll(int notches) => _cursor.HandleSdlEvent(SdlEvents.Wheel(notches));
    }

    protected override SkiaHostTests.IHostCursorRig CreateRig() => new SdlCursorRig();

    [Fact]
    public void Wheel_FlippedDirection_ScrollsTheOtherWay()
    {
        Cursor cursor = new Cursor();
        cursor.Activity(0);

        cursor.HandleSdlEvent(SdlEvents.Wheel(2, SDL.MouseWheelDirection.Flipped));
        cursor.Activity(0.016);

        cursor.ScrollWheelChange.ShouldBe(-2);
    }

    [Fact]
    public void FocusLost_ReleasesHeldButtons()
    {
        Cursor cursor = new Cursor();
        cursor.HandleSdlEvent(SdlEvents.Button(1, true));

        cursor.HandleSdlEvent(SdlEvents.FocusLost());
        cursor.Activity(0);

        cursor.PrimaryDown.ShouldBeFalse();
    }
}
