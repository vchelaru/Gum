using Gum.Input;
using Gum.Tests.Shared;
using Gum.Wireframe;
using XnaButtonState = Microsoft.Xna.Framework.Input.ButtonState;
using XnaMouseState = Microsoft.Xna.Framework.Input.MouseState;

namespace KniSkiaGum.Tests;

public class CursorScrollKniTests : CursorScrollTestsBase
{
    private readonly Cursor _cursor = new Cursor();

    protected override ICursor RunFrame(int wheelTotal)
    {
        _cursor.ReadMouse = () => new XnaMouseState(0, 0, wheelTotal, XnaButtonState.Released, XnaButtonState.Released,
            XnaButtonState.Released, XnaButtonState.Released, XnaButtonState.Released);
        _cursor.Activity(0);
        return _cursor;
    }
}
