using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Without Gum.Expressions a reference between variables of different types keeps the target's old value and
/// reports an error through <see cref="CustomSetPropertyOnRenderable.PropertyAssignmentError"/> instead of throwing at
/// creation (#6428). Variables of the same type, and the conversions the setters already make, are unchanged.
/// </summary>
public class ReferenceBetweenMismatchedTypesTests : BaseTestClass
{
    private readonly List<string> _errors = new();

    public ReferenceBetweenMismatchedTypesTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    // PropertyAssignmentError also carries font and file failures; only the reference messages are under test.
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
        base.Dispose();
    }

    // Each row: the target variable, its authored value (the old value the reference must keep), the source variable
    // and its authored value. Together they cover every way the types can differ.
    public static TheoryData<string, object, string, object> MismatchedPairs => new()
    {
        { "Width", 77f, "FontSize", 24 },            // int into float
        { "Red", 7, "Width", 150f },                  // float into int
        { "Width", 77f, "IsBold", true },             // bool into float
        { "Width", 77f, "Text", "wide" },             // string into float
        { "Text", "authored", "FontSize", 24 },       // int into string
        { "Visible", true, "FontSize", 24 },          // int into bool
        { "XOrigin", HorizontalAlignment.Center, "YOrigin", VerticalAlignment.Bottom }, // one enum into another
        { "HorizontalAlignment", HorizontalAlignment.Left, "Text", "Right" }, // string into enum
    };

    [Theory]
    [MemberData(nameof(MismatchedPairs))]
    public void Create_MismatchedTypes_DoesNotThrowAndKeepsTheOldValue(string target, object authored, string source, object sourceValue)
    {
        GraphicalUiElement targetGue = null!;

        Should.NotThrow(() => targetGue = CreatePair($"{target} = Source.{source}", out _, (target, authored), (source, sourceValue)));

        Read(targetGue, target).ShouldBe(authored);
    }

    [Theory]
    [MemberData(nameof(MismatchedPairs))]
    public void Create_MismatchedTypes_ReportsAnErrorNamingTheReference(string target, object authored, string source, object sourceValue)
    {
        TryCreate($"{target} = Source.{source}", (target, authored), (source, sourceValue));

        _errors.ShouldNotBeEmpty();
        _errors.ShouldAllBe(message => message.Contains($"{target} = Source.{source}") && message.Contains(target));
    }

    [Fact]
    public void Create_IntIntoFloat_ErrorNamesTheTypesAndPointsToGumExpressions()
    {
        TryCreate("Width = Source.FontSize", ("Width", 77f), ("FontSize", 24));

        _errors.ShouldNotBeEmpty();
        _errors[0].ShouldBe(
            "Variable reference 'Width = Source.FontSize' was not applied in Pair (Container): Source.FontSize is an int and Target.Width is a float. " +
            "Add the Gum.Expressions package and call GumExpressionService.Initialize() to convert between them. " +
            "Target.Width keeps its current value.");
    }

    [Fact]
    public void Create_BoolIntoFloat_ErrorSaysTheTypesCannotBeConverted()
    {
        TryCreate("Width = Source.IsBold", ("Width", 77f), ("IsBold", true));

        _errors.ShouldNotBeEmpty();
        _errors[0].ShouldBe(
            "Variable reference 'Width = Source.IsBold' was not applied in Pair (Container): Source.IsBold is a bool and Target.Width is a float, " +
            "which cannot be converted. Target.Width keeps its current value.");
    }

    [Theory]
    [InlineData("Width", 77f, "IsBold", true)]
    [InlineData("Width", 77f, "Text", "wide")]
    [InlineData("Visible", true, "FontSize", 24)]
    public void Create_TypesNoConversionCanBridge_DoNotSuggestGumExpressions(string target, object authored, string source, object sourceValue)
    {
        TryCreate($"{target} = Source.{source}", (target, authored), (source, sourceValue));

        _errors.ShouldNotBeEmpty();
        _errors.ShouldAllBe(message => !message.Contains("Gum.Expressions"));
    }

    [Theory]
    [InlineData("Width", 77f, "FontSize", 24)]
    [InlineData("Red", 7, "Width", 150f)]
    [InlineData("Text", "authored", "FontSize", 24)]
    [InlineData("HorizontalAlignment", HorizontalAlignment.Left, "Text", "Right")]
    public void Create_TypesGumExpressionsConverts_SuggestGumExpressions(string target, object authored, string source, object sourceValue)
    {
        TryCreate($"{target} = Source.{source}", (target, authored), (source, sourceValue));

        _errors.ShouldNotBeEmpty();
        _errors.ShouldAllBe(message => message.Contains("Add the Gum.Expressions package"));
    }

    [Fact]
    public void LiveUpdate_MismatchedTypes_DoesNotThrowAndKeepsTheOldValue()
    {
        GraphicalUiElement target = null!;
        GraphicalUiElement source = null!;
        Should.NotThrow(() => target = CreatePair("Width = Source.FontSize", out source, ("Width", 77f), ("FontSize", 24)));

        Should.NotThrow(() => ((TextRuntime)source).FontSize = 30);

        Read(target, "Width").ShouldBe(77f);
        _errors.ShouldNotBeEmpty();
    }

    // A fractional FontSize reads as a float, but FontSize is declared int, so it is still the refused int-into-float pair.
    [Fact]
    public void LiveUpdate_FractionalFontSizeIntoFloat_KeepsTheOldValue()
    {
        GraphicalUiElement target = CreatePair("Width = Source.FontSize", out GraphicalUiElement source, ("Width", 77f), ("FontSize", 24));

        ((TextRuntime)source).FontSize = 30.5f;

        Read(target, "Width").ShouldBe(77f);
    }

    [Fact]
    public void LiveUpdate_IntIntoString_KeepsTheOldText()
    {
        GraphicalUiElement target = CreatePair("Text = Source.FontSize", out GraphicalUiElement source, ("Text", "authored"), ("FontSize", 24));

        ((TextRuntime)source).FontSize = 30;

        ((TextRuntime)target).Text.ShouldBe("authored");
    }

    [Fact]
    public void ApplyAllVariableReferences_MismatchedTypes_KeepsTheOldValueAndReports()
    {
        BuildPair("Width = Source.FontSize", useExpressions: false, ("Width", 77f), ("FontSize", 24));
        ComponentSave pair = ObjectFinder.Self.GumProjectSave!.Components[0];

        Should.NotThrow(() => ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences());

        pair.DefaultState!.GetValue("Target.Width").ShouldBe(77f);
        _errors.ShouldNotBeEmpty();
    }

    [Fact]
    public void LiveUpdate_BrokenRowChangingEveryFrame_ReportsOnce()
    {
        GraphicalUiElement target = CreatePair("Width = Source.FontSize", out GraphicalUiElement source, ("Width", 77f), ("FontSize", 24));

        for (int frame = 0; frame < 300; frame++)
        {
            ((TextRuntime)source).FontSize = 25 + frame;
        }

        _errors.Count.ShouldBe(1);
        Read(target, "Width").ShouldBe(77f);
    }

    [Fact]
    public void LiveUpdate_BrokenRowChangedThroughSetProperty_ReportsOnce()
    {
        CreatePair("Width = Source.FontSize", out GraphicalUiElement source, ("Width", 77f), ("FontSize", 24));

        for (int frame = 0; frame < 300; frame++)
        {
            source.SetProperty("FontSize", 25 + frame);
        }

        _errors.Count.ShouldBe(1);
    }

    [Fact]
    public void Create_TheSameBrokenComponentTwice_EachNewInstanceReportsOnceForItself()
    {
        ComponentSave pair = BuildPair("Width = Source.FontSize", useExpressions: false, ("Width", 77f), ("FontSize", 24));

        GraphicalUiElement first = pair.ToGraphicalUiElement();
        _errors.Count.ShouldBe(1);
        GraphicalUiElement second = pair.ToGraphicalUiElement();
        _errors.Count.ShouldBe(2);

        ((TextRuntime)first.GetGraphicalUiElementByName("Source")!).FontSize = 30;
        ((TextRuntime)second.GetGraphicalUiElementByName("Source")!).FontSize = 31;
        _errors.Count.ShouldBe(2);
    }

    [Fact]
    public void ApplyAllVariableReferences_BrokenRow_ReportsOncePerCall()
    {
        BuildPair("Width = Source.FontSize", useExpressions: false, ("Width", 77f), ("FontSize", 24));
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;

        project.ApplyAllVariableReferences();
        _errors.Count.ShouldBe(1);
        project.ApplyAllVariableReferences();

        _errors.Count.ShouldBe(2);
    }

    [Fact]
    public void Create_ASubscriberThrows_CreationStillCompletesAndTheFailureIsWrittenToConsoleError()
    {
        // The pair's Texts also report that their font can't be resolved in this host; that path doesn't guard its
        // subscribers, and this test is about the reference report.
        Action<string> throwing = message =>
        {
            if (!message.StartsWith("No usable font"))
            {
                throw new InvalidOperationException("the subscriber failed");
            }
        };
        System.IO.TextWriter originalError = Console.Error;
        System.IO.StringWriter captured = new System.IO.StringWriter();
        Console.SetError(captured);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += throwing;
        GraphicalUiElement target = null!;
        try
        {
            Should.NotThrow(() => target = CreatePair("Width = Source.FontSize", out _, ("Width", 77f), ("FontSize", 24)));
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= throwing;
            Console.SetError(originalError);
        }

        Read(target, "Width").ShouldBe(77f);
        captured.ToString().ShouldContain("the subscriber failed");
    }

    [Fact]
    public void Create_MismatchedTypes_WritesTheMessageToConsoleError()
    {
        System.IO.TextWriter originalError = Console.Error;
        System.IO.StringWriter captured = new System.IO.StringWriter();
        Console.SetError(captured);
        try
        {
            TryCreate("Width = Source.FontSize", ("Width", 77f), ("FontSize", 24));
        }
        finally
        {
            Console.SetError(originalError);
        }

        captured.ToString().ShouldContain("[Gum] Variable reference 'Width = Source.FontSize' was not applied in Pair");
    }

    [Theory]
    [InlineData("MinWidth", 50f, "FontSize", 24)]
    [InlineData("MaxWidth", 50f, "FontSize", 24)]
    [InlineData("MinHeight", 50f, "Red", 9)]
    [InlineData("MaxHeight", 50f, "Alpha", 9)]
    [InlineData("MaxNumberOfLines", 3, "Width", 150f)]
    public void LiveUpdate_MismatchedTypesIntoANullableVariable_KeepsTheOldValue(string target, object authored, string source, object sourceValue)
    {
        GraphicalUiElement targetGue = null!;
        GraphicalUiElement sourceGue = null!;
        Should.NotThrow(() => targetGue = CreatePair($"{target} = Source.{source}", out sourceGue, (target, authored), (source, sourceValue)));

        sourceGue.SetProperty(source, sourceValue is int sourceInt ? sourceInt + 1 : (object)((float)sourceValue + 1));

        Read(targetGue, target).ShouldBe(authored);
    }

    [Fact]
    public void ApplyAllVariableReferences_ThenCreate_DoesNotThrow()
    {
        ComponentSave pair = BuildPair("Width = Source.IsBold", useExpressions: false, ("Width", 77f), ("IsBold", true));
        ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences();

        GraphicalUiElement created = null!;
        Should.NotThrow(() => created = pair.ToGraphicalUiElement());

        ((TextRuntime)created.GetGraphicalUiElementByName("Target")!).Width.ShouldBe(77f);
    }

    [Fact]
    public void Create_MismatchedTypesWithGumExpressions_StillConverts()
    {
        GraphicalUiElement target = CreatePair("Width = Source.FontSize", out _, useExpressions: true, ("Width", 77f), ("FontSize", 24));

        ((TextRuntime)target).Width.ShouldBe(24f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_StringNamingAnEnumValueWithGumExpressions_StillConverts()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.Text", out _, useExpressions: true,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("Text", "Right"));

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    // With Gum.Expressions an enum value read into a different enum type is refused like it is without the package
    // (#6441): Enum.ToObject on its number would turn VerticalAlignment.Bottom into HorizontalAlignment.Right.
    public static TheoryData<string, object, string, object> OtherEnumTypePairs => new()
    {
        { "XOrigin", HorizontalAlignment.Center, "YOrigin", VerticalAlignment.Bottom },
        { "YOrigin", VerticalAlignment.Center, "XOrigin", HorizontalAlignment.Right },
        { "HorizontalAlignment", HorizontalAlignment.Left, "VerticalAlignment", VerticalAlignment.Bottom },
        { "VerticalAlignment", VerticalAlignment.Top, "HorizontalAlignment", HorizontalAlignment.Right },
    };

    [Theory]
    [MemberData(nameof(OtherEnumTypePairs))]
    public void Create_EnumIntoOtherEnumTypeWithGumExpressions_KeepsTheOldValue(string target, object authored, string source, object sourceValue)
    {
        GraphicalUiElement targetGue = CreatePair($"{target} = Source.{source}", out _, useExpressions: true, (target, authored), (source, sourceValue));

        Read(targetGue, target).ShouldBe(authored);
    }

    [Fact]
    public void Create_EnumIntoOtherEnumTypeWithGumExpressions_ReportsThatItCannotBeConverted()
    {
        TryCreate("XOrigin = Source.YOrigin", useExpressions: true,
            ("XOrigin", HorizontalAlignment.Center), ("YOrigin", VerticalAlignment.Bottom));

        _errors.ShouldBe(new[]
        {
            "Variable reference 'XOrigin = Source.YOrigin' was not applied in Pair (Container): Source.YOrigin is a VerticalAlignment " +
            "and Target.XOrigin is a HorizontalAlignment, which cannot be converted. Target.XOrigin keeps its current value."
        });
    }

    [Fact]
    public void Create_EnumIntoOtherEnumTypeWithoutGumExpressions_ReportsTheSameMessage()
    {
        TryCreate("XOrigin = Source.YOrigin", useExpressions: false,
            ("XOrigin", HorizontalAlignment.Center), ("YOrigin", VerticalAlignment.Bottom));

        _errors.ShouldBe(new[]
        {
            "Variable reference 'XOrigin = Source.YOrigin' was not applied in Pair (Container): Source.YOrigin is a VerticalAlignment " +
            "and Target.XOrigin is a HorizontalAlignment, which cannot be converted. Target.XOrigin keeps its current value."
        });
    }

    [Fact]
    public void LiveUpdate_EnumIntoOtherEnumTypeWithGumExpressions_KeepsTheOldValueAndReportsOnce()
    {
        GraphicalUiElement target = CreatePair("XOrigin = Source.YOrigin", out GraphicalUiElement source, useExpressions: true,
            ("XOrigin", HorizontalAlignment.Center), ("YOrigin", VerticalAlignment.Bottom));

        ((TextRuntime)source).YOrigin = VerticalAlignment.Top;
        ((TextRuntime)source).YOrigin = VerticalAlignment.Center;
        source.SetProperty("YOrigin", VerticalAlignment.Bottom);

        Read(target, "XOrigin").ShouldBe(HorizontalAlignment.Center);
        _errors.Count.ShouldBe(1);
    }

    [Fact]
    public void ApplyAllVariableReferences_EnumIntoOtherEnumTypeWithGumExpressions_KeepsTheOldValueAndReports()
    {
        BuildPair("XOrigin = Source.YOrigin", useExpressions: true,
            ("XOrigin", HorizontalAlignment.Center), ("YOrigin", VerticalAlignment.Bottom));
        ComponentSave pair = ObjectFinder.Self.GumProjectSave!.Components[0];

        ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences();

        pair.DefaultState!.GetValue("Target.XOrigin").ShouldBe(HorizontalAlignment.Center);
        _errors.Count.ShouldBe(1);
    }

    // A float the int cannot hold (infinity, NaN, beyond the int range) is refused with Gum.Expressions too, rather than
    // becoming a platform-defined int (#6456). The variable keeps its value and the row is reported once.
    [Theory]
    [InlineData(float.PositiveInfinity, "Infinity")]
    [InlineData(float.NegativeInfinity, "-Infinity")]
    [InlineData(float.NaN, "NaN")]
    [InlineData(1e10f, "1E+10")]
    [InlineData(2147483648f, "2.1474836E+09")]
    public void Create_FloatTheIntCannotHoldWithGumExpressions_KeepsTheOldValueAndReports(float sourceValue, string shown)
    {
        GraphicalUiElement target = CreatePair("OutlineThickness = Source.Z", out _, useExpressions: true, ("OutlineThickness", 7), ("Z", sourceValue));

        Read(target, "OutlineThickness").ShouldBe(7);
        _errors.ShouldBe(new[]
        {
            $"Variable reference 'OutlineThickness = Source.Z' was not applied in Pair (Container): Source.Z is {shown}, " +
            "which does not fit the int Target.OutlineThickness. Target.OutlineThickness keeps its current value."
        });
    }

    [Fact]
    public void LiveUpdate_FloatTheIntCannotHoldWithGumExpressions_KeepsTheOldValueAndReportsOnce()
    {
        GraphicalUiElement target = CreatePair("OutlineThickness = Source.Z", out GraphicalUiElement source, useExpressions: true, ("OutlineThickness", 7), ("Z", 5f));
        Read(target, "OutlineThickness").ShouldBe(5);

        source.SetProperty("Z", float.PositiveInfinity);
        source.SetProperty("Z", 1e10f);

        Read(target, "OutlineThickness").ShouldBe(5);
        _errors.Count.ShouldBe(1);
    }

    [Fact]
    public void LiveUpdate_FloatTheIntCannotHoldIntoNullableIntWithGumExpressions_KeepsTheOldValue()
    {
        GraphicalUiElement target = CreatePair("MaxNumberOfLines = Source.Z", out GraphicalUiElement source, useExpressions: true,
            ("MaxNumberOfLines", 3), ("Z", 5f));

        source.SetProperty("Z", float.PositiveInfinity);

        Read(target, "MaxNumberOfLines").ShouldBe(5);
        _errors.Count.ShouldBe(1);
    }

    [Fact]
    public void ApplyAllVariableReferences_FloatTheIntCannotHoldWithGumExpressions_KeepsTheOldValueAndReports()
    {
        BuildPair("OutlineThickness = Source.Z", useExpressions: true, ("OutlineThickness", 7), ("Z", float.PositiveInfinity));
        ComponentSave pair = ObjectFinder.Self.GumProjectSave!.Components[0];

        ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences();

        pair.DefaultState!.GetValue("Target.OutlineThickness").ShouldBe(7);
        _errors.Count.ShouldBe(1);
    }

    // The same for a finite double beyond the float range, which would round to infinity. The double comes from a variable
    // authored as a double on the source instance.
    [Theory]
    [InlineData(1e300, "1E+300")]
    [InlineData(-1e300, "-1E+300")]
    [InlineData(3.4028235677973366e38, "3.4028235677973366E+38")]
    public void Create_DoubleBeyondTheFloatRangeWithGumExpressions_KeepsTheOldValueAndReports(double sourceValue, string shown)
    {
        GraphicalUiElement target = CreatePair("Z = Source.Big", out _, useExpressions: true, ("Z", 7f), ("Big", sourceValue));

        Read(target, "Z").ShouldBe(7f);
        _errors.ShouldBe(new[]
        {
            $"Variable reference 'Z = Source.Big' was not applied in Pair (Container): Source.Big is {shown}, " +
            "which does not fit the float Target.Z. Target.Z keeps its current value."
        });
    }

    [Fact]
    public void ApplyAllVariableReferences_DoubleBeyondTheFloatRangeWithGumExpressions_KeepsTheOldValueAndReports()
    {
        BuildPair("Z = Source.Big", useExpressions: true, ("Z", 7f), ("Big", 1e300));
        ComponentSave pair = ObjectFinder.Self.GumProjectSave!.Components[0];

        ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences();

        pair.DefaultState!.GetValue("Target.Z").ShouldBe(7f);
        _errors.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(3.4e38)]
    public void Create_DoubleTheFloatCanHoldWithGumExpressions_AppliesWithoutReporting(double sourceValue)
    {
        GraphicalUiElement target = CreatePair("Z = Source.Big", out _, useExpressions: true, ("Z", 7f), ("Big", sourceValue));

        Read(target, "Z").ShouldBe((float)sourceValue);
        _errors.ShouldBeEmpty();
    }

    // A value the int can hold is never reported as not fitting, fraction or not.
    [Theory]
    [InlineData(3.7f, 3)]
    [InlineData(-2147483648f, int.MinValue)]
    public void Create_FractionalOrBoundaryFloatWithGumExpressions_AppliesWithoutReporting(float sourceValue, int expected)
    {
        GraphicalUiElement target = CreatePair("OutlineThickness = Source.Z", out _, useExpressions: true, ("OutlineThickness", 7), ("Z", sourceValue));

        Read(target, "OutlineThickness").ShouldBe(expected);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_FloatTheIntCanHoldWithGumExpressions_Applies()
    {
        GraphicalUiElement target = CreatePair("MaxNumberOfLines = Source.Z", out _, useExpressions: true,
            ("MaxNumberOfLines", 3), ("Z", 2147483520f));

        Read(target, "MaxNumberOfLines").ShouldBe(2147483520);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_SameEnumTypeWithGumExpressions_Applies()
    {
        GraphicalUiElement target = CreatePair("XOrigin = Source.HorizontalAlignment", out _, useExpressions: true,
            ("XOrigin", HorizontalAlignment.Left), ("HorizontalAlignment", HorizontalAlignment.Right));

        ((TextRuntime)target).XOrigin.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void LiveUpdate_SameEnumTypeWithGumExpressions_Applies()
    {
        GraphicalUiElement target = CreatePair("XOrigin = Source.XOrigin", out GraphicalUiElement source, useExpressions: true,
            ("XOrigin", HorizontalAlignment.Left), ("XOrigin", HorizontalAlignment.Center));

        ((TextRuntime)source).XOrigin = HorizontalAlignment.Right;

        ((TextRuntime)target).XOrigin.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyAllVariableReferences_SameEnumTypeWithGumExpressions_Applies()
    {
        BuildPair("XOrigin = Source.XOrigin", useExpressions: true,
            ("XOrigin", HorizontalAlignment.Left), ("XOrigin", HorizontalAlignment.Right));
        ComponentSave pair = ObjectFinder.Self.GumProjectSave!.Components[0];

        ObjectFinder.Self.GumProjectSave!.ApplyAllVariableReferences();

        pair.DefaultState!.GetValue("Target.XOrigin").ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_WholeNumberIntoEnumWithGumExpressions_SelectsTheEnumValue()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.FontSize", out _, useExpressions: true,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("FontSize", 2));

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void LiveUpdate_WholeNumberIntoEnumWithGumExpressions_SelectsTheEnumValue()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.Red", out GraphicalUiElement source, useExpressions: true,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("Red", 2));

        ((TextRuntime)source).Red = 1;

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Center);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_TextNamingAnEnumValueWithGumExpressions_IgnoresCase()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.Text", out _, useExpressions: true,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("Text", "rIGHT"));

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_EnumIntoStringWithGumExpressions_WritesTheValueName()
    {
        GraphicalUiElement target = CreatePair("Text = Source.HorizontalAlignment", out _, useExpressions: true,
            ("Text", "authored"), ("HorizontalAlignment", HorizontalAlignment.Right));

        ((TextRuntime)target).Text.ShouldBe("Right");
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_EnumIntoIntWithGumExpressions_KeepsTheOldValue()
    {
        GraphicalUiElement target = CreatePair("FontSize = Source.HorizontalAlignment", out _, useExpressions: true,
            ("FontSize", 18), ("HorizontalAlignment", HorizontalAlignment.Right));

        ((TextRuntime)target).FontSize.ShouldBe(18f);
    }

    [Fact]
    public void Create_EnumIntoFloatWithGumExpressions_KeepsTheOldValue()
    {
        GraphicalUiElement target = CreatePair("Width = Source.HorizontalAlignment", out _, useExpressions: true,
            ("Width", 77f), ("HorizontalAlignment", HorizontalAlignment.Right));

        ((TextRuntime)target).Width.ShouldBe(77f);
    }

    [Fact]
    public void Create_BoolIntoFloatWithGumExpressions_KeepsTheOldValueWithoutThrowing()
    {
        GraphicalUiElement target = CreatePair("Width = Source.IsBold", out _, useExpressions: true, ("Width", 77f), ("IsBold", true));

        ((TextRuntime)target).Width.ShouldBe(77f);
    }

    [Fact]
    public void Create_SameType_Applies()
    {
        GraphicalUiElement target = CreatePair("Width = Source.Width", out _, ("Width", 77f), ("Width", 150f));

        ((TextRuntime)target).Width.ShouldBe(150f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_SameTypeString_Applies()
    {
        GraphicalUiElement target = CreatePair("Text = Source.Text", out _, ("Text", "authored"), ("Text", "copied"));

        ((TextRuntime)target).Text.ShouldBe("copied");
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_SameEnumType_Applies()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.HorizontalAlignment", out _,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("HorizontalAlignment", HorizontalAlignment.Right));

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_FloatIntoNullableFloat_Applies()
    {
        GraphicalUiElement target = CreatePair("MinWidth = Source.Width", out _, ("MinWidth", 5f), ("Width", 150f));

        ((TextRuntime)target).MinWidth.ShouldBe(150f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_FloatVariableIntoFontSize_StaysFractional()
    {
        GraphicalUiElement target = CreatePair("FontSize = Source.Width", out _, ("FontSize", 18), ("Width", 12.5f));

        ((TextRuntime)target).FontSize.ShouldBe(12.5f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_FontSizeIntoFontSize_Applies()
    {
        GraphicalUiElement target = CreatePair("FontSize = Source.FontSize", out _, ("FontSize", 18), ("FontSize", 30));

        ((TextRuntime)target).FontSize.ShouldBe(30f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_IntIntoEnum_Applies()
    {
        GraphicalUiElement target = CreatePair("HorizontalAlignment = Source.FontSize", out _,
            ("HorizontalAlignment", HorizontalAlignment.Left), ("FontSize", 2));

        ((TextRuntime)target).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Create_NegatedBoolIntoBool_Applies()
    {
        GraphicalUiElement target = CreatePair("Visible = !Source.IsBold", out _, ("Visible", true), ("IsBold", true));

        ((TextRuntime)target).Visible.ShouldBe(false);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void LiveUpdate_NegatedBoolIntoBool_Follows()
    {
        GraphicalUiElement target = CreatePair("Visible = !Source.Visible", out GraphicalUiElement source, ("Visible", true), ("FontSize", 24));
        target.Visible.ShouldBe(false);

        source.Visible = false;

        target.Visible.ShouldBe(true);
        _errors.ShouldBeEmpty();
    }

    // The type a row writes comes from the instance's base element, which can change in place, directly or through
    // the base element's own base, or by replacing the base element with a new one of the same name (a reload).
    [Theory]
    [InlineData("instance")]
    [InlineData("base")]
    [InlineData("replaced")]
    public void LiveUpdate_TargetBaseTypeChangedToAnotherType_ReportsTheMismatch(string change)
    {
        ComponentSave pair = ReferencePairBuilder.Build("Value = Source.Text", false,
            new (string, object?)[] { ("Width", 10f), ("Text", "hi") }, targetBaseType: "TextComp");
        NewComponentWithValue("TextBase", "Container", "string", "start");
        bool throughBase = change != "instance";
        ComponentSave textComp = NewComponentWithValue("TextComp", throughBase ? "TextBase" : "Container", "string", "start");
        if (throughBase)
        {
            textComp.DefaultState!.Variables.Clear();
        }
        NewComponentWithValue("NumComp", "Container", "float", 0f);
        GraphicalUiElement source = pair.ToGraphicalUiElement().GetGraphicalUiElementByName("Source")!;
        ((TextRuntime)source).Text = "yo";
        _errors.ShouldBeEmpty();

        if (change == "instance")
        {
            pair.Instances.Find(instance => instance.Name == "Target")!.BaseType = "NumComp";
        }
        else if (change == "base")
        {
            textComp.BaseType = "NumComp";
        }
        else
        {
            ObjectFinder.Self.GumProjectSave!.Components.Remove(textComp);
            ComponentSave reloaded = new ComponentSave { Name = "TextComp", BaseType = "NumComp" };
            reloaded.States.Add(new StateSave { Name = "Default", ParentContainer = reloaded });
            ObjectFinder.Self.GumProjectSave.Components.Add(reloaded);
        }
        ((TextRuntime)source).Text = "zz";

        _errors.Count.ShouldBe(1);
        _errors[0].ShouldContain("float");
    }

    private static ComponentSave NewComponentWithValue(string name, string baseType, string type, object value)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "Value", Type = type, Value = value, SetsValue = true });
        component.States.Add(state);
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);
        return component;
    }

    // A "/" made the plain lookup take the right side for an element path (Components/X.Y) and cut it at a dot it
    // does not have.
    [Theory]
    [InlineData("Width = 10 / 2")]
    [InlineData("Width = Source.FontSize * 2 + 1")]
    public void Create_ExpressionWithoutGumExpressions_KeepsTheOldValueAndReportsOnce(string row)
    {
        GraphicalUiElement target = null!;

        Should.NotThrow(() => target = CreatePair(row, out _, ("Width", 77f), ("FontSize", 24)));

        Read(target, "Width").ShouldBe(77f);
        string right = row.Substring(row.IndexOf('=') + 1).Trim();
        _errors.ShouldBe(new[]
        {
            $"Variable reference '{row}' was not applied in Pair (Container): {right} is an expression. " +
            "Add the Gum.Expressions package and call GumExpressionService.Initialize() to evaluate it. " +
            "Target.Width keeps its current value."
        });
    }

    // A live change to what the expression reads keeps the value and adds no second report.
    [Fact]
    public void LiveUpdate_ExpressionWithoutGumExpressions_KeepsTheOldValueAndReportsOnlyAtCreation()
    {
        GraphicalUiElement target = CreatePair("Width = Source.FontSize * 2", out GraphicalUiElement source, ("Width", 77f), ("FontSize", 24));
        _errors.Count.ShouldBe(1);

        ((TextRuntime)source).FontSize = 30;

        Read(target, "Width").ShouldBe(77f);
        _errors.Count.ShouldBe(1);
    }

    private static object? Read(GraphicalUiElement element, string name)
    {
        element.TryGetProperty(name, out object? value).ShouldBeTrue();
        return value;
    }

    private GraphicalUiElement CreatePair(string row, out GraphicalUiElement source, params (string Name, object? Value)[] authored)
        => CreatePair(row, out source, useExpressions: false, authored);

    private GraphicalUiElement CreatePair(string row, out GraphicalUiElement source, bool useExpressions, params (string Name, object? Value)[] authored)
    {
        ComponentSave pair = BuildPair(row, useExpressions, authored);
        GraphicalUiElement root = pair.ToGraphicalUiElement();
        source = root.GetGraphicalUiElementByName("Source")!;
        return root.GetGraphicalUiElementByName("Target")!;
    }

    // Creates the pair like CreatePair but leaves a throw to the caller's assertion on _errors (the throw itself is
    // pinned by the Create_MismatchedTypes_DoesNotThrow tests).
    private void TryCreate(string row, params (string Name, object? Value)[] authored)
        => TryCreate(row, useExpressions: false, authored);

    private void TryCreate(string row, bool useExpressions, params (string Name, object? Value)[] authored)
    {
        ComponentSave pair = BuildPair(row, useExpressions, authored);
        try
        {
            pair.ToGraphicalUiElement();
        }
        catch (InvalidCastException)
        {
        }
    }

    private static ComponentSave BuildPair(string row, bool useExpressions, params (string Name, object? Value)[] authored)
        => ReferencePairBuilder.Build(row, useExpressions, authored);
}
