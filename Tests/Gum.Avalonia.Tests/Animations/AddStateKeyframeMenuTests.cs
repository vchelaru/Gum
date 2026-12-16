using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.StateAnimation.SaveClasses;
using Gum.ViewModels;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The keyframe + menu's State item is a cascading submenu: the element's uncategorized states
/// (Default) first, then one submenu per category listing its states, in the element's order.
/// Picking a state adds the keyframe; no dialog opens.
/// </summary>
public class AddStateKeyframeMenuTests
{
    private static string[] Headers(IEnumerable<object?> items) =>
        items.OfType<MenuItem>().Select(item => (string)item.Header!).ToArray();

    [AvaloniaFact]
    public void StateSubmenu_ListsDefault_ThenEachCategoryWithItsStates_AndPickingOneAddsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "Size", "Small", "Large");
        StateSaveCategory color = new StateSaveCategory { Name = "Color" };
        color.States.Add(new StateSave { Name = "Red", ParentContainer = button });
        button.Categories.Add(color);
        editor.Select(button);
        editor.AddAnimation("Grow");

        MenuItem state = editor.OpenAddKeyframeMenuItem("State");
        Headers(state.Items).ShouldBe(new[] { "Default", "Size", "Color" });
        Headers(((MenuItem)state.Items[1]!).Items).ShouldBe(new[] { "Small", "Large" });
        Headers(((MenuItem)state.Items[2]!).Items).ShouldBe(new[] { "Red" });
        ((MenuFlyout)editor.AddKeyframeButton.Flyout!).Hide();

        AnimatedKeyframeViewModel large = editor.AddStateKeyframe("Size/Large");
        AnimatedKeyframeViewModel defaultKeyframe = editor.AddStateKeyframe("Default");

        large.StateName.ShouldBe("Size/Large");
        defaultKeyframe.StateName.ShouldBe("Default");
        editor.ViewModel.SelectedAnimation!.SelectedKeyframe.ShouldBe(defaultKeyframe);
        AnimationSave saved = editor.ReadSavedAnimations(button)!.Animations.Single();
        saved.States.Select(keyframe => keyframe.StateName).ShouldBe(new[] { "Size/Large", "Default" });
    }

    [AvaloniaFact]
    public void StateSubmenu_OfAnElementWithNoCategories_ListsOnlyDefault()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave panel = editor.AddComponent("Panel", "Size");
        panel.Categories.Clear();
        editor.Select(panel);
        editor.AddAnimation("Idle");

        MenuItem state = editor.OpenAddKeyframeMenuItem("State");

        Headers(state.Items).ShouldBe(new[] { "Default" });
    }

    [AvaloniaFact]
    public void KeyframeListRightClick_AddKeyframeState_IsTheSameSubmenu()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "Size", "Small", "Large");
        editor.Select(button);
        editor.AddAnimation("Grow");

        ContextMenuItemViewModel state = editor.ViewModel.AnimationStateRightClickItems
            .Single(item => item.Text == "Add Keyframe").Children.Single(item => item.Text == "State");

        state.Children.Select(item => item.Text).ShouldBe(new[] { "Default", "Size" });
        state.Children[1].Children.Select(item => item.Text).ShouldBe(new[] { "Small", "Large" });
        state.Children[1].Children[1].Action!();
        editor.Layout();
        editor.ViewModel.SelectedAnimation!.SelectedKeyframe!.StateName.ShouldBe("Size/Large");
    }
}
