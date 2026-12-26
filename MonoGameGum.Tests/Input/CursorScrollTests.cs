using Gum.Input;
using Gum.Tests.Shared;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace MonoGameGum.Tests.Input;

public class CursorScrollTests : CursorScrollTestsBase
{
    private readonly Cursor _cursor = new Cursor((GameWindow?)null);

    protected override ICursor RunFrame(int wheelTotal)
    {
        _cursor.Activity(0, new MouseState(0, 0, wheelTotal, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released), new TouchCollection());
        return _cursor;
    }
}
