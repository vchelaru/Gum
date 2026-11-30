using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// The VisualTemplate a generated Forms class registers, which `new X()` and a by-name build both use (#8615).
public partial class GeneratedFormsConstructionTests
{
    private object ParityCardTemplate(Assembly generated)
    {
        Type cardType = TypeNamed(generated, "ParityCard");
        Type frameworkElement = cardType;
        while (frameworkElement.Name != "FrameworkElement")
        {
            frameworkElement = frameworkElement.BaseType!;
        }
        IDictionary templates = (IDictionary)frameworkElement
            .GetProperty("DefaultFormsTemplates", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        return templates[cardType]!;
    }

    private static GraphicalUiElement CreateContent(object template) =>
        (GraphicalUiElement)template.GetType().GetMethod("CreateContent")!.Invoke(template, new object?[] { null, false })!;

    private Assembly GenerateFindByNameParityCard(Action? afterCodegen = null)
    {
        Assembly generated = GenerateAndCompile(
            OutputLibrary.GumForms, ObjectInstantiationType.FindByName, editProject: AddParityCard, afterCodegen: afterCodegen);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();
        return generated;
    }

    [Fact]
    public void FindByNameTemplate_RootConstruction_RunsNoLayout()
    {
        Assembly generated = GenerateFindByNameParityCard();
        object template = ParityCardTemplate(generated);

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement built = CreateContent(template);
        int templateLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        // The same build with a root that ran no layout while it was constructed.
        GraphicalUiElement.IsAllLayoutSuspended = true;
        GraphicalUiElement root;
        try
        {
            root = (GraphicalUiElement)Activator.CreateInstance(MonoGameGum.GetType("Gum.GueDeriving.ContainerRuntime", throwOnError: true)!)!;
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        before = GraphicalUiElement.UpdateLayoutCallCount;
        global::GumRuntime.ElementSaveExtensions.SetGraphicalUiElement(Gum.Managers.ObjectFinder.Self.GetElementSave(ParityCardName)!, root, null!);
        int buildLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        templateLayouts.ShouldBe(buildLayouts);
        DescribeTree(built).ShouldBe(DescribeTree(root));
    }

    [Fact]
    public void FindByNameNewFormsControl_CustomInitialize_SeesLaidOutAbsoluteWidth()
    {
        Assembly generated = GenerateFindByNameParityCard(afterCodegen: () =>
        {
            string custom = Directory.GetFiles(_generatedDirectory, "ParityCard.cs", SearchOption.AllDirectories).Single();
            string namespaceName = File.ReadAllLines(custom).First(line => line.StartsWith("namespace "))
                .Substring("namespace ".Length).TrimEnd(';', ' ', '{');
            File.WriteAllText(custom,
                $"namespace {namespaceName};\n" +
                "partial class ParityCard\n{\n" +
                "    public float WidthSeenInCustomInitialize { get; set; } = -1;\n" +
                "    partial void CustomInitialize() => WidthSeenInCustomInitialize = Visual.AbsoluteWidth;\n}\n");
        });

        object card = Activator.CreateInstance(TypeNamed(generated, "ParityCard"))!;

        Get(card, "WidthSeenInCustomInitialize").ShouldBe(100f);
    }

    [Fact]
    public void FindByNameTemplate_ThrowWhileCreatingRoot_LeavesLayoutUnsuspended()
    {
        Assembly generated = GenerateFindByNameParityCard();
        object template = ParityCardTemplate(generated);
        // The element lookup inside the suspended part of the template now fails.
        Gum.Managers.ObjectFinder.Self.GumProjectSave = new GumProjectSave();

        Should.Throw<TargetInvocationException>(() => CreateContent(template));

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }
}
