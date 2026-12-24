using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>What <c>gumcli check</c> and <c>gumcli edit</c> do with an error check that throws (#9872).</summary>
public class FailedErrorCheckTests : CheckHandWrittenFileHarness
{
    private readonly TestSource _source = new TestSource();

    public FailedErrorCheckTests()
    {
        CheckCommand.ExtraErrorSources = [_source];
    }

    public override void Dispose()
    {
        CheckCommand.ExtraErrorSources = [];
        base.Dispose();
    }

    [Fact]
    public void Check_ACheckThatThrows_IsOneRowPerElement_KeepsTheOtherRows_AndPrintsTheException()
    {
        string project = CreateProjectWithTwoComponents();
        _source.FailsOn = element => element.Name == "First";

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(1);
        CheckEntry failed = run.Entries.Where(entry => entry.Code == "GUM0056").ShouldHaveSingleItem();
        failed.Element.ShouldBe("First");
        failed.Message.ShouldContain(nameof(TestSource));
        failed.Message.ShouldContain("InvalidOperationException: unexpected");
        run.Entries.Where(entry => entry.Message.Contains("NoSuchType")).Select(entry => entry.Element).ShouldBe(["First", "Second"], ignoreOrder: true);
        run.StandardError.ShouldContain(nameof(InvalidOperationException));
        run.StandardError.ShouldContain("   at ");
    }

    [Fact]
    public void Edit_IsNotRefused_ForACheckThatFailedBeforeIt()
    {
        string project = CreateProjectWithTwoComponents();
        _source.FailsOn = _ => true;

        // The new element fails the same check, which is not the edit's doing.
        Edit(project, """{ "op": "addComponent", "name": "Third" }""").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Edit_IsNotRefused_WhenAFailedCheckWorksAfterIt()
    {
        string project = CreateProjectWithTwoComponents();
        _source.FailsOn = element => element.Name == "First" && element.Instances.Count == 1;
        _source.Rows = true;

        Edit(project, """{ "op": "addInstance", "element": "First", "name": "Another", "type": "Container" }""").ExitCode.ShouldBe(0);
    }

    /// <summary>A failed project check is a row of the project, but the rows it gives when it works name elements.</summary>
    [Fact]
    public void Edit_IsNotRefused_WhenAFailedProjectCheckWorksAfterIt()
    {
        string project = CreateProjectWithTwoComponents();
        AddReference(project, """  <ComponentReference Name="Second" />""");
        Check(project).Entries.ShouldContain(entry => entry.Code == "GUM0023" && entry.Element == "Second");
        // The null reference breaks the duplicate references check before the edit, and is gone for the one after it.
        bool isAfterEdit = false;
        _source.OnCheck = (_, save) =>
        {
            isAfterEdit |= save.Components.Any(component => component.Name == "First" && component.Instances.Count > 1);
            save.ComponentReferences.RemoveAll(reference => reference == null);
            if (!isAfterEdit)
            {
                save.ComponentReferences.Add(null!);
            }
        };

        CliTestHelper run = Edit(project, """{ "op": "addInstance", "element": "First", "name": "Another", "type": "Container" }""");

        run.StandardError.ShouldContain("\"Duplicate references\" failed");
        run.StandardOutput.ShouldNotContain("referenced more than once");
        run.ExitCode.ShouldBe(0, run.StandardOutput + run.StandardError);
    }

    [Fact]
    public void Edit_IsRefused_WhenItMakesACheckFail()
    {
        string project = CreateProjectWithTwoComponents();
        _source.FailsOn = element => element.Name == "Third";

        CliTestHelper run = Edit(project, """{ "op": "addComponent", "name": "Third" }""");

        run.ExitCode.ShouldBe(1);
        run.StandardOutput.ShouldContain("check failed on \"Third\"");
    }

    private string CreateProjectWithTwoComponents()
    {
        string project = CreateProject("FailedCheck");
        AddComponent(project, "First", "Container", DefaultState() + Instance("Child", "NoSuchType"));
        AddComponent(project, "Second", "Container", DefaultState() + Instance("Child", "NoSuchType"));
        return project;
    }

    private CliTestHelper Edit(string project, string operation)
    {
        string operations = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operations, $$"""{ "version": 1, "operations": [ {{operation}} ] }""");
        return CliTestHelper.Run("edit", project, operations);
    }

    private class TestSource : IAdditionalErrorSource
    {
        public Func<ElementSave, bool> FailsOn { get; set; } = _ => false;

        /// <summary>Gives a row for every element it does not fail on.</summary>
        public bool Rows { get; set; }

        public Action<ElementSave, GumProjectSave> OnCheck { get; set; } = (_, _) => { };

        public IEnumerable<ErrorResult> GetErrors(ElementSave element, GumProjectSave project)
        {
            OnCheck(element, project);
            if (FailsOn(element))
            {
                throw new InvalidOperationException("unexpected");
            }
            return Rows ? [new ErrorResult { ElementName = element.Name, Message = "a row", Severity = ErrorSeverity.Error }] : [];
        }
    }
}
