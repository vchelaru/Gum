using System.Collections.Generic;
using Gum.Forms;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using GumKeys = Gum.Forms.Input.Keys;

namespace SkiaGum.Tests;

/// <summary>
/// A host keyboard replaced through <see cref="FormsUtilities.SetKeyboard"/> stops buffering the host's
/// text input, and installing it again lets text through again (#9438).
/// </summary>
public class PolledKeyboardReplacedTextInputTests : BaseTestClass
{
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;

    public override void Dispose()
    {
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    private sealed class HostKeyboard : PolledKeyboard
    {
        protected override IEnumerable<GumKeys> SupportedKeys => new GumKeys[0];

        protected override bool IsDeviceKeyDown(GumKeys key) => false;

        public void HostTyped(string text) => AppendTypedText(text);
    }

    [Fact]
    public void SetKeyboard_ReplacedPolledKeyboard_DropsHostTextUntilInstalledAgain()
    {
        HostKeyboard replaced = new HostKeyboard();
        FormsUtilities.SetKeyboard(replaced);
        replaced.HostTyped("before");

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);
        replaced.HostTyped("hello world");
        replaced.Activity(1);

        replaced.GetStringTyped().ShouldBe("", "because text typed after the replacement belongs to the new keyboard");

        FormsUtilities.SetKeyboard(replaced);
        replaced.HostTyped("hi");
        replaced.Activity(2);

        replaced.GetStringTyped().ShouldBe("hi");
    }
}
