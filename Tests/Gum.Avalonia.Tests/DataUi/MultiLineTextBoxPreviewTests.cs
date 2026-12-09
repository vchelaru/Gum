using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.DataUi;

/// <summary>How the multi-line editor drives a member's <see cref="InstanceMember.ValuePreview"/>.</summary>
public class MultiLineTextBoxPreviewTests
{
    // "cancelled": the setter refuses the value. "readOnly": the row became read-only while the edit
    // was open (a lock, a variable reference), so the commit never reaches the setter.
    [AvaloniaTheory]
    [InlineData("cancelled")]
    [InlineData("readOnly")]
    public void AnApplyThatFails_ShowsTheSavedTextInTheBoxAndThePreview_AndLeavesNothingToApply(string failure)
    {
        string stored = "saved";
        RecordingPreview preview = new RecordingPreview();
        TogglableMember member = new TogglableMember { ValuePreview = preview };
        member.CustomGetTypeEvent += _ => typeof(string);
        member.CustomGetEvent += _ => stored;
        member.CustomSetPropertyEvent += (_, args) => args.IsAssignmentCancelled = true;
        MultiLineTextBoxDisplay display = new MultiLineTextBoxDisplay { InstanceMember = member };

        display.EditorTextBox.Text = "typed";
        preview.Shown.ShouldBe("typed");
        display.ApplyButton.IsVisible.ShouldBeTrue();
        member.ReadOnly = failure == "readOnly";

        display.ApplyButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        stored.ShouldBe("saved");
        display.EditorTextBox.Text.ShouldBe("saved", "the box shows what the data holds");
        display.ApplyButton.IsVisible.ShouldBeFalse();
        preview.Reverts.ShouldBe(1, "the canvas shows the saved text again");
    }

    private sealed class TogglableMember : InstanceMember
    {
        public TogglableMember() : base("Text", null!)
        {
        }

        public bool ReadOnly { get; set; }

        public override bool IsReadOnly => ReadOnly;
    }

    private sealed class RecordingPreview : IValuePreview
    {
        public object? Shown { get; private set; }

        public int Reverts { get; private set; }

        public void Show(object? value) => Shown = value;

        public void Revert() => Reverts++;
    }
}
