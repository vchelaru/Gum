using Gum.Controls;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests;

public class TreeNodeClickDispatchLogicTests : BaseTestClass
{
    private readonly TreeNodeClickDispatchLogic _logic;

    public TreeNodeClickDispatchLogicTests()
    {
        _logic = new TreeNodeClickDispatchLogic();
    }

    [Fact]
    public void GetReaction_NoExistingSelection_ReturnsToggleSelection()
    {
        // With nothing currently selected, even a plain click toggles the clicked node on.
        TreeNodeClickReaction reaction = _logic.GetReaction(
            hasExistingSelection: false,
            TreeModifierKeys.None, MultiSelectBehavior.CtrlDown);

        reaction.ShouldBe(TreeNodeClickReaction.ToggleSelection);
    }

    [Fact]
    public void GetReaction_ControlModifier_ReturnsToggleSelection()
    {
        TreeNodeClickReaction reaction = _logic.GetReaction(
            hasExistingSelection: true,
            TreeModifierKeys.Control, MultiSelectBehavior.CtrlDown);

        reaction.ShouldBe(TreeNodeClickReaction.ToggleSelection);
    }

    [Fact]
    public void GetReaction_RegularClickBehavior_ReturnsToggleSelection()
    {
        // MultiSelectBehavior.RegularClick always toggles, even without a modifier.
        TreeNodeClickReaction reaction = _logic.GetReaction(
            hasExistingSelection: true,
            TreeModifierKeys.None, MultiSelectBehavior.RegularClick);

        reaction.ShouldBe(TreeNodeClickReaction.ToggleSelection);
    }

    [Fact]
    public void GetReaction_ShiftModifier_ReturnsRangeSelect()
    {
        TreeNodeClickReaction reaction = _logic.GetReaction(
            hasExistingSelection: true,
            TreeModifierKeys.Shift, MultiSelectBehavior.CtrlDown);

        reaction.ShouldBe(TreeNodeClickReaction.RangeSelect);
    }

    [Fact]
    public void GetReaction_NoModifierWithExistingSelection_ReturnsSingleSelect()
    {
        TreeNodeClickReaction reaction = _logic.GetReaction(
            hasExistingSelection: true,
            TreeModifierKeys.None, MultiSelectBehavior.CtrlDown);

        reaction.ShouldBe(TreeNodeClickReaction.SingleSelect);
    }
}
