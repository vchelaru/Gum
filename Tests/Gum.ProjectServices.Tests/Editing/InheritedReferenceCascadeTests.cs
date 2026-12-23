using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// #9608: a component stores the result of a line it inherits when it differs from the value it inherits, and drops it
/// when it no longer does. Card has the instance Cap, 60 wide, with the line <c>Height = @Width</c>. Big inherits from
/// Card and Huge from Big.
/// </summary>
public class InheritedReferenceCascadeTests : BaseTestClass
{
    private readonly ComponentSave _card;
    private readonly ComponentSave _big;
    private readonly ComponentSave _huge;

    public InheritedReferenceCascadeTests()
    {
        GumExpressionService.Initialize();
        _card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(_card, "Cap", "Container");
        Store(_card, "Cap.Width", 60f);
        AddLines(_card, "Cap", "Height = @Width");
        _big = AddDerived("Big", "Card");
        _huge = AddDerived("Huge", "Big");
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        base.Dispose();
    }

    private ComponentSave AddDerived(string name, string baseType)
    {
        ComponentSave derived = EditingTestProject.AddComponent(Project, name, baseType);
        foreach (InstanceSave instance in Project.Components.Single(item => item.Name == baseType).Instances)
        {
            EditingTestProject.AddInstance(derived, instance.Name, instance.BaseType).DefinedByBase = true;
        }
        return derived;
    }

