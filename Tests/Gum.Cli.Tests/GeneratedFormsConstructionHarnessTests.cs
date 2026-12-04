using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using RenderingLibrary.Content;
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

    // A raylib command run earlier in the process leaves raylib's loader installed, which cannot load
    // the MonoGame Texture2D the template's sprites ask for.
    [Fact]
    public void InstallHeadlessRuntime_AfterRaylibLoaderInstalled_InstallsMonoGameLoader()
    {
        IContentLoader? original = LoaderManager.Self.ContentLoader;
        try
        {
            LoaderManager.Self.ContentLoader = (IContentLoader)Activator.CreateInstance(
                Assembly.Load("RaylibGum").GetType("RenderingLibrary.Content.ContentLoader", throwOnError: true)!)!;

            InstallHeadlessRuntime();

            LoaderManager.Self.ContentLoader!.GetType().Assembly.ShouldBeSameAs(MonoGameGum);
        }
        finally
        {
            LoaderManager.Self.ContentLoader = original;
        }
    }
}
