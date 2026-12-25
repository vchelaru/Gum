using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Localization;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Without Gum.Expressions a row may apply one operator (+, -, * or /) and one number to a plain read
/// (<c>MaxHeight = CanvasHeight - 50</c>). It must give exactly what Gum.Expressions (and so the tool) gives; any other
/// shape still needs the package.
/// </summary>
public class PlainReferenceConstantTests : BaseTestClass
{
    private readonly float _oldCanvasHeight = GraphicalUiElement.CanvasHeight;
    private readonly List<string> _errors = new List<string>();

    public PlainReferenceConstantTests()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    private void Record(string message)
    {
        if (message.StartsWith("Variable reference"))
        {
            _errors.Add(message);
        }
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= Record;
        GraphicalUiElement.CanvasHeight = _oldCanvasHeight;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        base.Dispose();
    }

    private static (GraphicalUiElement Root, GraphicalUiElement Source, GraphicalUiElement Target) Build(bool useExpressions,
        string row, params (string Name, object Value)[] stored)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, row);
        foreach ((string name, object value) in stored)
        {
            component.DefaultState!.Variables.Add(new VariableSave
            {
                Name = name, Type = value is int ? "int" : "float", Value = value, SetsValue = true
            });
        }
        GraphicalUiElement root = component.ToGraphicalUiElement();
        return (root, root.GetGraphicalUiElementByName("Source")!, root.GetGraphicalUiElementByName("Target")!);
    }

    private static object? Read(GraphicalUiElement element, string name)
    {
        element.TryGetPropertyExact(name, out object? value);
        return value;
    }

    // Each row applies without the package and gives the value the package gives.
    [Theory]
    [InlineData("X = Source.X - 50", "X", 120f)]
    [InlineData("X = Source.X-50", "X", 120f)]
    [InlineData("X = Source.X + 50", "X", 120f)]
    [InlineData("X = Source.X + 0.1", "X", 0.2f)]
    [InlineData("X = Source.X - 0.3f", "X", 0.7f)]
    [InlineData("X = Source.X + 16777219", "X", 3f)]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells + 2", "AutoGridHorizontalCells", 3)]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells - 1", "AutoGridHorizontalCells", 3)]
    [InlineData("X = Source.X * 2", "X", 120f)]
    [InlineData("X = Source.X*0.1", "X", 0.7f)]
    [InlineData("X = Source.X * 0.3f", "X", 0.7f)]
    [InlineData("X = Source.X / 3", "X", 10f)]
    [InlineData("X = Source.X/3", "X", 10f)]
    [InlineData("X = Source.X / 0.1", "X", 0.9f)]
    [InlineData("X = Source.X / 0.3f", "X", 1f)]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells * 2", "AutoGridHorizontalCells", 3)]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells * 2147483647", "AutoGridHorizontalCells", 3)]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells / 2", "AutoGridHorizontalCells", 7)]
    public void Create_ReadWithOneOperatorAndNumber_MatchesGumExpressions(string row, string variable, object sourceValue)
    {
        object stored = sourceValue is int ? 9 : (object)7f;
        var without = Build(false, row, ("Source." + variable, sourceValue), ("Target." + variable, stored));
        object? plain = Read(without.Target, variable);
        var with = Build(true, row, ("Source." + variable, sourceValue), ("Target." + variable, stored));
        object? evaluated = Read(with.Target, variable);

        _errors.ShouldBeEmpty();
        plain.ShouldNotBe(stored);
        plain.ShouldBe(evaluated);
    }

    [Theory]
    [InlineData(false, "X = Source.X - 50", 250f)]
    [InlineData(true, "X = Source.X - 50", 250f)]
    [InlineData(false, "X = Source.X * 2", 600f)]
    [InlineData(true, "X = Source.X * 2", 600f)]
    [InlineData(false, "X = Source.X / 4", 75f)]
    [InlineData(true, "X = Source.X / 4", 75f)]
    public void LiveUpdate_SourceChanged_TargetFollowsWithTheConstant(bool useExpressions, string row, float expected)
    {
        var lay = Build(useExpressions, row, ("Source.X", 120f), ("Target.X", 7f));

        lay.Source.X = 300;

        lay.Target.X.ShouldBe(expected);
    }

    // A division by zero keeps the value and is reported once, in the package's words, at creation and after a live update.
    [Theory]
    [InlineData("X = Source.X / 0")]
    [InlineData("X = Source.X / 0.0")]
    [InlineData("X = Source.X / 0f")]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells / 0")]
    public void DivideByZero_KeepsTheValueAndReportsLikeGumExpressions(string row)
    {
        (string Name, object Value)[] stored = { ("Source.X", 120f), ("Target.X", 7f),
            ("Source.AutoGridHorizontalCells", 3), ("Target.AutoGridHorizontalCells", 9) };
        var with = Build(true, row, stored);
        with.Source.X = 300;
        with.Source.AutoGridHorizontalCells = 4;
        string[] evaluatedErrors = _errors.ToArray();
        _errors.Clear();

        var without = Build(false, row, stored);
        without.Source.X = 300;
        without.Source.AutoGridHorizontalCells = 4;

        without.Target.X.ShouldBe(7f);
        without.Target.AutoGridHorizontalCells.ShouldBe(9);
        _errors.Count.ShouldBe(1);
        _errors[0].ShouldContain("divides by zero");
        _errors.ShouldBe(evaluatedErrors);
    }

    // The data overload (the one the tool runs, with the package) writes the same value into the state.
    [Theory]
    [InlineData("X = Source.X / 3")]
    [InlineData("X = Source.X * 0.1")]
    [InlineData("X = Source.X - 50")]
    public void ApplyToState_OneOperatorAndNumber_MatchesGumExpressions(string row)
    {
        object? Apply(bool useExpressions)
        {
            GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
            ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, row);
            VariableReferenceLiveReadTests.Store(component.DefaultState!, "Source.X", 10f);
            VariableReferenceLiveReadTests.Store(component.DefaultState!, "Target.X", 7f);
            component.ApplyVariableReferences(component.DefaultState!);
            return VariableReferenceLiveReadTests.StoredValue(component, "Target.X");
        }

        object? plain = Apply(false);
        object? evaluated = Apply(true);

        _errors.ShouldBeEmpty();
        plain.ShouldNotBe(7f);
        plain.ShouldBe(evaluated);
    }

    [Fact]
    public void CanvasHeight_Resized_TargetFollowsWithTheConstant()
    {
        var lay = Build(false, "Height = GraphicalUiElement.CanvasHeight - 50");
        GraphicalUiElement.CanvasHeight = 400;
        lay.Root.UpdateLayout();
        lay.Target.Height.ShouldBe(350f);

        GraphicalUiElement.CanvasHeight = 480;
        lay.Root.UpdateLayout();

        lay.Target.Height.ShouldBe(430f);
    }

    [Fact]
    public void AbsoluteX_SourceMoved_TargetFollowsWithTheConstant()
    {
        var lay = Build(false, "X = Source.AbsoluteX + 10", ("Target.X", 7f));
        lay.Source.X = 40;
        lay.Root.UpdateLayout();
        lay.Target.X.ShouldBe(50f);

        lay.Source.X = 55;
        lay.Root.UpdateLayout();

        lay.Target.X.ShouldBe(65f);
    }

    [Fact]
    public void Index_SiblingInserted_TargetFollowsWithTheConstant()
    {
        var lay = Build(false, "AutoGridHorizontalCells = @Index + 1");
        lay.Target.AutoGridHorizontalCells.ShouldBe(2);

        lay.Root.Children.Insert(0, new ContainerRuntime());

        lay.Target.AutoGridHorizontalCells.ShouldBe(3);
    }

    [Fact]
    public void CurrentLanguage_Switched_TargetFollowsWithTheConstant()
    {
        LocalizationService localization = new LocalizationService();
        localization.AddDatabase(
            new Dictionary<string, string[]> { { "Greeting", new[] { "Hello", "Hola", "Bonjour" } } },
            new List<string> { "English", "Spanish", "French" });
        localization.CurrentLanguage = 1;
        CustomSetPropertyOnRenderable.LocalizationService = localization;
        var lay = Build(false, "AutoGridHorizontalCells = global::Localization.CurrentLanguage + 1");
        lay.Root.AddToRoot();
        lay.Target.AutoGridHorizontalCells.ShouldBe(2);

        localization.CurrentLanguage = 2;

        lay.Target.AutoGridHorizontalCells.ShouldBe(3);
    }

    // A sum beyond float is refused as a NaN or infinity is for a plain read (#6457); the package refuses its cast.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_SumBeyondFloat_KeepsTheValueAndReports(bool useExpressions)
    {
        var lay = Build(useExpressions, "X = Source.X + 340000000000000000000000000000000000000.0",
            ("Source.X", float.MaxValue), ("Target.X", 7f));

        lay.Target.X.ShouldBe(7f);
        _errors.Count.ShouldBe(1);
    }

    // A '/' followed by a name continues an element path; followed by a number or a space it divides.
    [Theory]
    [InlineData("Components/Folder/Styles.X", false, null, '\0')]
    [InlineData("Components/Folder/Styles.X / 2", true, "Components/Folder/Styles.X", '/')]
    [InlineData("Screens/Main/Folder.Inst.X/3", true, "Screens/Main/Folder.Inst.X", '/')]
    [InlineData("Source.X\t-\t50", true, "Source.X", '-')]
    public void TryParsePlainConstant_SlashAndWhitespace_SplitsTheReadFromTheOperator(string right, bool parses,
        string? expectedRead, char expectedOperator)
    {
        bool result = ElementSaveExtensions.TryParsePlainConstant(right, out string read, out ElementSaveExtensions.PlainArithmetic arithmetic);

        result.ShouldBe(parses);
        if (parses)
        {
            read.ShouldBe(expectedRead);
            arithmetic.Operator.ShouldBe(expectedOperator);
        }
    }

    // A tab around the operator applies like a space, with the package's value.
    [Fact]
    public void Create_TabAroundTheOperator_MatchesGumExpressions()
    {
        string row = "X = Source.X\t- 50";
        var without = Build(false, row, ("Source.X", 120f), ("Target.X", 7f));
        var with = Build(true, row, ("Source.X", 120f), ("Target.X", 7f));

        _errors.ShouldBeEmpty();
        without.Target.X.ShouldBe(70f);
        with.Target.X.ShouldBe(70f);
    }

    // An int read into a float variable is a type mismatch without the package, as for a plain read; the package
    // converts it.
    [Fact]
    public void Create_IntReadWithAConstantIntoAFloat_ReportsTheMismatchWithoutThePackage()
    {
        string row = "Width = Source.AutoGridHorizontalCells * 2";
        var with = Build(true, row, ("Source.AutoGridHorizontalCells", 3), ("Target.Width", 7f));
        with.Target.Width.ShouldBe(6f);
        _errors.ShouldBeEmpty();

        var without = Build(false, row, ("Source.AutoGridHorizontalCells", 3), ("Target.Width", 7f));

        without.Target.Width.ShouldBe(7f);
        _errors.ShouldBe(new[]
        {
            "Variable reference 'Width = Source.AutoGridHorizontalCells * 2' was not applied in Lay (Container): " +
            "Source.AutoGridHorizontalCells * 2 is an int and Target.Width is a float. Add the Gum.Expressions package " +
            "and call GumExpressionService.Initialize() to convert between them. Target.Width keeps its current value."
        });
    }

    // Every other shape needs the package, exactly as before: the value is kept and one report says so.
    [Theory]
    [InlineData("X = 50 + Source.X")]
    [InlineData("X = -Source.X")]
    [InlineData("X = Source.X - -50")]
    [InlineData("X = Source.X + +50")]
    [InlineData("X = Source.X - 50 - 10")]
    [InlineData("X = (Source.X - 50)")]
    [InlineData("X = Source.X * 2 + 1")]
    [InlineData("X = Source.X / -2")]
    [InlineData("X = Source.X % 2")]
    [InlineData("X = Source.X/Source.Y")]
    [InlineData("X = Source.X ** 2")]
    [InlineData("X = Source.X - 1e3")]
    [InlineData("X = Source.X - 50,5")]
    [InlineData("X = Source.X - .5")]
    [InlineData("X = Source.X - 5.")]
    [InlineData("X = Source.X - 50d")]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells + 0.5")]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells * 0.5")]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells / 2f")]
    [InlineData("AutoGridHorizontalCells = Source.AutoGridHorizontalCells + 2147483648")]
    public void Create_OtherShapes_StillNeedGumExpressions(string row)
    {
        var lay = Build(false, row, ("Source.X", 120f), ("Target.X", 7f),
            ("Source.AutoGridHorizontalCells", 3), ("Target.AutoGridHorizontalCells", 9));

        lay.Target.X.ShouldBe(7f);
        lay.Target.AutoGridHorizontalCells.ShouldBe(9);
        _errors.Count.ShouldBe(1);
        _errors[0].ShouldContain("Add the Gum.Expressions package");
    }

    // A bool read plus a number is no number: it needs the package, which refuses it too.
    [Fact]
    public void Create_ConstantOnABoolRead_NeedsGumExpressions()
    {
        var lay = Build(false, "X = Source.Visible + 1", ("Target.X", 7f));

        lay.Target.X.ShouldBe(7f);
        _errors.Count.ShouldBe(1);
        _errors[0].ShouldContain("Add the Gum.Expressions package");
    }

    // Other.X is 15. A path is found after every operator, with and without spaces, and its element is recorded as read.
    [Theory]
    [InlineData("Components/Other.X", 15f)]
    [InlineData("global::Components/Other.X", 15f)]
    [InlineData("Source.X>100?Components/Other.X:1", 15f)]
    [InlineData("Source.X > 100 ? Components/Other.X : 1", 15f)]
    [InlineData("Source.X<100?1:Components/Other.X", 15f)]
    [InlineData("Source.X < 100 ? 1 : Components/Other.X", 15f)]
    [InlineData("(Components/Other.X)", 15f)]
    [InlineData("( Components/Other.X )", 15f)]
    [InlineData("Max(1,Components/Other.X)", 15f)]
    [InlineData("Max(1, Components/Other.X)", 15f)]
    [InlineData("-Components/Other.X", -15f)]
    [InlineData("- Components/Other.X", -15f)]
    [InlineData("Source.X-Components/Other.X", 105f)]
    [InlineData("Source.X>100&&!Components/Other.Visible?1:2", 2f)]
    [InlineData("Source.X > 100 && ! Components/Other.Visible ? 1 : 2", 2f)]
    public void Create_ElementPathAfterAnOperator_IsReadWithThePackage(string right, float expected)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: true);
        ComponentSave other = VariableReferenceLiveReadTests.NewComponent(project, "Other", "Container", false, null);
        other.DefaultState!.SetValue("X", 15f, "float");
        other.DefaultState.SetValue("Visible", true, "bool");
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, "X = " + right);
        component.DefaultState!.SetValue("Source.X", 120f, "float");
        component.DefaultState.SetValue("Target.X", 7f, "float");

        component.ToGraphicalUiElement().GetGraphicalUiElementByName("Target")!.X.ShouldBe(expected);
        VariableReferenceGraph.GetForState(component, component.DefaultState).OrderedRows[0].ElementReads.Count.ShouldBe(1);
        _errors.ShouldBeEmpty();
    }

    // The package cannot read a path that lacks Components/, so the row does not ask for it.
    [Fact]
    public void Create_ElementPathWithoutItsFolder_DoesNotAskForThePackage()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: false);
        VariableReferenceLiveReadTests.NewComponent(project, "Folder/Other", "Container", false, null);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, "X = Folder/Other.X");
        component.DefaultState!.SetValue("Target.X", 7f, "float");

        component.ToGraphicalUiElement().GetGraphicalUiElementByName("Target")!.X.ShouldBe(7f);
        _errors.ShouldBeEmpty();
    }

    // A missing variable stays silent, with or without a constant.
    [Fact]
    public void Create_ConstantOnAMissingVariable_IsSilent()
    {
        var lay = Build(false, "X = Source.NoSuchThing + 1", ("Target.X", 7f));

        lay.Target.X.ShouldBe(7f);
        _errors.ShouldBeEmpty();
    }

    // The ! of a bool row and a constant do not combine, so the row is an expression.
    [Fact]
    public void Create_NegationPlusConstant_IsReported()
    {
        var lay = Build(false, "X = !Source.X + 1", ("Source.X", 120f), ("Target.X", 7f));

        lay.Target.X.ShouldBe(7f);
        _errors.ShouldHaveSingleItem().ShouldContain("is an expression");
    }
}
