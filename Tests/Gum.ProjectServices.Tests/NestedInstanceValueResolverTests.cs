using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9459: the resolver must give the value the runtime ends up with, so every case also builds the screen with
/// the real runtime and compares.
/// </summary>
/// <remarks>
/// The project: <c>Holder</c> (screen) holds <c>Row1</c>, a <c>RowType</c> or a component deriving from it, which
/// holds <c>Icon</c>, an <c>IconType</c>, which holds <c>ItemIcon</c>, a Sprite.
/// </remarks>
public class NestedInstanceValueResolverTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousCreate;
    private readonly ElementTypeRegistry _previousTypes;

    private readonly ComponentSave _icon;
    private readonly ComponentSave _row;
    private readonly ScreenSave _screen;

    public NestedInstanceValueResolverTests()
    {
        _previousCreate = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        _previousTypes = ElementTypeRegistry.Base.Snapshot();
        ElementTypeRegistry.Base.Clear();
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (_, _) => new InvisibleRenderable();

        _icon = AddElement(Project.Components, new ComponentSave { Name = "IconType", BaseType = "Container" }, Instance("ItemIcon", "Sprite"));
        _row = AddElement(Project.Components, new ComponentSave { Name = "RowType", BaseType = "Container" }, Instance("Icon", "IconType"));
        _screen = AddElement(Project.Screens, new ScreenSave { Name = "Holder" }, Instance("Row1", "RowType"));
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousCreate;
        ElementTypeRegistry.Base.Restore(_previousTypes);
        base.Dispose();
    }

    private static InstanceSave Instance(string name, string baseType, bool definedByBase = false) =>
        new InstanceSave { Name = name, BaseType = baseType, DefinedByBase = definedByBase };

    private static T AddElement<T>(List<T> elements, T element, InstanceSave instance) where T : ElementSave
    {
        element.Instances.Add(instance);
        element.States.Add(new StateSave { Name = "Default" });
        elements.Add(element);
        return element;
    }

    private static void Set(StateSave state, string name, object? value, string? exposedAs = null)
    {
        state.Variables.RemoveAll(item => item.Name == name);
        state.Variables.Add(new VariableSave
        {
            Name = name,
            Type = value is bool ? "bool" : "string",
            Value = value,
            SetsValue = value != null,
            ExposedAsName = exposedAs
        });
    }

    private static StateSave AddState(ElementSave element, string category, string stateName)
    {
        StateSaveCategory? existing = element.Categories.FirstOrDefault(item => item.Name == category);
        if (existing == null)
        {
            existing = new StateSaveCategory { Name = category };
            element.Categories.Add(existing);
        }
        StateSave state = new StateSave { Name = stateName };
        existing.States.Add(state);
        return state;
    }

    private static void Set(ElementSave element, string name, object? value, string? exposedAs = null) =>
        Set(element.DefaultState!, name, value, exposedAs);

    private readonly record struct Drawn(string SourceFile, bool SpriteVisible, bool IconVisible, bool RowVisible);

    /// <summary>What the runtime ends up with for Row1.Icon.ItemIcon, after checking that the resolver agrees.</summary>
    private Drawn Resolve(string because = "")
    {
        ObjectFinder.Self.GumProjectSave = Project;
        // Both a game and gumcli do this after loading.
        Project.Initialize(tolerateMissingDefaultStates: true);

        GraphicalUiElement row = _screen.ToGraphicalUiElement(systemManagers: null!, addToManagers: false)
            .GetGraphicalUiElementByName("Row1")!;
        GraphicalUiElement icon = row.GetGraphicalUiElementByName("Icon")!;
        GraphicalUiElement sprite = icon.GetGraphicalUiElementByName("ItemIcon")!;
        Drawn runtime = new Drawn(sprite.AssignedSourceFile ?? "", sprite.Visible, icon.Visible, row.Visible);

        InstanceSave[] path = { _screen.Instances[0], _row.Instances[0], _icon.Instances[0] };
        Drawn resolved = new Drawn(
            GetValue(path, "SourceFile") as string ?? "",
            GetValue(path, "Visible") is not false,
            GetValue(path.Take(2), "Visible") is not false,
            GetValue(path.Take(1), "Visible") is not false);

        resolved.ShouldBe(runtime, because);
        return runtime;
    }

    private object? GetValue(IEnumerable<InstanceSave> path, string variableName) =>
        NestedInstanceValueResolver.Create(_screen, path.ToArray())!.GetValue(variableName);

    [Theory]
    [InlineData("AState", "BState", false)]
    [InlineData("BState", "AState", true)]
    public void GetValue_TwoCategoriesSetTheSameVariable_LastAppliedWins(string showingSelector, string hidingSelector, bool expectedVisible)
    {
        StateSave showing = AddState(_row, showingSelector[..1], "Picked");
        Set(showing, "Icon.Visible", true);
        Set(showing, "Icon.ItemIcon.SourceFile", "shown.png");
        StateSave hiding = AddState(_row, hidingSelector[..1], "Picked");
        Set(hiding, "Icon.Visible", false);
        Set(hiding, "Icon.ItemIcon.SourceFile", "");
        Set(_screen, "Row1." + showingSelector, "Picked");
        Set(_screen, "Row1." + hidingSelector, "Picked");

        Drawn drawn = Resolve();

        drawn.IconVisible.ShouldBe(expectedVisible);
        drawn.SourceFile.ShouldBe(expectedVisible ? "shown.png" : "");
    }

    [Theory]
    // A state picked on a direct instance applies first, whatever the names.
    [InlineData("A", "row.png", "icon.png")]
    [InlineData("Z", "row.png", "icon.png")]
    public void GetValue_CategoriesPickedAtDifferentLevels_InnerPickAppliesAfterTheDirectOne(string rowCategory, string rowFile, string iconFile)
    {
        Set(AddState(_row, rowCategory, "Picked"), "Icon.ItemIcon.SourceFile", rowFile);
        Set(AddState(_icon, "Look", "Picked"), "ItemIcon.SourceFile", iconFile);
        Set(_screen, "Row1." + rowCategory + "State", "Picked");
        Set(_screen, "Row1.Icon.LookState", "Picked");

        Resolve().SourceFile.ShouldBe(iconFile);
    }

    [Theory]
    // Listed before and after the direct value.
    [InlineData("A")]
    [InlineData("Z")]
    public void GetValue_DirectValueBesideACategoryOfTheInstance_DirectValueWins(string category)
    {
        StateSave picked = AddState(_row, category, "Picked");
        Set(picked, "Icon.ItemIcon.SourceFile", "");
        Set(picked, "Icon.Visible", false);
        Set(_screen, "Row1." + category + "State", "Picked");
        Set(_screen, "Row1.Icon.ItemIcon.SourceFile", "direct.png");
        Set(_screen, "Row1.Icon.Visible", true);

        Drawn drawn = Resolve();

        drawn.SourceFile.ShouldBe("direct.png");
        drawn.IconVisible.ShouldBeTrue();
    }

    [Theory]
    // A state picked further in is ordered by name with the direct values, so it can apply after them.
    [InlineData("A", "direct.png")]
    [InlineData("Z", "picked.png")]
    public void GetValue_DirectValueBesideACategoryOfADeeperInstance_LastListedWins(string category, string expected)
    {
        Set(AddState(_icon, category, "Picked"), "ItemIcon.SourceFile", "picked.png");
        Set(_screen, "Row1.Icon." + category + "State", "Picked");
        Set(_screen, "Row1.Icon.ItemIcon.SourceFile", "direct.png");

        Resolve().SourceFile.ShouldBe(expected);
    }

    [Fact]
    public void GetValue_DerivedComponentRedefinesACategory_UsesTheDerivedOne()
    {
        Set(AddState(_row, "Look", "Picked"), "Icon.ItemIcon.SourceFile", "base.png");
        ComponentSave derived = AddElement(Project.Components, new ComponentSave { Name = "DerivedRow", BaseType = "RowType" },
            Instance("Icon", "IconType", definedByBase: true));
        Set(AddState(derived, "Look", "Picked"), "Icon.ItemIcon.SourceFile", "derived.png");
        _screen.Instances[0].BaseType = "DerivedRow";
        Set(_screen, "Row1.LookState", "Picked");

        Resolve().SourceFile.ShouldBe("derived.png");
    }

    [Fact]
    public void GetValue_RandomProjects_ShouldMatchTheRuntime()
    {
        HashSet<Drawn> seen = new HashSet<Drawn>();
        for (int seed = 0; seed < 400; seed++)
        {
            Randomize(new Random(seed));
            seen.Add(Resolve("seed " + seed));
        }

        // The projects must not all end up the same.
        seen.Count.ShouldBeGreaterThan(20);
    }

    private void Randomize(Random random)
    {
        Project.Components.RemoveAll(item => item != _icon && item != _row);
        ElementSave[] elements = { _icon, _row, _screen };
        foreach (ElementSave element in elements)
        {
            element.States[0].Variables.Clear();
            element.Categories.Clear();
        }

        ComponentSave? derived = null;
        if (random.Next(2) == 0)
        {
            derived = AddElement(Project.Components, new ComponentSave { Name = "DerivedRow", BaseType = "RowType" },
                Instance("Icon", "IconType", definedByBase: true));
        }
        _screen.Instances[0].BaseType = derived?.Name ?? "RowType";

        // State and category names repeat across elements, and B sorts before Icon while K and Z sort after it.
        foreach (string category in new[] { "B", "K", "Z" })
        {
            foreach (string stateName in new[] { "One", "Two" })
            {
                Fill(random, AddState(_icon, category, stateName), "", isRow: false, density: 3);
                Fill(random, AddState(_row, category, stateName), "", isRow: true, density: 4);
                if (derived != null && category != "K")
                {
                    Fill(random, AddState(derived, category, stateName), "", isRow: true, density: 4);
                }
            }
        }

        Fill(random, _icon.DefaultState!, "", isRow: false, density: 3);
        Fill(random, _row.DefaultState!, "", isRow: true, density: 5);
        if (derived != null)
        {
            Fill(random, derived.DefaultState!, "", isRow: true, density: 5);
        }
        Fill(random, _screen.DefaultState!, "Row1.", isRow: true, density: 5);

        Expose(random, _icon, "ItemIcon.SourceFile", "Art");
        Expose(random, _icon, "ItemIcon.Visible", "Shown");
        Expose(random, _row, "Icon.Art", "RowArt");
        Expose(random, _row, "Icon.KState", "IconLook");
        Expose(random, _row, "Icon.ItemIcon.Visible", "SpriteShown");
    }

    private static void Expose(Random random, ElementSave element, string name, string exposedAs)
    {
        if (random.Next(4) == 0)
        {
            return;
        }
        VariableSave? variable = element.DefaultState!.Variables.FirstOrDefault(item => item.Name == name);
        if (variable == null)
        {
            Set(element, name, value: null);
            variable = element.DefaultState.Variables.Last();
        }
        variable.ExposedAsName = exposedAs;
    }

    // Sets about one in density of the names a state can use for the Sprite, the icon and the row.
    private static void Fill(Random random, StateSave state, string prefix, bool isRow, int density)
    {
        string[] iconNames = { "Visible", "ItemIcon.Visible", "Shown", "ItemIcon.SourceFile", "Art", "BState", "KState", "ZState" };
        IEnumerable<string> names = isRow
            ? iconNames.Select(name => "Icon." + name)
                .Concat(new[] { "Visible", "RowArt", "IconLook", "SpriteShown", "BState", "KState", "ZState", "State" })
            : iconNames;
        foreach (string name in names)
        {
            if (random.Next(density) != 0)
            {
                continue;
            }
            object value = name.EndsWith("State") || name == "IconLook" ? new[] { "One", "Two", "Missing" }[random.Next(3)]
                : name.EndsWith("Visible") || name.EndsWith("Shown") ? random.Next(2) == 0
                : random.Next(3) == 0 ? "" : random.Next(100) + ".png";
            Set(state, prefix + name, value);
        }
    }
}
