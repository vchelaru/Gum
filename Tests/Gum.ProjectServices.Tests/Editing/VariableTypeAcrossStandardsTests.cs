using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>A type change drops a value whose variable has another type in the new type, so shared variables must agree.</summary>
public class VariableTypeAcrossStandardsTests : BaseTestClass
{
    [Fact]
    public void AVariableTwoStandardElementsShare_CountsAsTheSameVariable()
    {
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(Project);
        VariableDefinedByTypeLogic logic = new VariableDefinedByTypeLogic();
        List<string> different = new List<string>();
        foreach (StandardElementSave from in Project.StandardElements)
        {
            foreach (VariableSave variable in from.GetDefaultStateOrThrow().Variables)
            {
                different.AddRange(Project.StandardElements
                    .Where(to => logic.GetIfVariableIsDefinedByType(variable.Name, to)
                        && !logic.GetIfVariableIsDefinedByType(variable.Name, variable.Type, to))
                    .Select(to => $"{from.Name}.{variable.Name} ({variable.Type}) in {to.Name}"));
            }
        }

        different.ShouldBeEmpty();
        logic.GetIfVariableIsDefinedByType("Width", "string", Project.StandardElements.First(item => item.Name == "Sprite")).ShouldBeFalse();
    }
}
