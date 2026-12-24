using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using System;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>Drives Forms controls through a <see cref="FakeGameWindowInput"/> with frames of any length.</summary>
public abstract class WindowKeyboardTestBase : BaseTestClass
{
    private readonly ICursor? _originalCursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard;
    private TimeSpan _total;

    internal FakeGameWindowInput Window { get; }
    internal Keyboard Keyboard { get; }

    /// <summary>The keyboard's wall clock.</summary>
    internal long Milliseconds { get; set; }

    protected WindowKeyboardTestBase()
    {
        _originalCursor = FormsUtilities.Cursor;
        _originalKeyboard = FormsUtilities.Keyboard;
        Window = new FakeGameWindowInput();
        Keyboard = Window.CreateKeyboard();
        Keyboard.KeyboardStateProcessor.ReadMilliseconds = () => Milliseconds;
        FormsUtilities.SetKeyboard(Keyboard);
        FormsUtilities.SetCursor(new IdleCursor());
        FrameworkElement.KeyboardsForUiControl.Add(Keyboard);
        // The keyboard takes window keys from its first frame on.
        Frame();
    }

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    private sealed class IdleCursor : Cursor
    {
        public IdleCursor() : base((GameWindow?)null) { }

        protected override MouseState GetMouseState() => new MouseState();

        protected override TouchCollection GetTouchCollection() => new TouchCollection();
    }

    /// <summary>Runs one Gum update, after a frame of <paramref name="milliseconds"/>.</summary>
    protected void Frame(double milliseconds = 16)
    {
        TimeSpan step = TimeSpan.FromMilliseconds(milliseconds);
        _total += step;
        Milliseconds += (long)milliseconds;
        Gum.GumService.Default.Update(new GameTime(_total, step));
    }

    protected void Frames(int count, double milliseconds = 16)
    {
        for (int i = 0; i < count; i++)
        {
            Frame(milliseconds);
        }
    }

    /// <summary>A focused text box with the caret after <paramref name="text"/>.</summary>
    protected TextBox FocusedTextBox(string text = "")
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.Text = text;
        textBox.IsFocused = true;
        textBox.CaretIndex = text.Length;
        return textBox;
    }
}
