using Gum.Input;
using Gum.Tests.Shared;
using Gum.Wireframe;
using System.Numerics;

namespace RaylibGum.Tests.Inputs;

public class CursorScrollTests : CursorScrollTestsBase
{
    private readonly Cursor _cursor = new Cursor();

    protected override ICursor RunFrame(int wheelTotal)
    {
        _cursor.Activity(0, new MouseState { ScrollWheelValue = wheelTotal }, TouchCollection.Create(0, _ => 0, _ => Vector2.Zero));
        return _cursor;
    }
}
