using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedFormsConstructionHarnessTests : GeneratedFormsConstructionHarness
{
    public GeneratedFormsConstructionHarnessTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A shared build's module initializer runs once, so a build in between must not leave it without its registrations.
    [Fact]
    public void GenerateAndCompile_SharedBuildReusedAfterAnotherBuild_BuildsItsOwnRuntimeTypes()
    {
        Assembly shared = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName);
        RuntimeHelpers.RunModuleConstructor(shared.ManifestModule.ModuleHandle);
        GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, freshAssembly: true);

        Assembly reused = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();

        reused.ShouldBeSameAs(shared);
        GraphicalUiElement built = BuildByReference("Elements/ChainA");
        built.GetType().Assembly.ShouldBeSameAs(shared, built.GetType().FullName);
    }
}
