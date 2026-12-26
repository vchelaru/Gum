using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.SkiaGum;

/// <summary>
/// A stored category state that its Forms control replaces.
/// </summary>
/// <param name="Stored">The state the project stores.</param>
/// <param name="ShownState">The state the control ends up in.</param>
public sealed record ReplacedState(StoredState Stored, string ShownState);

/// <summary>
/// Finds the stored category states a Forms control replaces with its own when it loads. It builds the elements with their
/// real controls, as a game does, and reads the state each control ends up in.
/// </summary>
public static class FormsStateCheck
{
    /// <summary>
    /// The states in <paramref name="storedStates"/> that do not last in the saved project at <paramref name="projectPath"/>.
    /// </summary>
    public static IReadOnlyList<ReplacedState> FindReplaced(string projectPath, IReadOnlyList<StoredState> storedStates)
    {
        List<ReplacedState> replaced = new List<ReplacedState>();
        if (storedStates.Count == 0)
        {
            return replaced;
        }

        // As in SkiaGumScreenshotService: a missing image is not what is checked here.
        MissingFileBehavior? previousMissingFileBehavior = GraphicalUiElement.AssignedMissingFileBehavior;
        GumService gumService = GumService.Default;
        try
        {
            using SKBitmap bitmap = new SKBitmap(1, 1);
            using SKCanvas canvas = new SKCanvas(bitmap);
            gumService.Initialize(canvas, projectPath);
            GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;

            // One build for all the values of a state.
            foreach (IGrouping<(ElementSave Element, StateSave State), StoredState> group in storedStates.GroupBy(item => (item.Element, item.State)))
            {
                ElementSave element = ObjectFinder.Self.GetElementSave(group.Key.Element.Name)!;
                GraphicalUiElement root = element.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
                if (group.Key.State != group.Key.Element.DefaultState)
                {
                    root.ApplyState(FindState(element, group.Key.Element, group.Key.State));
                }
                foreach (StoredState stored in group)
                {
                    GraphicalUiElement? visual = root;
                    foreach (string name in stored.InstancePath)
                    {
                        visual = visual?.ContainedElements.FirstOrDefault(item => item.Name == name);
                    }
                    if (visual is InteractiveGue { FormsControlAsObject: not null }
                        && visual.GetAppliedState(stored.CategoryName) is { } shown && shown != stored.Value)
                    {
                        replaced.Add(new ReplacedState(stored, shown));
                    }
                }
            }
        }
        finally
        {
            gumService.Uninitialize();
            GraphicalUiElement.AssignedMissingFileBehavior = previousMissingFileBehavior;
        }
        return replaced;
    }

    // The runtime loads the project again, so the edited state's counterpart is found by name.
    private static StateSave FindState(ElementSave element, ElementSave editedElement, StateSave editedState)
    {
        StateSaveCategory? category = editedElement.Categories.FirstOrDefault(item => item.States.Contains(editedState));
        IEnumerable<StateSave> states = category == null ? element.States : element.Categories.First(item => item.Name == category.Name).States;
        return states.First(item => item.Name == editedState.Name);
    }
}
