using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// #9849, #9850: a derived component's line follows an edit in another element when it reads the value by an exposed name,
/// or reads the result of a line it inherits. Card has the instances First, Middle, End and Other, and the instance
/// Caption of Label. Big inherits from Card and Huge from Big.
/// </summary>
public class ExposedNameCascadeTests : BaseTestClass
{
    private readonly ComponentSave _label;
    private readonly ComponentSave _card;
    private readonly ComponentSave _big;
    private readonly ComponentSave _huge;

    public ExposedNameCascadeTests()
    {
        GumExpressionService.Initialize();
        _label = EditingTestProject.AddComponent(Project, "Label");
        _card = EditingTestProject.AddComponent(Project, "Card");
        foreach (string name in new[] { "First", "Middle", "End", "Other" })
        {
            EditingTestProject.AddInstance(_card, name, "Container");
        }
        EditingTestProject.AddInstance(_card, "Caption", "Label");
        _big = AddDerived("Big", _card);
        _huge = AddDerived("Huge", _big);
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        base.Dispose();
    }

    private ComponentSave AddDerived(string name, ComponentSave baseComponent)
    {
        ComponentSave derived = EditingTestProject.AddComponent(Project, name, baseComponent.Name);
        foreach (InstanceSave instance in baseComponent.Instances)
        {
            EditingTestProject.AddInstance(derived, instance.Name, instance.BaseType).DefinedByBase = true;
        }
        return derived;
    }

    private static void Expose(ElementSave element, string variable, string name) =>
        element.DefaultState!.Variables.Add(new VariableSave { Name = variable, Type = "float", ExposedAsName = name });

    private static void AddLine(ElementSave element, StateSave state, string instance, string line, bool isApplied = true)
    {
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = instance + ".VariableReferences", Type = "string", Value = new List<string> { line }
        });
        if (isApplied)
        {
            element.ApplyVariableReferences(state);
        }
    }

    private static void AddLine(ElementSave element, string instance, string line, bool isApplied = true) =>
        AddLine(element, element.DefaultState!, instance, line, isApplied);

    private static void Edit(ElementSave element, string name, float value)
    {
        StateSave state = element.DefaultState!;
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.SetValue(name, value, "float");
        InstanceSave? instance = element.GetInstance(VariableSave.GetSourceObject(name) ?? "");
        EditedMember edit = new EditedMember(instance, VariableSave.GetRootName(name), name);
        new VariableReferenceCascade().ReactToEdit(element, state, before, new[] { edit }, _ => null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NameOnlyADerivedComponentExposes_FollowsAnEditInTheBase(bool isLineOneLevelDown)
    {
        _card.DefaultState!.SetValue("Middle.Height", 50f, "float");
        Expose(_big, "Middle.Height", "OwnName");
        ComponentSave reader = isLineOneLevelDown ? _huge : _big;
        AddLine(reader, "End", "Height = OwnName");

        Edit(_card, "Middle.Height", 70f);

        reader.DefaultState!.GetValue("End.Height").ShouldBe(70f);
    }

    [Fact]
    public void NameOnlyADerivedComponentExposes_FollowsInItsOtherState()
    {
        _card.DefaultState!.SetValue("Middle.Height", 50f, "float");
        Expose(_big, "Middle.Height", "OwnName");
        StateSave wide = EditingTestProject.AddCategory(_big, "Sizes", "Wide").States[0];
        AddLine(_big, wide, "End", "Height = OwnName");

        Edit(_card, "Middle.Height", 70f);

        wide.GetValue("End.Height").ShouldBe(70f);
    }

    /// <summary>Big uses the name Card gives Middle's height for Other's.</summary>
    [Fact]
    public void NameThatStandsForAnotherVariableInTheDerivedComponent_FollowsThatVariable()
    {
        _card.DefaultState!.SetValue("Middle.Height", 50f, "float");
        _card.DefaultState!.SetValue("Other.Height", 20f, "float");
        _card.DefaultState!.GetVariableSave("Middle.Height")!.ExposedAsName = "Size";
        Expose(_big, "Other.Height", "Size");
        AddLine(_big, "End", "Height = Size");

        Edit(_card, "Other.Height", 30f);

        _big.DefaultState!.GetValue("End.Height").ShouldBe(30f);
    }

    /// <summary>The line in Card makes something change there, so the derived component is told what changed in its base.</summary>
    [Fact]
    public void NameTheBaseExposesFromAnInstance_FollowsAnEditInTheInstancesType()
    {
        _label.DefaultState!.SetValue("Width", 50f, "float");
        Expose(_card, "Caption.Width", "CaptionWidth");
        AddLine(_card, "Other", "Height = Caption.Width");
        AddLine(_big, "End", "Height = CaptionWidth");

        Edit(_label, "Width", 70f);

        _big.DefaultState!.GetValue("End.Height").ShouldBe(70f);
    }

    [Fact]
    public void OwnLine_FollowsTheResultOfAnInheritedLine()
    {
        _card.DefaultState!.SetValue("First.X", 50f, "float");
        AddLine(_card, "End", "Height = Middle.Height");
        AddLine(_big, "Middle", "Height = First.X");
        AddLine(_big, "Other", "Height = End.Height");
        new VariableReferenceCascade().ApplyRows(_big, _big.DefaultState!, liveRoot: null);

        Edit(_card, "First.X", 70f);

        _big.DefaultState!.GetValue("End.Height").ShouldBe(70f);
        _big.DefaultState!.GetValue("Other.Height").ShouldBe(70f);
    }

    /// <summary>
    /// Big's End reads Middle by the name Card gives it, Big's Middle reads the height of its Label, and Label reads Big's End.
    /// </summary>
    [Fact]
    public void LoopThroughANameTheBaseExposes_IsNotApplied()
    {
        _card.DefaultState!.SetValue("Middle.Height", 50f, "float");
        _card.DefaultState!.GetVariableSave("Middle.Height")!.ExposedAsName = "Size";
        _big.DefaultState!.SetValue("Middle.Height", 50f, "float");
        _big.DefaultState!.SetValue("End.Height", 50f, "float");
        EditingTestProject.AddInstance(_label, "Box", "Container");
        _label.DefaultState!.SetValue("Box.Height", 50f, "float");
        _label.DefaultState!.GetVariableSave("Box.Height")!.ExposedAsName = "BoxHeight";
        AddLine(_big, "End", "Height = Size + 1", isApplied: false);
        AddLine(_big, "Middle", "Height = Caption.BoxHeight + 1", isApplied: false);
        AddLine(_label, "Box", "Height = Components/Big.End.Height + 1", isApplied: false);

        Edit(_label, "Box.X", 1f);
        Edit(_label, "Box.X", 2f);

        _big.DefaultState!.GetValue("End.Height").ShouldBe(50f);
        _big.DefaultState!.GetValue("Middle.Height").ShouldBe(50f);
        _label.DefaultState!.GetValue("Box.Height").ShouldBe(50f);
    }
}
