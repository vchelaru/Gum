using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class CategoryVariablePropagatorTests : BaseTestClass
{
    [Fact]
    public void PropagateAllVariablesInCategory_FillsSiblingStatesAndReportsEachAddition()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave normal = new StateSave { Name = "Normal", ParentContainer = hud };
        StateSave big = new StateSave { Name = "Big", ParentContainer = hud };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 50f, SetsValue = true });
        category.States.Add(normal);
        category.States.Add(big);
        hud.Categories.Add(category);

        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        normal.GetValue("Width").ShouldBe(10f);
        big.GetValue("Width").ShouldBe(50f);
        added.Count.ShouldBe(1);
        added[0].State.ShouldBe(normal);
        added[0].Name.ShouldBe("Width");
    }

    [Fact]
    public void PropagateVariablesInCategory_ExistingEntryWithNoValue_GetsTheDefaultValue()
    {
        // #7662: an existing entry that held null with SetsValue false must not become Value null with SetsValue true.
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = hud };
        VariableSave bigWidth = new VariableSave { Name = "Width", Type = "float", Value = null, SetsValue = false };
        big.Variables.Add(bigWidth);
        category.States.Add(big);
        hud.Categories.Add(category);

        new CategoryVariablePropagator().PropagateVariablesInCategory("Width", hud, category.States);

        bigWidth.Value.ShouldBe(10f);
        bigWidth.SetsValue.ShouldBeTrue();
    }

    // A line that writes a value the state stores would overwrite it on the next edit, and one for a variable no state
    // of the category sets stays with the Default state (#9464).
    [Theory]
    [InlineData("VariableReferences", false)]
    [InlineData("Box.VariableReferences", false)]
    [InlineData("VariableReferences", true)]
    public void PropagateAllVariablesInCategory_MissingReferenceLines_GetTheDefaultStatesLinesForTheCategorysVariables(string listName, bool linesAreInherited)
    {
        ComponentSave root = EditingTestProject.AddComponent(Project, "Root");
        foreach (string channel in new[] { "Red", "Green", "Blue" })
        {
            root.DefaultState!.SetValue(channel, 0, "int");
        }
        root.DefaultState!.SetValue("X", 10f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud", "Root");
        EditingTestProject.AddInstance(hud, "Box", "Root");
        (linesAreInherited ? root : hud).DefaultState!.VariableLists.Add(
            Lines(listName, "Color = Style.Color", "Height = Width", "StrokeColor = Style.Color", "X = Width"));
        string prefix = listName.Replace("VariableReferences", "");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].VariableLists.Add(Lines(listName, "Y = Width"));
        category.States[0].SetValue(prefix + "Height", 50f, "float");
        // Normal gets lines only for the channels it does not store.
        category.States[0].SetValue(prefix + "Green", 5, "int");
        category.States[1].SetValue(prefix + "X", 9f, "float");

        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        added.ShouldContain(new PropagatedVariable(category.States[0], listName));
        category.States[0].GetVariableListSave(listName).ShouldNotBeNull().ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "X = Width", "Red = Style.Red", "Blue = Style.Blue" }, ignoreOrder: true);
        category.States[1].GetVariableListSave(listName).ShouldNotBeNull().ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "Y = Width", "Height = Width", "Color = Style.Color" }, ignoreOrder: true);
        category.States[0].GetValue(prefix + "Height").ShouldBe(50f);
        category.States[0].GetValue(prefix + "Green").ShouldBe(5);
        category.States[1].GetValue(prefix + "X").ShouldBe(9f);
    }

    [Fact]
    public void PropagateAllVariablesInCategory_MissingPoints_StillGetTheDefaultStatesPoints()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Shape", "Polygon");
        VariableListSave<Vector2> defaultPoints = new VariableListSave<Vector2> { Name = "Shape.Points", Type = "Vector2" };
        defaultPoints.Value.Add(new Vector2(3, 4));
        hud.DefaultState!.VariableLists.Add(defaultPoints);
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].VariableLists.Add(new VariableListSave<Vector2> { Name = "Shape.Points", Type = "Vector2", Value = { new Vector2(9, 9) } });

        new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        category.States[0].GetVariableListSave("Shape.Points").ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { new Vector2(3, 4) });
    }

    private static VariableListSave<string> Lines(string listName, params string[] lines) =>
        new VariableListSave<string> { Name = listName, Type = "string", Value = lines.ToList() };

    [Fact]
    public void PropagateAllVariablesInCategory_NoDefaultReferenceLines_AddsAnEmptyList()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].VariableLists.Add(Lines("VariableReferences", "Y = Width"));

        new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        category.States[0].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
    }

    // Big sets only Red. The whole Color line is copied, so Green and Blue are stored in both states too.
    [Fact]
    public void PropagateAllVariablesInCategory_CompositeLineWithOneChannelInTheCategory_StoresEveryChannelInEveryState()
    {
        ComponentSave root = EditingTestProject.AddComponent(Project, "Root");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud", "Root");
        EditingTestProject.AddInstance(hud, "Style", "Root");
        foreach (string channel in new[] { "Red", "Green", "Blue" })
        {
            root.DefaultState!.SetValue(channel, 0, "int");
            hud.DefaultState!.SetValue("Style." + channel, 40, "int");
        }
        hud.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Color = Style.Color"));
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("Red", 9, "int");
        category.States[1].VariableLists.Add(Lines("VariableReferences"));

        new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        category.States[0].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { "Color = Style.Color" });
        category.States.Select(state => state.GetVariableSave("Red")?.Value).ShouldBe(new object[] { 40, 9 });
        category.States.Select(state => state.GetVariableSave("Green")?.Value).ShouldBe(new object[] { 40, 40 });
        category.States.Select(state => state.GetVariableSave("Blue")?.Value).ShouldBe(new object[] { 40, 40 });
    }

    // The line can also be further down: in a category state of the type, or in the type of an instance whose variable
    // the type exposes. A value the Default state sets itself follows no line, so it is filled.
    [Theory]
    [InlineData("category state", false)]
    [InlineData("exposed", false)]
    [InlineData("base of the type", false)]
    [InlineData("overridden", true)]
    public void PropagateAllVariablesInCategory_ALineOfTheInstancesTypeAndASiblingsLine_FillsNothing(string where, bool isFilled)
    {
        ComponentSave root = EditingTestProject.AddComponent(Project, "Root");
        root.DefaultState!.SetValue("Height", 18f, "float");
        root.DefaultState!.SetValue("Width", 18f, "float");
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label", "Root");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        string name = "Caption.Height";
        if (where == "category state")
        {
            StateSaveCategory modes = EditingTestProject.AddCategory(label, "Mode", "Tall");
            modes.States[0].SetValue("Height", 18f, "float");
            modes.States[0].VariableLists.Add(Lines("VariableReferences", "Height = Width"));
            hud.DefaultState!.SetValue("Caption.ModeState", "Tall", "Mode");
        }
        else
        {
            root.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Height = Width"));
        }
        if (where == "exposed")
        {
            EditingTestProject.AddInstance(label, "Inner", "Root");
            label.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Height", ExposedAsName = "InnerHeight", Type = "float" });
            name = "Caption.InnerHeight";
        }
        if (where == "overridden")
        {
            hud.DefaultState!.SetValue("Caption.Height", 18f, "float");
        }
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue(name, 30f, "float");
        category.States[1].VariableLists.Add(Lines("Caption.VariableReferences", name.Replace("Caption.", "") + " = 15 * 2"));

        new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        category.States[0].GetVariableSave(name)?.Value.ShouldBe(isFilled ? 18f : null);
        (category.States[0].GetVariableSave(name) != null).ShouldBe(isFilled);
        category.States[1].GetValue(name).ShouldBe(30f);
    }

    // Label has two Root instances, Inner and In-ner. Every variable read is given its own value, so a line pointed at
    // the wrong one shows.
    [Theory]
    [InlineData("", "Height", "Height = Components/Styles.Strong.Height / 2", "Height = Components/Styles.Strong.Height / 2", 9f)]
    [InlineData("", "Height", "Height = Width", "Height = @Width", 90f)]
    [InlineData("", "Height", "Height = Components/Label.Width", "Height = @Width", 90f)]
    [InlineData("", "Height", "Height = Max(Inner.Width, Y) + 1", "Height = Max(@Inner.Width, @Y) + 1", 13f)]
    [InlineData("", "Height", "Height = Width > 5 ? 3 : Y", "Height = @Width > 5 ? 3 : @Y", 3f)]
    [InlineData("Inner", "InnerHeight", "Height = Width", "InnerHeight = @Width", 90f)]
    [InlineData("Inner", "InnerHeight", "Height = @Width", "InnerHeight = @Inner.Width", 12f)]
    // These can't be written on Caption, so the value is stored without a line.
    [InlineData("", "Height", "Height = In-ner.Width", null, 40f)]
    [InlineData("", "Height", "// Height = Width", null, 40f)]
    public void PropagateVariablesInCategory_ALineOfTheInstancesType_IsWrittenAsALineOnTheInstance(
        string rowOwner, string variable, string typeLine, string? expectedLine, float expectedValue)
    {
        GumExpressionService.Initialize();
        ComponentSave styles = EditingTestProject.AddComponent(Project, "Styles");
        EditingTestProject.AddInstance(styles, "Strong", "Container");
        styles.DefaultState!.SetValue("Strong.Height", 18f, "float");
        ComponentSave root = EditingTestProject.AddComponent(Project, "Root");
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        EditingTestProject.AddInstance(label, "Inner", "Root");
        EditingTestProject.AddInstance(label, "In-ner", "Root");
        foreach (ComponentSave component in new[] { root, label })
        {
            component.DefaultState!.SetValue("Width", 20f, "float");
            component.DefaultState!.SetValue("Height", 40f, "float");
            component.DefaultState!.SetValue("Y", 7f, "float");
        }
        label.DefaultState!.SetValue("Inner.Width", 12f, "float");
        label.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Height", ExposedAsName = "InnerHeight", Type = "float", Value = 40f, SetsValue = true });
        label.DefaultState!.VariableLists.Add(Lines(rowOwner == "" ? "VariableReferences" : rowOwner + ".VariableReferences", typeLine));
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        hud.DefaultState!.SetValue("Caption.Width", 90f, "float");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        string name = "Caption." + variable;
        category.States[1].SetValue(name, 30f, "float");

        new CategoryVariablePropagator().PropagateVariablesInCategory(name, hud, category.States);

        category.States[0].GetVariableSave(name).ShouldNotBeNull().Value.ShouldBe(expectedValue);
        category.States[0].GetVariableListSave("Caption.VariableReferences")?.ValueAsIList.Cast<string>().SingleOrDefault().ShouldBe(expectedLine);
        category.States[1].GetValue(name).ShouldBe(30f);
        (category.States[1].GetVariableListSave("Caption.VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
    }

    // Label selects nothing; Normal selects its Tall state, whose line reads what Tall sets.
    [Fact]
    public void PropagateVariablesInCategory_ALineOfTheSelectedTypeState_IsWrittenAsALineOnTheInstance()
    {
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        label.DefaultState!.SetValue("Width", 20f, "float");
        label.DefaultState!.SetValue("Height", 40f, "float");
        StateSaveCategory modes = EditingTestProject.AddCategory(label, "Mode", "Short", "Tall");
        modes.States[1].SetValue("Width", 44f, "float");
        modes.States[1].SetValue("Height", 44f, "float");
        modes.States[1].VariableLists.Add(Lines("VariableReferences", "Height = Width"));
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Other", "Big");
        category.States[0].SetValue("Caption.ModeState", "Tall", "Mode");
        category.States[1].SetValue("Caption.ModeState", "Short", "Mode");
        category.States[2].SetValue("Caption.Height", 30f, "float");

        new CategoryVariablePropagator().PropagateVariablesInCategory("Caption.Height", hud, category.States);

        category.States.Select(state => state.GetVariableSave("Caption.Height")?.Value).ShouldBe(new object[] { 44f, 40f, 30f });
        category.States.Select(state => state.GetVariableListSave("Caption.VariableReferences")!.ValueAsIList.Cast<string>().SingleOrDefault())
            .ShouldBe(new[] { "Height = @Width", null, null });
    }

    // Default overrides Red in the second case, so only the channels that still follow the line get one.
    [Theory]
    [InlineData(false, new[] { "Color = Components/Styles.Color" })]
    [InlineData(true, new[] { "Green = Components/Styles.Green" })]
    public void PropagateVariablesInCategory_ACompositeLineOfTheInstancesType_NeverDrivesAnOverriddenChannel(bool isRedOverridden, string[] expectedLines)
    {
        ComponentSave styles = EditingTestProject.AddComponent(Project, "Styles");
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        foreach (string channel in new[] { "Red", "Green", "Blue" })
        {
            styles.DefaultState!.SetValue(channel, 50, "int");
            label.DefaultState!.SetValue(channel, 50, "int");
        }
        label.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Color = Components/Styles.Color"));
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        if (isRedOverridden)
        {
            hud.DefaultState!.SetValue("Caption.Red", 9, "int");
        }
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("Caption.Green", 3, "int");

        new CategoryVariablePropagator().PropagateVariablesInCategory("Caption.Green", hud, category.States);

        category.States[0].GetVariableListSave("Caption.VariableReferences").ShouldNotBeNull().ValueAsIList.ShouldBe(expectedLines);
        category.States[0].GetVariableSave("Caption.Green").ShouldNotBeNull().Value.ShouldBe(50);
        category.States[1].GetVariableSave("Caption.Green").ShouldNotBeNull().Value.ShouldBe(3);
    }

    // The fill's own line is not a value the edit set, so taking the edit back in one state fills no other gap.
    [Fact]
    public void CompleteEditedCategories_ALineOfTheInstancesTypeThatAFillWouldGive_IsNoNewValue()
    {
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        label.DefaultState!.SetValue("Width", 20f, "float");
        label.DefaultState!.SetValue("Height", 20f, "float");
        label.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Height = Width"));
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("X", 5f, "float");
        ComponentSave before = (ComponentSave)hud.Clone();
        category.States[0].SetValue("Caption.Height", 20f, "float");
        category.States[0].VariableLists.Add(Lines("Caption.VariableReferences", "Height = @Width"));

        new CategoryVariablePropagator().CompleteEditedCategories(hud, before).ShouldBeEmpty();
    }

    // The type has another category with a state of the same name.
    [Fact]
    public void PropagateVariablesInCategory_TwoStatesOfTheTypeShareAName_StoresTheValueOfTheSelectedCategorysState()
    {
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        label.DefaultState!.SetValue("Height", 150f, "float");
        EditingTestProject.AddCategory(label, "Mode", "Tall").States[0].SetValue("Height", 70f, "float");
        EditingTestProject.AddCategory(label, "Style", "Tall").States[0].SetValue("Height", 44f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Caption", "Label");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("Caption.StyleState", "Tall", "Style");
        category.States[1].SetValue("Caption.Height", 30f, "float");

        new CategoryVariablePropagator().PropagateVariablesInCategory("Caption.Height", hud, category.States);

        category.States[0].GetValue("Caption.Height").ShouldBe(44f);
    }

    // Big's own ModeState gives the inner instance 50; the Default state's ToneState would replace that with 44.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompleteEditedCategories_SelectorThatWouldChangeAnInnerValue_IsFilledOnlyWhenTheValueCanBeKept(bool isExposed)
    {
        EditingTestProject.AddComponent(Project, "Leaf").DefaultState!.SetValue("Height", 20f, "float");
        ComponentSave mid = EditingTestProject.AddComponent(Project, "Mid");
        EditingTestProject.AddInstance(mid, "Inner", "Leaf");
        if (isExposed)
        {
            mid.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Height", ExposedAsName = "InnerHeight", Type = "float" });
        }
        mid.DefaultState!.SetValue("Width", 5f, "float");
        EditingTestProject.AddCategory(mid, "Mode", "Dim").States[0].SetValue("Inner.Height", 50f, "float");
        EditingTestProject.AddCategory(mid, "Tone", "Low", "High").States[1].SetValue("Inner.Height", 44f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "One", "Mid");
        hud.DefaultState!.SetValue("One.ToneState", "High", "Tone");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("One.ToneState", "Low", "Tone");
        category.States[1].SetValue("One.ModeState", "Dim", "Mode");
        ElementSave before = hud.Clone();
        category.States[1].SetValue("One.Width", 9f, "float");

        new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        category.States[1].GetVariableSave("One.InnerHeight")?.Value.ShouldBe(isExposed ? 50f : null);
        (category.States[1].GetVariableSave("One.InnerHeight") != null).ShouldBe(isExposed);
        (category.States[1].GetVariableSave("One.ToneState") != null).ShouldBe(isExposed);
    }

    // Normal shows the Default state's StyleState, which wins over a ModeState because it is applied after it. Without a
    // copy of it, the first ModeState would win.
    [Fact]
    public void PropagateVariablesInCategory_UnsetSelector_FillsTheOtherSelectorsOfTheInstanceToo()
    {
        ComponentSave leaf = EditingTestProject.AddComponent(Project, "Leaf");
        leaf.DefaultState!.Variables.Add(new VariableSave { Name = "ModeState", Type = "Mode", SetsValue = true });
        EditingTestProject.AddCategory(leaf, "Mode", "Dim").States[0].SetValue("Height", 33f, "float");
        EditingTestProject.AddCategory(leaf, "Style", "On", "Off").States[1].SetValue("Height", 44f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "One", "Leaf");
        hud.DefaultState!.SetValue("One.StyleState", "Off", "Style");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("One.ModeState", "Dim", "Mode");
        category.States[1].SetValue("One.StyleState", "On", "Style");

        new CategoryVariablePropagator().PropagateVariablesInCategory("One.ModeState", hud, category.States);

        category.States[0].Variables.Select(variable => (variable.Name, variable.Value))
            .ShouldBe(new (string, object?)[] { ("One.ModeState", "Dim"), ("One.StyleState", "Off") }, ignoreOrder: true);
    }

    // Saving sorts the variables, so after a load StyleState is applied last although ModeState was set last.
    [Fact]
    public void PropagateVariablesInCategory_TwoSelectors_FillsTheValueShownInSavedOrder()
    {
        ComponentSave leaf = EditingTestProject.AddComponent(Project, "Leaf");
        leaf.DefaultState!.SetValue("Height", 20f, "float");
        EditingTestProject.AddCategory(leaf, "Mode", "Dim").States[0].SetValue("Height", 33f, "float");
        EditingTestProject.AddCategory(leaf, "Style", "On").States[0].SetValue("Height", 44f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "One", "Leaf");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("One.StyleState", "On", "Style");
        category.States[0].SetValue("One.ModeState", "Dim", "Mode");
        category.States[1].SetValue("One.Height", 30f, "float");

        new CategoryVariablePropagator().PropagateVariablesInCategory("One.Height", hud, category.States);

        category.States[0].GetVariableSave("One.Height").ShouldNotBeNull().Value.ShouldBe(44f);
    }

    // Normal's StyleState gets the first state, On. Big sets Height, so Normal keeps its 20 as a fill of Height would.
    [Fact]
    public void PropagateVariablesInCategory_UnsetSelector_KeepsTheValueOfAVariableTheCategorySets()
    {
        ComponentSave leaf = EditingTestProject.AddComponent(Project, "Leaf");
        leaf.DefaultState!.SetValue("Height", 20f, "float");
        leaf.DefaultState!.SetValue("Width", 5f, "float");
        leaf.DefaultState!.Variables.Add(new VariableSave { Name = "StyleState", Type = "Style", SetsValue = true });
        StateSave on = EditingTestProject.AddCategory(leaf, "Style", "On", "Off").States[0];
        on.SetValue("Height", 44f, "float");
        on.SetValue("Width", 6f, "float");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "One", "Leaf");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("One.Height", 30f, "float");
        category.States[1].SetValue("One.StyleState", "Off", "Style");

        new CategoryVariablePropagator().PropagateVariablesInCategory("One.StyleState", hud, category.States);

        category.States[0].Variables.Select(variable => (variable.Name, variable.Value))
            .ShouldBe(new (string, object?)[] { ("One.Height", 20f), ("One.StyleState", "On") }, ignoreOrder: true);
    }

    // The first state of an unset selector, or a value from inside the type, could change what the state shows.
    [Fact]
    public void CompleteEditedCategories_UnsetSelectorTheEditDidNotSet_IsLeftOut()
    {
        ComponentSave leaf = EditingTestProject.AddComponent(Project, "Leaf");
        leaf.DefaultState!.SetValue("Height", 20f, "float");
        ComponentSave mid = EditingTestProject.AddComponent(Project, "Mid");
        EditingTestProject.AddInstance(mid, "Inner", "Leaf");
        mid.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Height", ExposedAsName = "InnerHeight", Type = "float" });
        mid.DefaultState!.Variables.Add(new VariableSave { Name = "ToneState", Type = "Tone", SetsValue = true });
        mid.DefaultState!.SetValue("Width", 5f, "float");
        EditingTestProject.AddCategory(mid, "Tone", "Low", "High");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "One", "Mid");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[1].SetValue("One.ToneState", "High", "Tone");
        category.States[1].SetValue("One.InnerHeight", 30f, "float");
        ElementSave before = hud.Clone();
        category.States[1].SetValue("One.Width", 9f, "float");

        new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        category.States[0].Variables.Select(variable => (variable.Name, variable.Value))
            .ShouldBe(new (string, object?)[] { ("One.InnerHeight", 20f), ("One.Width", 5f) });
    }

    // A reset gives a state back the Default state's line and the value it gives, which is not a value the user set.
    [Fact]
    public void CompleteEditedCategories_ValuesFromLinesAResetGives_FillNoOtherGap()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Width", 10f, "float");
        hud.DefaultState!.SetValue("Height", 10f, "float");
        hud.DefaultState!.SetValue("X", 1f, "float");
        hud.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Height = Width"));
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("Width", 300f, "float");
        category.States[0].SetValue("Height", 300f, "float");
        category.States[1].SetValue("Width", 200f, "float");
        category.States[1].SetValue("X", 5f, "float");
        category.States[1].SetValue("Height", 60f, "float");
        category.States[0].VariableLists.Add(Lines("VariableReferences"));
        category.States[1].VariableLists.Add(Lines("VariableReferences", "Y = Width"));
        ElementSave before = hud.Clone();
        category.States[1].Variables.RemoveAll(variable => variable.Name == "Height");
        CategoryVariablePropagator propagator = new CategoryVariablePropagator();

        propagator.PropagateVariablesInCategory("Height", hud, category.States);
        propagator.CompleteEditedCategories(hud, before);

        category.States[1].GetValue("Height").ShouldBe(200f);
        category.States[1].GetVariableListSave("VariableReferences")!.ValueAsIList.ShouldBe(new[] { "Y = Width", "Height = Width" });
        category.States[0].GetVariableSave("X").ShouldBeNull();
    }

    // The tool spreads the edited variable first, so Normal has a copied Height by the time its lines are filled.
    [Fact]
    public void CompleteEditedCategories_AValueTheSameEditSpread_DoesNotDropItsLine()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Height", 20f, "float");
        hud.DefaultState!.VariableLists.Add(Lines("VariableReferences", "Height = Width"));
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("Width", 300f, "float");
        category.States[1].VariableLists.Add(Lines("VariableReferences", "Y = Width"));
        ElementSave before = hud.Clone();
        category.States[1].SetValue("Height", 60f, "float");
        CategoryVariablePropagator propagator = new CategoryVariablePropagator();
        propagator.PropagateVariablesInCategory("Height", hud, category.States);

        propagator.CompleteEditedCategories(hud, before);

        category.States[0].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { "Height = Width" });
        category.States[0].GetValue("Height").ShouldBe(300f);
    }

    [Fact]
    public void CompleteEditedCategories_FillsOnlyTheCategoryWhoseStateChanged()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Width", 10f, "float");
        hud.DefaultState!.SetValue("Height", 20f, "float");
        StateSaveCategory edited = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        edited.States[1].SetValue("Width", 50f, "float");
        StateSaveCategory untouched = EditingTestProject.AddCategory(hud, "Other", "On", "Off");
        untouched.States[0].SetValue("Width", 70f, "float");
        ElementSave before = hud.Clone();
        // A rename changes no value.
        untouched.Name = "Renamed";
        untouched.States[0].Name = "Renamed";

        edited.States[0].SetValue("Height", 5f, "float");
        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        added.Select(addition => $"{addition.State.Name}.{addition.Name}").ShouldBe(new[] { "Normal.Width", "Big.Height" }, ignoreOrder: true);
        edited.States[0].GetValue("Width").ShouldBe(10f);
        edited.States[1].GetValue("Height").ShouldBe(20f);
        untouched.States[1].Variables.ShouldBeEmpty();
    }

    [Fact]
    public void CompleteEditedCategories_CompleteCategory_KeepsEveryValueButTheEditedOne()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Width", 10f, "float");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("Width", 30f, "float");
        category.States[1].SetValue("Width", 50f, "float");
        ElementSave before = hud.Clone();

        category.States[0].SetValue("Width", 35f, "float");
        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        added.ShouldBeEmpty();
        category.States[0].Variables.ShouldHaveSingleItem().Value.ShouldBe(35f);
        category.States[1].Variables.ShouldHaveSingleItem().Value.ShouldBe(50f);
    }

    [Theory]
    [InlineData("rename instance")]
    [InlineData("rename element")]
    [InlineData("remove one variable from every state")]
    [InlineData("remove one variable from one state")]
    [InlineData("empty the reference lines of one state")]
    [InlineData("delete instance")]
    [InlineData("reorder variables")]
    [InlineData("reorder states")]
    [InlineData("remove state")]
    [InlineData("reset to the default state's value")]
    public void CompleteEditedCategories_ChangeThatSetsNoValue_FillsNothing(string change)
    {
        ComponentSave hud = CreateHudWithIncompleteCategory();
        List<StateSave> states = hud.Categories.Single().States;
        ElementSave before = hud.Clone();

        switch (change)
        {
            case "rename instance":
                hud.Instances[0].Name = "Crate";
                states[0].Variables[0].Name = "Crate.X";
                states[0].Variables[1].Name = "Crate.Y";
                states[1].Variables[1].Value = "Crate";
                states[1].VariableLists[0].ValueAsIList[0] = "Height = Crate.X";
                break;
            case "rename element":
                hud.Name = "Panel";
                states[1].VariableLists[0].ValueAsIList[1] = "Width = Components/Panel.Icon.X";
                break;
            case "remove one variable from every state":
                states[0].Variables.RemoveAll(variable => variable.Name == "Box.X");
                break;
            case "remove one variable from one state":
                states[1].VariableLists.Clear();
                break;
            case "empty the reference lines of one state":
                states[1].VariableLists[0].ValueAsIList.Clear();
                break;
            case "delete instance":
                hud.Instances.RemoveAt(0);
                states[0].Variables.Clear();
                break;
            case "reorder variables":
                states[0].Variables.Reverse();
                states[1].Variables.Reverse();
                break;
            case "reorder states":
                states.Reverse();
                break;
            case "reset to the default state's value":
                states[0].Variables[0].Value = 1f;
                break;
            case "remove state":
                states.RemoveAt(2);
                break;
        }

        new CategoryVariablePropagator().CompleteEditedCategories(hud, before).ShouldBeEmpty();
    }

    [Fact]
    public void CompleteEditedCategories_RenameTogetherWithAValueEdit_StillFills()
    {
        ComponentSave hud = CreateHudWithIncompleteCategory();
        List<StateSave> states = hud.Categories.Single().States;
        ElementSave before = hud.Clone();

        hud.Instances[0].Name = "Crate";
        states[0].Variables[0].Name = "Crate.X";
        states[0].Variables[1].Name = "Crate.Y";
        states[0].Variables[1].Value = 99f;

        new CategoryVariablePropagator().CompleteEditedCategories(hud, before).ShouldNotBeEmpty();
    }

    [Fact]
    public void CompleteEditedCategories_VariableRemovedInTheSameEdit_IsNotPutBack()
    {
        ComponentSave hud = CreateHudWithIncompleteCategory();
        List<StateSave> states = hud.Categories.Single().States;
        states[1].SetValue("Box.X", 7f, "float");
        ElementSave before = hud.Clone();

        states[1].Variables.RemoveAll(variable => variable.Name == "Box.X");
        states[0].Variables.Single(variable => variable.Name == "Box.Y").Value = 99f;
        new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        states[1].GetVariableSave("Box.X").ShouldBeNull();
        states[1].GetVariableSave("Box.Y").ShouldNotBeNull();
    }

    // On sets Box.X and Box.Y; Off sets Height, a Parent and reference lines; Idle sets nothing.
    private ComponentSave CreateHudWithIncompleteCategory()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Box", "Container");
        EditingTestProject.AddInstance(hud, "Icon", "Container");
        hud.DefaultState!.SetValue("Height", 20f, "float");
        hud.DefaultState!.SetValue("Box.X", 1f, "float");
        hud.DefaultState!.SetValue("Box.Y", 2f, "float");
        hud.DefaultState!.SetValue("Crate.X", 1f, "float");
        hud.DefaultState!.SetValue("Crate.Y", 2f, "float");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Looks", "On", "Off", "Idle");
        category.States[0].SetValue("Box.X", 5f, "float");
        category.States[0].SetValue("Box.Y", 6f, "float");
        category.States[1].SetValue("Height", 50f, "float");
        category.States[1].SetValue("Icon.Parent", "Box", "string");
        category.States[1].VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Height = Box.X", "Width = Components/Hud.Icon.X" },
        });
        return hud;
    }
}
