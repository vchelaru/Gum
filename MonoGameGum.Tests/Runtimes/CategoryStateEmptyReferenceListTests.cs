using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// #7662: what an empty <c>Background.VariableReferences</c> list in one category state does to a value
/// another state of the category set through a reference. A state's reference rows only fill that
/// state's own scalars; switching states restores a value only through the scalar the state sets.
/// </summary>
public class CategoryStateEmptyReferenceListTests : BaseTestClass
{
    private const int RestingRed = 10;
    private const int SwatchRed = 200;

    public CategoryStateEmptyReferenceListTests()
    {
        StandardElementsManager.Self.Initialize();
        StandardRuntimeRegistrations.Register();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void ApplyState_EmptyListWithoutScalar_KeepsTheValueTheOtherStatesReferenceWrote()
    {
        GraphicalUiElement item = Build(enabledSetsRed: false);

        item.ApplyState("ItemCategory", "Highlighted");
        Red(item).ShouldBe(SwatchRed);
        item.ApplyState("ItemCategory", "Enabled");

        Red(item).ShouldBe(SwatchRed);
    }

    [Fact]
    public void ApplyState_EmptyListWithScalar_RestoresTheStatesOwnValue()
    {
        GraphicalUiElement item = Build(enabledSetsRed: true);

        item.ApplyState("ItemCategory", "Highlighted");
        Red(item).ShouldBe(SwatchRed);
        item.ApplyState("ItemCategory", "Enabled");

        Red(item).ShouldBe(RestingRed);
    }

    // Only the default state's rows are live (VariableReferenceGraph.GetFor), so a category state's row
    // never follows its source at runtime, whether the next state has an empty list or none.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SourceChange_AfterHighlightedThenEnabled_DoesNotReachBackground(bool enabledHasEmptyList)
    {
        GraphicalUiElement item = BuildWithLiveSource(enabledHasEmptyList);

        item.ApplyState("ItemCategory", "Highlighted");
        item.ApplyState("ItemCategory", "Enabled");
        Rectangle(item, "Source").Red = 77;

        Red(item).ShouldBe(RestingRed);
    }

    [Fact]
    public void SourceChange_WhileHighlightedApplied_DoesNotReachBackground()
    {
        GraphicalUiElement item = BuildWithLiveSource(enabledHasEmptyList: true);

        item.ApplyState("ItemCategory", "Highlighted");
        Red(item).ShouldBe(SwatchRed);
        Rectangle(item, "Source").Red = 77;

        Red(item).ShouldBe(SwatchRed);
    }

    // Control: the same row on the default state does follow the source.
    [Fact]
    public void SourceChange_RowOnDefaultState_ReachesBackground()
    {
        GraphicalUiElement item = BuildWithLiveSource(enabledHasEmptyList: true, rowOnDefault: true);

        Rectangle(item, "Source").Red = 77;

        Red(item).ShouldBe(77);
    }

    private static int Red(GraphicalUiElement item) =>
        Rectangle(item, "Background").Red;

#pragma warning disable CS0618 // ColoredRectangle is what StandardRuntimeRegistrations registers for a headless build
    private static ColoredRectangleRuntime Rectangle(GraphicalUiElement item, string name) =>
        (ColoredRectangleRuntime)item.GetGraphicalUiElementByName(name)!;
#pragma warning restore CS0618

    // Item holds Source (Red = SwatchRed) and Background; Highlighted reads Source.Red into Background.Red.
    private static GraphicalUiElement BuildWithLiveSource(bool enabledHasEmptyList, bool rowOnDefault = false)
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string standard in new[] { "Container", "ColoredRectangle" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!);
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
        }

