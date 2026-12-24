using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Localization;
using Gum.Managers;
using Gum.Wireframe;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace GumExpressions.Tests;

public class EvaluatedSyntaxTests : BaseTestClass
{
    #region Helpers

    private static EvaluatedSyntax Evaluate(string expression, StateSave state, GraphicalUiElement? liveRoot = null)
    {
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(expression);
        // Parse as an expression (matches GumExpressionService) so top-level ternaries are not
        // mis-parsed as nullable variable declarations.
        Microsoft.CodeAnalysis.SyntaxNode syntax = Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseExpression(csharp);
        return EvaluatedSyntax.FromSyntaxNode(syntax, state, liveRoot: liveRoot);
    }

    private static StateSave BuildState(params (string name, object value, string type)[] variables)
    {
        StateSave state = new StateSave();
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        state.ParentContainer = screen;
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

        return state;
    }

    #endregion

    #region Arithmetic

    [Fact]
    public void FromSyntaxNode_AdditionOfFloats_ReturnsSumAsFloat()
    {
        StateSave state = BuildState(
            ("Instance.Width", 100f, "float"),
            ("Instance.Height", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width + Instance.Height", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(150f);
    }

    [Fact]
    public void FromSyntaxNode_AdditionOfInts_ReturnsSumAsInt()
    {
        StateSave state = BuildState(
            ("Instance.Red", 100, "int"),
            ("Instance.Green", 55, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Red + Instance.Green", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(155);
    }

    [Fact]
    public void FromSyntaxNode_DivisionByConstant_ReturnsDividedValue()
    {
        StateSave state = BuildState(("Instance.Width", 200f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width / 2", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(100f);
    }

    [Fact]
    public void FromSyntaxNode_DivisionByZero_ReturnsNullValue()
    {
        StateSave state = BuildState(
            ("Instance.Width", 100f, "float"),
            ("Instance.Height", 0f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width / Instance.Height", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_DivisionByZeroInt_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Width", 100, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Width / 0", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_Modulo_ReturnsRemainder()
    {
        StateSave state = BuildState(("Instance.Index", 10, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Index % 4", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(2);
    }

    [Fact]
    public void FromSyntaxNode_ModuloOfFloats_ReturnsRemainder()
    {
        StateSave state = BuildState(("Instance.Width", 10.5f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width % 4", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(2.5f);
    }

    [Fact]
    public void FromSyntaxNode_ModuloByZeroInt_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Index", 10, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Index % 0", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_ModuloByZeroFloat_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Width", 10f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width % 0", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_ModuloInsideTernaryCondition_PicksBranch()
    {
        StateSave state = BuildState(("Instance.Index", 8, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Index % 4 == 0 ? \"Even\" : \"Odd\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("Even");
    }

    [Fact]
    public void FromSyntaxNode_DivisionOfTwoVariables_ReturnsDividedValue()
    {
        StateSave state = BuildState(
            ("Instance.Width", 200f, "float"),
            ("Instance.Height", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width / Instance.Height", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(4f);
    }

    [Fact]
    public void FromSyntaxNode_DivisionWithParentheses_ReturnsDividedValue()
    {
        StateSave state = BuildState(
            ("Instance.Width", 100f, "float"),
            ("Instance.Margin", 20f, "float"));

        EvaluatedSyntax result = Evaluate("(Instance.Width + Instance.Margin) / 2", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(60f);
    }

    [Fact]
    public void FromSyntaxNode_ConstantDividedByVariable_ReturnsDividedValue()
    {
        StateSave state = BuildState(("Instance.Width", 50f, "float"));

        EvaluatedSyntax result = Evaluate("100 / Instance.Width", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(2f);
    }

    [Fact]
    public void FromSyntaxNode_MultiplicationOfFloats_ReturnsProduct()
    {
        StateSave state = BuildState(("Instance.Width", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width * 3", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(150f);
    }

    [Fact]
    public void FromSyntaxNode_SubtractionOfFloats_ReturnsDifference()
    {
        StateSave state = BuildState(("Instance.Width", 100f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width - 30", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(70f);
    }

    #endregion

    #region CastTo

    [Fact]
    public void CastTo_StringToGumEnum_ParsesTheEnum()
    {
        EvaluatedSyntax result = Evaluate("\"LeftToRightStack\"", BuildState());

        result.CastTo("ChildrenLayout").ShouldBeTrue();

        result.Value.ShouldBe(ChildrenLayout.LeftToRightStack);
    }

    [Fact]
    public void CastTo_DoubleToFloat_CastsCorrectly()
    {
        StateSave state = BuildState(("Instance.Width", 3.14, "double"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("float").ShouldBeTrue();
        result.Value.ShouldBeOfType<float>();
    }

    [Fact]
    public void CastTo_FloatToInt_Truncates()
    {
        StateSave state = BuildState(("Instance.Width", 3.7f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("int").ShouldBeTrue();
        result.Value.ShouldBe(3);
    }

    // Only the values the int can hold convert: infinity, NaN and anything beyond the int range would otherwise become a
    // platform-defined int (#6456). 2147483648f is 2^31, the first float above the int range, and -2147483904f is the
    // first float below it.
    [Theory]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.NaN)]
    [InlineData(1e10f)]
    [InlineData(-1e10f)]
    [InlineData(2147483648f)]
    [InlineData(-2147483904f)]
    public void CastTo_FloatOutsideTheIntRangeToInt_Fails(float value)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "float")));

        result.CastTo("int").ShouldBeFalse();
        result.Value.ShouldBe(value);
        result.EvaluatedType.ShouldBe("float");
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    [InlineData(1e10)]
    [InlineData(-1e10)]
    [InlineData(2147483648.0)]
    [InlineData(-2147483649.0)]
    [InlineData(-2147483650.0)]
    public void CastTo_DoubleOutsideTheIntRangeToInt_Fails(double value)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "double")));

        result.CastTo("int").ShouldBeFalse();
        result.Value.ShouldBe(value);
        result.EvaluatedType.ShouldBe("double");
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(42f, 42)]
    [InlineData(-42f, -42)]
    [InlineData(3.7f, 3)]
    [InlineData(-3.7f, -3)]
    [InlineData(2147483520f, 2147483520)]
    [InlineData(-2147483648f, int.MinValue)]
    public void CastTo_FloatInsideTheIntRangeToInt_Converts(float value, int expected)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "float")));

        result.CastTo("int").ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(42.0, 42)]
    [InlineData(-3.7, -3)]
    [InlineData(2147483647.0, int.MaxValue)]
    [InlineData(2147483647.9, int.MaxValue)]
    [InlineData(-2147483648.0, int.MinValue)]
    [InlineData(-2147483648.5, int.MinValue)]
    [InlineData(-2147483648.99, int.MinValue)]
    public void CastTo_DoubleInsideTheIntRangeToInt_Converts(double value, int expected)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "double")));

        result.CastTo("int").ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    // A finite double beyond the float range would round to infinity. Infinity and NaN themselves are the same value
    // as a float, so they convert.
    [Theory]
    [InlineData(1e300)]
    [InlineData(-1e300)]
    [InlineData(3.5e38)]
    [InlineData(-3.5e38)]
    public void CastTo_FiniteDoubleBeyondTheFloatRangeToFloat_Fails(double value)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "double")));

        result.CastTo("float").ShouldBeFalse();
        result.Value.ShouldBe(value);
        result.EvaluatedType.ShouldBe("double");
    }

    [Theory]
    [InlineData(0.0, 0f)]
    [InlineData(3.14, 3.14f)]
    [InlineData(3.4e38, 3.4e38f)]
    [InlineData(-3.4e38, -3.4e38f)]
    [InlineData(double.PositiveInfinity, float.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, float.NegativeInfinity)]
    [InlineData(double.NaN, float.NaN)]
    public void CastTo_DoubleInsideTheFloatRangeToFloat_Converts(double value, float expected)
    {
        EvaluatedSyntax result = Evaluate("Instance.Width", BuildState(("Instance.Width", value, "double")));

        result.CastTo("float").ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    [Fact]
    public void CastTo_IntToFloat_CastsCorrectly()
    {
        StateSave state = BuildState(("Instance.Width", 42, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("float").ShouldBeTrue();
        result.Value.ShouldBe(42f);
        result.Value.ShouldBeOfType<float>();
    }

    [Fact]
    public void CastTo_SameType_ReturnsTrue()
    {
        StateSave state = BuildState(("Instance.Width", 100f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("float").ShouldBeTrue();
    }

    [Fact]
    public void CastTo_ToString_ConvertsAnyValue()
    {
        StateSave state = BuildState(("Instance.Width", 42, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("string").ShouldBeTrue();
        result.Value.ShouldBe("42");
    }

    [Fact]
    public void CastTo_EnumOfAnotherEnumType_Fails()
    {
        StateSave state = BuildState(("Instance.YOrigin", RenderingLibrary.Graphics.VerticalAlignment.Bottom, "VerticalAlignment"));

        EvaluatedSyntax result = Evaluate("Instance.YOrigin", state);

        result.CastTo("HorizontalAlignment").ShouldBeFalse();
    }

    [Fact]
    public void CastTo_BoolIntoEnum_Fails()
    {
        StateSave state = BuildState(("Instance.IsBold", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsBold", state);

        result.CastTo("HorizontalAlignment").ShouldBeFalse();
    }

    // A state category is not a type the cast knows; the value reaches the setter unchanged, as without the package (#6465).
    [Theory]
    [InlineData("Pressed", "string")]
    [InlineData(2, "int")]
    [InlineData(true, "bool")]
    public void CastTo_TypeTheCastDoesNotKnow_LeavesTheValueAlone(object value, string declaredType)
    {
        StateSave state = BuildState(("Instance.Source", value, declaredType));

        EvaluatedSyntax result = Evaluate("Instance.Source", state);

        result.CastTo("ButtonCategory").ShouldBeTrue();
        result.Value.ShouldBe(value);
    }

    [Fact]
    public void CastTo_NoTypeAtAll_LeavesTheValueAlone()
    {
        StateSave state = BuildState(("Instance.Source", 2, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Source", state);

        result.CastTo(null).ShouldBeTrue();
        result.Value.ShouldBe(2);
    }

    [Fact]
    public void CastTo_EnumOfTheSameEnumType_Succeeds()
    {
        StateSave state = BuildState(("Instance.XOrigin", RenderingLibrary.Graphics.HorizontalAlignment.Right, "HorizontalAlignment"));

        EvaluatedSyntax result = Evaluate("Instance.XOrigin", state);

        result.CastTo("HorizontalAlignment").ShouldBeTrue();
        result.Value.ShouldBe(RenderingLibrary.Graphics.HorizontalAlignment.Right);
    }

    [Fact]
    public void CastTo_WholeNumberToEnum_SelectsTheEnumValue()
    {
        StateSave state = BuildState(("Instance.Width", 2, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Width", state);

        result.CastTo("HorizontalAlignment").ShouldBeTrue();
        result.Value.ShouldBe(RenderingLibrary.Graphics.HorizontalAlignment.Right);
    }

    [Fact]
    public void CastTo_TextNamingAnEnumValueToEnum_SelectsTheEnumValueIgnoringCase()
    {
        StateSave state = BuildState(("Instance.Text", "rIGHT", "string"));

        EvaluatedSyntax result = Evaluate("Instance.Text", state);

        result.CastTo("HorizontalAlignment").ShouldBeTrue();
        result.Value.ShouldBe(RenderingLibrary.Graphics.HorizontalAlignment.Right);
    }

    [Fact]
    public void CastTo_EnumToString_WritesTheValueName()
    {
        StateSave state = BuildState(("Instance.XOrigin", RenderingLibrary.Graphics.HorizontalAlignment.Right, "HorizontalAlignment"));

        EvaluatedSyntax result = Evaluate("Instance.XOrigin", state);

        result.CastTo("string").ShouldBeTrue();
        result.Value.ShouldBe("Right");
    }

    #endregion

    #region ComparisonOperators

    [Fact]
    public void FromSyntaxNode_EqualityOfNumericValues_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.A", 10f, "float"),
            ("Instance.B", 10f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.A == Instance.B", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_EqualityOfStrings_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.Name", "Hello", "string"));

        EvaluatedSyntax result = Evaluate("Instance.Name == \"Hello\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_GreaterThanOrEqual_ReturnsBool()
    {
        StateSave state = BuildState(("Instance.Width", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width >= 50", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_GreaterThan_ReturnsBool()
    {
        StateSave state = BuildState(("Instance.Width", 100f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width > 50", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_InequalityOfNumericValues_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.A", 10f, "float"),
            ("Instance.B", 20f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.A != Instance.B", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_LessThanOrEqual_ReturnsBool()
    {
        StateSave state = BuildState(("Instance.Width", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.Width <= 50", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_LessThan_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.IntVal", 5, "int"),
            ("Instance.FloatVal", 10f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.IntVal < Instance.FloatVal", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    #endregion

    #region ConvertSyntax

    [Fact]
    public void ConvertToCSharpSyntax_ComponentsSlashPath_ConvertsToGlobalQualified()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Components/Button.Width");

        result.ShouldBe("global::Components.Button.Width");
    }

    [Fact]
    public void ConvertToCSharpSyntax_NoSlashes_ReturnsUnchanged()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Instance.Width");

        result.ShouldBe("Instance.Width");
    }

    [Fact]
    public void ConvertToCSharpSyntax_ScreensSlashPath_ConvertsToGlobalQualified()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Screens/MainMenu.Instance.X");

        result.ShouldBe("global::Screens.MainMenu.Instance.X");
    }

    [Fact]
    public void ConvertToSlashSyntax_RoundtripsWithConvertToCSharpSyntax()
    {
        string original = "Components/Button.Width";
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(original);
        string roundtripped = EvaluatedSyntax.ConvertToSlashSyntax(csharp);

        roundtripped.ShouldBe(original);
    }

    [Fact]
    public void ConvertToCSharpSyntax_DivisionByConstant_PreservesSlash()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Instance.Width / 2");

        result.ShouldBe("Instance.Width / 2");
    }

    [Fact]
    public void ConvertToCSharpSyntax_DivisionOfTwoVariables_PreservesSlash()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Instance.Width / Instance.Height");

        result.ShouldBe("Instance.Width / Instance.Height");
    }

    [Fact]
    public void ConvertToCSharpSyntax_DivisionWithParentheses_PreservesSlash()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("(Instance.Width + 10) / 2");

        result.ShouldBe("(Instance.Width + 10) / 2");
    }

    [Fact]
    public void ConvertToCSharpSyntax_DivisionWithSpacesNoContext_PreservesSlash()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("SomeVar / AnotherVar");

        result.ShouldBe("SomeVar / AnotherVar");
    }

    // Only Components/, Screens/ and Standards/ start an element path, which ends at the dot after the element name.
    [Theory]
    [InlineData("N1/N2")]
    [InlineData("N1 /N2")]
    [InlineData("N1/ N2")]
    [InlineData("CustomVariable/OtherComponent.X")]
    [InlineData("MyComponents/N2")]
    public void ConvertToCSharpSyntax_SlashOutsideAnElementPath_IsADivision(string expression)
    {
        EvaluatedSyntax.ConvertToCSharpSyntax(expression).ShouldBe(expression);
    }

    [Theory]
    [InlineData("Components/A.X", "global::Components.A.X")]
    [InlineData("global::Components/A.X", "global::Components.A.X")]
    [InlineData("IsA?Components/A.X:Components/B.X", "IsA?global::Components.A.X:global::Components.B.X")]
    [InlineData("IsA ? Components/A.X : Components/B.X", "IsA ? global::Components.A.X : global::Components.B.X")]
    [InlineData("Max(Components/A.X,Components/B.X)", "Max(global::Components.A.X,global::Components.B.X)")]
    [InlineData("Max( Components/A.X, Components/B.X )", "Max( global::Components.A.X, global::Components.B.X )")]
    [InlineData("!Components/A.Visible", "!global::Components.A.Visible")]
    [InlineData("! Components/A.Visible", "! global::Components.A.Visible")]
    [InlineData("N1-Components/A.X", "N1-global::Components.A.X")]
    [InlineData("N1 - Components/A.X", "N1 - global::Components.A.X")]
    [InlineData("Components/Button.Width/N2", "global::Components.Button.Width/N2")]
    [InlineData("N1/Components/Folder/Button.Width", "N1/global::Components.Folder\u1234Button.Width")]
    [InlineData("Components/Folder/2nd/Button.Width", "global::Components.Folder\u12342nd\u1234Button.Width")]
    public void ConvertToCSharpSyntax_ElementPathNextToAnOperator_ConvertsOnlyThePath(string expression, string expected)
    {
        EvaluatedSyntax.ConvertToCSharpSyntax(expression).ShouldBe(expected);
    }

    [Fact]
    public void ConvertToCSharpSyntax_MixedPathAndDivision_ConvertsBoth()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Components/Button.Width / 2");

        result.ShouldBe("global::Components.Button.Width / 2");
    }

    [Fact]
    public void ConvertToCSharpSyntax_SubfolderPathWithDivision_ConvertsBoth()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Components/Folder/Button.Width / 2");

        result.ShouldContain("global::Components.");
        result.ShouldEndWith(" / 2");
    }

    [Fact]
    public void ConvertToCSharpSyntax_SubfolderPath_ReplacesSlashes()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("Components/Folder/SubFolder/Button.Width");

        result.ShouldStartWith("global::Components.");
        result.ShouldNotContain("/");
    }

    [Fact]
    public void ConvertToCSharpSyntax_SlashInStringLiteral_LeavesLiteralUntouched()
    {
        string result = EvaluatedSyntax.ConvertToCSharpSyntax("IsZh ? \"Fonts/Cjk.ttf\" : \"Components/Latin.ttf\"");

        result.ShouldBe("IsZh ? \"Fonts/Cjk.ttf\" : \"Components/Latin.ttf\"");
    }

    [Fact]
    public void ConvertToSlashSyntax_StandardsPath_RoundtripsCorrectly()
    {
        string original = "Standards/Text.FontSize";
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(original);
        string roundtripped = EvaluatedSyntax.ConvertToSlashSyntax(csharp);

        roundtripped.ShouldBe(original);
    }

    #endregion

    #region CrossElementReferences

    [Fact]
    public void FromSyntaxNode_CrossElementComponentReference_ResolvesValue()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave button = new ComponentSave { Name = "Button" };
        StateSave buttonState = new StateSave { Name = "Default", ParentContainer = button };
        buttonState.Variables.Add(new VariableSave
        {
            Name = "Width",
            Value = 200f,
            Type = "float",
            SetsValue = true
        });
        button.States.Add(buttonState);
        project.Components.Add(button);

        StateSave localState = BuildState();

        EvaluatedSyntax result = Evaluate("Components/Button.Width", localState);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(200f);
    }

    [Fact]
    public void FromSyntaxNode_QualifiedReferenceToOwnElement_ResolvesAgainstTheGivenState()
    {
        // A preview evaluates against a state that differs from the element's stored default (an animated
        // or selected state merged over it). A reference qualified with its own element's name, as in
        // "Components/Button.Width", must see that state's value, not the stored default's.
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave button = new ComponentSave { Name = "Button" };
        StateSave storedDefault = new StateSave { Name = "Default", ParentContainer = button };
        storedDefault.Variables.Add(new VariableSave { Name = "Width", Value = 200f, Type = "float", SetsValue = true });
        button.States.Add(storedDefault);
        project.Components.Add(button);

        StateSave previewState = storedDefault.Clone();
        previewState.SetValue("Width", 300f, "float");

        EvaluatedSyntax result = Evaluate("Components/Button.Width", previewState);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(300f);
    }

    [Fact]
    public void FromSyntaxNode_CrossElementReferenceWithNoVariable_ReturnsNull()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        project.Components.Add(button);

        EvaluatedSyntax? result = Evaluate("Components/Button", BuildState());

        result.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_CrossElementReferenceToMissingElement_ReturnsNull()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();

        EvaluatedSyntax? result = Evaluate("Components/Missing.Width", BuildState());

        result.ShouldBeNull();
    }

    #endregion

    #region Literals

    [Fact]
    public void FromSyntaxNode_FloatLiteral_ReturnsValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("3.14", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(3.14);
    }

    [Fact]
    public void FromSyntaxNode_IntegerLiteral_ReturnsValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("42", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(42);
    }

    #endregion

    #region LogicalOperators

    [Fact]
    public void FromSyntaxNode_LogicalAnd_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.IsVisible", true, "bool"),
            ("Instance.IsEnabled", false, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsVisible && Instance.IsEnabled", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(false);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_LogicalOr_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.IsVisible", true, "bool"),
            ("Instance.IsEnabled", false, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsVisible || Instance.IsEnabled", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    [Fact]
    public void FromSyntaxNode_LogicalAndWithComparison_ReturnsBool()
    {
        StateSave state = BuildState(
            ("Instance.Count", 5, "int"),
            ("Instance.IsVisible", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.Count > 0 && Instance.IsVisible", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
        result.EvaluatedType.ShouldBe("bool");
    }

    #endregion

    #region Negation

    [Fact]
    public void FromSyntaxNode_NotOperatorOnBool_InvertsValue()
    {
        StateSave state = BuildState(("Instance.Visible", true, "bool"));

        EvaluatedSyntax result = Evaluate("!Instance.Visible", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(false);
    }

    [Fact]
    public void FromSyntaxNode_NotOperatorOnFalseBool_ReturnsTrue()
    {
        StateSave state = BuildState(("Instance.Visible", false, "bool"));

        EvaluatedSyntax result = Evaluate("!Instance.Visible", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
    }

    #endregion

    #region Numeric sign

    [Fact]
    public void FromSyntaxNode_LeadingMinusLiteralPlusVariable_Evaluates()
    {
        StateSave state = BuildState(("OffsetY", 10f, "float"));

        Evaluate("-150 + OffsetY", state).Value.ShouldBe(-140f);
    }

    [Fact]
    public void FromSyntaxNode_NegatedInt_ReturnsInt()
    {
        Evaluate("-5", BuildState()).Value.ShouldBe(-5);
    }

    [Fact]
    public void FromSyntaxNode_NegatedFloatLiteral_ReturnsFloat()
    {
        Evaluate("-1.5f", BuildState()).Value.ShouldBe(-1.5f);
    }

    [Fact]
    public void FromSyntaxNode_NegatedDoubleLiteral_ReturnsDouble()
    {
        Evaluate("-2.5", BuildState()).Value.ShouldBe(-2.5);
    }

    [Fact]
    public void FromSyntaxNode_NegatedReferencedValue_Negates()
    {
        StateSave state = BuildState(("Other.X", 7f, "float"));

        Evaluate("-Other.X", state).Value.ShouldBe(-7f);
    }

    [Fact]
    public void FromSyntaxNode_NegatedParenthesizedSum_Negates()
    {
        StateSave state = BuildState(("OffsetY", 4, "int"));

        Evaluate("-(OffsetY + 1)", state).Value.ShouldBe(-5);
    }

    [Fact]
    public void FromSyntaxNode_SubtractNegatedReference_Adds()
    {
        StateSave state = BuildState(("OffsetY", 4f, "float"));

        Evaluate("5 - -OffsetY", state).Value.ShouldBe(9f);
    }

    [Fact]
    public void FromSyntaxNode_DoubleNegation_ReturnsOriginal()
    {
        StateSave state = BuildState(("OffsetY", 4f, "float"));

        Evaluate("- -OffsetY", state).Value.ShouldBe(4f);
    }

    [Fact]
    public void FromSyntaxNode_UnaryPlusOnReferencedValue_ReturnsValue()
    {
        StateSave state = BuildState(("OffsetY", 4f, "float"));

        Evaluate("+OffsetY", state).Value.ShouldBe(4f);
    }

    [Fact]
    public void FromSyntaxNode_MinusOnUnresolvedReference_ReturnsNullValue()
    {
        Evaluate("-Missing.X", BuildState())?.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_MinusOnString_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Text", "Hi", "string"));

        Evaluate("-Instance.Text", state)?.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_MinusOnBool_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Visible", true, "bool"));

        Evaluate("-Instance.Visible", state)?.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_UnsupportedPrefixOperator_ReturnsNullValue()
    {
        StateSave state = BuildState(("OffsetY", 4, "int"));

        Evaluate("~OffsetY", state)?.Value.ShouldBeNull();
    }

    #endregion

    #region NullAndMissing

    [Fact]
    public void FromSyntaxNode_MissingVariable_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("NonExistent.Width", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    #endregion

    #region Parenthesized

    [Fact]
    public void FromSyntaxNode_ParenthesizedExpression_EvaluatesCorrectly()
    {
        StateSave state = BuildState(
            ("Instance.Width", 100f, "float"),
            ("Instance.Margin", 10f, "float"));

        EvaluatedSyntax result = Evaluate("(Instance.Width + Instance.Margin) * 2", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(220f);
    }

    #endregion

    #region SimpleVariableLookup

    [Fact]
    public void FromSyntaxNode_SimpleVariable_ResolvesValue()
    {
        StateSave state = BuildState(("Instance.X", 42f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.X", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(42f);
    }

    #endregion

    #region AbsoluteValues

    // Positive resolution (an Absolute* identifier actually resolving to a live, laid-out pixel
    // value) requires a real contained renderable - a bare GraphicalUiElement's IPSO X/Width
    // getters just return 0/CanvasWidth with no ContainedObject, and Parent assignment throws
    // without one ("did you create a proper Visual... such as ContainerRuntime?"). That case is
    // covered end-to-end in MonoGameGum.Tests/Runtimes/ApplyVariableReferencesRuntimeTests.cs using
    // ContainerRuntime. These tests cover the routing/null-safety paths that don't need real layout.

    [Fact]
    public void FromSyntaxNode_AbsoluteWidthWithNoLiveRoot_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("Source.AbsoluteWidth", state, liveRoot: null);

        (result?.Value).ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_AbsoluteWidthOfUnknownInstance_ReturnsNullValue()
    {
        StateSave state = BuildState();

        GraphicalUiElement root = new GraphicalUiElement();

        EvaluatedSyntax result = Evaluate("Nonexistent.AbsoluteWidth", state, root);

        (result?.Value).ShouldBeNull();
    }

    #endregion

    #region SiblingIndex

    [Fact]
    public void FromSyntaxNode_IndexWithNoLiveRoot_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("Item.Index", state, liveRoot: null);

        (result?.Value).ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_IndexWithNoLiveRoot_CountsInstancesSharingTheSameParentValue()
    {
        // Nothing is displayed (no live tree), so Index comes from the element's own data: instance
        // order plus each instance's Parent variable. Siblings share the same Parent value.
        StateSave state = BuildState(
            ("Item1.Parent", "Holder", "string"),
            ("Item2.Parent", "Other", "string"),
            ("Item3.Parent", "Holder", "string"),
            ("Item4.Parent", "Holder", "string"));
        ElementSave element = state.ParentContainer!;
        foreach (string name in new[] { "Holder", "Other", "Item1", "Item2", "Item3", "Item4", "Loose" })
        {
            element.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = element });
        }

        object?[] indexes = new[] { "Holder", "Other", "Loose", "Item1", "Item2", "Item3", "Item4" }
            .Select(name => Evaluate(name + ".Index", state)?.Value)
            .ToArray();

        indexes.ShouldBe([0, 1, 2, 0, 0, 1, 2]);
    }

    [Fact]
    public void FromSyntaxNode_IndexWithNoLiveRootOfInstanceTheElementDoesNotHave_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("Ghost.Index", state, liveRoot: null);

        (result?.Value).ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_IndexOfUnknownInstance_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("Nonexistent.Index", state, new GraphicalUiElement());

        (result?.Value).ShouldBeNull();
    }

    #endregion

    #region LocalizationValues

    [Fact]
    public void FromSyntaxNode_LocalizationCurrentLanguage_ResolvesLanguageIndex()
    {
        LocalizationService localizationService = new() { CurrentLanguage = 2 };
        LocalizationRuntimeState.Current = localizationService;
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("global::Localization.CurrentLanguage", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(2);
    }

    [Fact]
    public void FromSyntaxNode_LocalizationCurrentLanguage_WithNoServiceSet_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("global::Localization.CurrentLanguage", state);

        (result?.Value).ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_LocalizationCurrentLanguageTernary_ResolvesMatchingBranch()
    {
        LocalizationService localizationService = new() { CurrentLanguage = 1 };
        LocalizationRuntimeState.Current = localizationService;
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate(
            "global::Localization.CurrentLanguage == 1 ? \"NotoSansCJK\" : \"Arial\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("NotoSansCJK");
    }

    #endregion

    #region Ternary

    [Fact]
    public void FromSyntaxNode_TernaryArithmeticInBranches_EvaluatesSelectedBranch()
    {
        StateSave state = BuildState(
            ("Instance.IsTall", true, "bool"),
            ("Instance.Width", 50f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.IsTall ? Instance.Width * 2 : Instance.Width", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(100f);
    }

    [Fact]
    public void FromSyntaxNode_TernaryBoolIdentifierCondition_TreatsAsBool()
    {
        // Reading a bool variable should yield the bool Value, not the string "true"/"false".
        // Covers Gap 4 (the existing ! operator already exercises this, but ternary
        // verifies the bool is propagated end-to-end through the condition slot).
        StateSave state = BuildState(
            ("Instance.IsEnabled", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsEnabled ? \"On\" : \"Off\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("On");
    }

    [Fact]
    public void FromSyntaxNode_TernaryFalseCondition_PicksWhenFalse()
    {
        StateSave state = BuildState(
            ("Instance.IsVisible", false, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsVisible ? 100 : 200", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(200);
    }

    [Fact]
    public void FromSyntaxNode_TernaryMixedTypeBranches_FalseCondition_ReturnsNumericBranch()
    {
        // Defensive pin: when ternary branches have mismatched types, the result reflects
        // whichever branch the condition picks. EvaluatedType is derived from the runtime
        // value type (FromSyntaxAndValue -> GetSimpleTypeNameForValue), so a numeric branch
        // taken on a false condition yields the int value with EvaluatedType "int".
        StateSave state = BuildState(("Instance.IsActive", false, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsActive ? \"hello\" : 42", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(42);
        result.EvaluatedType.ShouldBe("int");
    }

    [Fact]
    public void FromSyntaxNode_TernaryMixedTypeBranches_TrueCondition_ReturnsStringBranch()
    {
        // Defensive pin: see FromSyntaxNode_TernaryMixedTypeBranches_FalseCondition_*. With a
        // true condition, the string branch is taken and EvaluatedType reflects the string
        // value, not the unselected numeric branch.
        StateSave state = BuildState(("Instance.IsActive", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsActive ? \"hello\" : 42", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("hello");
        result.EvaluatedType.ShouldBe("string");
    }

    [Fact]
    public void FromSyntaxNode_TernaryNonBoolCondition_ReturnsNullValue()
    {
        // Defensive: a non-bool condition (e.g., int) should not crash; it should yield null.
        StateSave state = BuildState(
            ("Instance.Count", 5, "int"));

        EvaluatedSyntax result = Evaluate("Instance.Count ? 1 : 0", state);

        // Whether result itself is null or just its Value, the line should be rejected gracefully.
        if (result != null)
        {
            result.Value.ShouldBeNull();
        }
    }

    [Fact]
    public void FromSyntaxNode_TernaryStringBranches_ResolvesToString()
    {
        StateSave state = BuildState(
            ("Instance.IsActive", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsActive ? \"Enabled\" : \"Disabled\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("Enabled");
    }

    [Fact]
    public void FromSyntaxNode_TernaryStringBranchesWithSlashes_PreservesSlashes()
    {
        StateSave state = BuildState(
            ("Instance.IsLocaleZh", false, "bool"));

        EvaluatedSyntax result = Evaluate(
            "Instance.IsLocaleZh ? \"Fonts/Cjk.ttf\" : \"Fonts/Latin.ttf\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("Fonts/Latin.ttf");
    }

    [Fact]
    public void FromSyntaxNode_TernaryTrueCondition_PicksWhenTrue()
    {
        StateSave state = BuildState(
            ("Instance.IsVisible", true, "bool"));

        EvaluatedSyntax result = Evaluate("Instance.IsVisible ? 100 : 200", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(100);
    }

    #endregion

    #region EnumerateAllBranches

    private static List<object> EnumerateAllBranches(string expression, StateSave state)
    {
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(expression);
        Microsoft.CodeAnalysis.SyntaxNode syntax = Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseExpression(csharp);
        return EvaluatedSyntax.EnumerateAllBranches(syntax, state).Select(evaluated => evaluated.Value).ToList();
    }

    [Fact]
    public void EnumerateAllBranches_NestedTernary_ReturnsAllFourLeafValues()
    {
        StateSave state = BuildState(
            ("Instance.IsTall", true, "bool"),
            ("Instance.IsWide", false, "bool"));

        List<object> values = EnumerateAllBranches(
            "Instance.IsTall ? (Instance.IsWide ? \"TallWide\" : \"TallNarrow\") : (Instance.IsWide ? \"ShortWide\" : \"ShortNarrow\")", state);

        values.ShouldBe(new object[] { "TallWide", "TallNarrow", "ShortWide", "ShortNarrow" });
    }

    [Fact]
    public void EnumerateAllBranches_NonConditionalExpression_ReturnsSingleValue()
    {
        StateSave state = BuildState(("Instance.Width", 100f, "float"));

        List<object> values = EnumerateAllBranches("Instance.Width + 10", state);

        values.ShouldBe(new object[] { 110f });
    }

    [Fact]
    public void EnumerateAllBranches_SimpleTernary_ReturnsBothBranchesRegardlessOfCondition()
    {
        StateSave state = BuildState(("Instance.IsLocaleZh", false, "bool"));

        List<object> values = EnumerateAllBranches("Instance.IsLocaleZh ? \"NotoSansCJK\" : \"Arial\"", state);

        values.ShouldBe(new object[] { "NotoSansCJK", "Arial" });
    }

    #endregion

    #region TypeWidening

    [Fact]
    public void FromSyntaxNode_IntAndFloatAddition_WidensToFloat()
    {
        StateSave state = BuildState(
            ("Instance.IntVal", 10, "int"),
            ("Instance.FloatVal", 2.5f, "float"));

        EvaluatedSyntax result = Evaluate("Instance.IntVal + Instance.FloatVal", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(12.5f);
    }

    #endregion

    #region DefaultsOnlyEvaluation

    // These tests pin the "evaluate with nothing authored" (defaults-only) behavior of
    // FromSyntaxNode and the FromSyntaxNodeUsingDefaultsOnly helper that encapsulates it.
    //
    // The footgun (see issue #3082): the StateSave handed to FromSyntaxNode is NOT the
    // source of truth. RecursiveVariableFinder re-derives values by name through
    // someState.ParentContainer, and GetVariableRecursive routes any non-default state to
    // the element's DefaultState. So an *empty* state owned by a real element still leaks
    // that element's authored values, silently defeating a defaults-only comparison.

    private static EvaluatedSyntax EvaluateWithFallback(string expression, StateSave state, Func<string, object?> fallback)
    {
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(expression);
        Microsoft.CodeAnalysis.SyntaxNode syntax = SyntaxFactory.ParseExpression(csharp);
        return EvaluatedSyntax.FromSyntaxNode(syntax, state, fallback);
    }

    [Fact]
    public void FromSyntaxNode_EmptyStateOwnedByRealElement_LeaksAuthoredValue()
    {
        // The element authors IsEnabled = false in its default state. The fallback (mimicking a
        // FormsProperty default) says IsEnabled = true. Evaluating against an empty state that is
        // *owned by the real element* should leak the authored false, NOT use the fallback — this
        // is the footgun the defaults-only helper exists to avoid.
        ComponentSave realElement = new ComponentSave { Name = "RealElement" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = realElement };
        defaultState.Variables.Add(new VariableSave
        {
            Name = "IsEnabled",
            Value = false,
            Type = "bool",
            SetsValue = true
        });
        realElement.States.Add(defaultState);

        StateSave emptyStateOnRealElement = new StateSave { Name = "Empty", ParentContainer = realElement };

        Func<string, object?> fallback = name => name == "IsEnabled" ? true : null;

        EvaluatedSyntax result = EvaluateWithFallback(
            "IsEnabled ? \"Enabled\" : \"Disabled\"", emptyStateOnRealElement, fallback);

        result.ShouldNotBeNull();
        // Leaks the element's authored false -> "Disabled", instead of the fallback's true -> "Enabled".
        result.Value.ShouldBe("Disabled");
    }

    [Fact]
    public void FromSyntaxNodeUsingDefaultsOnly_AuthoredValueOnRealElement_DoesNotLeak()
    {
        // Same fallback as the leak test, but the helper isolates from any real element's authored
        // values: every identifier resolves through the fallback, so IsEnabled -> true -> "Enabled".
        // This is the sharp guard: the leak test above proves a hand-rolled empty state leaks; this
        // proves the helper does not.
        Func<string, object?> fallback = name => name == "IsEnabled" ? true : null;

        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax("IsEnabled ? \"Enabled\" : \"Disabled\"");
        Microsoft.CodeAnalysis.SyntaxNode syntax = SyntaxFactory.ParseExpression(csharp);

        EvaluatedSyntax? result = EvaluatedSyntax.FromSyntaxNodeUsingDefaultsOnly(syntax, fallback);

        result.ShouldNotBeNull();
        result.Value.ShouldBe("Enabled");
    }

    #endregion

    #region EnumStringEquality

    // Variable references like "ScrollBarVisibilityState = VerticalScrollBarVisibility == \"Hidden\" ? ..."
    // are authored as ternaries comparing an enum-typed variable to a string literal. The
    // tool's load pipeline (FixEnumerationsWithReflection) promotes int-on-disk values to
    // boxed enums in memory before evaluation, so the eval sees a boxed enum on one side
    // and a string literal on the other. Without bridging, object.Equals always returns
    // false and the ternary collapses to the wrong branch.
    [Fact]
    public void FromSyntaxNode_EnumEqualsMatchingStringLiteral_ReturnsTrue()
    {
        StateSave state = BuildState(
            ("Instance.VerticalScrollBarVisibility", Gum.Forms.Controls.ScrollBarVisibility.Hidden,
             "Gum.Forms.Controls.ScrollBarVisibility"));

        EvaluatedSyntax result = Evaluate("Instance.VerticalScrollBarVisibility == \"Hidden\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(true);
    }

    [Fact]
    public void FromSyntaxNode_EnumEqualsNonMatchingStringLiteral_ReturnsFalse()
    {
        StateSave state = BuildState(
            ("Instance.VerticalScrollBarVisibility", Gum.Forms.Controls.ScrollBarVisibility.Auto,
             "Gum.Forms.Controls.ScrollBarVisibility"));

        EvaluatedSyntax result = Evaluate("Instance.VerticalScrollBarVisibility == \"Hidden\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(false);
    }

    [Fact]
    public void FromSyntaxNode_EnumNotEqualsMatchingStringLiteral_ReturnsFalse()
    {
        StateSave state = BuildState(
            ("Instance.VerticalScrollBarVisibility", Gum.Forms.Controls.ScrollBarVisibility.Hidden,
             "Gum.Forms.Controls.ScrollBarVisibility"));

        EvaluatedSyntax result = Evaluate("Instance.VerticalScrollBarVisibility != \"Hidden\"", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(false);
    }

    #endregion

    #region Functions

    [Fact]
    public void FromSyntaxNode_BareMax_ReturnsLarger()
    {
        StateSave state = BuildState(("Instance.Width", 30f, "float"));

        EvaluatedSyntax result = Evaluate("Max(Instance.Width, 50)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(50f);
    }

    [Fact]
    public void FromSyntaxNode_MathPrefixedMax_IsNotAGumFunction()
    {
        StateSave state = BuildState(("Instance.Width", 30f, "float"));

        EvaluatedSyntax result = Evaluate("Math.Max(Instance.Width, 50)", state);

        (result?.Value).ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_Sin_UsesDegrees()
    {
        StateSave state = BuildState(("Instance.Angle", 90f, "float"));

        EvaluatedSyntax result = Evaluate("Sin(Instance.Angle)", state);

        result.ShouldNotBeNull();
        ((float)result.Value!).ShouldBe(1f, 0.0001f);
    }

    [Fact]
    public void FromSyntaxNode_TrigAtExactAngles_ReturnsExactValues()
    {
        StateSave state = BuildState();

        Evaluate("Sin(180)", state).Value.ShouldBe(0f);
        Evaluate("Cos(90)", state).Value.ShouldBe(0f);
        Evaluate("Sin(30)", state).Value.ShouldBe(0.5f);
        Evaluate("Cos(60)", state).Value.ShouldBe(0.5f);
        Evaluate("Tan(45)", state).Value.ShouldBe(1f);
    }

    [Fact]
    public void FromSyntaxNode_CosInsideArithmetic_Composes()
    {
        StateSave state = BuildState(("Instance.Angle", 0f, "float"));

        EvaluatedSyntax result = Evaluate("100 * Cos(Instance.Angle) + 5", state);

        result.ShouldNotBeNull();
        ((float)result.Value!).ShouldBe(105f, 0.0001f);
    }

    [Fact]
    public void FromSyntaxNode_NestedCalls_Evaluate()
    {
        StateSave state = BuildState(("Instance.Value", -7f, "float"));

        EvaluatedSyntax result = Evaluate("Clamp(Abs(Instance.Value), 0, 5)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(5f);
    }

    [Fact]
    public void FromSyntaxNode_AbsOfInt_StaysInt()
    {
        StateSave state = BuildState(("Instance.Red", -4, "int"));

        EvaluatedSyntax result = Evaluate("Abs(Instance.Red)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(4);
    }

    [Fact]
    public void FromSyntaxNode_MinOfIntAndFloat_WidensToFloat()
    {
        StateSave state = BuildState(("Instance.Red", 3, "int"));

        EvaluatedSyntax result = Evaluate("Min(Instance.Red, 2.5f)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBe(2.5f);
    }

    [Fact]
    public void FromSyntaxNode_FloorCeilingRound_MatchMath()
    {
        StateSave state = BuildState(("Instance.Width", 2.5f, "float"));

        Evaluate("Floor(Instance.Width)", state).Value.ShouldBe(2f);
        Evaluate("Ceiling(Instance.Width)", state).Value.ShouldBe(3f);
        // Math.Round default is banker's rounding.
        Evaluate("Round(Instance.Width)", state).Value.ShouldBe(2f);
    }

    [Fact]
    public void FromSyntaxNode_SqrtOfNegative_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Width", -4f, "float"));

        EvaluatedSyntax result = Evaluate("Sqrt(Instance.Width)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_ClampWithMinGreaterThanMax_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Width", 1f, "float"));

        EvaluatedSyntax result = Evaluate("Clamp(Instance.Width, 10, 0)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_FunctionWithMissingVariable_ReturnsNullValue()
    {
        StateSave state = BuildState();

        EvaluatedSyntax result = Evaluate("Sin(Instance.Missing)", state);

        result.ShouldNotBeNull();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void FromSyntaxNode_UnknownFunction_ReturnsNullValue()
    {
        StateSave state = BuildState(("Instance.Width", 1f, "float"));

        EvaluatedSyntax result = Evaluate("Foo(Instance.Width)", state);

        (result?.Value).ShouldBeNull();
    }

    [Theory]
    [InlineData("Sin(1, 2)", "Sin expects 1 argument but got 2")]
    [InlineData("Clamp(1, 2)", "Clamp expects 3 arguments but got 2")]
    [InlineData("Foo(1)", "Unknown function 'Foo'")]
    [InlineData("Math.Foo(1)", "Unknown function 'Math.Foo'")]
    [InlineData("Math.Max(1, 2)", "Unknown function 'Math.Max'. Gum functions have no Math. prefix, write Max(...)")]
    [InlineData("Other.Sin(1)", "Unknown function 'Other.Sin'")]
    public void GetFunctionCallProblem_InvalidCall_ReturnsMessage(string expression, string expectedStart)
    {
        Microsoft.CodeAnalysis.SyntaxNode syntax = SyntaxFactory.ParseExpression(
            EvaluatedSyntax.ConvertToCSharpSyntax(expression));

        string? problem = EvaluatedSyntax.GetFunctionCallProblem(syntax);

        problem.ShouldNotBeNull();
        problem.ShouldStartWith(expectedStart);
    }

    [Fact]
    public void GetFunctionCallProblem_ValidNestedCalls_ReturnsNull()
    {
        Microsoft.CodeAnalysis.SyntaxNode syntax = SyntaxFactory.ParseExpression("Max(Sin(A), Min(1, 2))");

        EvaluatedSyntax.GetFunctionCallProblem(syntax).ShouldBeNull();
    }

    #endregion

    #region Operators without dynamic

    // The C# runtime binder behind `dynamic` throws under NativeAOT, so the evaluator must not use it.
    [Fact]
    public void Evaluator_DoesNotReferenceTheRuntimeBinder()
    {
        typeof(EvaluatedSyntax).Assembly.GetReferencedAssemblies()
            .Select(name => name.Name)
            .ShouldNotContain("Microsoft.CSharp");
    }

    [Fact]
    public void Operators_FollowCSharpResultTypes()
    {
        StateSave state = BuildState();

        Evaluate("1u + 2u", state).Value.ShouldBe(3u);
        Evaluate("-1u", state).Value.ShouldBe(-1L);
        Evaluate("+1u", state).Value.ShouldBe(1u);
        Evaluate("2L * 3", state).Value.ShouldBe(6L);
        Evaluate("7m / 2m", state).Value.ShouldBe(3.5m);
        Evaluate("7 % 4", state).Value.ShouldBe(3);
        Evaluate("1.5 - 1", state).Value.ShouldBe(0.5);
        Evaluate("1 <= 1.5f", state).Value.ShouldBe(true);
        Evaluate("2147483647 + 1", state).Value.ShouldBe(int.MinValue);
        Evaluate("\"a\" + \"b\"", state).Value.ShouldBe("ab");
        Evaluate("\"a\" + 1", state).Value.ShouldBe("a1");
    }

    [Fact]
    public void Operators_WithNoCSharpOperator_AreNotEvaluated()
    {
        StateSave state = BuildState();

        (Evaluate("-(1ul)", state)?.Value).ShouldBeNull();
        (Evaluate("\"a\" - \"b\"", state)?.Value).ShouldBeNull();
        (Evaluate("\"a\" < \"b\"", state)?.Value).ShouldBeNull();
        (Evaluate("1 / 0", state)?.Value).ShouldBeNull();
        (Evaluate("1m / 0m", state)?.Value).ShouldBeNull();
    }

    #endregion
}
