using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// Two categories of one component can hold a state of the same name. A lookup reads the one in the category the
/// selector names, which is the one the runtime applies, so each value here is also read from the built visual (#9540).
/// The component's own selectors can set its children too (#9557), and so can an exposed selector of a child (#9575).
/// </summary>
public class SameNamedStateLookupTests : BaseTestClass
{
    private const float DefaultHeight = 10;

    private readonly GumProjectSave _project;

    public SameNamedStateLookupTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetValueRecursive_SelectorInDefaultState_ReadsTheSelectedCategory(bool otherCategoryFirst)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetValueRecursive_SelectorInCategoryState_ReadsTheSelectedCategory(bool otherCategoryFirst)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst);
        ComponentSave card = AddHolder("Card", "One", icon);
        StateSave hovered = AddState(card, "Look", "Hovered");
        Set(hovered, "One.StyleState", "Big");

        hovered.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightInGame(card, "One", hovered).ShouldBe(44f);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void GetVariableListRecursive_ReadsTheSelectedCategory(bool otherCategoryFirst, bool selectorInDefaultState)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst);
        ComponentSave card = AddHolder("Card", "One", icon);
        StateSave state = selectorInDefaultState ? card.DefaultState! : AddState(card, "Look", "Hovered");
        Set(state, "One.StyleState", "Big");

        LinesOf(state.GetVariableListRecursive("One.VariableReferences")).ShouldBe(new[] { "Y = Style" });
        ((IEnumerable<string>)state.GetValueRecursive("One.VariableReferences")!).ShouldBe(new[] { "Y = Style" });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lookups_CategoriesDefinedInTheBase_ReadTheSelectedCategory(bool otherCategoryFirst)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst);
        ComponentSave derivedIcon = AddComponent("DerivedIcon", icon.Name);
        ComponentSave card = AddHolder("Card", "One", derivedIcon);
        Set(card.DefaultState!, "One.StyleState", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(44f);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBe(new[] { "Y = Style" });
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Fact]
    public void GetValueRecursive_DerivedTypeHasTheNameInAnotherCategory_ReadsTheBaseCategory()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        ComponentSave derivedIcon = AddComponent("DerivedIcon", icon.Name);
        Set(AddState(derivedIcon, "Extra", "Big"), "Height", 99f);
        ComponentSave card = AddHolder("Card", "One", derivedIcon);
        Set(card.DefaultState!, "One.StyleState", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Fact]
    public void GetValueRecursive_StateNameInAnotherCategoryOnly_ReadsTheDefault()
    {
        // The selected state no longer exists in Style, and Other still has one of that name.
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "OnlyInOther");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(DefaultHeight);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBeEmpty();
        HeightInGame(card, "One").ShouldBe(DefaultHeight);
    }

    [Fact]
    public void GetValueRecursive_ExposedSelector_IgnoresAStateOfTheSameNameInTheExposingComponent()
    {
        ComponentSave mid = AddMid();
        // Mid's own Big is not what InnerStyle selects.
        StateSave midBig = AddState(mid, "Size", "Big");
        Set(midBig, "Height", 64f);
        AddLine(midBig, "Y = Mid");
        ComponentSave card = AddHolder("Card", "One", mid);
        Set(card.DefaultState!, "One.InnerStyle", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(30f);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBeEmpty();
        HeightInGame(card, "One").ShouldBe(30f);
    }

    [Fact]
    public void GetItemNamesOwnedByReachableCategorizedStates_ReadsTheSelectedCategory()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        Set(icon.Categories.Single(item => item.Name == "Other").States.Single(item => item.Name == "Big"), "Width", 7f);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "Big");

        HashSet<string> owned = card.DefaultState!.GetItemNamesOwnedByReachableCategorizedStates(card.Instances.Single());

        owned.ShouldContain("One.Height");
        owned.ShouldNotContain("One.Width");
    }

    [Theory]
    [InlineData("OtherState", "StyleState", 44f)]
    [InlineData("StyleState", "OtherState", 70f)]
    public void GetValueRecursive_TwoSelectorsThatSetTheSameVariable_ReadsTheOneAppliedLast(string first, string last, float height)
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One." + first, "Big");
        Set(card.DefaultState!, "One." + last, "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(height);
        HeightInGame(card, "One").ShouldBe(height);
    }

    [Theory]
    [InlineData("OtherState", "StyleState", 44f)]
    [InlineData("StyleState", "OtherState", 70f)]
    public void GetValueRecursive_TwoOwnSelectorsThatSetTheSameVariable_ReadsTheOneAppliedLast(string first, string last, float height)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        icon.DefaultState!.Variables.RemoveAll(variable => variable.Name == "Height");
        Set(icon.DefaultState!, first, "Big");
        Set(icon.DefaultState!, last, "Big");
        ComponentSave card = AddHolder("Card", "One", icon);

        icon.DefaultState!.GetValueRecursive("Height").ShouldBe(height);
        HeightInGame(card, "One").ShouldBe(height);
    }

    [Fact]
    public void RecursiveVariableFinder_ForAState_KeepsThatStateOnItsStack()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(AddState(card, "Size", "Active"), "One.StyleState", "OnlyInStyle");
        StateSave lookActive = AddState(card, "Look", "Active");

        new RecursiveVariableFinder(lookActive).ElementStack.Single().StateSave.ShouldBeSameAs(lookActive);
    }

    [Fact]
    public void GetValueByBottomName_SelectorExposedTwice_DoesNotReadTheInnermostStateAsTheMiddleComponents()
    {
        ComponentSave mid = AddMid(exposedName: "InnerStyleState");
        ComponentSave outer = AddHolder("Outer", "Middle", mid);
        Expose(outer.DefaultState!, "Middle.InnerStyleState", "MidStyle");
        ComponentSave card = AddHolder("Card", "One", outer);
        Set(card.DefaultState!, "One.MidStyle", "Big");
        RecursiveVariableFinder finder = new RecursiveVariableFinder(new List<ElementWithState>
        {
            new ElementWithState(card) { InstanceName = "One" },
            new ElementWithState(outer) { InstanceName = "Middle" },
            new ElementWithState(mid),
        });

        finder.GetValueByBottomName("Height").ShouldBe(30f);
        HeightInGame(card, "One.Middle").ShouldBe(30f);
    }

    [Fact]
    public void Lookups_SelectorInTheBaseComponent_ReadTheSelectedState()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One.StyleState", "Big");
        ComponentSave derived = AddDerivedHolder("DerivedCard", card);

        derived.DefaultState!.GetValueRecursive("One.Height").ShouldBe(44f);
        LinesOf(derived.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBe(new[] { "Y = Style" });
        HeightFromInstance(derived).ShouldBe(44f);
        HeightInGame(derived, "One").ShouldBe(44f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lookups_CategoryStateWithTheSelectorInDefault_ReadTheSelectedState(bool selectorInBase)
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One.StyleState", "Big");
        ComponentSave shown = selectorInBase ? AddDerivedHolder("DerivedCard", card) : card;
        StateSave hovered = AddState(shown, "Look", "Hovered");

        hovered.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightFromInstance(shown, hovered).ShouldBe(44f);
        HeightInGame(shown, "One", hovered).ShouldBe(44f);
    }

    [Fact]
    public void Lookups_CategoryState_DoNotReadTheListOfAStateSelectedInDefault()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One.StyleState", "Big");
        StateSave hovered = AddState(card, "Look", "Hovered");

        hovered.GetVariableListRecursive("One.VariableReferences").ShouldBeNull();
        (hovered.GetValueRecursive("One.VariableReferences") as IEnumerable<string> ?? new string[0]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CategoryStatesValue_OverridesALineOfTheStateSelectedInDefault(bool lineReadsAnotherComponent)
    {
        ComponentSave styles = AddComponent("Styles", "Container");
        Set(styles.DefaultState!, "Height", 44f);
        ComponentSave icon = AddComponent("Icon", "Container");
        StateSave unique = AddState(icon, "Style", "Unique");
        Set(unique, "Height", 44f);
        Set(unique, "Width", 44f);
        AddLine(unique, lineReadsAnotherComponent ? "Width = Components/Styles.Height" : "Width = Height");
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "Unique");
        StateSave hovered = AddState(card, "Look", "Hovered");
        Set(hovered, "One.Width", 50f);
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        GraphicalUiElement one = visual.GetGraphicalUiElementByName("One")!;
        one.Width.ShouldBe(44f);

        visual.ApplyState(hovered);

        one.Width.ShouldBe(50f);
        hovered.GetValueRecursive("One.Width").ShouldBe(50f);
    }

    [Fact]
    public void GetValueRecursive_CategoryStatesSelector_BeatsTheValueInDefault()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One.Height", 5f);
        StateSave hovered = AddState(card, "Look", "Hovered");
        Set(hovered, "One.StyleState", "Big");

        hovered.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightInGame(card, "One", hovered).ShouldBe(44f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetValueRecursive_OwnSelectorInDefault_IsReadByACategoryStateAndADerivedComponent(bool isDerived)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        icon.DefaultState!.Variables.RemoveAll(variable => variable.Name == "Height");
        Set(icon.DefaultState!, "StyleState", "Big");
        ComponentSave shown = isDerived ? AddComponent("DerivedIcon", "Icon") : icon;
        StateSave state = isDerived ? shown.DefaultState! : AddState(icon, "Look", "Hovered");
        ComponentSave card = AddHolder("Card", "One", shown);
        if (!isDerived)
        {
            Set(card.DefaultState!, "One.LookState", "Hovered");
        }

        state.GetValueRecursive("Height").ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetVariableFromThisOrBase_ReadsTheSelectedCategory(bool otherCategoryFirst)
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst));
        Set(card.DefaultState!, "One.StyleState", "Big");

        HeightFromInstance(card).ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Fact]
    public void GetVariableFromThisOrBase_CategoryDefinedInTheBase_ReadsTheSelectedState()
    {
        AddIcon(otherCategoryFirst: true);
        ComponentSave card = AddHolder("Card", "One", AddComponent("DerivedIcon", "Icon"));
        Set(card.DefaultState!, "One.StyleState", "Big");

        HeightFromInstance(card).ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    #region Own selector that sets a child

    // Selectors apply in list order, whichever object they are on, and before the state's plain values.
    [Theory]
    [InlineData(new[] { "LookState" }, 91f)]
    [InlineData(new[] { "LookState", "One.StyleState" }, 44f)]
    [InlineData(new[] { "One.StyleState", "LookState" }, 91f)]
    [InlineData(new[] { "LookState", "MoodState" }, 92f)]
    [InlineData(new[] { "MoodState", "LookState" }, 91f)]
    [InlineData(new[] { "LookState", "One.Height" }, 5f)]
    [InlineData(new[] { "One.Height", "LookState" }, 5f)]
    public void GetValueRecursive_OwnSelector_ReadsTheValueAppliedLast(string[] setInDefault, float height)
    {
        ComponentSave card = AddCardWithOwnStates();
        ComponentSave derived = AddDerivedHolder("DerivedCard", card);
        StateSave hovered = AddState(card, "Hover", "Hovered");
        SetAll(card.DefaultState!, setInDefault);

        AssertHeight(card, card.DefaultState!, height);
        AssertHeight(card, hovered, height);
        AssertHeight(derived, derived.DefaultState!, height);
    }

    [Theory]
    [InlineData(new[] { "LookState" }, 91f)]
    [InlineData(new[] { "LookState", "One.StyleState" }, 44f)]
    [InlineData(new[] { "One.Height", "LookState" }, 5f)]
    public void GetValueRecursive_OwnSelectorInACategoryState_ReadsTheValueAppliedLast(string[] setInHovered, float height)
    {
        ComponentSave card = AddCardWithOwnStates();
        SetAll(card.DefaultState!, "MoodState");
        StateSave hovered = AddState(card, "Hover", "Hovered");
        SetAll(hovered, setInHovered);

        AssertHeight(card, hovered, height);
    }

    [Fact]
    public void GetValueRecursive_OwnSelectorSetsAnExposedVariable_ReadsItByEitherName()
    {
        ComponentSave card = AddCardWithOwnStates();
        Expose(card.DefaultState!, "One.Height", "OneHeight");
        ComponentSave screen = AddHolder("Panel", "Inner", card);
        Set(screen.DefaultState!, "Inner.LookState", "On");

        screen.DefaultState!.GetValueRecursive("Inner.OneHeight").ShouldBe(91f);
        HeightInGame(screen, "Inner.One").ShouldBe(91f);

        Set(card.DefaultState!, "LookState", "On");
        card.DefaultState!.GetValueRecursive("OneHeight").ShouldBe(91f);
        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(91f);
        HeightInGame(card, "One").ShouldBe(91f);
    }

    [Fact]
    public void GetValueRecursive_StatesThatSelectEachOther_ReadTheOneTheVisualShows()
    {
        ComponentSave card = AddCardWithOwnStates();
        StateSave on = card.Categories.Single(item => item.Name == "Look").States.Single();
        on.Variables.Clear();
        Set(on, "MoodState", "On");
        Set(card.Categories.Single(item => item.Name == "Mood").States.Single(), "LookState", "On");
        SetAll(card.DefaultState!, "LookState");

        AssertHeight(card, card.DefaultState!, 92f);
    }

    [Fact]
    public void GetValueRecursive_CategoryStateClearsWhatTheStateDefaultSelectsSets_IsNull()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(AddState(card, "Look", "Limited"), "One.MaxHeight", 252f);
        StateSave free = AddState(card, "Look", "Free");
        Clear(free, "One.MaxHeight");
        Set(card.DefaultState!, "LookState", "Limited");
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        GraphicalUiElement one = visual.GetGraphicalUiElementByName("One")!;

        card.DefaultState!.GetValueRecursive("One.MaxHeight").ShouldBe(252f);
        one.MaxHeight.ShouldBe(252f);

        visual.ApplyState(free);
        free.GetValueRecursive("One.MaxHeight").ShouldBeNull();
        one.MaxHeight.ShouldBeNull();
    }

    [Fact]
    public void GetValueRecursive_IgnoringTheOwnValueOfTheStateDefaultSelects_DoesNotReadItBack()
    {
        ComponentSave card = AddCardWithOwnStates();
        SetAll(card.DefaultState!, "LookState");
        StateSave on = card.Categories.Single(item => item.Name == "Look").States.Single();

        on.GetValueRecursive("One.Height", ignoreOwnValue: true).ShouldBe(DefaultHeight);
    }

    [Fact]
    public void Lookups_OwnSelectorSetsAList_ReadPointsButNotReferenceLines()
    {
        ComponentSave card = AddCardWithOwnStates();
        List<System.Numerics.Vector2> points = new List<System.Numerics.Vector2> { new System.Numerics.Vector2(1, 2) };
        StateSave on = card.Categories.Single(item => item.Name == "Look").States.Single();
        on.VariableLists.Add(new VariableListSave<System.Numerics.Vector2> { Name = "One.Points", Type = "Vector2", Value = points });
        on.VariableLists.Add(new VariableListSave<string> { Name = "One.VariableReferences", Type = "string", Value = new List<string> { "Width = Height" } });
        SetAll(card.DefaultState!, "LookState");

        card.DefaultState!.GetValueRecursive("One.Points").ShouldBe(points);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBeEmpty();
    }

    [Fact]
    public void GetValueRecursive_RandomSelectorsAndValues_MatchTheVisual()
    {
        System.Random random = new System.Random(9557);
        string[] names = { "LookState", "MoodState", "One.StyleState", "One.OtherState", "One.Height" };
        for (int i = 0; i < 400; i++)
        {
            _project.Components.Clear();
            ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: random.Next(2) == 0));
            StateSave hovered = AddState(card, "Hover", "Hovered");
            StateSave lookOn = AddState(card, "Look", "On");
            StateSave moodOn = AddState(card, "Mood", "On");
            ComponentSave derived = AddDerivedHolder("DerivedCard", card);
            StateSave derivedHovered = AddState(derived, "DerivedHover", "Hovered");
            foreach (StateSave state in new[] { card.DefaultState!, hovered, lookOn, moodOn, derived.DefaultState!, derivedHovered })
            {
                foreach (string name in names.OrderBy(_ => random.Next()).Take(random.Next(4)).ToArray())
                {
                    object value = name == "One.Height" ? 100f + random.Next(1000) : name.StartsWith("One.") ? "Big" : "On";
                    Set(state, name, value);
                }
            }

            AssertHeight(card, card.DefaultState!, null);
            AssertHeight(card, hovered, null);
            AssertHeight(derived, derived.DefaultState!, null);
            AssertHeight(derived, derivedHovered, null);
        }
    }

    // Card holds an Icon named One; its states Look.On and Mood.On set One.Height to 91 and 92.
    private ComponentSave AddCardWithOwnStates()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(AddState(card, "Look", "On"), "One.Height", 91f);
        Set(AddState(card, "Mood", "On"), "One.Height", 92f);
        return card;
    }

    private static void SetAll(StateSave state, params string[] names)
    {
        foreach (string name in names)
        {
            Set(state, name, name == "One.Height" ? 5f : name == "One.StyleState" ? "Big" : "On");
        }
    }

    // Null checks only that the lookups agree with the visual.
    private static void AssertHeight(ComponentSave shown, StateSave state, float? expected)
    {
        float inGame = HeightInGame(shown, "One", state == shown.DefaultState ? null : state);
        string setup = string.Join("; ", shown.AllStates.Select(item => item.Name + ": " + string.Join(", ", item.Variables.Select(variable => variable.Name))));
        inGame.ShouldBe(expected ?? inGame, setup);
        state.GetValueRecursive("One.Height").ShouldBe(inGame, setup);
        HeightFromInstance(shown, state).ShouldBe(inGame, setup);
    }

    #endregion

    #region Exposed selector

    [Theory]
    [InlineData("Default")]
    [InlineData("CategoryState")]
    [InlineData("BaseComponent")]
    [InlineData("CategoryStateWithSelectorInDefault")]
    public void Lookups_ExposedSelector_ReadTheStateOfTheInnerInstance(string selectorIn)
    {
        ComponentSave mid = AddMid();
        Expose(mid.DefaultState!, "Inner.Height", "InnerHeight");
        ComponentSave card = AddHolder("Card", "One", mid);
        ComponentSave shown = selectorIn == "BaseComponent" ? AddDerivedHolder("DerivedCard", card) : card;
        StateSave state = selectorIn.StartsWith("CategoryState") ? AddState(card, "Look", "Hovered") : shown.DefaultState!;
        Set(selectorIn == "CategoryState" ? state : card.DefaultState!, "One.InnerStyle", "Big");

        state.GetValueRecursive("One.InnerHeight").ShouldBe(44f);
        (shown.GetInstance("One")!.GetVariableFromThisOrBase(new ElementWithState(shown) { StateSave = state }, "InnerHeight")?.Value).ShouldBe(44f);
        HeightInGame(shown, "One.Inner", state == shown.DefaultState ? null : state).ShouldBe(44f);
    }

    [Theory]
    [InlineData("InnerOther", "InnerStyle", 44f)]
    [InlineData("InnerStyle", "InnerOther", 70f)]
    public void GetValueRecursive_TwoExposedSelectorsThatSetTheSameVariable_ReadsTheOneAppliedLast(string first, string last, float height)
    {
        ComponentSave mid = AddMid();
        Expose(mid.DefaultState!, "Inner.OtherState", "InnerOther");
        Expose(mid.DefaultState!, "Inner.Height", "InnerHeight");
        ComponentSave card = AddHolder("Card", "One", mid);
        Set(card.DefaultState!, "One." + first, "Big");
        Set(card.DefaultState!, "One." + last, "Big");

        card.DefaultState!.GetValueRecursive("One.InnerHeight").ShouldBe(height);
        HeightInGame(card, "One.Inner").ShouldBe(height);
    }

    [Fact]
    public void GetValueRecursive_CategoryStateClearsAnExposedVariableWithoutRepeatingTheName_IsNull()
    {
        ComponentSave mid = AddMid();
        mid.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Inner.MaxHeight", Type = "float?", Value = 252f, SetsValue = true, ExposedAsName = "InnerMax"
        });
        StateSave free = AddState(mid, "Size", "Free");
        Clear(free, "Inner.MaxHeight");
        GraphicalUiElement visual = mid.ToGraphicalUiElement();
        visual.ApplyState(free);

        free.GetValueRecursive("InnerMax").ShouldBeNull();
        visual.GetGraphicalUiElementByName("Inner")!.MaxHeight.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetVariableFromThisOrBase_VariableClearedInTheBaseComponent_IsNull(bool onlyIfSetsValue)
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        Set(icon.DefaultState!, "MaxHeight", 252f);
        ComponentSave card = AddHolder("Card", "One", icon);
        Clear(card.DefaultState!, "One.MaxHeight");
        ComponentSave derived = AddDerivedHolder("DerivedCard", card);
        InstanceSave one = derived.GetInstance("One")!;
        List<ElementWithState> stack = new List<ElementWithState> { new ElementWithState(derived) { StateSave = derived.DefaultState! } };

        VariableSave? found = one.GetVariableFromThisOrBase(
            stack, new RecursiveVariableFinder(one, stack), "MaxHeight", forceDefault: false, onlyIfSetsValue);

        found.ShouldNotBeNull().Value.ShouldBeNull();
        derived.ToGraphicalUiElement().GetGraphicalUiElementByName("One")!.MaxHeight.ShouldBeNull();
    }

    // Icon in Mid in Outer in Card: each exposes the selectors and the height of the one inside it.
    [Fact]
    public void GetValueRecursive_RandomExposedSelectorsAndValues_MatchTheVisual()
    {
        System.Random random = new System.Random(9575);
        for (int i = 0; i < 150; i++)
        {
            _project.Components.Clear();
            ComponentSave mid = AddHolder("Mid", "Inner", AddIcon(otherCategoryFirst: random.Next(2) == 0));
            FillStates(random, mid, "SizeState", new[] { "Inner.StyleState", "Inner.OtherState", "Inner.Height" }, new[] { "MidStyle", "MidOther", "MidHeight" });
            ComponentSave outer = AddHolder("Outer", "Middle", mid);
            FillStates(random, outer, "LookState", new[] { "Middle.MidStyle", "Middle.MidOther", "Middle.MidHeight", "Middle.SizeState" },
                new[] { "OuterStyle", "OuterOther", "OuterHeight", null });
            ComponentSave card = AddHolder("Card", "One", outer);
            string[] onOne = { "One.OuterStyle", "One.OuterOther", "One.OuterHeight", "One.LookState" };
            FillStates(random, card, "HoverState", onOne, new string?[onOne.Length]);
            ComponentSave derived = AddDerivedHolder("DerivedCard", card);
            FillStates(random, derived, "ExtraState", onOne, new string?[onOne.Length]);

            foreach ((ComponentSave shown, string name, string path) in new[]
            {
                (mid, "MidHeight", "Inner"), (outer, "OuterHeight", "Middle.Inner"),
                (card, "One.OuterHeight", "One.Middle.Inner"), (derived, "One.OuterHeight", "One.Middle.Inner"),
            })
            {
                foreach (StateSave state in shown.AllStates.ToArray())
                {
                    string setup = string.Join("; ", _project.Components.SelectMany(component => component.AllStates.Select(item =>
                        component.Name + "." + item.Name + ": " + string.Join(", ", item.Variables.Select(variable => variable.Name + "=" + variable.Value)))));
                    state.GetValueRecursive(name).ShouldBe(HeightInGame(shown, path, state == shown.DefaultState ? null : state), setup);
                }
            }
        }
    }

    // Gives the component a category of one state, and sets a random part of the names in it and in Default, in random order.
    private static void FillStates(System.Random random, ComponentSave component, string ownSelector, string[] names, string?[] exposedNames)
    {
        StateSave big = AddState(component, ownSelector.Substring(0, ownSelector.Length - "State".Length), "Big");
        foreach (StateSave state in new[] { component.DefaultState!, big })
        {
            foreach (string name in names.Append(ownSelector).OrderBy(_ => random.Next()).ToArray())
            {
                int index = System.Array.IndexOf(names, name);
                string? exposedName = state == big || index < 0 ? null : exposedNames[index];
                if (random.Next(5) < 2)
                {
                    // An empty name selects nothing.
                    object value = name.EndsWith("Height") ? 100f + random.Next(1000) : random.Next(4) == 0 ? "" : "Big";
                    Set(state, name, value);
                    state.Variables.Last().ExposedAsName = exposedName;
                }
                else if (exposedName != null)
                {
                    Expose(state, name, exposedName);
                }
            }
        }
    }

    private static void Clear(StateSave state, string name) =>
        state.Variables.Add(new VariableSave { Name = name, Type = "float?", Value = null, SetsValue = true });

    #endregion

    #region Unchanged results

    [Fact]
    public void Lookups_DerivedComponentsOwnValue_BeatsTheBaseComponentsSelector()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One.StyleState", "Big");
        ComponentSave derived = AddDerivedHolder("DerivedCard", card);
        Set(derived.DefaultState!, "One.Height", 7f);

        derived.DefaultState!.GetValueRecursive("One.Height").ShouldBe(7f);
        HeightFromInstance(derived).ShouldBe(7f);
        HeightInGame(derived, "One").ShouldBe(7f);
    }

    [Fact]
    public void GetValueRecursive_StateNameInOneCategory_ReadsIt()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "OnlyInStyle");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(55f);
        HeightInGame(card, "One").ShouldBe(55f);
    }

    [Fact]
    public void GetValueRecursive_StateNameThatNoCategoryHas_ReadsTheDefault()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.StyleState", "Deleted");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(DefaultHeight);
        HeightInGame(card, "One").ShouldBe(DefaultHeight);
    }

    [Fact]
    public void GetValueRecursive_StateWithoutCategoryAfterASelector_ReadsTheSelector()
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: false));
        Set(card.DefaultState!, "One.StyleState", "Big");
        Set(card.DefaultState!, "One.State", "Default");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(44f);
        HeightInGame(card, "One").ShouldBe(44f);
    }

    [Fact]
    public void Lookups_StateWithoutCategory_SelectsNothing()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        StateSave uncategorizedBig = new StateSave { Name = "Big", ParentContainer = icon };
        Set(uncategorizedBig, "Height", 33f);
        AddLine(uncategorizedBig, "Y = Uncategorized");
        icon.States.Add(uncategorizedBig);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.State", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(DefaultHeight);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBeEmpty();
        HeightFromInstance(card).ShouldBe(DefaultHeight);
        HeightInGame(card, "One").ShouldBe(DefaultHeight);
    }

    [Theory]
    [InlineData("Mid", "InnerStyle")]
    [InlineData("Outer", "MidInnerStyle")]
    public void GetValueRecursive_ExposedSelector_KeepsTheExposingComponentsOwnHeight(string typeName, string selector)
    {
        ComponentSave mid = AddMid();
        ComponentSave outer = AddHolder("Outer", "Middle", mid);
        Set(outer.DefaultState!, "Height", 31f);
        Expose(outer.DefaultState!, "Middle.InnerStyle", "MidInnerStyle");
        ComponentSave type = _project.Components.Single(item => item.Name == typeName);
        float height = typeName == "Mid" ? 30f : 31f;
        ComponentSave card = AddHolder("Card", "One", type);
        Set(card.DefaultState!, "One." + selector, "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(height);
        HeightInGame(card, "One").ShouldBe(height);
        HeightInGame(card, typeName == "Mid" ? "One.Inner" : "One.Middle.Inner").ShouldBe(44f);
    }

    [Fact]
    public void GetValueRecursive_OwnSelector_ReadsTheSelectedCategory()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        icon.DefaultState!.Variables.RemoveAll(item => item.Name == "Height");
        Set(icon.DefaultState!, "StyleState", "Big");

        icon.DefaultState!.GetValueRecursive("Height").ShouldBe(44f);
        icon.ToGraphicalUiElement().Height.ShouldBe(44f);
    }

    #endregion

    // Icon: Height 10; category Other has Big (70) and OnlyInOther (71), category Style has Big (44) and OnlyInStyle (55).
    private ComponentSave AddIcon(bool otherCategoryFirst)
    {
        ComponentSave icon = AddComponent("Icon", "Container");
        Set(icon.DefaultState!, "Height", DefaultHeight);
        foreach (string category in otherCategoryFirst ? new[] { "Other", "Style" } : new[] { "Style", "Other" })
        {
            StateSave big = AddState(icon, category, "Big");
            Set(big, "Height", category == "Style" ? 44f : 70f);
            AddLine(big, "Y = " + category);
            StateSave only = AddState(icon, category, "OnlyIn" + category);
            Set(only, "Height", category == "Style" ? 55f : 71f);
            AddLine(only, "Y = Only" + category);
        }
        return icon;
    }

    // Mid: Height 30, exposes the StyleState of its Icon.
    private ComponentSave AddMid(string exposedName = "InnerStyle")
    {
        ComponentSave mid = AddHolder("Mid", "Inner", AddIcon(otherCategoryFirst: true));
        Set(mid.DefaultState!, "Height", 30f);
        Expose(mid.DefaultState!, "Inner.StyleState", exposedName);
        return mid;
    }

    private ComponentSave AddHolder(string name, string instanceName, ComponentSave type)
    {
        ComponentSave holder = AddComponent(name, "Container");
        holder.Instances.Add(new InstanceSave { Name = instanceName, BaseType = type.Name, ParentContainer = holder });
        return holder;
    }

    private ComponentSave AddComponent(string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        _project.Components.Add(component);
        return component;
    }

    private static StateSave AddState(ComponentSave component, string categoryName, string stateName)
    {
        StateSaveCategory? category = component.Categories.FirstOrDefault(item => item.Name == categoryName);
        if (category == null)
        {
            category = new StateSaveCategory { Name = categoryName };
            component.Categories.Add(category);
        }
        StateSave state = new StateSave { Name = stateName, ParentContainer = component };
        category.States.Add(state);
        return state;
    }

    private static void Set(StateSave state, string name, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = value is float ? "float" : "string", Value = value, SetsValue = true });

    private static void Expose(StateSave state, string name, string exposedName) =>
        state.Variables.Add(new VariableSave { Name = name, Type = "string", ExposedAsName = exposedName, SetsValue = false });

    private static void AddLine(StateSave state, string line)
    {
        VariableListSave<string> list = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        list.Value.Add(line);
        state.VariableLists.Add(list);
    }

    private static string[]? LinesOf(VariableListSave? list) => list?.ValueAsIList.Cast<string>().ToArray();

    private ComponentSave AddDerivedHolder(string name, ComponentSave baseHolder)
    {
        ComponentSave derived = AddComponent(name, baseHolder.Name);
        foreach (InstanceSave instance in baseHolder.Instances)
        {
            derived.Instances.Add(new InstanceSave
            {
                Name = instance.Name, BaseType = instance.BaseType, DefinedByBase = true, ParentContainer = derived
            });
        }
        return derived;
    }

    private static object? HeightFromInstance(ComponentSave holder, StateSave? state = null) =>
        holder.GetInstance("One")!.GetVariableFromThisOrBase(new ElementWithState(holder) { StateSave = state ?? holder.DefaultState! }, "Height")?.Value;

    private static float HeightInGame(ComponentSave component, string path, StateSave? state = null)
    {
        GraphicalUiElement visual = component.ToGraphicalUiElement();
        if (state != null)
        {
            visual.ApplyState(state);
        }
        foreach (string name in path.Split('.'))
        {
            visual = visual.GetGraphicalUiElementByName(name)!;
        }
        return visual.Height;
    }
}
