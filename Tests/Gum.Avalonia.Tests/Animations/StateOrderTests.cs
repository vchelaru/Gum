using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The keyframe State box lists the element's states in their category order, so an edit in the
/// States tab that changes the order or a state's category must refresh it (issue #9318).
/// </summary>
public class StateOrderTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void DraggingAState_ReordersTheKeyframesStateBox()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released", "Hover");
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel keyframe = editor.AddStateKeyframe($"{Category}/Pressed");
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        states.Drag(states.ItemFor(Category, "Hover"), states.ItemFor(Category, "Pressed"), 0.2);
        editor.Layout();

        CategoryStates(keyframe).ShouldBe(new[] { "Hover", "Pressed", "Released" });
    }

    [AvaloniaFact]
    public void SortingACategory_ReordersTheKeyframesStateBox()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Zed", "Alpha");
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel keyframe = editor.AddStateKeyframe($"{Category}/Zed");
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        states.RightClick(states.ItemFor(Category));
        states.PickMenu("Sort Alphabetically");
        editor.Layout();

        CategoryStates(keyframe).ShouldBe(new[] { "Alpha", "Zed" });
    }

    [AvaloniaFact]
    public void MovingAStateToAnotherCategory_OffersItUnderTheNewCategory()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        size.States.Add(new StateSave { Name = "Big", ParentContainer = button });
        button.Categories.Add(size);
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel keyframe = editor.AddStateKeyframe($"{Category}/Pressed");
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        states.RightClick(states.ItemFor(Category, "Released"));
        states.PickMenu("Move to category", "Size");
        editor.Layout();

        keyframe.AvailableStates.ShouldNotBeNull().ShouldContain("Size/Released");
        keyframe.AvailableStates.ShouldNotContain($"{Category}/Released");
    }

    private static List<string> CategoryStates(AnimatedKeyframeViewModel keyframe) =>
        keyframe.AvailableStates.ShouldNotBeNull()
            .Where(name => name.StartsWith(Category + "/", StringComparison.Ordinal))
            .Select(name => name.Substring(Category.Length + 1))
            .ToList();
}