        ComponentSave item = new ComponentSave { Name = "Item", BaseType = "Container" };
        StateSave itemDefault = new StateSave { Name = "Default", ParentContainer = item };
        item.States.Add(itemDefault);
        item.Instances.Add(new InstanceSave { Name = "Source", BaseType = "ColoredRectangle", ParentContainer = item });
        item.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle", ParentContainer = item });
        itemDefault.Variables.Add(new VariableSave { Name = "Source.Red", Type = "int", Value = SwatchRed, SetsValue = true });
        itemDefault.Variables.Add(new VariableSave { Name = "Background.Red", Type = "int", Value = RestingRed, SetsValue = true });
        if (rowOnDefault)
        {
            itemDefault.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Background.VariableReferences",
                Type = "string",
                Value = new List<string> { "Red = Source.Red" }
            });
        }

        StateSaveCategory category = new StateSaveCategory { Name = "ItemCategory" };
        StateSave enabled = new StateSave { Name = "Enabled", ParentContainer = item };
        if (enabledHasEmptyList)
        {
            enabled.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Background.VariableReferences",
                Type = "string",
                Value = new List<string>()
            });
        }
        enabled.Variables.Add(new VariableSave { Name = "Background.Red", Type = "int", Value = RestingRed, SetsValue = true });
        StateSave highlighted = new StateSave { Name = "Highlighted", ParentContainer = item };
        highlighted.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Background.VariableReferences",
            Type = "string",
            Value = new List<string> { "Red = Source.Red" }
        });
        category.States.Add(enabled);
        category.States.Add(highlighted);
        item.Categories.Add(category);
        project.Components.Add(item);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Item1", BaseType = "Item", ParentContainer = screen });
        project.Screens.Add(screen);

        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        project.ApplyAllVariableReferences();
        highlighted.GetValue("Background.Red").ShouldBe(SwatchRed);

        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        return screenVisual.GetGraphicalUiElementByName("Item1")!;
    }

    private static GraphicalUiElement Build(bool enabledSetsRed)
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string standard in new[] { "Container", "ColoredRectangle" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!);
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
        }

        ComponentSave styles = new ComponentSave { Name = "Styles", BaseType = "Container" };
        StateSave stylesDefault = new StateSave { Name = "Default", ParentContainer = styles };
        styles.States.Add(stylesDefault);
        styles.Instances.Add(new InstanceSave { Name = "Swatch", BaseType = "ColoredRectangle", ParentContainer = styles });
        stylesDefault.Variables.Add(new VariableSave { Name = "Swatch.Red", Type = "int", Value = SwatchRed, SetsValue = true });
        project.Components.Add(styles);

        ComponentSave item = new ComponentSave { Name = "Item", BaseType = "Container" };
        StateSave itemDefault = new StateSave { Name = "Default", ParentContainer = item };
        item.States.Add(itemDefault);
        item.Instances.Add(new InstanceSave { Name = "Background", BaseType = "ColoredRectangle", ParentContainer = item });
        itemDefault.Variables.Add(new VariableSave { Name = "Background.Red", Type = "int", Value = RestingRed, SetsValue = true });

        StateSaveCategory category = new StateSaveCategory { Name = "ItemCategory" };
        StateSave enabled = new StateSave { Name = "Enabled", ParentContainer = item };
        enabled.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Background.VariableReferences",
            Type = "string",
            Value = new List<string>()
        });
        if (enabledSetsRed)
        {
            enabled.Variables.Add(new VariableSave { Name = "Background.Red", Type = "int", Value = RestingRed, SetsValue = true });
        }
        StateSave highlighted = new StateSave { Name = "Highlighted", ParentContainer = item };
        highlighted.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Background.VariableReferences",
            Type = "string",
            Value = new List<string> { "Red = Components/Styles.Swatch.Red" }
        });
        category.States.Add(enabled);
        category.States.Add(highlighted);
        item.Categories.Add(category);
        project.Components.Add(item);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Item1", BaseType = "Item", ParentContainer = screen });
        project.Screens.Add(screen);

        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        // What GumService does before the first build: fills Highlighted's scalar from its reference row.
        project.ApplyAllVariableReferences();

        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        return screenVisual.GetGraphicalUiElementByName("Item1")!;
    }
}
