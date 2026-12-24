using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>A check that throws is one GUM0056 row, and every other check still gives its rows (#9872).</summary>
public class HeadlessErrorCheckerFailedCheckTests : BaseTestClass
{
    private readonly List<(string Description, Exception Exception)> _logged = new List<(string Description, Exception Exception)>();

    [Fact]
    public void GetErrorsFor_ReportsABuiltInCheckThatThrows_AndTheOtherChecksRows()
    {
        ComponentSave component = AddComponentWithMissingType("Button");
        BreakBehaviorCheck(component);

        IReadOnlyList<ErrorResult> errors = CreateChecker().GetErrorsFor(component, Project);

        ErrorResult failed = errors.Where(error => error.Code == "GUM0056").ShouldHaveSingleItem();
        failed.ElementName.ShouldBe("Button");
        failed.Severity.ShouldBe(ErrorSeverity.Error);
        failed.Message.ShouldContain("\"Behavior requirements\"");
        failed.Message.ShouldContain("\"Button\"");
        FailedCheckDetails details = failed.Details.ShouldBeOfType<FailedCheckDetails>();
        details.CheckName.ShouldBe("Behavior requirements");
        details.ExceptionType.ShouldBe(nameof(NullReferenceException));
        errors.ShouldContain(error => error.CheckName == "Instance types");
    }

    [Fact]
    public void GetErrorsFor_KeepsTheOtherSourcesRows_AndDropsTheRowsOfTheOneThatThrows()
    {
        ComponentSave component = AddComponentWithMissingType("Button");
        HeadlessErrorChecker checker = CreateChecker(new YieldsThenThrows(), new OneRow());

        IReadOnlyList<ErrorResult> errors = checker.GetErrorsFor(component, Project);

        errors.Where(error => error.Code == "GUM0056").ShouldHaveSingleItem().Message.ShouldContain(nameof(YieldsThenThrows));
        errors.ShouldNotContain(error => error.Message == "before the exception");
        errors.ShouldContain(error => error.Message == "from the other source");
        errors.ShouldContain(error => error.CheckName == "Instance types");
    }

    [Fact]
    public void GetAllErrors_StillChecksTheOtherElementsAndTheProject()
    {
        BreakBehaviorCheck(AddComponentWithMissingType("Broken"));
        AddComponentWithMissingType("Other");
        ListAComponentTwice();

        IReadOnlyList<ErrorResult> errors = CreateChecker().GetAllErrors(Project);

        // The null reference also breaks the project check that reads it, which is a row of its own.
        errors.Where(error => error.Code == "GUM0056").Select(error => error.ElementName).ShouldBe(["Broken", "(project)"], ignoreOrder: true);
        errors.ShouldContain(error => error.CheckName == "Instance types" && error.ElementName == "Other");
        errors.ShouldContain(error => error.CheckName == "Duplicate references");
    }

    // The tool checks the project in steps, with the last one on a worker thread.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProjectErrors_ReportAProjectCheckThatThrows_AndTheOtherProjectRows(bool inSteps)
    {
        ListAComponentTwice();
        Mock<IOrphanCodeFileProvider> orphans = new Mock<IOrphanCodeFileProvider>();
        orphans.Setup(provider => provider.GetOrphans(Project)).Throws(new InvalidOperationException("no scan"));
        HeadlessErrorChecker checker = new HeadlessErrorChecker(new DefaultTypeResolver(), [], orphans.Object);

        IReadOnlyList<ErrorResult> errors = inSteps ? RunInSteps(checker.BeginProjectErrors(Project)) : checker.GetAllErrors(Project);

        ErrorResult failed = errors.Where(error => error.Code == "GUM0056").ShouldHaveSingleItem();
        failed.ElementName.ShouldBe("(project)");
        failed.Message.ShouldContain("no scan");
        errors.ShouldContain(error => error.CheckName == "Duplicate references");
    }

    [Fact]
    public void ACheckThatKeepsFailing_IsOneRowEachTime_AndLoggedOnce_UntilItWorksAgain()
    {
        ComponentSave component = AddComponentWithMissingType("Button");
        HeadlessErrorChecker checker = CreateChecker();

        BreakBehaviorCheck(component);
        for (int i = 0; i < 5; i++)
        {
            checker.GetErrorsFor(component, Project).Count(error => error.Code == "GUM0056").ShouldBe(1);
        }
        _logged.ShouldHaveSingleItem().Exception.ShouldBeOfType<NullReferenceException>();

        component.Behaviors.Clear();
        checker.GetErrorsFor(component, Project).ShouldNotContain(error => error.Code == "GUM0056");

        BreakBehaviorCheck(component);
        checker.GetErrorsFor(component, Project).ShouldContain(error => error.Code == "GUM0056");
        _logged.Count.ShouldBe(2);
    }

    // The tool runs some project checks in two halves; the first one working says nothing about the second.
    [Fact]
    public void ACheckWhoseSecondHalfKeepsFailing_IsLoggedOnce()
    {
        HeadlessErrorChecker checker = CreateChecker();

        for (int i = 0; i < 3; i++)
        {
            checker.RunCheck([], "Files", "(project)", () => [], isPartial: true);
            checker.RunCheck([], "Files", "(project)", () => throw new InvalidOperationException("unexpected"));
        }

        _logged.Count.ShouldBe(1);
    }

    private HeadlessErrorChecker CreateChecker(params IAdditionalErrorSource[] sources) =>
        new HeadlessErrorChecker(new DefaultTypeResolver(), sources)
        {
            LogFailedCheck = (description, exception) => _logged.Add((description, exception))
        };

    // A loaded project never has a null reference, so the check does not expect one.
    private static void BreakBehaviorCheck(ComponentSave component) => component.Behaviors.Add(null!);

    private void ListAComponentTwice()
    {
        Project.ComponentReferences.Add(new ElementReference { Name = "Twice", ElementType = ElementType.Component });
        Project.ComponentReferences.Add(new ElementReference { Name = "Twice", ElementType = ElementType.Component });
    }

    private ComponentSave AddComponentWithMissingType(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Child", BaseType = "NoSuchType", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    private static IReadOnlyList<ErrorResult> RunInSteps(ProjectErrorCheck check)
    {
        while (!check.IsPrepared)
        {
            check.PrepareNext();
        }
        return check.Check();
    }

    private class YieldsThenThrows : IAdditionalErrorSource
    {
        public IEnumerable<ErrorResult> GetErrors(ElementSave element, GumProjectSave project)
        {
            yield return new ErrorResult { ElementName = element.Name, Message = "before the exception" };
            throw new InvalidOperationException("unexpected");
        }
    }

    private class OneRow : IAdditionalErrorSource
    {
        public IEnumerable<ErrorResult> GetErrors(ElementSave element, GumProjectSave project) =>
            [new ErrorResult { ElementName = element.Name, Message = "from the other source" }];
    }
}
