using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// A rename updates every place in a <c>VariableReferences</c> line that names the renamed thing and nothing else (#9621).
/// Card (in the folder UI) has the instances Front, FrontPanel, X, my-logo and Badge (a Badge, whose own instance is also
/// named Front). Big derives from Card and Huge from Big. Reader has Shown (a Card) and Deep (a Huge).
/// </summary>
public class RenameInReferenceLineTests : BaseTestClass
{
    private readonly ProjectRenamer _renamer;
    private readonly ComponentSave _badge;
    private readonly ComponentSave _card;
    private readonly ComponentSave _big;
    private readonly ComponentSave _huge;
    private readonly ComponentSave _reader;

    public RenameInReferenceLineTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        _renamer = new ProjectRenamer(new ReferenceFinder(new ObjectFinderProjectProvider()), new InheritanceSync(),
            new RenameReferenceApplier(), new PendingFileChanges(Project), new ExposedNameSync());

        _badge = AddComponent("Badge", null, ("Front", "Text"));
        AddVariable(_badge, "Speed", isCustom: true);
        _card = AddComponent("UI/Card", null, ("Front", "Badge"), ("FrontPanel", "Badge"), ("X", "Text"), ("my-logo", "Badge"), ("Badge", "Badge"));
        AddVariable(_card, "Speed", isCustom: true);
        AddVariable(_card, "Front.Speed", exposedAs: "FrontSpeed");
        _card.Categories.Add(new StateSaveCategory { Name = "Mode" });
        _card.Categories[0].States.Add(new StateSave { Name = "On", ParentContainer = _card });
        AddVariable(_card, "Mood", isCustom: true);
        _big = AddInheriting("Big", "UI/Card", ("Front", "Badge"));
        _huge = AddInheriting("Huge", "Big", ("Front", "Badge"));
        _reader = AddComponent("Reader", null, ("Shown", "UI/Card"), ("Deep", "Huge"), ("Front", "Text"));
        AddVariable(_reader, "Shown.ModeState", exposedAs: "ShownMode");
        AddVariable(_reader, "Front.Parent", value: "Shown");
    }

    private ComponentSave AddComponent(string name, string? baseType, params (string Name, string Type)[] instances)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType ?? "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach ((string instanceName, string type) in instances)
        {
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = type, ParentContainer = component });
        }
        Project.Components.Add(component);
        return component;
    }

    private ComponentSave AddInheriting(string name, string baseType, params (string Name, string Type)[] inherited)
    {
        ComponentSave component = AddComponent(name, baseType, inherited);
        component.Instances.ForEach(item => item.DefinedByBase = true);
        return component;
    }

    private static void AddVariable(ComponentSave component, string name, bool isCustom = false, string? exposedAs = null, string? value = null) =>
        component.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = "float", IsCustomVariable = isCustom, ExposedAsName = exposedAs, Value = value });

    private void ShouldBecome(ComponentSave container, string? row, string line, string expected, Action rename)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = (row == null ? "" : row + ".") + "VariableReferences" };
        list.Value.Add("// Front.X stays");
        list.Value.Add(line);
        container.DefaultState!.VariableLists.Add(list);

        rename();

        list.Value.ShouldBe(new[] { "// Front.X stays", expected });
    }

    private ComponentSave Get(string name) => Project.Components.Single(item => item.Name == name || item.Name == "UI/" + name);

    [Theory]
    // Where in the right side the name is.
    [InlineData("Card", null, "Width = X.X + Front.X", "Width = X.X + Face.X")]
    [InlineData("Card", null, "Width = X.X + X.Y + Front.X", "Width = X.X + X.Y + Face.X")]
    [InlineData("Card", null, "Width = (Front.X + 1) * 2", "Width = (Face.X + 1) * 2")]
    [InlineData("Card", null, "Width = Max(X.X, Front.X)", "Width = Max(X.X, Face.X)")]
    [InlineData("Card", null, "Width = Front.X + Front.Y", "Width = Face.X + Face.Y")]
    [InlineData("Card", null, "Visible = !Front.Visible", "Visible = !Face.Visible")]
    [InlineData("Card", null, "Width = X.Visible ? 1 : Front.X", "Width = X.Visible ? 1 : Face.X")]
    [InlineData("Card", null, "Width = X.X/Front.X", "Width = X.X/Face.X")]
    // Both sides.
    [InlineData("Card", null, "Front.Width = X.X + Front.X", "Face.Width = X.X + Face.X")]
    [InlineData("Card", "X", "Front.Width = 5", "Face.Width = 5")]
    // Spacing and comments.
    [InlineData("Card", null, "  Width=X.X+  Front.X   // Front.X here", "  Width=X.X+  Face.X   // Front.X here")]
    [InlineData("Card", null, "Width = 1 /* Front.X */ + Front.X", "Width = 1 /* Front.X */ + Face.X")]
    // Qualified, in the element itself, in others and through a derived one.
    [InlineData("Reader", null, "Width = 1 + Components/UI/Card.Front.X", "Width = 1 + Components/UI/Card.Face.X")]
    [InlineData("Card", null, "Width = Components/UI/Card.Front.X", "Width = Components/UI/Card.Face.X")]
    [InlineData("Reader", null, "Width = Components/Big.Front.X + Components/Huge.Front.X", "Width = Components/Big.Face.X + Components/Huge.Face.X")]
    [InlineData("Reader", null, "Width = 1 + global::Components.UI\u1234Card.Front.X", "Width = 1 + global::Components.UI\u1234Card.Face.X")]
    [InlineData("Reader", null, "Width = global::Components.Big.Front.X", "Width = global::Components.Big.Face.X")]
    // Through instances.
    [InlineData("Reader", null, "Width = 1 + Shown.Front.X + Deep.Front.X", "Width = 1 + Shown.Face.X + Deep.Face.X")]
    [InlineData("Reader", null, "Shown.Front.Width = 5", "Shown.Face.Width = 5")]
    [InlineData("Reader", "Shown", "Width = 1 + @Front.X", "Width = 1 + @Face.X")]
    [InlineData("Reader", "Shown", "Front.Width = 1", "Face.Width = 1")]
    [InlineData("Reader", "Front", "Width = @Parent.Front.X", "Width = @Parent.Face.X")]
    // Derived components, two levels.
    [InlineData("Big", null, "Width = 1 + Front.X", "Width = 1 + Face.X")]
    [InlineData("Huge", "FrontPanel", "Width = 1 + Front.X", "Width = 1 + Face.X")]
    // Other things of that name.
    [InlineData("Card", null, "Text = \"Front\" + Front.Text + \"Front.X\"", "Text = \"Front\" + Face.Text + \"Front.X\"")]
    [InlineData("Card", null, "Width = FrontPanel.X + Front.X", "Width = FrontPanel.X + Face.X")]
    [InlineData("Card", null, "Width = Front + X.Front", "Width = Front + X.Front")]
    [InlineData("Card", null, "Width = Front.Front.X", "Width = Face.Front.X")]
    [InlineData("Card", null, "Width = Badge.Front.X", "Width = Badge.Front.X")]
    [InlineData("Reader", null, "Width = Front.X + Shown.Front.X", "Width = Front.X + Shown.Face.X")]
    [InlineData("Reader", null, "Width = Components/Badge.Front.X", "Width = Components/Badge.Front.X")]
    [InlineData("Badge", null, "Width = 1 + Front.X", "Width = 1 + Front.X")]
    [InlineData("Card", null, "Width = {Front:Front.X} + Front.X", "Width = {Front:Front.X} + Face.X")]
    public void RenameInstance(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected, () => _renamer.RenameInstance(_card, _card.GetInstance("Front")!, "Face"));

    [Theory]
    [InlineData("Card", null, "X = X.X + X + X.Y", "X = Mark.X + X + Mark.Y")]
    [InlineData("Card", "X", "X = X + @X + X.X", "X = X + @X + Mark.X")]
    public void RenameInstance_NamedLikeAVariable(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected, () => _renamer.RenameInstance(_card, _card.GetInstance("X")!, "Mark"));

    [Theory]
    [InlineData("Card", null, "Width = 1 + my-logo.X", "Width = 1 + Front2.X")]
    [InlineData("Card", null, "Width = my-logo.Front.X - my-logo.X", "Width = Front2.Front.X - Front2.X")]
    [InlineData("Reader", null, "Width = 1 + Components/UI/Card.my-logo.X", "Width = 1 + Components/UI/Card.Front2.X")]
    [InlineData("Card", null, "Width = my - logo.X", "Width = my - logo.X")]
    public void RenameInstance_WhoseNameIsNotAnIdentifier(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected, () => _renamer.RenameInstance(_card, _card.GetInstance("my-logo")!, "Front2"));

    [Fact]
    public void RenameInstance_ToANameThatIsNotAnIdentifier_IsWrittenAsIs() =>
        ShouldBecome(_card, null, "Width = 1 + Front.X", "Width = 1 + the front.X",
            () => _renamer.RenameInstance(_card, _card.GetInstance("Front")!, "the front"));

    [Fact]
    public void RenameInstance_InsideAnInstanceWhoseNameIsNotAnIdentifier() =>
        ShouldBecome(_card, null, "Width = 1 + my-logo.Front.X + Front.X", "Width = 1 + my-logo.Face.X + Front.X",
            () => _renamer.RenameInstance(_badge, _badge.GetInstance("Front")!, "Face"));

    [Theory]
    [InlineData("Width = 1 + Components/UI/Card.X", "Width = 1 + Components/Menus/My Panel.X")]
    [InlineData("Width = Max(Components/UI/Card.X, (Components/UI/Card.Front.X))", "Width = Max(Components/Menus/My Panel.X, (Components/Menus/My Panel.Front.X))")]
    [InlineData("Width = 1 + global::Components.UI\u1234Card.X", "Width = 1 + global::Components.Menus\u1234My Panel.X")]
    [InlineData("Text = \"Components/UI/Card.X\" + Components/UI/Card.Name", "Text = \"Components/UI/Card.X\" + Components/Menus/My Panel.Name")]
    [InlineData("Width = Components/UI/CardBack.X + Screens/UI/Card.X + Components/UI/Card.X", "Width = Components/UI/CardBack.X + Screens/UI/Card.X + Components/Menus/My Panel.X")]
    [InlineData("Width = 2 / Components/UI/Card.X", "Width = 2 / Components/Menus/My Panel.X")]
    public void RenameElement_IntoAnotherFolder(string line, string expected) =>
        ShouldBecome(_reader, "Shown", line, expected, () => _renamer.RenameElement(Project, _card, "Menus/My Panel"));

    [Theory]
    [InlineData("Card", null, "Width = 1 + Speed + Badge.Speed", "Width = 1 + Pace + Badge.Speed")]
    [InlineData("Card", null, "Speed = Speed * 2", "Pace = Pace * 2")]
    [InlineData("Card", "Front", "Speed = @Speed + Speed", "Speed = @Speed + Pace")]
    [InlineData("Huge", null, "Width = (Speed)", "Width = (Pace)")]
    [InlineData("Reader", null, "Width = Max(Shown.Speed, Deep.Speed) + Speed", "Width = Max(Shown.Pace, Deep.Pace) + Speed")]
    [InlineData("Reader", "Shown", "Speed = @Speed + 1 + Speed", "Pace = @Pace + 1 + Speed")]
    [InlineData("Reader", "Front", "Width = @Parent.Speed + 1", "Width = @Parent.Pace + 1")]
    [InlineData("Reader", null, "Width = Components/UI/Card.Speed + Components/Huge.Speed + Components/Badge.Speed", "Width = Components/UI/Card.Pace + Components/Huge.Pace + Components/Badge.Speed")]
    [InlineData("Reader", null, "Text = \"Speed\" + Shown.Speed", "Text = \"Speed\" + Shown.Pace")]
    public void RenameVariable_Custom(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected,
            () => _renamer.RenameVariable(_card, _card.DefaultState!.Variables.Single(item => item.Name == "Speed"), renameExposedName: false, "Pace"));

    [Theory]
    [InlineData("Card", null, "Width = 1 + FrontSpeed + Front.Speed", "Width = 1 + FrontPace + Front.Speed")]
    [InlineData("Reader", "Deep", "FrontSpeed = (Shown.FrontSpeed)", "FrontPace = (Shown.FrontPace)")]
    public void RenameVariable_Exposed(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected,
            () => _renamer.RenameVariable(_card, _card.DefaultState!.Variables.Single(item => item.Name == "Front.Speed"), renameExposedName: true, "FrontPace"));

    [Theory]
    [InlineData("Card", null, "ModeState = \"On\"", "ModeState = \"Lit\"")]
    [InlineData("Reader", "Shown", "ModeState = Front.Visible ? \"On\" : (\"Off\")", "ModeState = Front.Visible ? \"Lit\" : (\"Off\")")]
    [InlineData("Reader", null, "Text = Deep.ModeState == \"On\" ? \"On\" : \"Off\"", "Text = Deep.ModeState == \"Lit\" ? \"On\" : \"Off\"")]
    [InlineData("Reader", null, "Visible = \"On\" != Shown.ModeState", "Visible = \"Lit\" != Shown.ModeState")]
    [InlineData("Reader", null, "Visible = ShownMode == \"On\"", "Visible = ShownMode == \"Lit\"")]
    [InlineData("Reader", null, "Visible = Shown.Mood == \"On\"", "Visible = Shown.Mood == \"On\"")]
    [InlineData("Badge", null, "ModeState = \"On\"", "ModeState = \"On\"")]
    public void RenameState(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected,
            () => _renamer.RenameState(_card, _card.Categories[0], _card.Categories[0].States[0], "Lit"));

    [Fact]
    public void RenameState_ALineThatSetIt_TakesItsStoredValueAlong()
    {
        VariableSave stored = new VariableSave { Name = "ModeState", Type = "Mode", Value = "On" };
        _card.DefaultState!.Variables.Add(stored);

        ShouldBecome(_card, null, "ModeState = \"On\"", "ModeState = \"Lit\"",
            () => _renamer.RenameState(_card, _card.Categories[0], _card.Categories[0].States[0], "Lit"));

        stored.Value.ShouldBe("Lit");
    }

    [Theory]
    [InlineData("Reader", "Shown", "ModeState = \"Mode\"", "LookState = \"Mode\"")]
    [InlineData("Reader", null, "Visible = Front.Visible && Deep.ModeState == \"On\"", "Visible = Front.Visible && Deep.LookState == \"On\"")]
    [InlineData("Badge", null, "ModeState = \"On\"", "ModeState = \"On\"")]
    public void RenameCategory(string container, string? row, string line, string expected) =>
        ShouldBecome(Get(container), row, line, expected, () => _renamer.RenameCategory(_card, _card.Categories[0], "Look"));

    /// <summary>A line stores its result under a name, so a rename that left the old one behind makes the next apply store a second.</summary>
    [Theory]
    [InlineData("category")]
    [InlineData("state")]
    [InlineData("custom")]
    [InlineData("exposed")]
    [InlineData("instance")]
    public void Rename_WhatTheLinesStored_FollowsTheLines(string kind)
    {
        GumExpressionService.Initialize();
        _card.Categories[0].States.Add(new StateSave { Name = "Off", ParentContainer = _card });
        InstanceSave mine = new InstanceSave { Name = "Mine", BaseType = "UI/Card", ParentContainer = _big };
        _big.Instances.Add(mine);
        _huge.Instances.Add(new InstanceSave { Name = "Mine", BaseType = "UI/Card", ParentContainer = _huge, DefinedByBase = true });
        StateSave wide = new StateSave { Name = "Wide", ParentContainer = _reader };
        _reader.Categories.Add(new StateSaveCategory { Name = "Size" });
        _reader.Categories[0].States.Add(wide);
        ComponentSave far = AddComponent("Far", null, ("Inner", "Reader"));
        AddLines(_big.DefaultState!, null, "ModeState = \"On\"", "Speed = 2", "FrontSpeed = 3", "Front.X = 4");
        AddLines(_huge.DefaultState!, null, "ModeState = \"On\"", "Speed = 5", "FrontSpeed = 6", "Front.X = 7");
        AddLines(_huge.DefaultState!, "Mine", "ModeState = \"On\"", "Speed = 8");
        AddLines(_reader.DefaultState!, "Shown", "ModeState = \"On\"", "Speed = 2", "FrontSpeed = 3");
        AddLines(_reader.DefaultState!, "Deep", "ModeState = \"On\"", "Speed = 2", "FrontSpeed = 3");
        AddLines(wide, "Shown", "ModeState = \"On\"", "Speed = 9", "FrontSpeed = 1");
        AddLines(far.DefaultState!, "Inner", "ShownMode = \"On\"");
        _reader.DefaultState!.Variables.RemoveAll(item => item.Name == "Shown.ModeState");
        ApplyAllLines();
        GetStored().ShouldContain("Reader Wide Shown.ModeState = On");

        switch (kind)
        {
            case "category": _renamer.RenameCategory(_card, _card.Categories[0], "Look"); break;
            case "state": _renamer.RenameState(_card, _card.Categories[0], _card.Categories[0].States[0], "Lit"); break;
            case "custom": _renamer.RenameVariable(_card, _card.DefaultState!.Variables.Single(item => item.Name == "Speed"), renameExposedName: false, "Pace"); break;
            case "exposed": _renamer.RenameVariable(_card, _card.DefaultState!.Variables.Single(item => item.Name == "Front.Speed"), renameExposedName: true, "FrontPace"); break;
            default: _renamer.RenameInstance(_card, _card.GetInstance("Front")!, "Face"); break;
        }

        List<string> afterRename = GetStored();
        ApplyAllLines();
        GetStored().ShouldBe(afterRename);
    }

    private static void AddLines(StateSave state, string? row, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string> { Type = "string", Name = (row == null ? "" : row + ".") + "VariableReferences", Value = lines.ToList() });

    private void ApplyAllLines()
    {
        foreach (ComponentSave component in Project.Components)
        {
            component.AllStates.ToList().ForEach(state => component.ApplyVariableReferences(state));
        }
    }

    private List<string> GetStored() => Project.Components
        .SelectMany(component => component.AllStates.SelectMany(state => state.Variables.Select(item => $"{component.Name} {state.Name} {item.Name} = {item.Value}")))
        .OrderBy(item => item, StringComparer.Ordinal).ToList();

    [Theory]
    [InlineData("Front", "Text", "Width = Front.Parent.my-logo.X + Front.Parent.Front.X", "Width = Front.Parent.Face.X + Front.Parent.Front.X", "my-logo")]
    [InlineData("Front", "Text", "Width = 1 + @Parent.my logo.X", "Width = 1 + @Parent.Face.X", "my logo")]
    [InlineData("Front", "Text", "Width = 1 + @Parent.class.X", "Width = 1 + @Parent.Face.X", "class")]
    public void RenameInstance_WhoseNameIsNotAnIdentifier_AfterParent(string row, string type, string line, string expected, string name)
    {
        _card.GetInstance("my-logo")!.Name = name;
        _reader.GetInstance(row)!.BaseType = type;

        ShouldBecome(_reader, row, line, expected, () => _renamer.RenameInstance(_card, _card.GetInstance(name)!, "Face"));
    }

    [Fact]
    public void Rename_LineInACategoryState_IsUpdated()
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        list.Value.Add("Width = X.X + Front.X");
        _card.Categories[0].States[0].VariableLists.Add(list);

        _renamer.RenameInstance(_card, _card.GetInstance("Front")!, "Face");

        list.Value.ShouldBe(new[] { "Width = X.X + Face.X" });
    }

    [Fact]
    public void RenameInstance_AnInheritingElementsOwnInstanceOfThatName_IsLeftAlone()
    {
        ComponentSave huge = (ComponentSave)Get("Huge");
        huge.Instances.RemoveAll(item => item.Name == "Front");
        huge.Instances.Add(new InstanceSave { Name = "Front", BaseType = "Text", ParentContainer = huge });

        ShouldBecome(_reader, null, "Width = Components/Huge.Front.X + Components/Big.Front.X", "Width = Components/Huge.Front.X + Components/Big.Face.X",
            () => _renamer.RenameInstance(_card, _card.GetInstance("Front")!, "Face"));
    }

    [Fact]
    public void References_ALineNamingTheThingTwice_IsListedOnce()
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        list.Value.Add("Width = X.X + Front.X + Front.Y");
        _card.DefaultState!.VariableLists.Add(list);
        ReferenceFinder finder = new ReferenceFinder(new ObjectFinderProjectProvider());

        InstanceReferences references = finder.GetReferencesToInstance(_card, _card.GetInstance("Front")!, "Front");

        references.VariableReferenceChanges.Count.ShouldBe(1);
        references.GetDeleteImpactDetails().ShouldContain("Width = X.X + Front.X + Front.Y in UI/Card");
    }
}
