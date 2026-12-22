using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

/// <summary>
/// A derived element generated Fully in Code holds its children in the order the same project has when it is loaded
/// from file (#9498). The expected order always comes from the loaded build.
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeDerivedChildOrderTests : GeneratedFormsConstructionHarness
{
    private const string Folder = "ChildOrder/";

    public FullyInCodeDerivedChildOrderTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_DerivedElements_HaveTheirChildrenInTheLoadedOrder(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, AddProjectElements,
            element => element is ComponentSave && element.Name.StartsWith(Folder), shareKey: "ChildOrder");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    [Fact]
    public void FullyInCode_DerivedScreen_HasItsChildrenInTheLoadedOrder()
    {
        Assembly generated = GenerateAndCompile(editProject: AddProjectElements, shareKey: "ChildOrder");
        LoadProjectForFindByName();
        string expected = ChildNames(BuildByNameWithoutGeneratedClasses(generated, Folder + "DerivedOrderMenu"));

        ChildNames(RootVisual(Construct(generated, "DerivedOrderMenu"))).ShouldBe(expected);
    }

    // The output of a class whose order base.AssignParents() already gives stays as it was.
    [Theory]
    [InlineData("After", true)]
    [InlineData("InheritedOnly", true)]
    [InlineData("OwnInPanelAfter", true)]
    [InlineData("InheritedMoved", true)]
    [InlineData("Behind", false)]
    [InlineData("Between", false)]
    [InlineData("Reordered", false)]
    [InlineData("ThirdLevel", false)]
    public void Codegen_GumForms_CallsBaseAssignParentsOnlyWhenItGivesTheLoadedOrder(string className, bool callsBase)
    {
        GenerateAndCompile(editProject: AddProjectElements, shareKey: "ChildOrder");

        AssignParentsBody(className).Contains("base.AssignParents();").ShouldBe(callsBase);
    }

    [Theory]
    [InlineData("Behind", "Background,A,B")]
    [InlineData("ThirdLevel", "Third,Second,B,A")]
    [InlineData("OwnInPanelReordered", "Panel,Nested,Second,Own,First,InSlot")]
    public void Codegen_GumForms_ClassThatWritesItsOwnOrder_ParentsEachInstanceOnce(string className, string instances)
    {
        GenerateAndCompile(editProject: AddProjectElements, shareKey: "ChildOrder");

        IEnumerable<string> parented = Regex.Matches(AssignParentsBody(className), @"AddChild\((?:this\.)?(\w+)")
            .Select(match => match.Groups[1].Value);

        parented.OrderBy(item => item, StringComparer.Ordinal)
            .ShouldBe(instances.Split(',').OrderBy(item => item, StringComparer.Ordinal));
    }

    [Fact]
    public void FullyInCode_HandWrittenCodeThatCallsAndOverridesAssignParents_CompilesAndRuns()
    {
        Assembly generated = GenerateAndCompile(editProject: AddProjectElements, afterCodegen: () =>
        {
            string generatedCode = File.ReadAllText(GeneratedFile("Behind"));
            string namespaceName = Regex.Match(generatedCode, @"namespace ([\w.]+)").Groups[1].Value;
            File.WriteAllText(Path.Combine(_generatedDirectory, "HandWritten.cs"), $$"""
                namespace {{namespaceName}}
                {
                    partial class Behind
                    {
                        public void AssignAgain() => AssignParents();
                    }
                    class HandWritten : Behind
                    {
                        protected override void AssignParents()
                        {
                            base.AssignParents();
                            Visual.Name = "Overridden";
                        }
                    }
                }
                """);
        });

        object handWritten = Construct(generated, "HandWritten");
        string expected = ChildNames(Get(handWritten, "Visual")!);
        handWritten.GetType().GetMethod("AssignAgain")!.Invoke(handWritten, null);

        Get(handWritten, "Visual.Name").ShouldBe("Overridden");
        ChildNames(Get(handWritten, "Visual")!).ShouldBe(expected);
    }

    private string GeneratedFile(string className) =>
        Directory.GetFiles(_generatedDirectory, className + ".Generated.cs", SearchOption.AllDirectories).Single();

    private string AssignParentsBody(string className)
    {
        string code = File.ReadAllText(GeneratedFile(className));
        int start = code.IndexOf("void AssignParents()", StringComparison.Ordinal);
        return code.Substring(start, code.IndexOf('}', start) - start);
    }

    private static void AddProjectElements(GumProjectSave project)
    {
        // Own instances behind, between and after inherited ones, and inherited ones reordered.
        AddOrdered(project, "Card", "Container", "A", "B");
        AddOrdered(project, "Behind", "Card", "Background", "A", "B");
        AddOrdered(project, "Between", "Card", "A", "Middle", "B");
        AddOrdered(project, "After", "Card", "A", "B", "Extra");
        AddOrdered(project, "Around", "Card", "Background", "A", "Middle", "B", "Extra");
        AddOrdered(project, "InheritedOnly", "Card", "A", "B");
        AddOrdered(project, "Reordered", "Card", "B", "A");

        // Three levels, each with its own order, and a level that keeps the order a reordering level gave it.
        AddOrdered(project, "SecondLevel", "Card", "B", "Second", "A");
        AddOrdered(project, "ThirdLevel", "SecondLevel", "Third", "Second", "B", "A");
        AddOrdered(project, "ThirdLevelAfter", "SecondLevel", "B", "Second", "A", "Third");
        AddOrdered(project, "ThirdLevelBackToBase", "SecondLevel", "A", "B", "Second");

        // Instances parented to an inherited container and to a slot inside an inherited component.
        AddOrdered(project, "Slotted", "Container", "Slot");
        ComponentSave board = AddOrdered(project, "Board", "Container", "Panel", "Nested:ChildOrder/Slotted", "First", "Second", "InSlot");
        SetParent(board, "First", "Panel");
        SetParent(board, "Second", "Panel");
        SetParent(board, "InSlot", "Nested.Slot");

        ComponentSave after = AddOrdered(project, "OwnInPanelAfter", "Board", "Panel", "Nested", "First", "Second", "InSlot", "Own");
        SetParent(after, "Own", "Panel");
        ComponentSave before = AddOrdered(project, "OwnInPanelBefore", "Board", "Own", "OwnInSlot", "Panel", "Nested", "First", "Second", "InSlot");
        SetParent(before, "Own", "Panel");
        SetParent(before, "OwnInSlot", "Nested.Slot");
        ComponentSave reordered = AddOrdered(project, "OwnInPanelReordered", "Board", "Nested", "InSlot", "Second", "Own", "First", "Panel");
        SetParent(reordered, "Own", "Panel");
        ComponentSave tree = AddOrdered(project, "OwnTree", "Board", "Leaf", "Holder", "Panel", "OtherLeaf", "Nested", "First", "Second", "InSlot");
        SetParent(tree, "Leaf", "Holder");
        SetParent(tree, "OtherLeaf", "Holder");
        SetParent(tree, "Holder", "Panel");

        // A derived component that sets the Parent of inherited instances.
        ComponentSave moved = AddOrdered(project, "InheritedMoved", "Board", "Panel", "Nested", "First", "Second", "InSlot", "Holder");
        SetParent(moved, "First", "Holder");
        ComponentSave movedOrder = AddOrdered(project, "InheritedMovedReordered", "Board", "Holder", "Second", "Nested", "InHolder", "First", "InSlot", "Panel");
        SetParent(movedOrder, "InHolder", "Holder");
        SetParent(movedOrder, "First", "Holder");
        SetParent(movedOrder, "InSlot", "Holder");
        ComponentSave movedIntoPanel = AddOrdered(project, "InheritedMovedIntoPanel", "Board", "InSlot", "Panel", "Nested", "First", "Second", "Own");
        SetParent(movedIntoPanel, "InSlot", "Panel");
        SetParent(movedIntoPanel, "Own", "Panel");
        ComponentSave sameParent = AddOrdered(project, "InheritedSameParent", "Board", "Panel", "Nested", "Second", "First", "InSlot");
        SetParent(sameParent, "First", "Panel");
        // The loader leaves an instance where it is when its Parent names nothing.
        ComponentSave emptyParent = AddOrdered(project, "InheritedEmptyParent", "Board", "Panel", "Nested", "First", "Second", "InSlot");
        SetParent(emptyParent, "First", "");
        ComponentSave movedTwice = AddOrdered(project, "InheritedMovedTwice", "InheritedMoved", "Holder", "Panel", "Nested", "Second", "First", "InSlot");
        SetParent(movedTwice, "First", "Panel");

        // A Forms control with its named children, held and derived from.
        ComponentSave dialog = AddOrdered(project, "Dialog", "Container", "Win:Controls/Window", "Content");
        SetParent(dialog, "Content", "Win.InnerPanelInstance");
        ComponentSave derivedDialog = AddOrdered(project, "DerivedDialog", "Dialog", "ContentBehind", "Backdrop", "Win", "Content");
        SetParent(derivedDialog, "ContentBehind", "Win.InnerPanelInstance");
        ComponentSave window = project.Components.Single(item => item.Name == "Controls/Window");
        ComponentSave backedWindow = AddOrdered(project, "BackedWindow", "Controls/Window",
            new[] { "Shadow" }.Concat(window.Instances.Select(item => item.Name)).Append("InWindow").ToArray());
        SetParent(backedWindow, "InWindow", "InnerPanelInstance");

        ScreenSave menu = AddScreen(project, Folder + "OrderMenu", null, ("Title", "Container"));
        menu.Instances.Add(new InstanceSave { Name = "Body", BaseType = "Container", ParentContainer = menu });
        ScreenSave derivedMenu = AddScreen(project, Folder + "DerivedOrderMenu", menu.Name, ("Backdrop", "Container"));
        derivedMenu.Instances.Reverse();
    }

    // Adds a component whose instances are saved in the given order; a name the base also has is an inherited instance.
    private static ComponentSave AddOrdered(GumProjectSave project, string name, string baseType, params string[] instances)
    {
        ComponentSave? baseComponent = project.Components.SingleOrDefault(item => item.Name == baseType || item.Name == Folder + baseType);
        ComponentSave component = new ComponentSave { Name = Folder + name, BaseType = baseComponent?.Name ?? baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (string entry in instances)
        {
            string[] parts = entry.Split(':');
            InstanceSave? inherited = baseComponent?.Instances.SingleOrDefault(item => item.Name == parts[0]);
            component.Instances.Add(new InstanceSave
            {
                Name = parts[0],
                BaseType = inherited?.BaseType ?? (parts.Length > 1 ? parts[1] : "Container"),
                DefinedByBase = inherited != null,
                ParentContainer = component,
            });
        }
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });
        return component;
    }

    private static void SetParent(ElementSave element, string instance, string parent) =>
        SetValue(element, instance + ".Parent", "string", parent);
}
