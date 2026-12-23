using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System.Reflection;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeOverriddenReferenceLineTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeOverriddenReferenceLineTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceLineAndOwnDefaultLine_KeepWinning(OutputLibrary outputLibrary)
    {
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddElements);
            LoadProjectForFindByName();

            GraphicalUiElement card = RootVisual(ConstructWithDefaults(generated, "LineCard" + suffix));
            GraphicalUiElement one = Child(card, "One");
            one.Height.ShouldBe(300);
            one.Width = 60;
            one.Height.ShouldBe(300, "the source of the line the instance overrides changed");
            Child(card, "Outside").Width = 310;
            one.Height.ShouldBe(310);

            // Its Default picks Lined, and the Default's own line wins over the line of a state it picks.
            GraphicalUiElement picked = RootVisual(ConstructWithDefaults(generated, "LinePicked" + suffix));
            picked.Width = 60;
            picked.Height.ShouldBe(60);
            Child(picked, "Other").Width = 170;
            picked.Height.ShouldBe(60);
        });
    }

    private static void AddElements(GumProjectSave project)
    {
        AddIcon(project, "Lines/LineIcon");
        SetValue(AddIcon(project, "Lines/LinePicked"), "StyleState", "Style", "Lined");

        ComponentSave card = AddComponent(project, "Lines/LineCard", "Container", ("One", "Lines/LineIcon"));
        card.Instances.Add(new InstanceSave { Name = "Outside", BaseType = "Container", ParentContainer = card });
        SetValue(card, "Outside.Width", "float", 300f);
        SetValue(card, "One.Height", "float", 300f);
        AddLine(card.DefaultState!, "One.VariableReferences", "Height = Outside.Width");
    }

    // Default: Height = Width. Lined: Height = Other.Width.
    private static ComponentSave AddIcon(GumProjectSave project, string name)
    {
        ComponentSave icon = AddComponent(project, name, "Container", ("Other", "Container"));
        SetValue(icon, "Width", "float", 44f);
        SetValue(icon, "Height", "float", 44f);
        SetValue(icon, "Other.Width", "float", 20f);
        AddLine(icon.DefaultState!, "VariableReferences", "Height = Width");
        AddCategory(icon, "Style", ("Lined", new (string, string, object)[] { ("Height", "float", 20f) }));
        AddLine(icon.Categories[0].States[0], "VariableReferences", "Height = Other.Width");
        return icon;
    }

    private static void AddLine(StateSave state, string listName, string line)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.Add(line);
        state.VariableLists.Add(list);
    }
}
