using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

/// <summary>
/// The size of a generated Gum Forms screen's visual, for every way the screen is created: it fills its parent,
/// unless the screen's CustomInitialize sets a size (#9472). A size saved in the screen's file is not used.
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedScreenSizeTests : GeneratedFormsConstructionHarness
{
    public GeneratedScreenSizeTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(ObjectInstantiationType.FindByName)]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    public void Screen_FillsItsParent_UnlessCustomInitializeSetsASize(ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType,
            editProject: project =>
            {
                AddScreen(project, "Screens/PlainScreen", null, ("Child", "Container"));
                AddScreen(project, "Screens/CustomSizeScreen", null, ("Child", "Container"));
                ScreenSave fileSize = AddScreen(project, "Screens/FileSizeScreen", null, ("Child", "Container"));
                SetValue(fileSize, "Width", "float", 123f);
                SetValue(fileSize, "WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
            },
            afterCodegen: SetSizeInCustomInitialize);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();

        List<string> sizes = new List<string>();
        foreach (string name in new[] { "PlainScreen", "CustomSizeScreen", "FileSizeScreen" })
        {
            sizes.Add($"{name} new: {SizeInParent(RootVisual(Construct(generated, name)))}");
            sizes.Add($"{name} from file: {SizeInParent(BuildByReference("Screens/" + name))}");
            sizes.Add($"{name} registered factory: {SizeInParent(global::GumRuntime.ElementSaveExtensions.CreateGueForElement(
                Gum.Managers.ObjectFinder.Self.GetElementSave("Screens/" + name)!, fullInstantiation: true))}");
        }

        sizes.ShouldBe(new[]
        {
            "PlainScreen new: 400x300",
            "PlainScreen from file: 400x300",
            "PlainScreen registered factory: 400x300",
            "CustomSizeScreen new: 200x100",
            "CustomSizeScreen from file: 200x100",
            "CustomSizeScreen registered factory: 200x100",
            "FileSizeScreen new: 400x300",
            "FileSizeScreen from file: 400x300",
            "FileSizeScreen registered factory: 400x300",
        });
    }

    private void SetSizeInCustomInitialize()
    {
        string custom = Directory.GetFiles(_generatedDirectory, "CustomSizeScreen.cs", SearchOption.AllDirectories).Single();
        string text = File.ReadAllText(custom);
        text.ShouldContain("partial void CustomInitialize()");
        // The stub's empty body becomes an unused method's.
        File.WriteAllText(custom, text.Replace("partial void CustomInitialize()", """
            partial void CustomInitialize()
            {
                Visual.Width = 200;
                Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
                Visual.Height = 100;
                Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            }
            private void UnusedStubBody()
            """));
    }

    private static string SizeInParent(GraphicalUiElement screen)
    {
        GraphicalUiElement parent = new GraphicalUiElement(new InvisibleRenderable()) { Width = 400, Height = 300 };
        parent.Children.Add(screen);
        return FormattableString.Invariant($"{screen.GetAbsoluteWidth()}x{screen.GetAbsoluteHeight()}");
    }
}
