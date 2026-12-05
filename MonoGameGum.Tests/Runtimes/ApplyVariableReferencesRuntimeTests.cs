using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Gum.GueDeriving;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class ApplyVariableReferencesRuntimeTests : BaseTestClass
{
    public ApplyVariableReferencesRuntimeTests()
    {
        // Ensure no expression evaluator is wired up by default for fallback tests
        ElementSaveExtensions.CustomEvaluateExpression = null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ObjectFinder.Self.GumProjectSave = null;
        Gum.Localization.LocalizationRuntimeState.Current = null;
        base.Dispose();
    }

    #region Helpers

    private static StateSave BuildStateWithVariableReference(
        string referenceString,
        string? sourceObject = null,
        params (string name, object value, string type)[] variables)
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        foreach ((string name, object value, string type) variable in variables)
        {
            state.Variables.Add(new VariableSave
            {
                Name = variable.name,
                Value = variable.value,
                Type = variable.type,
                SetsValue = true
            });
        }

        string listName = sourceObject != null
            ? $"{sourceObject}.VariableReferences"
            : "VariableReferences";

        VariableListSave<string> varRefList = new VariableListSave<string>
        {
            Type = "string",
            Name = listName
        };
        varRefList.Value.Add(referenceString);
        state.VariableLists.Add(varRefList);

        return state;
    }

    #endregion

    #region CommentSkipping

    [Fact]
    public void ApplyVariableReferences_CommentedOutLine_DoesNotApplyToRuntime()
    {
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 0;

        StateSave state = BuildStateWithVariableReference(
            "// X = SourceInstance.X",
            null,
            ("X", 0f, "float"),
            ("SourceInstance.X", 100f, "float"));

        parent.ApplyVariableReferences(state);

        parent.X.ShouldBe(0);
    }

    #endregion

    #region FallbackPath

    [Fact]
    public void ApplyVariableReferences_WithoutCustomEvaluator_FallsBackToRecursiveVariableFinder()
    {
        // CustomEvaluateExpression is null (set in constructor), so this uses the fallback path
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 0;

        StateSave state = BuildStateWithVariableReference(
            "X = SourceInstance.X",
            null,
            ("X", 0f, "float"),
            ("SourceInstance.X", 75f, "float"));

        parent.ApplyVariableReferences(state);

        parent.X.ShouldBe(75f);
    }

    [Fact]
    public void ApplyVariableReferences_WithoutCustomEvaluator_ResolvesStandardElementReference()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        StateSave containerState = new StateSave { Name = "Default", ParentContainer = container };
        containerState.Variables.Add(new VariableSave
        {
            Name = "Width",
            Value = 150f,
            Type = "float",
            SetsValue = true
        });
        container.States.Add(containerState);
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;

        ContainerRuntime parent = new ContainerRuntime();
        parent.Width = 0;

        StateSave state = BuildStateWithVariableReference(
            "Width = Standards/Container.Width",
            null,
            ("Width", 0f, "float"));

        parent.ApplyVariableReferences(state);

        parent.Width.ShouldBe(150f);
    }

    #endregion

    #region InstanceScoped

    [Fact]
    public void ApplyVariableReferences_InstanceScopedReference_AppliesToChildInstance()
    {
        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime child = new ContainerRuntime();
        child.Name = "MyChild";
        child.Tag = new InstanceSave { Name = "MyChild" };
        child.X = 0;
        child.Parent = parent;

        StateSave state = BuildStateWithVariableReference(
            "X = SourceInstance.X",
            sourceObject: "MyChild",
            ("SourceInstance.X", 55f, "float"));

        parent.ApplyVariableReferences(state);

        child.X.ShouldBe(55f);
    }

    [Fact]
    public void ApplyVariableReferences_AtPrefixOnInstanceRow_ResolvesAgainstOwningInstance()
    {
        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime child = new ContainerRuntime();
        child.Name = "MyChild";
        child.Tag = new InstanceSave { Name = "MyChild" };
        child.X = 0;
        child.Parent = parent;

        StateSave state = BuildStateWithVariableReference(
            "X = @Y",
            sourceObject: "MyChild",
            ("MyChild.Y", 77f, "float"));

        parent.ApplyVariableReferences(state);

        child.X.ShouldBe(77f);
    }

    [Theory]
    [InlineData("gum-logo-256")]
    [InlineData("3d icon")]
    [InlineData("Item1")]
    public void ResolveOwnerPrefix_OwnerNameThatIsNotAnIdentifier_IsEncodedAndDecodesBack(string owner)
    {
        // The rewritten expression is parsed as C#, where "gum-logo-256.Index" is a subtraction.
        string rewritten = ElementSaveExtensions.ResolveOwnerPrefix("@Index * 2", owner);

        System.Text.RegularExpressions.Regex.IsMatch(rewritten, @"^[A-Za-z_]\w*\.Index \* 2$").ShouldBeTrue(rewritten);
        ElementSaveExtensions.DecodeOwnerName(rewritten).ShouldBe(owner + ".Index * 2");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyVariableReferences_AtPrefixOnInstanceWithHyphenatedName_ResolvesAgainstOwningInstance(bool useExpressionService)
    {
        if (useExpressionService)
        {
            GumExpressionService.Initialize();
        }
        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime child = new ContainerRuntime();
        child.Name = "my-item";
        child.Tag = new InstanceSave { Name = "my-item" };
        child.Parent = parent;

        StateSave state = BuildStateWithVariableReference(
            "X = @Y",
            sourceObject: "my-item",
            ("my-item.X", 0f, "float"),
            ("my-item.Y", 77f, "float"));

        parent.ApplyVariableReferences(state);

        child.X.ShouldBe(77f);
    }

    [Theory]
    [InlineData("gum-logo-256", true)]
    [InlineData("gum-logo-256", false)]
    [InlineData("3d icon", true)]
    [InlineData("3d icon", false)]
    public void ApplyVariableReferences_RightSideNamesInstanceThatIsNotAnIdentifier_Resolves(string otherName, bool useExpressionService)
    {
        if (useExpressionService)
        {
            GumExpressionService.Initialize();
        }
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 0;

        StateSave state = BuildStateWithVariableReference(
            $"X = {otherName}.Y",
            null,
            ("X", 0f, "float"),
            ($"{otherName}.Y", 77f, "float"));
        state.ParentContainer!.Instances.Add(new InstanceSave { Name = otherName, ParentContainer = state.ParentContainer });

        parent.ApplyVariableReferences(state);

        parent.X.ShouldBe(77f);
    }

    [Theory]
    [InlineData("a-b.Width", "a_x002D_b.Width")]
    [InlineData("x-y.Width + a.Width", "x_x002D_y.Width + a.Width")]
    [InlineData("\"x-y.Width\"", "\"x-y.Width\"")]
    [InlineData("Other.x-y.Width", "Other.x-y.Width")]
    [InlineData("x-yy.Width", "x-yy.Width")]
    [InlineData("x-y-z.Width + x-y.Width", "x_x002D_y_x002D_z.Width + x_x002D_y.Width")]
    public void ResolveOwnerPrefix_InstanceNamesNeedingEncoding_AreEncodedAtTokenBoundaries(string expression, string expected)
    {
        // "a" and "x-y" are also instances; the longer name must win where both match. "a-b" is listed twice.
        string[] instanceNames = { "a", "a-b", "x-y", "x-y-z", "a-b" };

        ElementSaveExtensions.ResolveOwnerPrefix(expression, null, instanceNames).ShouldBe(expected);
    }

    [Theory]
    [InlineData("@Index * 2", "Item1", "Item1.Index * 2")]
    [InlineData("@Child.Prop", "Item1", "Item1.Child.Prop")]
    [InlineData("@Height", null, "Height")]
    [InlineData("@Height", "gum-logo", "gum_x002D_logo.Height")]
    [InlineData("Other.Width", "Item1", "Other.Width")]
    [InlineData("\"@Name\"", "Item1", "\"@Name\"")]
    public void ResolveOwnerPrefix_RewritesOutsideLiteralsOnly(string expression, string? owner, string expected)
    {
        ElementSaveExtensions.ResolveOwnerPrefix(expression, owner).ShouldBe(expected);
    }

    #endregion

    #region MalformedInput

    [Fact]
    public void ApplyVariableReferences_EmptyReferenceString_DoesNotThrow()
    {
        ContainerRuntime parent = new ContainerRuntime();

        StateSave state = BuildStateWithVariableReference("");

        Should.NotThrow(() => parent.ApplyVariableReferences(state));
    }

    [Fact]
    public void ApplyVariableReferences_MalformedLine_DoesNotThrow()
    {
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 5;

        StateSave state = BuildStateWithVariableReference("not a valid reference");

        Should.NotThrow(() => parent.ApplyVariableReferences(state));
        parent.X.ShouldBe(5f);
    }

    #endregion

    #region CompositeColorExpansion

    [Fact]
    public void ApplyVariableReferences_CollapsedColorReference_ExpandsToAllChannels()
    {
        // "Color = Source.Color" must expand to Red/Green/Blue at apply time even though
        // it stays a single collapsed line in VariableReferences.
        SpriteRuntime parent = new SpriteRuntime();
        parent.Red = 0;
        parent.Green = 0;
        parent.Blue = 0;

        StateSave state = BuildStateWithVariableReference(
            "Color = Source.Color",
            null,
            ("Red", 0, "int"),
            ("Green", 0, "int"),
            ("Blue", 0, "int"),
            ("Source.Red", 10, "int"),
            ("Source.Green", 20, "int"),
            ("Source.Blue", 30, "int"));

        parent.ApplyVariableReferences(state);

        parent.Red.ShouldBe(10);
        parent.Green.ShouldBe(20);
        parent.Blue.ShouldBe(30);
    }

    [Fact]
    public void ApplyVariableReferences_CrossNamedCompositeReference_PairsChannelsPositionally()
    {
        // "StrokeColor = Source.FillColor" - different composite names on each side (Stroke vs Fill)
        // that both resolve to the same Color descriptor (Red/Green/Blue order), so channels must
        // pair positionally: StrokeRed = Source.FillRed, etc. - not require identical names.
        RectangleRuntime parent = new RectangleRuntime();
        parent.StrokeRed = 0;
        parent.StrokeGreen = 0;
        parent.StrokeBlue = 0;

        StateSave state = BuildStateWithVariableReference(
            "StrokeColor = Source.FillColor",
            null,
            ("StrokeRed", 0, "int"),
            ("StrokeGreen", 0, "int"),
            ("StrokeBlue", 0, "int"),
            ("Source.FillRed", 10, "int"),
            ("Source.FillGreen", 20, "int"),
            ("Source.FillBlue", 30, "int"));

        parent.ApplyVariableReferences(state);

        parent.StrokeRed.ShouldBe(10);
        parent.StrokeGreen.ShouldBe(20);
        parent.StrokeBlue.ShouldBe(30);
    }

    #endregion

    #region ExpandCompositeReferenceLine

    [Fact]
    public void ExpandCompositeReferenceLine_CrossNamedComposite_PairsChannelsPositionally()
    {
        ScreenSave owner = new ScreenSave { Name = "Owner" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = owner };
        owner.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "DropshadowRed", Value = 0, Type = "int", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "DropshadowGreen", Value = 0, Type = "int", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "DropshadowBlue", Value = 0, Type = "int", SetsValue = true });

        List<string> expanded = ElementSaveExtensions
            .ExpandCompositeReferenceLine("DropshadowColor = Source.FillColor", owner)
            .ToList();

        expanded.ShouldBe(new[]
        {
            "DropshadowRed = Source.FillRed",
            "DropshadowGreen = Source.FillGreen",
            "DropshadowBlue = Source.FillBlue"
        });
    }

    [Fact]
    public void ExpandCompositeReferenceLine_RightSideNotSameCompositeToken_LeavesLineUnchanged()
    {
        // Left is a real Color composite, but the right side's trailing member ("Width") doesn't
        // contain the "Color" token at all - not a composite reference, must not be mangled.
        ScreenSave owner = new ScreenSave { Name = "Owner" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = owner };
        owner.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "Red", Value = 0, Type = "int", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Green", Value = 0, Type = "int", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Blue", Value = 0, Type = "int", SetsValue = true });

        List<string> expanded = ElementSaveExtensions
            .ExpandCompositeReferenceLine("Color = Source.Width", owner)
            .ToList();

        expanded.ShouldBe(new[] { "Color = Source.Width" });
    }

    #endregion

    #region SimpleAssignment

    [Fact]
    public void ApplyVariableReferences_SimpleAssignment_SetsPropertyOnRuntime()
    {
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 0;

        StateSave state = BuildStateWithVariableReference(
            "X = SourceInstance.X",
            null,
            ("X", 0f, "float"),
            ("SourceInstance.X", 42f, "float"));

        parent.ApplyVariableReferences(state);

        parent.X.ShouldBe(42f);
    }

    [Fact]
    public void ApplyVariableReferences_MultipleReferences_AppliesAll()
    {
        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 0;
        parent.Y = 0;

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        state.Variables.Add(new VariableSave { Name = "X", Value = 0f, Type = "float", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Y", Value = 0f, Type = "float", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Source.X", Value = 10f, Type = "float", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Source.Y", Value = 20f, Type = "float", SetsValue = true });

        VariableListSave<string> varRefList = new VariableListSave<string>
        {
            Type = "string",
            Name = "VariableReferences"
        };
        varRefList.Value.Add("X = Source.X");
        varRefList.Value.Add("Y = Source.Y");
        state.VariableLists.Add(varRefList);

        parent.ApplyVariableReferences(state);

        parent.X.ShouldBe(10f);
        parent.Y.ShouldBe(20f);
    }

    #endregion

    #region Ternary

    [Fact]
    public void ApplyVariableReferences_TernaryConditional_AppliesSelectedBranchValue()
    {
        // Locks in that top-level ternary RHS expressions survive the runtime path end-to-end.
        // Regression guard for the SyntaxFactory.ParseExpression switch in
        // GumExpressionService.EvaluateExpression — without it, "Foo ? a : b" parsed as a
        // NullableType + variable declaration and produced no value.
        GumExpressionService.Initialize();

        ContainerRuntime parent = new ContainerRuntime();
        parent.Width = 0;

        StateSave state = BuildStateWithVariableReference(
            "Width = SourceInstance.IsTall ? 200 : 50",
            null,
            ("Width", 0f, "float"),
            ("SourceInstance.IsTall", true, "bool"));

        parent.ApplyVariableReferences(state);

        parent.Width.ShouldBe(200f);
    }

    #endregion

    #region VisibleProperty

    [Fact]
    public void ApplyVariableReferences_BooleanProperty_SetsCorrectly()
    {
        ContainerRuntime parent = new ContainerRuntime();
        parent.Visible = true;

        StateSave state = BuildStateWithVariableReference(
            "Visible = Source.Visible",
            null,
            ("Visible", true, "bool"),
            ("Source.Visible", false, "bool"));

        parent.ApplyVariableReferences(state);

        parent.Visible.ShouldBeFalse();
    }

    #endregion

    #region AbsoluteValues

    [Fact]
    public void ApplyVariableReferences_RightSideReferencesAbsoluteWidthOfSibling_ResolvesLiveLayoutValue()
    {
        // AbsoluteWidth only exists on a live, already-laid-out GraphicalUiElement - it can't be
        // derived from authored StateSave data - so this locks in that the runtime apply path
        // threads the top-level element through to EvaluatedSyntax so it can resolve it.
        GumExpressionService.Initialize();

        ContainerRuntime parent = new ContainerRuntime();
        parent.Width = 0;

        ContainerRuntime source = new ContainerRuntime();
        source.Name = "Source";
        source.Width = 120f;
        source.Parent = parent;

        StateSave state = BuildStateWithVariableReference(
            "Width = Source.AbsoluteWidth",
            null,
            ("Width", 0f, "float"));

        parent.ApplyVariableReferences(state);

        parent.Width.ShouldBe(120f);
    }

    [Fact]
    public void ApplyVariableReferences_RightSideReferencesOwnAbsoluteX_ResolvesLiveLayoutValue()
    {
        GumExpressionService.Initialize();

        ContainerRuntime parent = new ContainerRuntime();
        parent.X = 15f;
        parent.Height = 0;

        StateSave state = BuildStateWithVariableReference(
            "Height = AbsoluteX",
            null,
            ("Height", 0f, "float"));

        parent.ApplyVariableReferences(state);

        parent.Height.ShouldBe(15f);
    }

    #endregion

    #region SiblingIndex

    [Fact]
    public void ApplyVariableReferences_AtIndexOnInstanceRows_ResolvesPositionAmongParentChildren()
    {
        GumExpressionService.Initialize();

        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime[] items = new ContainerRuntime[3];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = new ContainerRuntime();
            items[i].Name = "Item" + i;
            items[i].Tag = new InstanceSave { Name = "Item" + i };
            items[i].Parent = parent;
        }

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        foreach (ContainerRuntime item in items)
        {
            state.Variables.Add(new VariableSave { Name = item.Name + ".X", Value = 0f, Type = "float", SetsValue = true });
            VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = item.Name + ".VariableReferences" };
            list.Value.Add("X = @Index * 10");
            state.VariableLists.Add(list);
        }

        parent.ApplyVariableReferences(state);

        items.Select(item => item.X).ShouldBe(new[] { 0f, 10f, 20f });
    }

    [Fact]
    public void ApplyVariableReferences_AtIndexWithNoParent_CountsOnlyOtherParentlessInstances()
    {
        // Instances with no Parent variable all sit in the containing element's flat list, which
        // also holds nested instances. Only the ones that share the null Parent are siblings.
        GumExpressionService.Initialize();

        ContainerRuntime root = new ContainerRuntime();
        ContainerRuntime first = CreateContained("First", root);
        ContainerRuntime nested = CreateContained("Nested", root);
        nested.Parent = first;
        ContainerRuntime last = CreateContained("Last", root);

        StateSave state = BuildStateWithVariableReference("X = @Index", "Last", ("Last.X", 0f, "float"));

        root.ApplyVariableReferences(state);

        last.X.ShouldBe(1f);

        static ContainerRuntime CreateContained(string name, ContainerRuntime container)
        {
            ContainerRuntime item = new ContainerRuntime();
            item.Name = name;
            item.Tag = new InstanceSave { Name = name };
            item.ElementGueContainingThis = container;
            return item;
        }
    }

    [Fact]
    public void ApplyVariableReferences_AtIndexWhenInstanceAuthorsIndexVariable_UsesAuthoredValue()
    {
        GumExpressionService.Initialize();

        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime item = new ContainerRuntime();
        item.Name = "Item";
        item.Tag = new InstanceSave { Name = "Item" };
        item.Parent = parent;

        StateSave state = BuildStateWithVariableReference(
            "X = @Index",
            "Item",
            ("Item.X", 0f, "float"),
            ("Item.Index", 42f, "float"));

        parent.ApplyVariableReferences(state);

        item.X.ShouldBe(42f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ApplyVariableReferences_ToolPathWithMaterializedScreen_AtIndexResolvesEachInstancePosition(bool useParentContainer)
    {
        // The tool applies references against the element's real materialized tree (ToGraphicalUiElement),
        // where a screen's instances have no Parent GraphicalUiElement unless a Parent variable says so.
        GumExpressionService.Initialize();

        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        StandardElementSave standard = new StandardElementSave { Name = "Container" };
        standard.States.Add(new StateSave { Name = "Default", ParentContainer = standard });
        // Declares Y's type, as every real standard does, so the live re-run after layout casts Index (an int) to it.
        standard.DefaultState!.Variables.Add(new VariableSave { Name = "Y", Type = "float", Value = 0f, SetsValue = true });
        project.StandardElements.Add(standard);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        project.Screens.Add(screen);

        if (useParentContainer)
        {
            screen.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = screen });
        }

        for (int i = 0; i < 3; i++)
        {
            string name = "Item" + i;
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = screen });
            state.Variables.Add(new VariableSave { Name = name + ".Y", Value = 0f, Type = "float", SetsValue = true });
            if (useParentContainer)
            {
                state.Variables.Add(new VariableSave { Name = name + ".Parent", Value = "Holder", Type = "string", SetsValue = true });
            }
            VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = name + ".VariableReferences" };
            list.Value.Add("Y=@Index * 40");
            state.VariableLists.Add(list);
        }

        GraphicalUiElement screenGue = Gum.ElementSaveExtensionMethods.ToGraphicalUiElement(screen);

        screen.ApplyVariableReferences(state, screenGue);

        state.GetValue("Item0.Y").ShouldBe(0f);
        state.GetValue("Item1.Y").ShouldBe(40f);
        state.GetValue("Item2.Y").ShouldBe(80f);
    }

    #endregion

    #region LocalizationValues

    [Fact]
    public void ApplyVariableReferences_RightSideReferencesLocalizationCurrentLanguage_ResolvesLanguageIndex()
    {
        // Locks in the runtime-apply plumbing the tool's own rebuild path relies on
        // (WireframeObjectManager.RefreshAll -> RootGue.ApplyVariableReferences): the
        // GraphicalUiElement overload must thread through to EvaluatedSyntax's
        // global::Localization.CurrentLanguage resolution the same as any other reference.
        GumExpressionService.Initialize();

        Gum.Localization.LocalizationService localizationService = new() { CurrentLanguage = 2 };
        Gum.Localization.LocalizationRuntimeState.Current = localizationService;

        ContainerRuntime parent = new ContainerRuntime();
        parent.Width = 0;

        StateSave state = BuildStateWithVariableReference(
            "Width = global::Localization.CurrentLanguage",
            null,
            ("Width", 0f, "float"));

        parent.ApplyVariableReferences(state);

        parent.Width.ShouldBe(2f);
    }

    #endregion
}
