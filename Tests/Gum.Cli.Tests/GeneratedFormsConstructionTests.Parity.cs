using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// A component built by its FullyInCode generated class ends in the same state as a by-name build of
// the same component: identity, creation state, container links, references and layout.
public partial class GeneratedFormsConstructionTests
{
    private const string ParityCardName = "Elements/ParityCard";

    // A stacking container with a category, two children joined by a reference row, and a root row
    // that reads the root's own Width.
    private static void AddParityCard(GumProjectSave project)
    {
        ComponentSave card = AddComponent(project, ParityCardName, "Container", ("Source", "Container"));
        card.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = card });
        SetValue(card, "ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
        SetValue(card, "Width", "float", 100f);
        SetValue(card, "Height", "float", 100f);
        SetValue(card, "Source.Width", "float", 40f);
        SetValue(card, "Target.Width", "float", 40f);
        SetValue(card, "Title.Text", "string", "Hello");

        VariableListSave<string> targetRows = new VariableListSave<string> { Name = "Target.VariableReferences", Type = "string" };
        targetRows.Value.Add("Width = Source.Width");
        card.DefaultState!.VariableLists.Add(targetRows);
        VariableListSave<string> rootRows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        rootRows.Value.Add("Height = Width");
        card.DefaultState.VariableLists.Add(rootRows);

        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = card };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 200f, SetsValue = true });
        look.States.Add(big);
        card.Categories.Add(look);
    }

    // FullyInCode first, then by name, both with the project loaded.
    private (GraphicalUiElement FullyInCode, GraphicalUiElement ByName) BuildParityCardBothWays(OutputLibrary outputLibrary)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddParityCard);
        LoadProjectForFindByName();
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, ParityCardType(outputLibrary)));
        return (fullyInCode, BuildByReference(ParityCardName));
    }

    private static GraphicalUiElement Child(GraphicalUiElement visual, string name) => visual.GetGraphicalUiElementByName(name)!;

    // #8628
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_Root_HasTheElementIdentityAByNameBuildHas(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays(outputLibrary);

        byName.ElementSave!.Name.ShouldBe(ParityCardName);
        fullyInCode.ElementSave.ShouldBeSameAs(byName.ElementSave);
        fullyInCode.Tag.ShouldBeSameAs(byName.Tag);
        fullyInCode.Categories.Keys.ShouldBe(byName.Categories.Keys);

        fullyInCode.ApplyState("Big");
        byName.ApplyState("Big");
        byName.AbsoluteWidth.ShouldBe(200f);
        fullyInCode.AbsoluteWidth.ShouldBe(byName.AbsoluteWidth);
    }

    // #8629
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EveryLevel_EndsFullyCreated_AndTheRootsOwnRowUpdates(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays(outputLibrary);

        foreach (GraphicalUiElement visual in new[] { fullyInCode, Child(fullyInCode, "Source"), Child(fullyInCode, "Title") })
        {
            visual.IsFullyCreated.ShouldBeTrue(visual.Name);
        }

        fullyInCode.Width = 150;
        byName.Width = 150;
        byName.Height.ShouldBe(150f);
        fullyInCode.Height.ShouldBe(byName.Height);
    }

    // #8630
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_Children_LinkToTheirContainer_AndAChildRowUpdates(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays(outputLibrary);

        fullyInCode.ContainedElements.Select(item => item.Name).ShouldBe(byName.ContainedElements.Select(item => item.Name));
        foreach (string name in new[] { "Source", "Target", "Title" })
        {
            Child(fullyInCode, name).ElementGueContainingThis.ShouldBeSameAs(fullyInCode, name);
            Child(fullyInCode, name).Tag.ShouldBeSameAs(Child(byName, name).Tag, name);
        }

        Child(fullyInCode, "Source").Width = 77;
        Child(byName, "Source").Width = 77;
        Child(byName, "Target").Width.ShouldBe(77f);
        Child(fullyInCode, "Target").Width.ShouldBe(Child(byName, "Target").Width);
    }

    // #8625
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_Constructor_LaysOutOnceAtTheEnd_WithTheSameResult(OutputLibrary outputLibrary)
    {
        string cardType = ParityCardType(outputLibrary);
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddParityCard,
            afterCodegen: () => WriteThrowingParityCard(cardType));
        LoadProjectForFindByName();
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, cardType));
        int fullyInCodeLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;
        before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement byName = BuildByReference(ParityCardName);
        int byNameLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        fullyInCodeLayouts.ShouldBe(byNameLayouts);
        DescribeTree(fullyInCode).ShouldBe(DescribeTree(byName));

        // A build that throws must not leave layout suspended for every later build on the thread.
        Should.Throw<TargetInvocationException>(() => ConstructWithDefaults(generated, "ThrowingParityCard"));
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8635
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RowReadingALaidOutValue_ReadsItAfterTheFinalLayout(OutputLibrary outputLibrary)
    {
        var previousEvaluator = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression;
        var previousAllBranches = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches;
        try
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            {
                AddParityCard(project);
                ComponentSave card = project.Components.Single(item => item.Name == ParityCardName);
                card.Instances.Add(new InstanceSave { Name = "Mirror", BaseType = "Container", ParentContainer = card });
                ((VariableListSave<string>)card.DefaultState!.VariableLists.Single(item => item.Name == "VariableReferences"))
                    .Value.Add("Mirror.Width = Source.AbsoluteWidth");
            });
            LoadProjectForFindByName();
            // Only Gum.Expressions resolves a row reading AbsoluteWidth.
            global::Gum.Expressions.GumExpressionService.Initialize();
            GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, ParityCardType(outputLibrary)));
            GraphicalUiElement byName = BuildByReference(ParityCardName);

            Child(byName, "Mirror").Width.ShouldBe(40f);
            Child(fullyInCode, "Mirror").Width.ShouldBe(Child(byName, "Mirror").Width);
        }
        finally
        {
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression = previousEvaluator;
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches = previousAllBranches;
        }
    }

    // Gum Forms classes wrap their visual; legacy runtime classes are the visual.
    private static string ParityCardType(OutputLibrary outputLibrary) =>
        outputLibrary == OutputLibrary.GumForms ? "ParityCard" : "ParityCardRuntime";

    // Legacy runtime classes take only optional arguments (fullInstantiation, tryCreateFormsObject).
    private static object ConstructWithDefaults(Assembly generated, string typeName)
    {
        ConstructorInfo constructor = TypeNamed(generated, typeName).GetConstructors()
            .First(item => item.GetParameters().All(parameter => parameter.IsOptional));
        return constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
    }

    private static GraphicalUiElement RootVisual(object built) =>
        built as GraphicalUiElement ?? (GraphicalUiElement)Get(built, "Visual")!;

    // Hand-written code that throws partway through the generated constructor.
    private void WriteThrowingParityCard(string cardType)
    {
        string generatedFile = Directory.GetFiles(_generatedDirectory, cardType + ".Generated.cs", SearchOption.AllDirectories).Single();
        string namespaceName = File.ReadAllLines(generatedFile).First(line => line.StartsWith("namespace "))
            .Substring("namespace ".Length).TrimEnd(';', ' ', '{');
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(generatedFile)!, "ThrowingParityCard.cs"),
            $"namespace {namespaceName}\n{{\n" +
            $"class ThrowingParityCard : {cardType}\n{{\n" +
            "    protected override void InitializeInstances() => throw new System.InvalidOperationException(\"instances\");\n}\n}\n");
    }
}
