using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>GUM0054: a behavior some component has names a default component the project does not have (#9469).</summary>
public class MissingDefaultImplementationErrorTests : BaseTestClass
{
    private void AddToggle(string? defaultImplementation, bool isBehaviorUsed)
    {
        Project.Behaviors.Add(new BehaviorSave { Name = "ToggleBehavior", DefaultImplementation = defaultImplementation });
        ComponentSave component = new ComponentSave { Name = "Controls/MyToggle", BaseType = "Container" };
        if (isBehaviorUsed)
        {
            component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ToggleBehavior" });
        }
        Project.Components.Add(component);
    }

    private static HeadlessErrorChecker CreateChecker() => new HeadlessErrorChecker(new DefaultTypeResolver());

    [Fact]
    public void AMissingDefaultComponent_IsAWarning_InTheCheckAndInTheErrorsTabsProjectRows()
    {
        AddToggle("Controls/TreeViewToggle", isBehaviorUsed: true);
        // Only a component can be a behavior's default.
        Project.Screens.Add(new ScreenSave { Name = "Controls/TreeViewToggle" });

        foreach (IReadOnlyList<ErrorResult> errors in new[] { CreateChecker().GetAllErrors(Project), CreateChecker().GetProjectErrors(Project) })
        {
            ErrorResult error = errors.Single(item => item.Code == "GUM0054");
            error.Severity.ShouldBe(ErrorSeverity.Warning);
            error.ElementName.ShouldBe("ToggleBehavior");
            error.Message.ShouldBe("The default implementation of \"ToggleBehavior\" names the component \"Controls/TreeViewToggle\", which the project does not have.");
            error.Details.ShouldBeOfType<MissingDefaultImplementationDetails>().ComponentName.ShouldBe("Controls/TreeViewToggle");
        }
    }

    [Theory]
    [InlineData("Controls/MyToggle", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Controls/TreeViewToggle", false)]
    public void AnExistingOrEmptyDefault_OrABehaviorNoComponentHas_IsQuiet(string? defaultImplementation, bool isBehaviorUsed)
    {
        AddToggle(defaultImplementation, isBehaviorUsed);

        CreateChecker().GetAllErrors(Project).ShouldNotContain(item => item.Code == "GUM0054");
    }

    [Theory]
    [InlineData("Controls/MyToggle", "Controls/Gone", true)]
    [InlineData("Controls/Gone", "Controls/MyToggle", false)]
    public void TheProjectsOverride_IsTheValueThatCounts(string inBehavior, string inProject, bool isReported)
    {
        string folder = Path.Combine(Path.GetTempPath(), "GumDefaultOverride_" + Guid.NewGuid().ToString("N"));
        try
        {
            string projectPath = Path.Combine(folder, "Game.gumx");
            new ProjectCreator().Create(projectPath);
            GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
            Directory.CreateDirectory(Path.Combine(folder, "Behaviors"));
            new BehaviorSave { Name = "ToggleBehavior", DefaultImplementation = inBehavior }
                .Save(Path.Combine(folder, "Behaviors", "ToggleBehavior.behx"));
            project.BehaviorReferences.Add(new BehaviorReference { Name = "ToggleBehavior", DefaultImplementationOverride = inProject });
            ComponentSave component = new ComponentSave { Name = "Controls/MyToggle", BaseType = "Container" };
            component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ToggleBehavior" });
            project.Components.Add(component);
            project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });
            project.Save(projectPath, saveElements: true);

            GumProjectSave reloaded = new ProjectLoader().Load(projectPath).Project!;

            CreateChecker().GetAllErrors(reloaded).Any(item => item.Code == "GUM0054").ShouldBe(isReported);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
