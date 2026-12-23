using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using System.Reflection;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeOverriddenReferenceLineTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeOverriddenReferenceLineTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // Lined sets Height through its own line, then the Width the default line for Height reads. The generated setter
    // assigns them one by one, so the state has to replace the default line before the first one (#9618).
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_StateAndInstanceLinesOverInheritedLines_WinAsByName(OutputLibrary outputLibrary)
    {
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddElements);
            LoadProjectForFindByName();
            ElementSave icon = Gum.Managers.ObjectFinder.Self.GetComponent("Lines/LineIcon")!;
            differences.AddRange(CompareElementWithByName(generated, outputLibrary, icon));
            differences.AddRange(CompareElementWithByName(generated, outputLibrary, icon, ("Style", "Lined")));
            differences.AddRange(CompareElementWithByName(generated, outputLibrary, icon, ("Style", "Lined"), ("Style", "Plain")));

            string typeName = outputLibrary == OutputLibrary.GumForms ? "LineCard" : "LineCardRuntime";
            GraphicalUiElement card = RootVisual(ConstructWithDefaults(generated, typeName));
            GraphicalUiElement one = Child(card, "One");
            one.Height.ShouldBe(300);
            one.Width = 60;
            one.Height.ShouldBe(300, "the source of the line the instance overrides changed");
            Child(card, "Outside").Width = 310;
            one.Height.ShouldBe(310);
        });

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    private static void AddElements(GumProjectSave project)
    {
        ComponentSave icon = AddComponent(project, "Lines/LineIcon", "Container", ("Other", "Container"));
        SetValue(icon, "Width", "float", 44f);
        SetValue(icon, "Height", "float", 44f);
        SetValue(icon, "Other.Width", "float", 20f);
        AddLine(icon.DefaultState!, "VariableReferences", "Height = Width");
        AddCategory(icon, "Style",
            ("Lined", new (string, string, object)[] { ("Height", "float", 20f), ("Width", "float", 50f) }),
            ("Plain", new (string, string, object)[] { ("Height", "float", 30f), ("Width", "float", 70f) }));
        AddLine(icon.Categories[0].States[0], "VariableReferences", "Height = Other.Width");

        ComponentSave card = AddComponent(project, "Lines/LineCard", "Container", ("One", "Lines/LineIcon"));
        card.Instances.Add(new InstanceSave { Name = "Outside", BaseType = "Container", ParentContainer = card });
        SetValue(card, "Outside.Width", "float", 300f);
        SetValue(card, "One.Height", "float", 300f);
        AddLine(card.DefaultState!, "One.VariableReferences", "Height = Outside.Width");
    }

    private static void AddLine(StateSave state, string listName, string line)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.Add(line);
        state.VariableLists.Add(list);
    }
}