    private static void Store(ElementSave element, string name, object value, string type = "float") =>
        element.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static void AddLines(ElementSave element, string instance, params string[] lines)
    {
        element.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = instance + ".VariableReferences",
            Type = "string",
            Value = lines.ToList()
        });
        element.ApplyVariableReferences(element.DefaultState!);
    }

    private static object? Stored(ElementSave element, string name) =>
        element.DefaultState!.Variables.SingleOrDefault(variable => variable.Name == name)?.Value;

    // As a typed edit does. Returns the names of the other elements the caller saves.
    private static string[] Edit(ElementSave element, string name, object? value, string type = "float",
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange = null)
    {
        StateSave state = element.DefaultState!;
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.Variables.RemoveAll(variable => variable.Name == name);
        if (value != null)
        {
            Store(element, name, value, type);
        }
        return React(element, before, name, oldLines: null, beforeInheritingChange);
    }

    private static string[] EditLines(ElementSave element, string instance, params string[] lines)
    {
        StateSave state = element.DefaultState!;
        string name = instance + ".VariableReferences";
        List<string> oldLines = state.GetVariableListSave(name)?.ValueAsIList.Cast<string>().ToList() ?? new List<string>();
        state.VariableLists.RemoveAll(list => list.Name == name);
        if (lines.Length > 0)
        {
            state.VariableLists.Add(new VariableListSave<string> { Name = name, Type = "string", Value = lines.ToList() });
        }
        return React(element, VariableReferenceCascade.SnapshotValues(state), name, oldLines, beforeInheritingChange: null);
    }

    private static string[] React(ElementSave element, Dictionary<string, object?> before, string name, List<string>? oldLines,
        Action<IReadOnlyCollection<ElementSave>>? beforeInheritingChange)
    {
        InstanceSave? instance = element.GetInstance(VariableSave.GetSourceObject(name) ?? "");
        EditedMember edit = new EditedMember(instance, VariableSave.GetRootName(name), name, oldLines);
        return new VariableReferenceCascade()
            .ReactToEdit(element, element.DefaultState!, before, new[] { edit }, _ => null, beforeInheritingChange: beforeInheritingChange)
            .Cascade.ChangedElements.Select(item => item.Name).ToArray();
    }

    [Fact]
    public void ValueSetInTheInheritingComponent_StoresTheLinesResultThere()
    {
        Edit(_big, "Cap.Width", 200f).ShouldBeEmpty();

        Stored(_big, "Cap.Height").ShouldBe(200f);
        Stored(_card, "Cap.Height").ShouldBe(60f);
        Stored(_huge, "Cap.Height").ShouldBeNull();
        _huge.DefaultState!.GetValueRecursive("Cap.Height").ShouldBe(200f);
    }

    [Fact]
    public void ClearingTheValue_DropsTheLinesResult()
    {
        Edit(_big, "Cap.Width", 200f);

        Edit(_big, "Cap.Width", null);

        _big.DefaultState!.Variables.ShouldBeEmpty();
    }

    [Fact]
    public void ValueSetToWhatIsInherited_StoresNoResult()
    {
        Edit(_big, "Cap.Width", 60f);

        _big.DefaultState!.Variables.Select(item => item.Name).ShouldBe(new[] { "Cap.Width" });
    }

    [Fact]
    public void EditOfAnotherValueTheLineReads_ReachesOnlyTheComponentsThatDiffer()
    {
        EditingTestProject.AddInstance(_card, "Pad", "Container");
        EditingTestProject.AddInstance(_big, "Pad", "Container").DefinedByBase = true;
        EditingTestProject.AddInstance(_huge, "Pad", "Container").DefinedByBase = true;
        Edit(_card, "Pad.X", 1f);
        EditLines(_card, "Cap", "Height = @Width + Pad.X");
        Edit(_huge, "Cap.Width", 200f);

        Edit(_card, "Pad.X", 5f).ShouldBe(new[] { "Huge" });

        Stored(_card, "Cap.Height").ShouldBe(65f);
        Stored(_big, "Cap.Height").ShouldBeNull();
        Stored(_huge, "Cap.Height").ShouldBe(205f);
    }

    [Fact]
    public void EditOfTheLine_UpdatesTheInheritingComponent()
    {
        Edit(_big, "Cap.Width", 200f);

        EditLines(_card, "Cap", "Height = @Width * 2").ShouldBe(new[] { "Big" });

        Stored(_big, "Cap.Height").ShouldBe(400f);
    }

    [Fact]
    public void RemovingTheLine_DropsTheResult_AndKeepsAValueTheComponentSetItself()
    {
        Edit(_big, "Cap.Width", 200f);
        Edit(_huge, "Cap.X", 7f);

        EditLines(_card, "Cap").ShouldBe(new[] { "Big" });

        Stored(_card, "Cap.Height").ShouldBe(60f);
        _big.DefaultState!.Variables.Select(item => item.Name).ShouldBe(new[] { "Cap.Width" });
        Stored(_huge, "Cap.X").ShouldBe(7f);
    }

    [Fact]
    public void AddingALine_ReplacesAValueTheInheritingComponentHeld()
    {
        EditLines(_card, "Cap");
        Edit(_big, "Cap.Height", 100f);

        EditLines(_card, "Cap", "Height = @Width").ShouldBe(new[] { "Big" });

        Stored(_big, "Cap.Height").ShouldBeNull();
    }

    [Fact]
    public void TwoLevels_EachStoresOnlyWhatDiffersFromItsOwnBase()
    {
        Edit(_big, "Cap.Width", 200f);
        Edit(_huge, "Cap.Width", 300f);

        Edit(_big, "Cap.Width", 300f).ShouldBe(new[] { "Huge" });

        Stored(_big, "Cap.Height").ShouldBe(300f);
        Stored(_huge, "Cap.Height").ShouldBeNull();
    }

    [Fact]
    public void OwnLineOnAnotherVariable_LeavesTheInheritedLineWorking()
    {
        EditLines(_big, "Cap", "Width = Width / 2");

        Edit(_big, "Width", 500f);

        Stored(_big, "Cap.Width").ShouldBe(250f);
        Stored(_big, "Cap.Height").ShouldBe(250f);
    }

    [Fact]
    public void OwnLineOnTheSameVariable_Wins_AndRemovingItBringsTheInheritedOneBack()
    {
        Edit(_big, "Cap.Width", 200f);

        EditLines(_big, "Cap", "Height = 5");
        Stored(_big, "Cap.Height").ShouldBe(5f);
        Edit(_card, "Cap.Width", 70f);
        Stored(_big, "Cap.Height").ShouldBe(5f);

        EditLines(_big, "Cap");
        Stored(_big, "Cap.Height").ShouldBe(200f);
    }

    [Fact]
    public void OwnLineThatReadsTheInheritedResult_FollowsIt()
    {
        Edit(_big, "Cap.Width", 200f);
        EditLines(_big, "Cap", "X = @Height");
        Stored(_big, "Cap.X").ShouldBe(200f);

        EditLines(_card, "Cap", "Height = @Width * 2");

        Stored(_big, "Cap.X").ShouldBe(400f);
    }

    [Fact]
    public void ALineThatReadsAnotherComponent_FollowsIt()
    {
        ComponentSave styles = EditingTestProject.AddComponent(Project, "Styles");
        Store(styles, "Width", 2f);
        EditLines(_card, "Cap", "Height = @Width * Components/Styles.Width");
        Edit(_big, "Cap.Width", 200f);
        Stored(_big, "Cap.Height").ShouldBe(400f);

        Edit(styles, "Width", 3f).ShouldBe(new[] { "Card", "Big" }, ignoreOrder: true);

        Stored(_big, "Cap.Height").ShouldBe(600f);
    }

    [Fact]
    public void ATokenLine_UsesTheInheritingComponentsValue()
    {
        string scale = "2";
        ElementSaveExtensions.CustomResolveDesignTokens = (string right, out string resolved, out DesignTokenFailure? failure) =>
        {
            resolved = DesignTokenReferences.ReplaceTokens(right, (_, _) => scale)!;
            failure = null;
            return true;
        };
        EditLines(_card, "Cap", "Height = @Width * {tokens:scale}");
        Edit(_big, "Cap.Width", 200f);
        Stored(_big, "Cap.Height").ShouldBe(400f);

        scale = "3";
        DesignTokenReapplier.Reapply(Project).ShouldBe(new ElementSave[] { _card, _big });

        Stored(_big, "Cap.Height").ShouldBe(600f);
    }

    [Fact]
    public void ALineThatReadsTheComponentsOwnValue_UsesTheInheritingComponentsOne()
    {
        EditLines(_card, "Cap", "Height = Width");

        Edit(_big, "Width", 500f);

        Stored(_big, "Cap.Height").ShouldBe(500f);
    }

    [Fact]
    public void AnExposedValue_SetInTheInheritingComponent_ReachesTheLine()
    {
        _card.DefaultState!.Variables.Single(item => item.Name == "Cap.Width").ExposedAsName = "CapWidth";

        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(_big.DefaultState!);
        _big.DefaultState!.SetValue("CapWidth", 200f, instanceSave: null, variableType: "float");
        React(_big, before, "CapWidth", oldLines: null, beforeInheritingChange: null);

        Stored(_big, "Cap.Height").ShouldBe(200f);
    }

    [Fact]
    public void ALineInALoopThroughTheInheritingComponent_IsNotApplied()
    {
        EditLines(_card, "Cap", "Height = Components/Big.Cap.Height + 1");
        Store(_big, "Cap.Height", 10f);

        Edit(_card, "Cap.X", 1f);
        Edit(_card, "Cap.X", 2f);

        Stored(_big, "Cap.Height").ShouldBe(10f);
    }

    [Fact]
    public void AComponentThatInheritedTheResult_StoresItWhenTheBaseMovesAway()
    {
        Edit(_big, "Cap.Width", 60f);
        Stored(_big, "Cap.Height").ShouldBeNull();

        Edit(_card, "Cap.Width", 70f).ShouldBe(new[] { "Big" });

        Stored(_big, "Cap.Height").ShouldBe(60f);
    }

    [Fact]
    public void ANewBaseTypeInTheMiddle_IsNoticedInTheComponentBelow()
    {
        ComponentSave plain = EditingTestProject.AddComponent(Project, "Plain");
        EditingTestProject.AddInstance(plain, "Cap", "Container");
        Edit(_huge, "Cap.Width", 300f);
        _big.BaseType = "Plain";

        VariableReferenceGraph.GetFor(_huge).OrderedRows.ShouldBeEmpty();
    }

    // The tool changes a base type first and adds the inherited instances after.
    [Fact]
    public void InstancesAddedAfterTheBaseTypeWasSet_GetTheInheritedLine()
    {
        ComponentSave late = EditingTestProject.AddComponent(Project, "Late", "Card");
        VariableReferenceGraph.GetFor(late).OrderedRows.ShouldBeEmpty();
        EditingTestProject.AddInstance(late, "Cap", "Container").DefinedByBase = true;

        Edit(late, "Cap.Width", 200f);

        Stored(late, "Cap.Height").ShouldBe(200f);
    }

    [Fact]
    public void ARenamedInstance_LeavesNoValueUnderItsOldName()
    {
        Edit(_big, "Cap.Width", 200f);

        InstanceSave cap = _card.GetInstance("Cap")!;
        cap.Name = "Lid";
        new RenameReferenceApplier().RenameInstanceInContainer(_card, cap, "Cap");
        // The tool reacts to the new name before the inheriting components get it.
        Edit(_card, "Lid.X", 2f);
        new InheritanceSync().RenameInstance(_card, cap, "Cap");
        Edit(_card, "Lid.X", 1f);

        _big.DefaultState!.Variables.Select(item => item.Name).ShouldBe(new[] { "Lid.Height", "Lid.Width" }, ignoreOrder: true);
        _huge.DefaultState!.Variables.ShouldBeEmpty();
    }

    [Fact]
    public void AnUnrelatedEdit_ChangesNoInheritingComponent()
    {
        Edit(_big, "Cap.Width", 200f);

        Edit(_card, "Cap.X", 5f).ShouldBeEmpty();
    }

    [Fact]
    public void BeforeInheritingChange_GetsEachComponentWhileItHoldsItsOldValues()
    {
        Edit(_big, "Cap.Width", 200f);
        List<(string Name, object? Height)> before = new List<(string Name, object? Height)>();

        Edit(_card, "Cap.X", 5f, beforeInheritingChange: Record);
        before.ShouldBeEmpty();

        Store(_huge, "Cap.Height", 9f);
        Edit(_card, "Cap.Width", 6f, beforeInheritingChange: Record);
        before.ShouldBe(new[] { ("Huge", (object?)9f) });

        void Record(IReadOnlyCollection<ElementSave> elements) =>
            before.AddRange(elements.Select(item => (item.Name, Stored(item, "Cap.Height"))));
    }

    [Fact]
    public void Check_ReportsAStaleOrMissingResultInTheInheritingComponent()
    {
        HeadlessErrorChecker checker = new HeadlessErrorChecker(new Moq.Mock<ITypeResolver>().Object);
        Store(_big, "Cap.Width", 200f);

        VariableReferenceConflict missing = Conflicts(_big).ShouldHaveSingleItem();
        missing.VariableName.ShouldBe("Cap.Height");
        missing.OldValue.ShouldBe(60f);
        missing.NewValue.ShouldBe(200f);

        Store(_big, "Cap.Height", 90f);
        Conflicts(_big).ShouldHaveSingleItem().OldValue.ShouldBe(90f);

        Edit(_big, "Cap.Width", 200f);
        Conflicts(_big).ShouldBeEmpty();
        Conflicts(_card).ShouldBeEmpty();
        Conflicts(_huge).ShouldBeEmpty();

        VariableReferenceConflict[] Conflicts(ElementSave element) => checker.GetErrorsFor(element, Project)
            .Where(error => error.Code == "GUM0002").Select(error => error.ReferenceConflict!).ToArray();
    }

    [Fact]
    public void ALineThatReadsIndex_FollowsAMoveInTheInheritingComponent()
    {
        EditLines(_card, "Cap", "X = @Index * 10");
        EditingTestProject.AddInstance(_big, "Extra", "Container");
        IReadOnlyDictionary<ElementSave, ElementSave> before = SiblingDependentReferences.CopyBeforeEdit(_big);
        InstanceSave cap = _big.GetInstance("Cap")!;
        _big.Instances.Remove(cap);
        _big.Instances.Add(cap);

        SiblingDependentReferences.Any(_big).ShouldBeTrue();
        SiblingDependentReferences.ApplyWithInheritingElements(
            _big, element => before.GetValueOrDefault(element), new VariableReferenceCascade(), _ => null);

        Stored(_big, "Cap.X").ShouldBe(10f);
    }
}
