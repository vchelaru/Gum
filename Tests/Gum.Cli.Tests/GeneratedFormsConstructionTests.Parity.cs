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
        return (fullyInCode, BuildByNameWithoutGeneratedClasses(generated, ParityCardName));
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
    // A by-name build creates its root with layout live (3 layouts). A Gum Forms constructor creates its root
    // suspended (#8615); a legacy root is the runtime, so its creation still runs them.
    [Theory]
    [InlineData(OutputLibrary.GumForms, 4, 7)]
    [InlineData(OutputLibrary.MonoGame, 7, 7)]
    public void FullyInCode_Constructor_LaysOutOnceAtTheEnd_WithTheSameResult(OutputLibrary outputLibrary,
        int expectedFullyInCodeLayouts, int expectedByNameLayouts)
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
        GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, ParityCardName);
        int byNameLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        fullyInCodeLayouts.ShouldBe(expectedFullyInCodeLayouts);
        byNameLayouts.ShouldBe(expectedByNameLayouts);
        DescribeTree(fullyInCode).ShouldBe(DescribeTree(byName));

        // A build that throws must not leave layout suspended for every later build on the thread.
        Should.Throw<TargetInvocationException>(() => ConstructWithDefaults(generated, "ThrowingParityCard"));
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8635. The by-name build must not reuse the generated class: legacy runtime codegen registers it for
    // the element name and its constructor builds the whole element, so BuildElement then skips
    // SetGraphicalUiElement and the comparison would check generated code against itself.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RowReadingALaidOutValue_ReadsItAfterTheFinalLayout(OutputLibrary outputLibrary)
    {
        WithGumExpressions(() =>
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
            GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, ParityCardType(outputLibrary)));
            GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, ParityCardName);

            Child(byName, "Mirror").Width.ShouldBe(40f);
            Child(fullyInCode, "Mirror").Width.ShouldBe(Child(byName, "Mirror").Width);
        });
    }

    // #8635: an inner generated constructor runs while the outer one has layout suspended, so it never
    // re-evaluates its own laid-out rows; the outer call has to reach them through ContainedElements.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_NestedComponentRowReadingALaidOutValue_ReadsItAfterTheOuterFinalLayout(OutputLibrary outputLibrary)
    {
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            {
                ComponentSave inner = AddComponent(project, "Elements/LiveInner", "Container", ("Source", "Container"));
                inner.Instances.Add(new InstanceSave { Name = "Mirror", BaseType = "Container", ParentContainer = inner });
                SetValue(inner, "Source.Width", "float", 40f);
                VariableListSave<string> rows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
                rows.Value.Add("Mirror.Width = Source.AbsoluteWidth");
                inner.DefaultState!.VariableLists.Add(rows);
                AddComponent(project, "Elements/LiveOuter", "Container", ("Nested", "Elements/LiveInner"));
            });
            LoadProjectForFindByName();
            string outerType = outputLibrary == OutputLibrary.GumForms ? "LiveOuter" : "LiveOuterRuntime";
            GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, outerType));
            GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, "Elements/LiveOuter");

            Child(Child(byName, "Nested"), "Mirror").Width.ShouldBe(40f);
            Child(Child(fullyInCode, "Nested"), "Mirror").Width.ShouldBe(Child(Child(byName, "Nested"), "Mirror").Width);
        });
    }

    // Only Gum.Expressions resolves a row reading AbsoluteWidth.
    private static void WithGumExpressions(Action test)
    {
        var previousEvaluator = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression;
        var previousAllBranches = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches;
        try
        {
            global::Gum.Expressions.GumExpressionService.Initialize();
            test();
        }
        finally
        {
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression = previousEvaluator;
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches = previousAllBranches;
        }
    }

    // A by-name build through SetGraphicalUiElement, with no generated class standing in for any element.
    private static GraphicalUiElement BuildByNameWithoutGeneratedClasses(Assembly generated, string elementName)
    {
        RemoveRegistrationsOutsideGumRuntime();
        // A generated type registered before the project loaded kept the Forms runtime types from registering
        // (they do not overwrite), so register them now, as a game without generated code has them.
        MonoGameGum.GetType("Gum.Forms.FormsUtilities", throwOnError: true)!
            .GetMethod("RegisterFromFileFormRuntimeDefaults", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);
        GraphicalUiElement byName = BuildByReference(elementName);
        foreach (GraphicalUiElement visual in new[] { byName }.Concat(byName.ContainedElements))
        {
            GumRuntimeAssemblies.ShouldContain(visual.GetType().Assembly, visual.Name);
        }
        return byName;
    }

    private static Assembly[] GumRuntimeAssemblies => new[] { typeof(GraphicalUiElement).Assembly, MonoGameGum };

    // A type or factory registered by any generated assembly (this test's or an earlier test's; a factory is its
    // RegisterRuntimeType template, which picks the root runtime itself) or by a test lambda would run generated or test
    // code in place of the by-name build, so only the runtime's own registrations stay. A factory wins over a type.
    private static void RemoveRegistrationsOutsideGumRuntime()
    {
        Assembly[] kept = GumRuntimeAssemblies;
        global::GumRuntime.ElementSaveExtensions.UnregisterGueInstantiationTypes(type => !kept.Contains(type.Assembly));
        Type registryType = typeof(GraphicalUiElement).Assembly.GetType("Gum.ElementTypeRegistry", throwOnError: true)!;
        object registry = registryType.GetProperty("Base", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var factories = (System.Collections.Generic.Dictionary<string, Func<GraphicalUiElement>>)registryType
            .GetField("_funcs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!;
        foreach (string name in factories.Where(pair => !kept.Contains(pair.Value.Method.DeclaringType!.Assembly))
            .Select(pair => pair.Key).ToList())
        {
            factories.Remove(name);
        }
    }

    // A by-name build in which each legacy generated class builds its element, registered as a factory so it wins
    // over whatever an earlier test registered for the same name.
    private GraphicalUiElement BuildByNameWithGeneratedClasses(Assembly generated, string elementName)
    {
        System.Text.RegularExpressions.Regex registration = new System.Text.RegularExpressions.Regex(
            @"RegisterGueInstantiationType\(""([^""]+)"", typeof\((\w+)\)\)");
        foreach (string file in Directory.GetFiles(_generatedDirectory, "*.Generated.cs", SearchOption.AllDirectories))
        {
            foreach (System.Text.RegularExpressions.Match match in registration.Matches(File.ReadAllText(file)))
            {
                string className = match.Groups[2].Value;
                global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiation(match.Groups[1].Value,
                    () => (GraphicalUiElement)ConstructWithDefaults(generated, className));
            }
        }
        return BuildByReference(elementName);
    }

    private const string ParityHostName = "Elements/ParityHost";

    // A component derived from another generated component, holding a nested component whose instance
    // reads a sibling through a reference row, and a Forms button.
    private static void AddParityHost(GumProjectSave project)
    {
        ComponentSave inner = AddComponent(project, "Elements/ParityInner", "Container", ("Label", "Text"));
        SetValue(inner, "Width", "float", 80f);

        ComponentSave hostBase = AddComponent(project, "Elements/ParityHostBase", "Container", ("BaseChild", "Container"));
        SetValue(hostBase, "ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
        SetValue(hostBase, "Width", "float", 120f);
        SetValue(hostBase, "BaseChild.Width", "float", 30f);

        ComponentSave host = AddComponent(project, ParityHostName, "Elements/ParityHostBase", ("Src", "Container"));
        host.Instances.Add(new InstanceSave { Name = "Nested", BaseType = "Elements/ParityInner", ParentContainer = host });
        host.Instances.Add(new InstanceSave { Name = "Btn", BaseType = "Controls/ButtonStandard", ParentContainer = host });
        // The source starts at a different value than the target, so an unapplied row shows.
        SetValue(host, "Src.Width", "float", 55f);
        SetValue(host, "Btn.Width", "float", 90f);
        VariableListSave<string> rows = new VariableListSave<string> { Name = "Nested.VariableReferences", Type = "string" };
        rows.Value.Add("Width = Src.Width");
        host.DefaultState!.VariableLists.Add(rows);
    }

    private (GraphicalUiElement FullyInCode, GraphicalUiElement ByName, int FullyInCodeLayouts, int ByNameLayouts)
        BuildParityHostBothWays(OutputLibrary outputLibrary, bool byNameUsesGeneratedClasses = false)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddParityHost);
        LoadProjectForFindByName();
        string typeName = outputLibrary == OutputLibrary.GumForms ? "ParityHost" : "ParityHostRuntime";
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, typeName));
        int fullyInCodeLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;
        before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement byName = byNameUsesGeneratedClasses
            ? BuildByNameWithGeneratedClasses(generated, ParityHostName)
            : BuildByNameWithoutGeneratedClasses(generated, ParityHostName);
        int byNameLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;
        return (fullyInCode, byName, fullyInCodeLayouts, byNameLayouts);
    }

    // #8633 (1)
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RowIntoANestedComponentInstance_AppliesAtConstruction(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName, _, _) = BuildParityHostBothWays(outputLibrary);

        Child(byName, "Nested").Width.ShouldBe(55f);
        Child(fullyInCode, "Nested").Width.ShouldBe(Child(byName, "Nested").Width);
    }

    // #8633 (2): a hidden child keeps the position of its last layout (layout of hidden children is deferred,
    // #6307), so the two builds differ only while the focus indicator is hidden. Shown, it is laid out the same.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_ButtonFocusIndicator_IsPlacedLikeByNameOnceShown(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName, _, _) = BuildParityHostBothWays(outputLibrary);

        GraphicalUiElement byNameIndicator = Child(Child(byName, "Btn"), "FocusedIndicator");
        GraphicalUiElement fullyInCodeIndicator = Child(Child(fullyInCode, "Btn"), "FocusedIndicator");
        byNameIndicator.Visible = true;
        fullyInCodeIndicator.Visible = true;
        fullyInCodeIndicator.AbsoluteTop.ShouldBe(byNameIndicator.AbsoluteTop);
    }

    // #8633 (3), #8615: only an instance name names a visual, so neither build names a standalone root.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_Root_HasNoNameLikeByName(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName) = BuildParityCardBothWays(outputLibrary);

        byName.Name.ShouldBeNullOrEmpty();
        fullyInCode.Name.ShouldBeNullOrEmpty();
    }

    // #8633 (4)
    // Gum Forms: the by-name build creates its root with layout live (3 more layouts, #8615). Legacy: the by-name
    // build still runs the generated classes (circular), because a real by-name build lays out fewer times than the
    // legacy constructor (#8698); the de-circularized row is on that issue's branch.
    [Theory]
    [InlineData(OutputLibrary.GumForms, 9, 12)]
    [InlineData(OutputLibrary.MonoGame, null, null)]
    public void FullyInCode_DerivedClass_LaysOutLikeByName(OutputLibrary outputLibrary,
        int? expectedFullyInCodeLayouts, int? expectedByNameLayouts)
    {
        (GraphicalUiElement fullyInCode, GraphicalUiElement byName, int fullyInCodeLayouts, int byNameLayouts) =
            BuildParityHostBothWays(outputLibrary, byNameUsesGeneratedClasses: outputLibrary == OutputLibrary.MonoGame);

        if (expectedFullyInCodeLayouts is int expectedFullyInCode && expectedByNameLayouts is int expectedByName)
        {
            fullyInCodeLayouts.ShouldBe(expectedFullyInCode);
            byNameLayouts.ShouldBe(expectedByName);
        }
        else
        {
            fullyInCodeLayouts.ShouldBe(byNameLayouts);
        }
        DescribeTree(fullyInCode).ShouldBe(DescribeTree(byName));
    }

    // #8615: a Gum Forms root is created with layout suspended, so the constructor runs only the final
    // layout: as many real layouts as one UpdateLayout on the finished root.
    [Fact]
    public void FullyInCode_Constructor_CreatesTheRootWithLayoutSuspended()
    {
        OutputLibrary outputLibrary = OutputLibrary.GumForms;
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
            AddComponent(project, "Elements/BareCard", "Container", ("Child", "Container")));
        LoadProjectForFindByName();
        string typeName = "BareCard";
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        GraphicalUiElement visual = RootVisual(ConstructWithDefaults(generated, typeName));
        int constructorLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;
        before = GraphicalUiElement.UpdateLayoutCallCount;
        visual.UpdateLayout();
        int finalLayouts = GraphicalUiElement.UpdateLayoutCallCount - before;

        constructorLayouts.ShouldBe(finalLayouts);
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8615: root creation that throws restores the layout flag. A ContainerRuntime declared in the
    // component's own namespace takes the place of Gum's in the generated root creation.
    [Fact]
    public void FullyInCode_RootCreationThrows_RestoresLayoutSuspension()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms,
            editProject: project => AddComponent(project, "Throwing/ThrowingRoot", "Container", ("Child", "Text")),
            afterCodegen: () =>
            {
                string generatedFile = Directory.GetFiles(_generatedDirectory, "ThrowingRoot.Generated.cs", SearchOption.AllDirectories).Single();
                string namespaceName = File.ReadAllLines(generatedFile).First(line => line.StartsWith("namespace "))
                    .Substring("namespace ".Length).TrimEnd(';', ' ', '{');
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(generatedFile)!, "ThrowingContainerRuntime.cs"),
                    $"namespace {namespaceName}\n{{\n" +
                    "class ContainerRuntime : global::Gum.GueDeriving.ContainerRuntime\n{\n" +
                    "    public ContainerRuntime() => throw new System.InvalidOperationException(\"root\");\n}\n}\n");
            });
        LoadProjectForFindByName();

        Should.Throw<TargetInvocationException>(() => ConstructWithDefaults(generated, "ThrowingRoot"));
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8615: a root sized by its children, holding a nested generated component, ends where a by-name
    // build puts it.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RootSizedByChildrenWithNestedComponent_MatchesByName(OutputLibrary outputLibrary)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
        {
            ComponentSave inner = AddComponent(project, "Elements/SizedInner", "Container", ("Box", "Container"));
            SetValue(inner, "Width", "float", 0f);
            SetValue(inner, "WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToChildren);
            SetValue(inner, "Box.Width", "float", 70f);

            ComponentSave outer = AddComponent(project, "Elements/SizedOuter", "Container", ("Nested", "Elements/SizedInner"));
            outer.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = outer });
            SetValue(outer, "ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
            SetValue(outer, "Width", "float", 10f);
            SetValue(outer, "WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToChildren);
            SetValue(outer, "Height", "float", 5f);
            SetValue(outer, "HeightUnits", "DimensionUnitType", DimensionUnitType.RelativeToChildren);
            SetValue(outer, "Title.Text", "string", "Hello");
        });
        LoadProjectForFindByName();
        string outerType = outputLibrary == OutputLibrary.GumForms ? "SizedOuter" : "SizedOuterRuntime";
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, outerType));
        GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, "Elements/SizedOuter");

        // Sized by its children: wider than its own 10.
        byName.GetAbsoluteWidth().ShouldBeGreaterThan(80f);
        foreach ((GraphicalUiElement generatedVisual, GraphicalUiElement byNameVisual) in new[]
        {
            (fullyInCode, byName),
            (Child(fullyInCode, "Nested"), Child(byName, "Nested")),
            (Child(fullyInCode, "Title"), Child(byName, "Title")),
        })
        {
            generatedVisual.GetAbsoluteWidth().ShouldBe(byNameVisual.GetAbsoluteWidth(), byNameVisual.Name);
            generatedVisual.GetAbsoluteHeight().ShouldBe(byNameVisual.GetAbsoluteHeight(), byNameVisual.Name);
            generatedVisual.AbsoluteTop.ShouldBe(byNameVisual.AbsoluteTop, byNameVisual.Name);
        }
        DescribeTree(fullyInCode).ShouldBe(DescribeTree(byName));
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
