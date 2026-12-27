using Gum.DataTypes;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Tests.Shared;
using MonoGameGum.Tests;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// A value under a Forms control's category state is refused only where a game doesn't show it (#10004). A game runs the same
/// cases in <c>ValueUnderCategoryStateInGameTests</c>.
/// </summary>
public class ValueUnderCategoryStateLockTests : BaseTestClass
{
    [Theory]
    [MemberData(nameof(ValueUnderCategoryStateCase.Indexes), MemberType = typeof(ValueUnderCategoryStateCase))]
    public void Width_IsLocked_OnlyWhereAGameDoesNotShowIt(int caseIndex)
    {
        ValueUnderCategoryStateCase stateCase = ValueUnderCategoryStateCase.All[caseIndex];
        GumExpressionService.Initialize();
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), "FormsTemplate", "GumProject.gumx"));
        GumProjectSave project = result.Project.ShouldNotBeNull(result.ErrorMessage);
        ObjectFinder.Self.GumProjectSave = project;

        List<string> wrong = new List<string>();
        foreach ((string place, ElementSave element, InstanceSave? instance, string row, _, bool shows) in stateCase.AddTo(project))
        {
            if (new VariableLocks(element, instance, element.DefaultState!).IsLocked(row) != (!shows && !stateCase.IsPickUnknown))
            {
                wrong.Add(place);
            }
        }

        string.Join(", ", wrong).ShouldBe("", stateCase.ToString());
    }
}
