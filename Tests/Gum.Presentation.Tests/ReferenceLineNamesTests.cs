using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The names found in a reference line are the ones whose change changes its result, for every form the evaluator accepts.
/// </summary>
public class ReferenceLineNamesTests : BaseTestClass
{
    private static readonly Dictionary<string, (string Type, object[] Values)> Inputs = new Dictionary<string, (string, object[])>
    {
        ["IsA"] = ("bool", new object[] { false, true }),
        ["IsB"] = ("bool", new object[] { false, true }),
        ["N1"] = ("float", new object[] { 1f, 2f, 5f }),
        ["N2"] = ("float", new object[] { 1f, 3f, 4f }),
        ["N3"] = ("float", new object[] { 2f, 3f, 7f }),
        ["Mode"] = ("string", new object[] { "On", "N1" }),
    };

    public static TheoryData<string> Expressions() => new TheoryData<string>
    {
        "N1",
        "(N1)",
        "-N1",
        "+N1",
        "!IsA",
        "10",
        "\"N1\"",
        "N1 * N2",
        "N1 * N2 * N3",
        "N1 * N2 + N3",
        "N1 * 2 + N2",
        "2 * N1",
        "N1 + N2",
        "N1 - N2",
        "N1/N2",
        "N1 /N2",
        "N1/ N2",
        "N1 / N2",
        "N1/N2 + N3",
        "N1/N2/N3",
        "N1 % N2",
        "(N1 + N2) * N3",
        "(N1) - N2",
        "N1 < N2",
        "N1 > N2 ? N1 : N3",
        "N1 <= N2 && IsA",
        "IsA || IsB",
        "IsA == IsB",
        "Mode == \"N1\"",
        "Mode != \"On\" ? N2 : 0",
        "Mode + N1",
        "IsA ? N1 : N2",
        "IsA ? N1 * 2 : 10",
        "IsA ? (N1 * 2) : 10",
        "(IsA ? N1 * 2 : 10)",
        "IsA ? N1 - 1 : N2 * N3",
        "IsA ? -N1 : N2",
        "!IsA ? N1 * 2 : 10",
        "IsA && IsB ? N1 * 2 : 10",
        "IsA ? IsB ? N1 : N2 : N3",
        "IsA ? 10 : IsB ? N1 * 2 : N3",
        "Max(N1, N2)",
        "Max(N1 * N2, 3)",
        "IsA ? Max(N1, 2) : N2",
        "Clamp(N1, 2, N3) * N2",
    };

    public ReferenceLineNamesTests()
    {
        GumExpressionService.Initialize();
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.VariableChangedThroughReference = null;
        base.Dispose();
    }

    [Theory]
    [MemberData(nameof(Expressions))]
    public void NamesFound_AreTheOnesThatChangeTheResult(string right)
    {
        (ComponentSave component, StateSave state) = CreateComponent(right);
        List<string> changing = GetNamesThatChangeTheResult(right, state);

        Inputs.Keys.Where(name => BehaviorToolOnlyReferencesApplier.GetUnderlyingMembersDrivenBy(component, null, name).Contains("Width"))
            .ShouldBe(changing, "behavior line");
        VariableReferenceGraph.GetForState(component, state).OrderedRows.Single().Reads.Distinct().Order(StringComparer.Ordinal)
            .ShouldBe(changing.Order(StringComparer.Ordinal), "VariableReferences row");
    }

    /// <summary>The names are also what is qualified for an instance: an unqualified one reads the element's own value.</summary>
    [Theory]
    [MemberData(nameof(Expressions))]
    public void BehaviorLine_OnAnInstance_ReadsTheValuesOfTheInstance(string right)
    {
        (ComponentSave component, StateSave componentState) = CreateComponent(right);
        (ScreenSave screen, StateSave state) = CreateScreen(component);
        foreach ((string name, (string type, object[] values)) in Inputs)
        {
            componentState.SetValue(name, values.Last(), type);
        }
        object? expected = Evaluate(right, componentState);
        foreach ((string name, (string type, object[] values)) in Inputs)
        {
            componentState.SetValue(name, values.First(), type);
        }

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);

