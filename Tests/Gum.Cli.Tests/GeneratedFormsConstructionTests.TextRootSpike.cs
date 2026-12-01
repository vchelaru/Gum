using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8718 spike: what visual does FullyInCode build for a Text-rooted Button?
public partial class GeneratedFormsConstructionTests
{
    private static void AddTextButton(GumProjectSave project)
    {
        ComponentSave component = AddComponent(project, "Spike/TextButton", "Text", ("Extra", "Container"));
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        SetValue(component, "FontSize", "int", 30);
        SetValue(component, "IsBold", "bool", true);
    }

    [Fact]
    public void Spike8718_FullyInCode_TextRootButton_VisualType()
    {
        Assembly generated = GenerateAndCompile(editProject: AddTextButton);
        object control = Construct(generated, "TextButton");
        object visual = control.GetType().GetProperty("Visual")!.GetValue(control)!;
        System.Type? type = visual.GetType();
        bool isText = false;
        string chain = "";
        while (type != null) { chain += type.Name + " > "; isText |= type.Name == "TextRuntime"; type = type.BaseType; }
        isText.ShouldBeTrue(chain);
    }

    [Fact]
    public void Spike8718_FullyInCode_TextRootButton_MatchesByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, AddTextButton,
            element => element.Name == "Spike/TextButton");
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
