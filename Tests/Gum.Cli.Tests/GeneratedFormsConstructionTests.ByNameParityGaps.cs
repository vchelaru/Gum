using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8697
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceParentedTwoLevelsIntoANestedComponent_IsParentedLikeByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave inner = AddComponent(project, "Gaps/DeepInner", "Container", ("Slot", "Container"));
            ComponentSave middle = AddComponent(project, "Gaps/DeepMiddle", "Container", ("Inner", "Gaps/DeepInner"));
            ComponentSave outer = AddComponent(project, "Gaps/DeepOuter", "Container", ("Middle", "Gaps/DeepMiddle"));
            outer.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Container", ParentContainer = outer });
            SetValue(outer, "Item.Parent", "string", "Middle.Inner.Slot");
        }, element => element.Name == "Gaps/DeepOuter");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

}
