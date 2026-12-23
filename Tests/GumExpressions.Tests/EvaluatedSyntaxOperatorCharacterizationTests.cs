using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Microsoft.CSharp.RuntimeBinder;
using MonoGameGum.Tests;
using Shouldly;
using System.Collections.Generic;

namespace GumExpressions.Tests;

/// <summary>
/// Pins what every binary arithmetic/comparison operator and unary sign returns for every pair of operand
/// types a variable can hold. The expected result comes from the C# runtime binder (<c>dynamic</c>) applied
/// the way the evaluator applied it before it stopped using <c>dynamic</c> (NativeAOT cannot run the binder),
/// so the typed implementation is held to exactly the same values, result types, failures and exceptions.
/// The pair sweep runs every pair in CI and a sample locally (<see cref="SweepScale"/>).
/// </summary>
public class EvaluatedSyntaxOperatorCharacterizationTests : BaseTestClass
{
    // 34 entries: a count that is not a multiple of SweepScale's stride, so a local sample still reaches every
    // operand on both sides.
    private static readonly (object value, string type)[] Operands =
    {
        ((byte)0, "byte"), ((byte)200, "byte"),
        ((sbyte)-3, "sbyte"),
        ((short)-300, "short"), ((short)5, "short"),
        ((ushort)60000, "ushort"),
        (0, "int"), (7, "int"), (-5, "int"), (int.MaxValue, "int"),
        (3u, "uint"), (uint.MaxValue, "uint"),
        (-9L, "long"), (long.MinValue, "long"),
        (5ul, "ulong"), (ulong.MaxValue, "ulong"),
        (0f, "float"), (2.5f, "float"), (-1.5f, "float"), (float.NaN, "float"), (float.PositiveInfinity, "float"),
        (0d, "double"), (1.25d, "double"), (-4d, "double"),
        (0m, "decimal"), (3.5m, "decimal"), (-2m, "decimal"), (decimal.MaxValue, "decimal"),
        ("a", "string"), ("", "string"), ("12", "string"),
        (true, "bool"),
        ('c', "char"),
        (DimensionUnitType.Absolute, "DimensionUnitType"),
    };

    private static readonly string[] BinaryOperators = { "+", "-", "*", "/", "%", "<", ">", "<=", ">=" };

