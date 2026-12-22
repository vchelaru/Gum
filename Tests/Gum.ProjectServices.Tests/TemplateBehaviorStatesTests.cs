using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Every template component has each category and state of the behaviors it implements, as it would after
/// adding the behavior in the tool, so add-forms --overwrite-behaviors has nothing to add to a fresh copy.
/// </summary>
public class TemplateBehaviorStatesTests
{
    public static IEnumerable<object[]> TemplateProjects => TemplateDerivedVariablesHiddenTests.TemplateProjects;

    [Theory]
    [MemberData(nameof(TemplateProjects))]
    public void Components_ShouldHaveEveryStateOfTheirBehaviors(string templateRelativePath)
    {
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(TemplateDerivedVariablesHiddenTests.FindTemplatesDirectory(),
            templateRelativePath, "GumProject.gumx");
        ProjectLoadResult result = new ProjectLoader().Load(projectPath);
        result.Success.ShouldBeTrue(result.ErrorMessage);
        GumProjectSave project = result.Project!;

        List<string> missing = new List<string>();
        foreach (ComponentSave component in project.Components)
        {
            foreach (ElementBehaviorReference reference in component.Behaviors)
            {
                BehaviorSave? behavior = project.Behaviors.FirstOrDefault(item => item.Name == reference.BehaviorName);
                if (behavior == null)
                {
                    continue;
                }
                foreach (StateSaveCategory behaviorCategory in behavior.Categories)
                {
                    StateSaveCategory? category = component.Categories.FirstOrDefault(item => item.Name == behaviorCategory.Name);
                    missing.AddRange(behaviorCategory.States
                        .Where(state => category == null || category.States.All(item => item.Name != state.Name))
                        .Select(state => $"{component.Name}: {behaviorCategory.Name}.{state.Name} (from {behavior.Name})"));
                }
            }
        }

        missing.ShouldBeEmpty();
    }
}
