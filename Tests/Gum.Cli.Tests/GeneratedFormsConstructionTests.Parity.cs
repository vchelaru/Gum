using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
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
    private (GraphicalUiElement FullyInCode, GraphicalUiElement ByName) BuildParityCardBothWays()
    {
        Assembly generated = GenerateAndCompile(editProject: AddParityCard);
        LoadProjectForFindByName();
        GraphicalUiElement fullyInCode = (GraphicalUiElement)Get(Construct(generated, "ParityCard"), "Visual")!;
        return (fullyInCode, BuildByReference(ParityCardName));
    }

    private static GraphicalUiElement Child(GraphicalUiElement visual, string name) => visual.GetGraphicalUiElementByName(name)!;

    // #8628
    [Fact]
    public void FullyInCode_Root_HasTheElementIdentityAByNameBuildHas()
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays();

        byName.ElementSave!.Name.ShouldBe(ParityCardName);
        fullyInCode.ElementSave.ShouldBeSameAs(byName.ElementSave);
        fullyInCode.Tag.ShouldBeSameAs(byName.Tag);
        fullyInCode.Categories.Keys.ShouldBe(byName.Categories.Keys);

        fullyInCode.ApplyState("Big");
        byName.ApplyState("Big");
        byName.GetAbsoluteWidth().ShouldBe(200f);
        fullyInCode.GetAbsoluteWidth().ShouldBe(byName.GetAbsoluteWidth());
    }

    // #8629
    [Fact]
    public void FullyInCode_EveryLevel_EndsFullyCreated_AndTheRootsOwnRowUpdates()
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays();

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
    [Fact]
    public void FullyInCode_Children_LinkToTheirContainer_AndAChildRowUpdates()
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays();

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
    [Fact]
    public void FullyInCode_Constructor_LaysOutOnceAtTheEnd_WithTheSameResult()
    {
        Assembly generated = GenerateAndCompile(editProject: AddParityCard, afterCodegen: WriteThrowingParityCard);
        LoadProjectForFindByName();
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement fullyInCode = (GraphicalUiElement)Get(Construct(generated, "ParityCard"), "Visual")!;
        int fullyInCodeLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;
        before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement byName = BuildByReference(ParityCardName);
        int byNameLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        fullyInCodeLayouts.ShouldBe(byNameLayouts);
        DescribeTree(fullyInCode).ShouldBe(DescribeTree(byName));

        // A build that throws must not leave layout suspended for every later build on the thread.
        Should.Throw<TargetInvocationException>(() => Construct(generated, "ThrowingParityCard"));
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // Hand-written code whose defaults throw partway through the generated constructor.
    private void WriteThrowingParityCard()
    {
        string generatedFile = Directory.GetFiles(_generatedDirectory, "ParityCard.Generated.cs", SearchOption.AllDirectories).Single();
        string namespaceLine = File.ReadAllLines(generatedFile).First(line => line.StartsWith("namespace "));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(generatedFile)!, "ThrowingParityCard.cs"),
            namespaceLine.TrimEnd(';', ' ') + ";\n" +
            "class ThrowingParityCard : ParityCard\n{\n" +
            "    protected override void ApplyDefaultVariables() => throw new System.InvalidOperationException(\"defaults\");\n}\n");
    }
}
