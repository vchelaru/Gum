using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8615 hybrid spike: a FullyInCode GumForms component builds through its generated constructor, by name
// included, until hot reload changes that component; then that type alone builds by name from its ElementSave.
public partial class GeneratedFormsConstructionTests
{
    private static void AddHybridComponents(GumProjectSave project)
    {
        SetValue(AddComponent(project, "Elements/HybridA", "Container", ("Box", "Rectangle")), "Width", "float", 33f);
        SetValue(AddComponent(project, "Elements/HybridB", "Container", ("Box", "Rectangle")), "Width", "float", 44f);
    }

    private static void SetExisting(ElementSave element, string name, object value) =>
        element.DefaultState!.Variables.Single(item => item.Name == name).Value = value;

    private static float WidthByName(string elementName) =>
        ElementSaveExtensions.CreateGueForElement(ObjectFinder.Self.GetRequiredElementSave(elementName)).Width;

    [Fact]
    public void Hybrid_HotReloadChangingOneComponent_BuildsOnlyThatTypeByName()
    {
        Assembly generated = GenerateAndCompile(editProject: AddHybridComponents, editSettings: settings => settings.SyntaxVersion = "10");
        File.ReadAllText(Directory.GetFiles(_generatedDirectory, "HybridA.Generated.cs", SearchOption.AllDirectories).Single())
            .ShouldContain("UsesByNameBuild(\"Elements/HybridA\")) return new HybridA().Visual;");
        LoadProjectForFindByName();
        foreach (string typeName in new[] { "HybridA", "HybridB" })
        {
            TypeNamed(generated, typeName).GetMethod("RegisterRuntimeType", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
        }
        ElementSaveExtensions.ResetByNameBuilds();
        try
        {
            GumProjectSave oldProject = ObjectFinder.Self.GumProjectSave!;

            // Before any reload, a by-name build runs the generated constructor: an in-memory edit of the
            // loaded element (no hot reload) does not reach it, since the generated code baked the value in.
            SetExisting(ObjectFinder.Self.GetRequiredElementSave("Elements/HybridB"), "Width", 55f);
            WidthByName("Elements/HybridB").ShouldBe(44f);
            SetExisting(ObjectFinder.Self.GetRequiredElementSave("Elements/HybridB"), "Width", 44f);

            // Hot reload loads the project again with HybridA edited on disk.
            GumProjectSave newProject = GumProjectSave.Load(Path.Combine(_generatedDirectory, "MyProject.gumx"), out _)!;
            newProject.Initialize();
            SetExisting(newProject.Components.Single(item => item.Name == "Elements/HybridA"), "Width", 77f);
            GumHotReloadManager.ApplyDiff(Array.Empty<GraphicalUiElement>(), newProject, null!, oldProject);
            ObjectFinder.Self.GumProjectSave = newProject;

            ElementSaveExtensions.UsesByNameBuild("Elements/HybridA").ShouldBeTrue();
            ElementSaveExtensions.UsesByNameBuild("Elements/HybridB").ShouldBeFalse();

            // HybridA, by name and through its own constructor, now reflects the edit.
            WidthByName("Elements/HybridA").ShouldBe(77f);
            RootVisual(Construct(generated, "HybridA")).Width.ShouldBe(77f);
            Get(Construct(generated, "HybridA"), "Box").ShouldNotBeNull();

            // HybridB stays generated: an in-memory edit (no reload) still does not reach it.
            SetExisting(ObjectFinder.Self.GetRequiredElementSave("Elements/HybridB"), "Width", 55f);
            WidthByName("Elements/HybridB").ShouldBe(44f);
            RootVisual(Construct(generated, "HybridB")).Width.ShouldBe(44f);
        }
        finally
        {
            ElementSaveExtensions.ResetByNameBuilds();
        }
    }
}
