using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// <see cref="GrabbedState.RemoveVariablesAddedWithoutChange"/> takes out what a canvas gesture added to
/// the selected state, and through category propagation to the category's other states, without
/// changing a value, and keeps every real change and everything that was there at the push.
/// </summary>
public class GrabbedStateRemoveVariablesAddedWithoutChangeTests : BaseTestClass
{
    [Fact]
    public void RemovesUnchangedAndNullAdditions_AndTheirPropagatedCopies_KeepsRealChangesAndPushTimeVariables()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = button };
        button.States.Add(defaultState);
        InstanceSave box = new InstanceSave { Name = "Box", BaseType = "Rectangle", ParentContainer = button };
        button.Instances.Add(box);
        project.Components.Add(button);
        defaultState.SetValue("Box.X", 40f, box, "float");
        defaultState.SetValue("Box.Width", 60f, box, "float");

        StateSaveCategory category = new StateSaveCategory { Name = "Position" };
        StateSave up = new StateSave { Name = "Up", ParentContainer = button };
        StateSave down = new StateSave { Name = "Down", ParentContainer = button };
        category.States.Add(up);
        category.States.Add(down);
        button.Categories.Add(category);
        up.SetValue("Box.Y", 40f, box, "float");
        down.SetValue("Box.Y", 80f, box, "float");
        down.SetValue("Box.Height", 10f, box, "float");

        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(x => x.SelectedStateSave).Returns(up);
        selectedState.Setup(x => x.SelectedStateCategorySave).Returns(category);
        selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        GrabbedState sut = new GrabbedState(selectedState.Object, Mock.Of<IWireframeObjectManager>(),
            Mock.Of<IGumCursorState>(), new CanvasDisplayScale());
        sut.HandlePush();

        float standardHeight = (float)defaultState.GetValueRecursive("Box.Height")!;
        List<Vector2> defaultPoints = new List<Vector2> { new Vector2(0, 0), new Vector2(10, 0), new Vector2(0, 10) };
        defaultState.VariableLists.Add(new VariableListSave<Vector2> { Name = "Box.Points", Type = "Vector2", Value = defaultPoints.ToList() });
        List<Vector2> movedPoints = defaultPoints.Select(point => point + new Vector2(5, 0)).ToList();

        // What the gesture wrote: X back at Default's value, Rotation set back to "not set", Height at
        // the standard's value, the points as Default has them, Width really changed, and Y
        // (there at the push) unchanged.
        up.SetValue("Box.X", 40f, box, "float");
        up.Variables.Add(new VariableSave { Name = "Box.Rotation", Type = "float", SetsValue = true, Value = null });
        up.SetValue("Box.Height", standardHeight, box, "float");
        up.VariableLists.Add(new VariableListSave<Vector2> { Name = "Box.Points", Type = "Vector2", Value = defaultPoints.ToList() });
        up.SetValue("Box.Width", 90f, box, "float");
        // Propagation copied each into Down, which already set Height.
        down.SetValue("Box.X", 40f, box, "float");
        down.SetValue("Box.Rotation", 0f, box, "float");
        down.VariableLists.Add(new VariableListSave<Vector2> { Name = "Box.Points", Type = "Vector2", Value = movedPoints });
        down.SetValue("Box.Width", 60f, box, "float");

        bool removed = sut.RemoveVariablesAddedWithoutChange(up, category);

        removed.ShouldBeTrue();
        up.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Width", "Box.Y" }, ignoreOrder: true);
        up.VariableLists.ShouldBeEmpty();
        down.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Height", "Box.Width", "Box.Y" }, ignoreOrder: true);
        down.GetValue("Box.Height").ShouldBe(10f);
        down.VariableLists.ShouldBeEmpty();

        sut.RemoveVariablesAddedWithoutChange(up, category).ShouldBeFalse("nothing is left to remove");
    }
}
