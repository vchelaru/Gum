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
    [InlineData("OtherState", "StyleState", 44f, "Y = Style")]
    [InlineData("StyleState", "OtherState", 70f, "Y = Other")]
    public void Lookups_TwoSelectorsThatSetTheSameVariable_ReadTheOneAppliedLast(string first, string last, float height, string line)
    {
        ComponentSave card = AddHolder("Card", "One", AddIcon(otherCategoryFirst: true));
        Set(card.DefaultState!, "One." + first, "Big");
        Set(card.DefaultState!, "One." + last, "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(height);
        LinesOf(card.DefaultState!.GetVariableListRecursive("One.VariableReferences")).ShouldBe(new[] { line });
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

    #region Unchanged results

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
    public void GetValueRecursive_StateWithoutCategory_ReadsTheUncategorizedState()
    {
        ComponentSave icon = AddIcon(otherCategoryFirst: true);
        StateSave uncategorizedBig = new StateSave { Name = "Big", ParentContainer = icon };
        Set(uncategorizedBig, "Height", 33f);
        icon.States.Add(uncategorizedBig);
        ComponentSave card = AddHolder("Card", "One", icon);
        Set(card.DefaultState!, "One.State", "Big");

        card.DefaultState!.GetValueRecursive("One.Height").ShouldBe(33f);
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
