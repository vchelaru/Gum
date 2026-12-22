using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9457: no shipped template stores a position unit of the other axis, such as <c>PixelsFromCenterX</c> for
/// <c>YUnits</c>.
/// </summary>
public class TemplateUnitAxisTests : BaseTestClass
{
    public static IEnumerable<object[]> TemplateDirectories() => CategoryStateConsistencyTemplateTests.TemplateDirectories();

    [Theory]
    [MemberData(nameof(TemplateDirectories))]
    public void PositionUnits_ShouldMeasureTheirVariablesAxis(string templateDir)
    {
        StandardElementsManager.Self.Initialize();
        GumProjectSave project = new ProjectLoader().Load(Path.Combine(CategoryStateConsistencyTemplateTests.FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", templateDir, "GumProject.gumx")).Project!;
        // The axis comes from the standard's root variable, which is found through the current project.
        ObjectFinder.Self.GumProjectSave = project;
        List<(ElementSave Element, VariableSave Variable)> units = project.AllElements
            .SelectMany(element => element.AllStates.SelectMany(state => state.Variables)
                .Where(variable => variable.Value is PositionUnitType)
                .Select(variable => (element, variable)))
            .ToList();

        units.ShouldNotBeEmpty();
        UnitAxis.IsOtherAxis(project.StandardElements.Single(item => item.Name == "Container"), "YUnits", PositionUnitType.PixelsFromLeft)
            .ShouldBeTrue("the check below would find nothing if the axis were unknown");
        units.Where(item => UnitAxis.IsOtherAxis(item.Element, item.Variable.Name, (PositionUnitType)item.Variable.Value!))
            .Select(item => $"{item.Element.Name} {item.Variable.Name} = {item.Variable.Value}")
            .ShouldBeEmpty();
    }
}
