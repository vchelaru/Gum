using Gum.DataTypes;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Whether a game shows a value that the states of a Forms control's category set too. The Gum tool refuses only the ones that
/// don't show (<c>ValueUnderCategoryStateLockTests</c> in Gum.Presentation.Tests, #10004).
/// </summary>
public class ValueUnderCategoryStateInGameTests : FileThemeInputTestBase
{
    [Theory]
    [MemberData(nameof(ValueUnderCategoryStateCase.Indexes), MemberType = typeof(ValueUnderCategoryStateCase))]
    public void Width_ShowsWhereExpected(int caseIndex)
    {
        ValueUnderCategoryStateCase stateCase = ValueUnderCategoryStateCase.All[caseIndex];
        LoadTheme("");
        List<string> places = new List<string>();
        for (int i = 0; i < 5; i++)
        {
            // Each edit is on a project of its own, so one value can't stand in for another.
            GumProjectSave project = LoadProject();
            (string place, ElementSave element, InstanceSave? instance, string row, ScreenSave screen, bool shows) = stateCase.AddTo(project)[i];
            ValueUnderCategoryStateCase.SetOwn(element, instance, row);

            float width = ValueUnderCategoryStateCase.GetControl(screen.ToGraphicalUiElement()).Width;

            if (width != (shows ? ValueUnderCategoryStateCase.Own : ValueUnderCategoryStateCase.InStates))
            {
                places.Add($"{place}: {width}");
            }
        }
        string.Join(", ", places).ShouldBe("", stateCase.ToString());
    }

    [Theory]
    [InlineData(true, ValueUnderCategoryStateCase.Own)]
    [InlineData(false, ValueUnderCategoryStateCase.InStates)]
    public void Width_WithTheOrientationSetThroughAnExposedVariable_ShowsWhenSetLast(bool isWidthLast, float expected)
    {
        LoadTheme("");
        ScreenSave screen = ValueUnderCategoryStateCase.AddExposedOrientationTo(LoadProject(), isWidthLast);

        ValueUnderCategoryStateCase.GetControl(screen.ToGraphicalUiElement()).Width.ShouldBe(expected);
    }

    private static GumProjectSave LoadProject()
    {
        GumProjectSave project = GumProjectSave.Load(Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates",
            "FormsTemplate", "GumProject.gumx"), out _)!;
        project.Initialize();
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;
        return project;
    }
}
