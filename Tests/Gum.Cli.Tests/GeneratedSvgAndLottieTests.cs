using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Tests.Shared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using System.Reflection;

namespace Gum.Cli.Tests;

// #9895: generated code for an Svg and a LottieAnimation compiles in a MonoGame game that has Gum.Shapes.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedSvgAndLottieTests : GeneratedFormsConstructionHarness
{
    public GeneratedSvgAndLottieTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName)]
    public void Generated_WithSetAndExposedSourceFiles_Compiles(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Generate(TempDirectory, outputLibrary, instantiationType, project =>
        {
            AddComponentWithFile(project, "LottieHolder", "LottieAnimation", StandardElementsManager.GetLottieAnimationState(), "walk.json");
            AddComponentWithFile(project, "SvgHolder", "Svg", StandardElementsManager.GetSvgState(), "logo.svg");
        });
        string[] files = Directory.GetFiles(TempDirectory, "*.cs", SearchOption.AllDirectories);
        string source = string.Concat(files.Where(file => file.Contains("Holder")).Select(File.ReadAllText));
        MetadataReference shapes = MetadataReference.CreateFromFile(Assembly.Load("MonoGameGumShapes").Location);

        List<string> errors = GeneratedCodeCompiler.CompileFiles(
            files,
            GeneratedCodeReferences.MonoGame.Append(shapes),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Annotations),
            out _);

        errors.ShouldBeEmpty();
        source.ShouldContain("LottieAnimationRuntime Picture");
        source.ShouldContain("SvgRuntime Picture");
        source.ShouldContain("set => Picture.SourceFile = value;");
    }

    private static void AddComponentWithFile(GumProjectSave project, string name, string baseType, StateSave standardState, string file)
    {
        StandardElementSave standard = new StandardElementSave { Name = baseType };
        StateSave state = standardState.Clone();
        state.ParentContainer = standard;
        standard.States.Add(state);
        project.StandardElements.Add(standard);
        project.StandardElementReferences.Add(new ElementReference { Name = baseType, ElementType = ElementType.Standard });

        ComponentSave component = AddComponent(project, name, "Container", ("Picture", baseType));
        component.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Picture.SourceFile", ExposedAsName = "PictureFile", Type = "string", Value = file, IsFile = true, SetsValue = true,
        });
    }
}
