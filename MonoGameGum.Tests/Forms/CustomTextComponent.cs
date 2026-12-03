using Gum.GueDeriving;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A text component made of a container holding a Text, as a user component would be. It has a Text
/// property but no IText renderable of its own, so a Forms control cannot read its text back.
/// </summary>
internal class CustomTextComponent : ContainerRuntime
{
    private readonly TextRuntime _inner;

    public CustomTextComponent()
    {
        _inner = new TextRuntime();
        Children.Add(_inner);
        Name = "TextInstance";
    }

    public string? Text
    {
        get => _inner.Text;
        set => _inner.Text = value;
    }
}