    [Fact]
    public void BinaryOperators_EveryOperandTypePair_MatchCSharpRuntimeBinder()
    {
        List<string> mismatches = new List<string>();
        int caseIndex = 0;

        foreach ((object left, string leftType) in Operands)
        {
            foreach ((object right, string rightType) in Operands)
            {
                if (!SweepScale.Includes(caseIndex++))
                {
                    continue;
                }
                StateSave state = BuildState(("I.A", left, leftType), ("I.B", right, rightType));
                foreach (string op in BinaryOperators)
                {
                    Outcome expected = ExpectedBinary(left, right, op);
                    Outcome actual = Actual($"I.A {op} I.B", state);
                    if (!expected.Equals(actual))
                    {
                        mismatches.Add($"{Describe(left)} {op} {Describe(right)}: expected {expected}, got {actual}");
                    }
                }
            }
        }

        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public void UnarySign_EveryNumericType_MatchesCSharpRuntimeBinder()
    {
        List<string> mismatches = new List<string>();

        foreach ((object operand, string type) in Operands)
        {
            StateSave state = BuildState(("I.A", operand, type));
            foreach (string op in new[] { "-", "+" })
            {
                Outcome expected = ExpectedSign(operand, op);
                Outcome actual = Actual($"{op}I.A", state);
                if (!expected.Equals(actual))
                {
                    mismatches.Add($"{op}{Describe(operand)}: expected {expected}, got {actual}");
                }
            }
        }

        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public void Operators_RepresentativeCases_ReturnPinnedValues()
    {
        StateSave state = BuildState(
            ("I.Byte", (byte)200, "byte"),
            ("I.Int", 7, "int"),
            ("I.Float", 2.5f, "float"),
            ("I.Double", 1.25d, "double"),
            ("I.Decimal", 3.5m, "decimal"),
            ("I.Long", -9L, "long"),
            ("I.Text", "a", "string"),
            ("I.Bool", true, "bool"));

        Evaluate("I.Byte + I.Byte", state).Value.ShouldBe(400);
        Evaluate("I.Int + I.Float", state).Value.ShouldBe(9.5f);
        Evaluate("I.Float * I.Double", state).Value.ShouldBe(3.125d);
        Evaluate("I.Double + I.Decimal", state).Value.ShouldBe(4.75m);
        Evaluate("I.Long - I.Int", state).Value.ShouldBe(-16L);
        Evaluate("I.Int / 2", state).Value.ShouldBe(3);
        Evaluate("I.Int % 4", state).Value.ShouldBe(3);
        Evaluate("I.Int < I.Float", state).Value.ShouldBe(false);
        Evaluate("I.Text + I.Int", state).Value.ShouldBe("a7");
        Evaluate("I.Int + I.Text", state).Value.ShouldBe("7a");

        EvaluatedSyntax.Failure = null;
        (Evaluate("I.Text + I.Bool", state)?.Value).ShouldBeNull();
        EvaluatedSyntax.Failure.ShouldBe("cannot be evaluated");

        EvaluatedSyntax.Failure = null;
        (Evaluate("I.Float / 0", state)?.Value).ShouldBeNull();
        EvaluatedSyntax.Failure.ShouldBe("divides by zero");
        EvaluatedSyntax.Failure = null;
    }

    [Fact]
    public void Operators_OperandWithNoCSharpOperator_AreReportedNotEvaluated()
    {
        StateSave state = BuildState(
            ("I.Int", 7, "int"),
            ("I.Bool", true, "bool"),
            ("I.Units", DimensionUnitType.Absolute, "DimensionUnitType"));

        foreach (string expression in new[] { "I.Int < I.Bool", "I.Int - I.Units", "I.Units * I.Int" })
        {
            EvaluatedSyntax.Failure = null;
            (Evaluate(expression, state)?.Value).ShouldBeNull(expression);
            EvaluatedSyntax.Failure.ShouldBe("cannot be evaluated", expression);
        }
        EvaluatedSyntax.Failure = null;
    }

    // The kinds of overflow a typed line can reach: the one int division with no int result, a negative number with a
    // literal beyond int, and a decimal with a number too large for it.
    [Theory]
    [InlineData("I.Min / -1")]
    [InlineData("I.Min / I.MinusOne")]
    [InlineData("I.MinusOne + 3000000000")]
    [InlineData("I.MinusOne < 9223372036854775808")]
    [InlineData("I.Huge * 1m")]
    [InlineData("79228162514264337593543950335m + 1")]
    public void Operators_ResultOutOfRange_AreReportedNotThrown(string expression)
    {
        Actual(expression, BuildOverflowState()).ShouldBe(new Outcome(null, "gives a number that is out of range", null));
    }

    // Values with no common type that holds both are different numbers.
    [Theory]
    [InlineData("I.MinusOne == 3000000000", false)]
    [InlineData("I.MinusOne != 3000000000", true)]
    [InlineData("9223372036854775808 == I.MinusOne", false)]
    [InlineData("I.Huge == 1m", false)]
    public void Equality_OperandOutOfRangeOfTheOtherType_IsNotEqual(string expression, bool expected)
    {
        Actual(expression, BuildOverflowState()).ShouldBe(new Outcome(expected, null, null));
    }

    private static StateSave BuildOverflowState() =>
        BuildState(("I.Min", int.MinValue, "int"), ("I.MinusOne", -1, "int"), ("I.Huge", 1e30f, "float"));

    #region Oracle

    // The evaluator before the rewrite: two numbers are converted to the wider of their types, a number or a string
    // with a number or a string is used as is. One deliberate change: any other pair (a bool, char or enum operand)
    // used to reach the binder as two nulls, which answered `-` with a silent null and `<` with false. C# has no
    // operator for those operands, so they are now reported as not evaluable, like `"a" - "b"`. An overflow, which used
    // to throw out of the evaluator, is reported too.
    private static Outcome ExpectedBinary(object left, object right, string op)
    {
        try
        {
            dynamic? a;
            dynamic? b;
            bool isLeftNumeric = IsNumeric(left);
            bool isRightNumeric = IsNumeric(right);
            if (isLeftNumeric && isRightNumeric)
            {
                Type wider = Wider(left.GetType(), right.GetType());
                a = Convert.ChangeType(left, wider);
                b = Convert.ChangeType(right, wider);
            }
            else if ((isLeftNumeric || left is string) && (isRightNumeric || right is string))
            {
                a = left;
                b = right;
            }
            else
            {
                return new Outcome(null, "cannot be evaluated", null);
            }

            try
            {
                object result = op switch
                {
                    "+" => a + b,
                    "-" => a - b,
                    "*" => a * b,
                    "/" => a / b,
                    "%" => a % b,
                    "<" => a < b,
                    ">" => a > b,
                    "<=" => a <= b,
                    _ => a >= b,
                };
                if (op == "/" && (result is float f && (float.IsInfinity(f) || float.IsNaN(f)) || result is double d && (double.IsInfinity(d) || double.IsNaN(d))))
                {
                    return new Outcome(null, "divides by zero", null);
                }
                if (op == "%" && (result is float fm && float.IsNaN(fm) || result is double dm && double.IsNaN(dm)))
                {
                    return new Outcome(null, "divides by zero", null);
                }
                return new Outcome(result, null, null);
            }
            catch (RuntimeBinderException)
            {
                return new Outcome(null, "cannot be evaluated", null);
            }
            catch (DivideByZeroException)
            {
                return new Outcome(null, "divides by zero", null);
            }
        }
        catch (OverflowException)
        {
            return new Outcome(null, "gives a number that is out of range", null);
        }
        catch (Exception exception)
        {
            return new Outcome(null, null, exception.GetType());
        }
    }

    private static Outcome ExpectedSign(object operand, string op)
    {
        if (!IsNumeric(operand))
        {
            return new Outcome(null, null, null);
        }
        dynamic value = operand;
        try
        {
            return new Outcome(op == "-" ? -value : +value, null, null);
        }
        catch (RuntimeBinderException)
        {
            return new Outcome(null, null, null);
        }
    }

    private static bool IsNumeric(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static Type Wider(Type left, Type right)
    {
        Type[] order =
        {
            typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
            typeof(int), typeof(uint), typeof(long), typeof(ulong),
            typeof(float), typeof(double), typeof(decimal)
        };
        return Array.IndexOf(order, left) >= Array.IndexOf(order, right) ? left : right;
    }

    #endregion

    #region Helpers

    private readonly record struct Outcome(object? Value, string? Failure, Type? Exception)
    {
        public bool Equals(Outcome other) =>
            Equals(Value, other.Value) && Value?.GetType() == other.Value?.GetType()
            && Failure == other.Failure && Exception == other.Exception;

        public override int GetHashCode() => 0;

        public override string ToString() => Exception != null ? $"throws {Exception.Name}"
            : Value != null ? $"{Value} ({Value.GetType().Name})"
            : $"null ({Failure ?? "silent"})";
    }

    private static Outcome Actual(string expression, StateSave state)
    {
        EvaluatedSyntax.Failure = null;
        try
        {
            EvaluatedSyntax? result = Evaluate(expression, state);
            return new Outcome(result?.Value, result?.Value == null ? EvaluatedSyntax.Failure : null, null);
        }
        catch (Exception exception)
        {
            return new Outcome(null, null, exception.GetType());
        }
        finally
        {
            EvaluatedSyntax.Failure = null;
        }
    }

    private static string Describe(object value) => $"({value.GetType().Name}){value}";

    private static EvaluatedSyntax Evaluate(string expression, StateSave state)
    {
        string csharp = EvaluatedSyntax.ConvertToCSharpSyntax(expression);
        Microsoft.CodeAnalysis.SyntaxNode syntax = Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseExpression(csharp);
        return EvaluatedSyntax.FromSyntaxNode(syntax, state);
    }

    private static StateSave BuildState(params (string name, object value, string type)[] variables)
    {
        StateSave state = new StateSave();
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        state.ParentContainer = screen;
        screen.States.Add(state);
        foreach ((string name, object value, string type) in variables)
        {
            state.Variables.Add(new VariableSave { Name = name, Value = value, Type = type, SetsValue = true });
        }
        return state;
    }

    #endregion
}