        object? written = state.GetValue("Card1.Width");
        if (written == null)
        {
            // Not stored where the instance shows it already, or where the line gives its resting value.
            expected.ShouldBe(Evaluate(right, new StateSave { ParentContainer = component }));
            return;
        }
        Convert.ToString(written).ShouldBe(Convert.ToString(expected));
    }

    // With N1 = 5, N2 = 4 and N3 = 7. The values are written out because the tests above compare with the evaluator itself.
    [Theory]
    [InlineData("N1/N2", 1.25f)]
    [InlineData("N1 /N2", 1.25f)]
    [InlineData("N1/ N2", 1.25f)]
    [InlineData("N1 / N2", 1.25f)]
    [InlineData("/* N2 */ N1", 5f)]
    [InlineData("N1 /* N2 */ * N3", 35f)]
    public void Slash_BetweenNames_DividesOrStartsAComment(string right, float expected)
    {
        (ComponentSave component, StateSave componentState) = CreateComponent(right);
        (ScreenSave screen, StateSave state) = CreateScreen(component);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);
        foreach ((string name, (string type, object[] values)) in Inputs)
        {
            componentState.SetValue(name, values.Last(), type);
        }
        BehaviorToolOnlyReferencesApplier.Apply(component, componentState);

        state.GetValue("Card1.Width").ShouldBe(expected, "instance");
        componentState.GetValue("Width").ShouldBe(expected, "component");
    }

    private static List<string> GetNamesThatChangeTheResult(string right, StateSave state)
    {
        List<string> names = new List<string>();
        foreach (string name in Inputs.Keys)
        {
            string[] others = Inputs.Keys.Where(item => item != name).ToArray();
            if (Assign(state, others, 0).Any(_ => Inputs[name].Values.Select(value =>
                {
                    state.SetValue(name, value, Inputs[name].Type);
                    return Evaluate(right, state);
                }).Distinct().Count() > 1))
            {
                names.Add(name);
            }
        }
        return names;
    }

    // Sets every combination of the values of names in the state, one after the other.
    private static IEnumerable<bool> Assign(StateSave state, string[] names, int index)
    {
        if (index == names.Length)
        {
            yield return true;
            yield break;
        }
        (string type, object[] values) = Inputs[names[index]];
        foreach (object value in values)
        {
            state.SetValue(names[index], value, type);
            foreach (bool set in Assign(state, names, index + 1))
            {
                yield return set;
            }
        }
    }

    private static object? Evaluate(string right, StateSave state)
    {
        EvaluatedSyntax? evaluated = EvaluatedSyntax.FromSyntaxNode(EvaluatedSyntax.ParseRightSide(right), state);
        evaluated?.Value.ShouldNotBeNull(right);
        return evaluated?.Value;
    }

    // A screen with an instance Card1 of the component, which has the last value of every input.
    private static (ScreenSave, StateSave) CreateScreen(ComponentSave component)
    {
        ScreenSave screen = new ScreenSave { Name = "Title" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Card1", BaseType = component.Name, ParentContainer = screen });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);
        foreach ((string name, (string type, object[] values)) in Inputs)
        {
            state.SetValue("Card1." + name, values.Last(), type);
        }
        return (screen, state);
    }

    private static (ComponentSave, StateSave) CreateComponent(string right)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "CardBehavior" };
        behavior.ToolOnlyVariableReferences.Add("Width = " + right);
        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
        VariableListSave<string> rows = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        rows.Value.Add("Width = " + right);
        state.VariableLists.Add(rows);
        foreach ((string name, (string type, object[] values)) in Inputs)
        {
            behavior.FormsProperties.Add(new VariableSave { Type = type, Name = name, Value = values.First() });
            state.SetValue(name, values.First(), type);
        }
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;
        return (component, state);
    }
}
