using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Wireframe;
using Gum.Managers;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A reference with a leading <c>!</c>, or a path to an element whose name is not an identifier, with and without
/// Gum.Expressions (#9862).
/// </summary>
public class ReferenceNegationAndElementNameTests : BaseTestClass
{
    private readonly List<string> _errors = new List<string>();
    private readonly ComponentSave _reader;

    public ReferenceNegationAndElementNameTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;

        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        Add("A", 100f);
        Add("B", 30f);
        Add("my-card", 11f);
        Add("My Card", 12f);
        Add("2nd", 13f);
        Add("Folder/3rd small-card", 14f);
        Add("Café", 15f);
        ComponentSave holder = Add("Holder", 16f);
        holder.Instances.Add(new InstanceSave { Name = "my-box", BaseType = "A", ParentContainer = holder });
        holder.Instances.Add(new InstanceSave { Name = "Box", BaseType = "A", ParentContainer = holder });
        Set(holder, "my-box.X", "float", 17f);
        Set(holder, "Box.X", "float", 18f);

        _reader = Add("Reader", 0f);
        Set(_reader, "Yes", "bool", true);
        Set(_reader, "No", "bool", false);
        Set(_reader, "Size", "float", 50f);
        Set(_reader, "Count", "int", 4);
        Set(_reader, "Label", "string", "On");
        Set(_reader, "Number", "float", 7f);
        Set(_reader, "Flag", "bool", false);
        Set(_reader, "Text", "string", "old");
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= Record;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        base.Dispose();
    }

    private void Record(string message)
    {
        if (message.StartsWith("Variable reference"))
        {
            _errors.Add(message);
        }
    }

    private static ComponentSave Add(string name, float x)
    {
        ComponentSave component = new ComponentSave { Name = name };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Set(component, "X", "float", x);
        Set(component, "Visible", "bool", true);
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);
        return component;
    }

    private static void Set(ElementSave element, string name, string type, object value) =>
        element.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private object? Apply(string line)
    {
        ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner((InstanceSave?)null, line, _reader.DefaultState!);
        return _reader.DefaultState!.GetValue(LeftOf(line));
    }

    private static string LeftOf(string line) => line.Substring(0, line.IndexOf('=')).Trim();

    [Theory]
    [InlineData("Number = !No ? 1 : 2", 1f)]
    [InlineData("Number = !Yes ? 1 : 2", 2f)]
    [InlineData("Number = ! Components/A.Visible ? 1 : 2", 2f)]
    [InlineData("Text = !Yes ? \"a\" : \"b\"", "b")]
    [InlineData("Flag = !No && Yes", true)]
    // !(Yes && No) and !(No || Yes) have the other value.
    [InlineData("Flag = !Yes && No", false)]
    [InlineData("Flag = !No || Yes", true)]
    [InlineData("Flag = !No == Yes", true)]
    [InlineData("Flag = !(Yes && No)", true)]
    [InlineData("Flag = !(Size > 60) && !No", true)]
    public void Negation_InALongerLine_BindsAsInCSharp(string line, object expected)
    {
        if (expected is false)
        {
            _reader.DefaultState!.SetValue("Flag", true, "bool");
        }
        GumExpressionService.Initialize();

        Apply(line).ShouldBe(expected);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Number = !No ? 1 : 2")]
    [InlineData("Flag = !No && Yes")]
    [InlineData("Flag = !(No)")]
    public void Negation_InALongerLineWithoutThePackage_IsReported(string line)
    {
        object? before = _reader.DefaultState!.GetValue(LeftOf(line));

        Apply(line).ShouldBe(before);

        _errors.ShouldHaveSingleItem().ShouldContain("is an expression");
    }

    [Theory]
    [InlineData("Flag = !Size")]
    [InlineData("Number = !Size ? 1 : 2")]
    [InlineData("Number = Size ? 1 : 2")]
    [InlineData("Flag = !Size && Yes")]
    [InlineData("Flag = Yes || Size")]
    public void Number_WhereABoolIsNeeded_IsReported(string line)
    {
        GumExpressionService.Initialize();

        Apply(line);

        _errors.ShouldHaveSingleItem().ShouldContain("cannot be evaluated");
    }

    [Theory]
    [InlineData("Number = Components/my-card.X", 11f)]
    [InlineData("Number = Components/My Card.X", 12f)]
    [InlineData("Number = Components/2nd.X", 13f)]
    [InlineData("Number = Components/Folder/3rd small-card.X", 14f)]
    [InlineData("Number = Components/Café.X", 15f)]
    [InlineData("Number = Components/Holder.my-box.X", 17f)]
    [InlineData("Number = Components/my-card.X - 5", 6f)]
    [InlineData("Flag = !Components/my-card.Visible", false)]
    public void ElementName_ThatIsNoIdentifier_IsReadWithAndWithoutThePackage(string line, object expected)
    {
        _reader.DefaultState!.SetValue("Flag", true, "bool");
        Apply(line).ShouldBe(expected);

        _reader.DefaultState!.SetValue("Number", 7f, "float");
        _reader.DefaultState!.SetValue("Flag", true, "bool");
        GumExpressionService.Initialize();

        Apply(line).ShouldBe(expected);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Number = Components/A.X-Components/B.X", 70f)]
    [InlineData("Number = Components/A.X - Components/B.X", 70f)]
    [InlineData("Number = Components/my-card.X-Components/2nd.X", -2f)]
    [InlineData("Number = Components/A.X-Size", 50f)]
    [InlineData("Number = Components/A.X-3", 97f)]
    [InlineData("Number = Size-Components/B.X", 20f)]
    // Holder has an instance Box and none called X-Box.
    [InlineData("Number = Components/Holder.X-Components/Holder.Box.X", -2f)]
    [InlineData("Number = Components/Holder.my-box.X-Components/Holder.Box.X", -1f)]
    public void Dash_AfterAVariable_Subtracts(string line, float expected)
    {
        GumExpressionService.Initialize();

        Apply(line).ShouldBe(expected);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Number = Size", 50f)]
    [InlineData("Number = -Size", -50f)]
    [InlineData("Number = Size-Count", 46f)]
    [InlineData("Number = Size - Count * 2", 42f)]
    [InlineData("Number = Size/Count", 12.5f)]
    [InlineData("Number = Size/Components/A.X", 0.5f)]
    [InlineData("Number = Size / Components/A.X", 0.5f)]
    [InlineData("Number = (Components/A.X + Components/B.X)/2", 65f)]
    [InlineData("Number = Components/A.Visible ? Components/A.X : Components/B.X", 100f)]
    [InlineData("Number = Yes ? 1 : 2", 1f)]
    [InlineData("Number = Max(Components/B.X, Size)", 50f)]
    [InlineData("Flag = !No", true)]
    [InlineData("Flag = !!Yes", true)]
    [InlineData("Flag = No != Yes", true)]
    [InlineData("Flag = Yes && !No", true)]
    [InlineData("Text = \"Components/my-card.X !a\"", "Components/my-card.X !a")]
    [InlineData("Text = Label == \"On\" ? \"a-b.c\" : \"d\"", "a-b.c")]
    public void CommonForm_KeepsItsValue(string line, object expected)
    {
        GumExpressionService.Initialize();

        Apply(line).ShouldBe(expected);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void AllBranches_OfANegatedConditional_AreNegated()
    {
        GumExpressionService.Initialize();

        List<object> values = ElementSaveExtensions
            .GetAllVariableReferenceBranches(null, "Flag = !(Yes ? No : Yes)", _reader.DefaultState!)!.Value.Values.ToList();

        values.ShouldBe(new List<object> { true, false });
    }

    [Theory]
    [InlineData("X = Components/my-card.X", "Components/my-card")]
    [InlineData("X = Components/My Card.X", "Components/My Card")]
    [InlineData("X = Components/2nd.X", "Components/2nd")]
    public void Graph_NamesTheElementARowReads(string line, string expected)
    {
        _reader.DefaultState!.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = { line } });

        ReferenceRow row = VariableReferenceGraph.GetFor(_reader).OrderedRows.ShouldHaveSingleItem();

        row.ElementReads.ShouldBe(new[] { expected });
        VariableReferenceGraph.GetElementPathReads(line).ShouldBe(new[] { (expected, "X") });
    }

    [Fact]
    public void Graph_RowReadingItsOwnElementByAName_ThatIsNoIdentifier_ReadsTheVariable()
    {
        ComponentSave card = ObjectFinder.Self.GetComponent("my-card")!;
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = { "Y = Components/my-card.X" }
        });

        VariableReferenceGraph.GetFor(card).OrderedRows.ShouldHaveSingleItem().Reads.ShouldBe(new[] { "X" });
    }
}
