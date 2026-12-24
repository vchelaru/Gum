using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>What codegen does when a project check that decides which elements it may generate fails (#9872).</summary>
public class HeadlessCodegenRunnerFailedCheckTests : BaseTestClass
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "GumCodegenFailedCheck_" + Guid.NewGuid().ToString("N"));

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Run_GeneratesNothing_AndExitsWith1_WhenTheDuplicateReferenceCheckFails()
    {
        Directory.CreateDirectory(_directory);
        string projectPath = Path.Combine(_directory, "Game.gumx");
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = "Card", ElementType = ElementType.Component });
        project.Save(projectPath, saveElements: true);
        File.WriteAllText(Path.Combine(_directory, "Game.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>");
        StringWriter error = new StringWriter();
        HeadlessCodegenRunner runner = new HeadlessCodegenRunner { ProjectLoaded = loaded => loaded.ComponentReferences.Add(null!) };

        int exitCode = runner.Run(projectPath, elementNames: null, prune: false, new StringWriter(), error);

        exitCode.ShouldBe(1, error.ToString());
        error.ToString().ShouldContain("error: The \"Duplicate references\" check failed on the project");
        error.ToString().ShouldContain("No code was generated");
        Directory.GetFiles(_directory, "*.Generated.cs", SearchOption.AllDirectories).ShouldBeEmpty();

        // The same project generates once the check works.
        new HeadlessCodegenRunner().Run(projectPath, elementNames: null, prune: false, new StringWriter(), new StringWriter()).ShouldBe(0);
        Directory.GetFiles(_directory, "Card*.Generated.cs", SearchOption.AllDirectories).ShouldNotBeEmpty();
    }
}
