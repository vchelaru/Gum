using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8692
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceExposeChildrenEvents_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/EventCard", "Container", ("Panel", "Container"));
            SetValue(card, "Panel.ExposeChildrenEvents", "bool", false);
        }, element => element.Name == "Gaps/EventCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8693
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RootHasEventsSetByTheComponent_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/QuietCard", "Container", ("Panel", "Container"));
            SetValue(card, "HasEvents", "bool", false);
        }, element => element.Name == "Gaps/QuietCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // Every event flag set away from its default on a root and on an instance, in the default state and in a
    // category state that flips it back.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EventFlagsOnRootsAndInstances_MatchByName(OutputLibrary outputLibrary)
    {
        (string Name, bool NonDefault)[] flags =
        {
            ("HasEvents", false),
            ("ExposeChildrenEvents", false),
            ("RaiseChildrenEventsOutsideOfBounds", true),
        };
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            foreach ((string name, bool nonDefault) in flags)
            {
                foreach (string target in new[] { "", "Panel." })
                {
                    string componentName = "Flags/" + name + (target == "" ? "OnRoot" : "OnInstance");
                    ComponentSave component = AddComponent(project, componentName, "Container", ("Panel", "Container"));
                    SetValue(component, target + name, "bool", nonDefault);
                    StateSaveCategory category = new StateSaveCategory { Name = "Flip" };
                    StateSave back = new StateSave { Name = "Back", ParentContainer = component };
                    back.Variables.Add(new VariableSave { Name = target + name, Type = "bool", Value = !nonDefault, SetsValue = true });
                    category.States.Add(back);
                    component.Categories.Add(category);
                }
            }
            // Sprite is not an InteractiveGue, so its flags must not become a typed assignment that cannot compile.
            ComponentSave sprites = AddComponent(project, "Flags/OnSprite", "Container", ("Icon", "Sprite"));
            foreach ((string name, bool nonDefault) in flags)
            {
                SetValue(sprites, "Icon." + name, "bool", nonDefault);
            }
        }, element => element.Name.StartsWith("Flags/"));

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // A component derived from the Label template has a Text root, whose Text-only members (color channels, font)
    // exist on TextRuntime and not on the InteractiveGue that Visual is typed as.
    [Fact]
    public void FullyInCode_LabelDerivedRootTextMembers_CompileAndMatchByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave label = AddComponent(project, "Gaps/TintedLabel", "Controls/Label", ("Extra", "Container"));
            SetValue(label, "Red", "int", 40);
            SetValue(label, "FontSize", "int", 30);
            StateSaveCategory category = new StateSaveCategory { Name = "Tint" };
            StateSave reddish = new StateSave { Name = "Reddish", ParentContainer = label };
            reddish.Variables.Add(new VariableSave { Name = "Red", Type = "int", Value = 10, SetsValue = true });
            reddish.Variables.Add(new VariableSave { Name = "FontSize", Type = "int", Value = 20, SetsValue = true });
            category.States.Add(reddish);
            label.Categories.Add(category);
        }, element => element.Name == "Gaps/TintedLabel");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
