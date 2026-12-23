using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// #9569: an instance line that reads its own component (<c>Height = @Width</c>), or any other value that comes through
/// an instance's type or a base component, saves the new value when that component is edited.
/// Label is a component 77 wide, and Hud has the instance Caption of it with the line <c>Height = @Width</c>.
/// </summary>
public class OwnComponentReferenceCascadeTests : BaseTestClass
{
    private readonly ComponentSave _label;
    private readonly ScreenSave _hud;

    public OwnComponentReferenceCascadeTests()
    {
        GumExpressionService.Initialize();
        _label = EditingTestProject.AddComponent(Project, "Label");
        Store(_label.DefaultState!, "Width", 77f);
        _hud = EditingTestProject.AddScreen(Project, "Hud");
        EditingTestProject.AddInstance(_hud, "Caption", "Label");
        AddLines(_hud, _hud.DefaultState!, "Caption", "Height = @Width");
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        base.Dispose();
    }

    private static void Store(StateSave state, string name, object value, string type = "float") =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static void AddLines(ElementSave element, StateSave state, string? instance, params string[] lines)
    {
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = instance == null ? "VariableReferences" : instance + ".VariableReferences",
            Type = "string",
            Value = lines.ToList()
        });
        element.ApplyVariableReferences(state);
    }

    // As a typed edit does. Returns the names of the other elements the caller saves.
    private static string[] Edit(ElementSave element, StateSave state, string name, object? value, string type = "float")
    {
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.Variables.RemoveAll(variable => variable.Name == name);
        if (value != null)
        {
            Store(state, name, value, type);
        }
        InstanceSave? instance = element.GetInstance(VariableSave.GetSourceObject(name) ?? "");
        EditedMember edit = new EditedMember(instance, VariableSave.GetRootName(name), name);
        return new VariableReferenceCascade().ReactToEdit(element, state, before, new[] { edit }, _ => null)
            .Cascade.ChangedElements.Select(item => item.Name).ToArray();
    }

    private static object? Stored(StateSave state, string name) =>
        state.Variables.SingleOrDefault(variable => variable.Name == name)?.Value;

    [Fact]
    public void EditOfTheComponent_SavesTheNewValueInTheElementWithTheInstance()
    {
        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(77f);

        Edit(_label, _label.DefaultState!, "Width", 55f).ShouldBe(new[] { "Hud" });

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfTheComponent_UpdatesALineThatReadsAnotherInstanceOfIt()
    {
        EditingTestProject.AddInstance(_hud, "Box", "Container");
        AddLines(_hud, _hud.DefaultState!, "Box", "Width = Caption.Width * 2");

        Edit(_label, _label.DefaultState!, "Width", 55f);

        Stored(_hud.DefaultState!, "Box.Width").ShouldBe(110f);
    }

    [Fact]
    public void EditOfTheComponent_ThatNoLineReads_SavesNoOtherElement() =>
        Edit(_label, _label.DefaultState!, "X", 5f).ShouldBeEmpty();

    [Fact]
    public void EditOfTheComponent_KeepsAValueTheInstanceSetsItself()
    {
        Store(_hud.DefaultState!, "Caption.Width", 100f);
        _hud.ApplyVariableReferences(_hud.DefaultState!);

        Edit(_label, _label.DefaultState!, "Width", 55f).ShouldBeEmpty();

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(100f);
    }

    [Fact]
    public void EditOfAnElementTheComponentReads_ReachesTheInstance()
    {
        ComponentSave styles = EditingTestProject.AddComponent(Project, "Styles");
        Store(styles.DefaultState!, "Width", 77f);
        AddLines(_label, _label.DefaultState!, null, "Width = Components/Styles.Width");

        Edit(styles, styles.DefaultState!, "Width", 55f).ShouldBe(new[] { "Label", "Hud" }, ignoreOrder: true);

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfTheComponentsOwnLineSource_ReachesTheInstance()
    {
        AddLines(_label, _label.DefaultState!, null, "Width = X");

        Edit(_label, _label.DefaultState!, "X", 55f);

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfABaseOfTheComponent_ReachesTheInstance()
    {
        ComponentSave baseLabel = EditingTestProject.AddComponent(Project, "BaseLabel");
        Store(baseLabel.DefaultState!, "Width", 77f);
        _label.BaseType = "BaseLabel";
        _label.DefaultState!.Variables.Clear();

        Edit(baseLabel, baseLabel.DefaultState!, "Width", 55f).ShouldBe(new[] { "Hud" });

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfAStandardElement_ReachesTheInstance()
    {
        StandardElementSave text = Project.StandardElements.Single(item => item.Name == "Text");
        Store(text.DefaultState!, "Width", 77f);
        EditingTestProject.AddInstance(_hud, "Title", "Text");
        AddLines(_hud, _hud.DefaultState!, "Title", "Height = @Width");

        Edit(text, text.DefaultState!, "Width", 55f);

        Stored(_hud.DefaultState!, "Title.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfTheStatePickedOnTheInstance_ReachesTheInstance()
    {
        StateSave big = EditingTestProject.AddCategory(_label, "Size", "Big").States[0];
        Store(big, "Width", 200f);
        Store(_hud.DefaultState!, "Caption.SizeState", "Big", "string");
        _hud.ApplyVariableReferences(_hud.DefaultState!);
        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(200f);

        Edit(_label, big, "Width", 300f).ShouldBe(new[] { "Hud" });

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(300f);
    }

    [Fact]
    public void PickingAStateOnTheInstance_UpdatesTheLineOfACategoryState()
    {
        StateSave big = EditingTestProject.AddCategory(_label, "Size", "Big").States[0];
        Store(big, "Width", 200f);
        StateSave wide = EditingTestProject.AddCategory(_hud, "Mode", "Wide").States[0];
        AddLines(_hud, wide, "Caption", "Height = @Width + 1");
        Stored(wide, "Caption.Height").ShouldBe(78f);

        Edit(_hud, _hud.DefaultState!, "Caption.SizeState", "Big", "string");

        Stored(wide, "Caption.Height").ShouldBe(201f);
    }

    [Fact]
    public void EditOfAnExposedVariable_AtAnyDepth_ReachesTheInstance()
    {
        // Hud.Caption reads Label.IconWidth, which exposes Icon.Width, a value of the component Icon.
        ComponentSave icon = EditingTestProject.AddComponent(Project, "Icon");
        Store(icon.DefaultState!, "Width", 16f);
        EditingTestProject.AddInstance(_label, "Icon", "Icon");
        _label.DefaultState!.Variables.Add(new VariableSave { Name = "Icon.Width", Type = "float", ExposedAsName = "IconWidth" });
        AddLines(_hud, _hud.DefaultState!, "Caption", "X = @IconWidth");
        Stored(_hud.DefaultState!, "Caption.X").ShouldBe(16f);

        Edit(icon, icon.DefaultState!, "Width", 32f).ShouldBe(new[] { "Hud" });

        Stored(_hud.DefaultState!, "Caption.X").ShouldBe(32f);
    }

    [Fact]
    public void EditOfTheComponent_UpdatesALineInACategoryState()
    {
        StateSave wide = EditingTestProject.AddCategory(_hud, "Mode", "Wide").States[0];
        AddLines(_hud, wide, "Caption", "Height = @Width + 1");

        Edit(_label, _label.DefaultState!, "Width", 55f);

        Stored(wide, "Caption.Height").ShouldBe(56f);
    }

    [Fact]
    public void EditOfTheComponent_WithTheLineInABaseComponent_SavesOnlyTheBase()
    {
        ComponentSave card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(card, "Inner", "Label");
        AddLines(card, card.DefaultState!, "Inner", "Height = @Width");
        ComponentSave bigCard = EditingTestProject.AddComponent(Project, "BigCard", "Card");
        EditingTestProject.AddInstance(bigCard, "Inner", "Label").DefinedByBase = true;

        Edit(_label, _label.DefaultState!, "Width", 55f).ShouldBe(new[] { "Hud", "Card" }, ignoreOrder: true);

        bigCard.DefaultState!.GetValueRecursive("Inner.Height").ShouldBe(55f);
    }

    [Fact]
    public void EditOfTheComponent_UpdatesALineThatReadsAValueInheritedFromABase()
    {
        ComponentSave derived = EditingTestProject.AddComponent(Project, "WideLabel", "Label");
        EditingTestProject.AddInstance(derived, "Box", "Container");
        AddLines(derived, derived.DefaultState!, "Box", "Width = Width");

        Edit(_label, _label.DefaultState!, "Width", 55f);

        Stored(derived.DefaultState!, "Box.Width").ShouldBe(55f);
    }

    [Fact]
    public void EditOfTheComponent_FollowsAChainThroughInstancesStatesAndElements()
    {
        EditingTestProject.AddInstance(_hud, "Box", "Container");
        AddLines(_hud, _hud.DefaultState!, "Box", "Width = Caption.Height + 1");
        StateSave wide = EditingTestProject.AddCategory(_hud, "Mode", "Wide").States[0];
        AddLines(_hud, wide, "Box", "X = Caption.Height + 2");
        // Listed before Hud in the project, so project order alone would read the old value.
        ComponentSave reader = EditingTestProject.AddComponent(Project, "Reader");
        AddLines(reader, reader.DefaultState!, null, "Width = Screens/Hud.Box.Width + 1");

        Edit(_label, _label.DefaultState!, "Width", 55f);

        Stored(_hud.DefaultState!, "Box.Width").ShouldBe(56f);
        Stored(wide, "Box.X").ShouldBe(57f);
        Stored(reader.DefaultState!, "Width").ShouldBe(57f);
    }

    [Fact]
    public void EditOfTheComponent_AppliesAnElementNestedInAnother_BeforeTheOneThatContainsIt()
    {
        // Panel is listed before the Row it contains, and reads the value Row's own line writes.
        ComponentSave panel = EditingTestProject.AddComponent(Project, "Panel");
        ComponentSave row = EditingTestProject.AddComponent(Project, "Row");
        EditingTestProject.AddInstance(row, "Caption", "Label");
        AddLines(row, row.DefaultState!, "Caption", "Height = @Width");
        row.DefaultState!.Variables.Single(item => item.Name == "Caption.Height").ExposedAsName = "CaptionHeight";
        EditingTestProject.AddInstance(panel, "First", "Row");
        AddLines(panel, panel.DefaultState!, "First", "X = @CaptionHeight");
        Stored(panel.DefaultState!, "First.X").ShouldBe(77f);

        Edit(_label, _label.DefaultState!, "Width", 55f);

        Stored(panel.DefaultState!, "First.X").ShouldBe(55f);
    }

    [Fact]
    public void ComponentThatReadsBackTheElementWithTheInstance_GetsTheNewValueInTheSameEdit()
    {
        AddLines(_label, _label.DefaultState!, null, "X = Screens/Hud.Caption.Height");

        Edit(_label, _label.DefaultState!, "Width", 55f).ShouldBe(new[] { "Hud", "Label" }, ignoreOrder: true);

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(55f);
        Stored(_label.DefaultState!, "X").ShouldBe(55f);
    }

    // Label's Width reads the height that Hud's line takes from Label's Width: every apply would add 1.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LoopThroughTheType_DoesNotCountUp_OnUnrelatedEdits(bool editsLabel)
    {
        AddLines(_label, _label.DefaultState!, null, "Width = Screens/Hud.Caption.Height + 1");
        (ElementSave element, string name) = editsLabel ? ((ElementSave)_label, "Y") : (_hud, "Caption.Y");
        Edit(element, element.DefaultState!, name, 1f);
        object? width = Stored(_label.DefaultState!, "Width");
        object? height = Stored(_hud.DefaultState!, "Caption.Height");

        Edit(element, element.DefaultState!, name, 2f).ShouldBeEmpty();
        Edit(element, element.DefaultState!, name, 3f).ShouldBeEmpty();

        Stored(_label.DefaultState!, "Width").ShouldBe(width);
        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(height);
    }

    [Theory]
    [InlineData("PicWidth", "Pic.Width")]
    [InlineData("Pic.Width", "Pic.Width")]
    public void StateLineReadingAnExposedVariableOrItsSource_FollowsAnEditOfIt(string read, string edited)
    {
        ComponentSave card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(card, "Pic", "Container");
        Store(card.DefaultState!, "Pic.Width", 20f);
        card.DefaultState!.Variables.Single(item => item.Name == "Pic.Width").ExposedAsName = "PicWidth";
        StateSave big = EditingTestProject.AddCategory(card, "Size", "Big").States[0];
        AddLines(card, big, null, "Height = " + read + " + 1");
        Stored(big, "Height").ShouldBe(21f);

        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(card.DefaultState!);
        card.DefaultState!.Variables.Single(item => item.Name == edited).Value = 30f;
        new VariableReferenceCascade().ReactToEdit(card, card.DefaultState!, before,
            new[] { new EditedMember(card.GetInstance("Pic"), "Width", edited) }, _ => null);

        Stored(big, "Height").ShouldBe(31f);
    }

    [Fact]
    public void RestoredElement_KeepsItsValue_WhileTheOthersFollow()
    {
        ScreenSave other = EditingTestProject.AddScreen(Project, "Other");
        EditingTestProject.AddInstance(other, "Caption", "Label");
        AddLines(other, other.DefaultState!, "Caption", "Height = @Width");
        _label.DefaultState!.Variables.Single(item => item.Name == "Width").Value = 55f;

        new VariableReferenceCascade().ApplyToElementsReading(_label, _ => null, isFullCommit: true, restored: new ElementSave[] { _label, _hud });

        Stored(_hud.DefaultState!, "Caption.Height").ShouldBe(77f);
        Stored(other.DefaultState!, "Caption.Height").ShouldBe(55f);
    }

    [Fact]
    public void Check_ReportsAStaleSavedValueOfALineThatReadsItsOwnComponent()
    {
        HeadlessErrorChecker checker = new HeadlessErrorChecker(new Moq.Mock<ITypeResolver>().Object);
        checker.GetErrorsFor(_hud, Project).ShouldNotContain(error => error.Code == "GUM0002");
        _label.DefaultState!.Variables.Single(item => item.Name == "Width").Value = 55f;

        VariableReferenceConflict conflict = checker.GetErrorsFor(_hud, Project)
            .Single(error => error.Code == "GUM0002").ReferenceConflict.ShouldNotBeNull();

        conflict.VariableName.ShouldBe("Caption.Height");
        conflict.NewValue.ShouldBe(55f);
    }
}
