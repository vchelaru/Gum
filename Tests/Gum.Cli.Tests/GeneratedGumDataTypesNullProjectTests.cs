using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8921: with GenerateGumDataTypes on, ApplyDefaultVariables applies each instance's references from the
// element's save object, which is null when no Gum project is loaded. The guard must skip the apply then.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedGumDataTypesNullProjectTests : GeneratedFormsConstructionHarness
{
    public GeneratedGumDataTypesNullProjectTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Fact]
    public void Construct_GumDataTypesWithNoProjectLoaded_DoesNotThrow()
    {
        Assembly generated = GenerateAndCompile(
            OutputLibrary.MonoGame,
            ObjectInstantiationType.FullyInCode,
            editProject: project =>
            {
                // GenerateGumDataTypes state code targets BindableGraphicalUiElement, which no runtime has, so the
                // template's elements (which have categories) are dropped to leave only the reference apply under test.
                project.Components.Clear();
                project.ComponentReferences.Clear();
                project.Screens.Clear();
                project.ScreenReferences.Clear();
                AddComponent(project, "Elements/ReferenceHolder", "Container", ("Child", "Container"));
            },
            editSettings: settings => settings.GenerateGumDataTypes = true);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = null;

        Should.NotThrow(() => ConstructWithDefaults(generated, "ReferenceHolderRuntime"));
    }
}
