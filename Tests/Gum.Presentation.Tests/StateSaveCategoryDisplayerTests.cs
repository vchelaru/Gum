using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Moq;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Presentation.Tests;

public class StateSaveCategoryDisplayerTests : BaseTestClass
{
    private readonly Mock<IVariableInCategoryPropagationLogic> _propagationLogic = new();
    private readonly ComponentSave _owner;

    public StateSaveCategoryDisplayerTests()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        _owner = new ComponentSave { Name = "Owner", BaseType = "Container" };
        _owner.States.Add(new StateSave { Name = "Default", ParentContainer = _owner });
        _owner.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Text", ParentContainer = _owner });
        _owner.Instances.Add(new InstanceSave { Name = "Other", BaseType = "Text", ParentContainer = _owner });
        _owner.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Rectangle", ParentContainer = _owner });
        project.Components.Add(_owner);
        ObjectFinder.Self.GumProjectSave = project;
    }

    private StateSaveCategoryDisplayer CreateSut() => new(_propagationLogic.Object, new CompositeMemberRegistry(), ObjectFinder.Self);

    private static StateSaveCategory CategoryWithState(params (string Name, object Value, string Type)[] variables)
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave state = new StateSave { Name = "First" };
        foreach ((string name, object value, string type) in variables)
        {
            state.SetValue(name, value, type);
        }
        category.States.Add(state);
        return category;
    }

    private List<string> ShownNames(StateSaveCategory category, InstanceSave? instance = null) =>
        CreateSut().BuildCommonMembersCategory(_owner, instance, category)!.Members.Select(m => m.Name).ToList();

    [Fact]
    public void BuildCommonMembersCategory_ShouldReturnNull_WhenCategoryHasNoStates()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };

        sut.BuildCommonMembersCategory(_owner, instance: null, category).ShouldBeNull();
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldIncludeVariableAndVariableListNames_WhenFirstStateHasThem()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave firstState = new StateSave();
        firstState.SetValue("Red", 255);
        firstState.VariableLists.Add(new VariableListSave<string> { Name = "Tags" });
        category.States.Add(firstState);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);

        result.ShouldNotBeNull();
        result!.Name.ShouldBe("Coloring Variables");
        result.Members.Select(m => m.Name).ShouldBe(new[] { "Red", "Tags" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldInterleaveVariableListsAlphabetically_WithVariables()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        StateSave state = new StateSave();
        state.SetValue("Background.FillBlue", 10);
        state.SetValue("TextInstance.Blue", 20);
        state.VariableLists.Add(new VariableListSave<string> { Name = "Background.VariableReferences" });
        category.States.Add(state);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Select(m => m.Name).ShouldBe(new[]
        {
            "Background.FillBlue",
            "Background.VariableReferences",
            "TextInstance.Blue"
        });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldSortAcrossStates_WhenLaterStateSetsEarlierName()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        StateSave first = new StateSave();
        first.SetValue("TextInstance.Blue", 1);
        StateSave second = new StateSave();
        second.SetValue("Background.FillBlue", 2);
        second.VariableLists.Add(new VariableListSave<string> { Name = "Background.VariableReferences" });
        category.States.Add(first);
        category.States.Add(second);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Select(m => m.Name).ShouldBe(new[]
        {
            "Background.FillBlue",
            "Background.VariableReferences",
            "TextInstance.Blue"
        });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldIncludeVariablesSetByAnyState_EachOnce()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave first = new StateSave();
        first.SetValue("Width", 1f);
        StateSave second = new StateSave();
        second.SetValue("Width", 2f);
        second.SetValue("Height", 3f);
        second.VariableLists.Add(new VariableListSave<string> { Name = "Tags" });
        StateSave third = new StateSave();
        third.SetValue("X", 4f);
        third.VariableLists.Add(new VariableListSave<string> { Name = "Tags" });
        category.States.Add(first);
        category.States.Add(second);
        category.States.Add(third);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Select(m => m.Name).ShouldBe(new[] { "Height", "Tags", "Width", "X" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldExcludeVariable_WhenExcludeFromInstancesIsSetAndInstanceProvided()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave firstState = new StateSave();
        firstState.SetValue("Red", 255);
        firstState.GetVariableSave("Red")!.ExcludeFromInstances = true;
        category.States.Add(firstState);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: new InstanceSave(), category);

        result.ShouldBeNull();
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldMarkRowsAsRemoveButtons_WhenBuilt()
    {
        StateSaveCategory category = CategoryWithState(("Red", 1, "int"), ("Green", 2, "int"), ("Blue", 3, "int"), ("Width", 4f, "float"));

        SyntheticCategoryDescriptor? result = CreateSut().BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Count.ShouldBe(2);
        result.Members.Select(m => m.PreferredDisplayerKindOverride)
            .ShouldAllBe(kind => kind == VariableDisplayerKind.RemoveButton);
    }

    [Fact]
    public void BuildCommonMembersCategory_RowSet_ShouldAskToRemoveVariableFromAllStatesInCategory()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave firstState = new StateSave();
        firstState.SetValue("Red", 255);
        category.States.Add(firstState);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);
        result!.Members.Single().Set!.Invoke(null);

        _propagationLogic.Verify(x => x.AskRemoveVariableFromAllStatesInCategory("Red", category), Times.Once);
    }

    [Fact]
    public void BuildCommonMembersCategory_RowGet_ShouldReturnVariableName()
    {
        StateSaveCategoryDisplayer sut = CreateSut();
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave firstState = new StateSave();
        firstState.SetValue("Red", 255);
        category.States.Add(firstState);

        SyntheticCategoryDescriptor? result = sut.BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Single().Get().ShouldBe("Red");
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldShowOneColorRow_WhenRedGreenAndBlueAreAllSet()
    {
        StateSaveCategory category = CategoryWithState(("Red", 1, "int"), ("Green", 2, "int"), ("Blue", 3, "int"), ("Width", 4f, "float"));

        SyntheticCategoryDescriptor? result = CreateSut().BuildCommonMembersCategory(_owner, instance: null, category);

        result!.Members.Select(m => m.Name).ShouldBe(new[] { "Color", "Width" });
        result.Members[0].Get().ShouldBe("Color");
    }

    [Theory]
    [InlineData("Red")]
    [InlineData("Green")]
    [InlineData("Blue")]
    [InlineData("Red", "Green")]
    [InlineData("Red", "Blue")]
    [InlineData("Green", "Blue")]
    public void BuildCommonMembersCategory_ShouldShowEachChannel_WhenAChannelIsMissing(params string[] channels)
    {
        StateSaveCategory category = CategoryWithState(channels.Select(channel => ("Inner." + channel, (object)5, "int")).ToArray());

        ShownNames(category).ShouldBe(channels.Select(channel => "Inner." + channel), ignoreOrder: true);
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldNameTheColorRowAfterTheInstance_WhenChannelsAreInstanceQualified()
    {
        StateSaveCategory category = CategoryWithState(("Inner.Red", 1, "int"), ("Inner.Green", 2, "int"), ("Inner.Blue", 3, "int"));

        ShownNames(category).ShouldBe(new[] { "Inner.Color" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldShowPrefixedColorRows_ForStrokeAndFill()
    {
        StateSaveCategory category = CategoryWithState(
            ("Box.StrokeRed", 1, "int"), ("Box.StrokeGreen", 2, "int"), ("Box.StrokeBlue", 3, "int"),
            ("Box.FillRed", 4, "int"), ("Box.FillGreen", 5, "int"), ("Box.FillBlue", 6, "int"));

        ShownNames(category).ShouldBe(new[] { "Box.FillColor", "Box.StrokeColor" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldShowTwoColorRows_WhenOneInstanceSetsTwoColors()
    {
        StateSaveCategory category = CategoryWithState(
            ("Inner.Red", 1, "int"), ("Inner.Green", 2, "int"), ("Inner.Blue", 3, "int"),
            ("Inner.DropshadowRed", 4, "int"), ("Inner.DropshadowGreen", 5, "int"), ("Inner.DropshadowBlue", 6, "int"));

        ShownNames(category).ShouldBe(new[] { "Inner.Color", "Inner.DropshadowColor" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldNotCombineChannels_FromDifferentInstances()
    {
        StateSaveCategory category = CategoryWithState(("Inner.Red", 1, "int"), ("Inner.Green", 2, "int"), ("Other.Blue", 3, "int"));

        ShownNames(category).ShouldBe(new[] { "Inner.Green", "Inner.Red", "Other.Blue" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldShowOneColorRowPerInstance_WhenTwoInstancesSetFullColors()
    {
        StateSaveCategory category = CategoryWithState(
            ("Inner.Red", 1, "int"), ("Inner.Green", 2, "int"), ("Inner.Blue", 3, "int"),
            ("Other.Red", 4, "int"), ("Other.Green", 5, "int"), ("Other.Blue", 6, "int"));

        ShownNames(category).ShouldBe(new[] { "Inner.Color", "Other.Color" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldCombineChannels_SetByDifferentStates()
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };
        StateSave first = new StateSave { Name = "First" };
        first.SetValue("Inner.Red", 1, "int");
        StateSave second = new StateSave { Name = "Second" };
        second.SetValue("Inner.Green", 2, "int");
        second.SetValue("Inner.Blue", 3, "int");
        category.States.Add(first);
        category.States.Add(second);

        ShownNames(category).ShouldBe(new[] { "Inner.Color" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldKeepAlphaAsItsOwnRow_WhenColorIsCombined()
    {
        StateSaveCategory category = CategoryWithState(
            ("Inner.Red", 1, "int"), ("Inner.Green", 2, "int"), ("Inner.Blue", 3, "int"), ("Inner.Alpha", 4, "int"));

        ShownNames(category).ShouldBe(new[] { "Inner.Alpha", "Inner.Color" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ShouldCombineExposedChannels_ByTheirRootVariable()
    {
        ComponentSave tinted = new ComponentSave { Name = "Tinted", BaseType = "Container" };
        tinted.States.Add(new StateSave { Name = "Default", ParentContainer = tinted });
        tinted.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = tinted });
        tinted.DefaultState.Variables.Add(new VariableSave { Name = "Label.Red", Type = "int", Value = 0, ExposedAsName = "TintR" });
        tinted.DefaultState.Variables.Add(new VariableSave { Name = "Label.Green", Type = "int", Value = 0, ExposedAsName = "TintG" });
        tinted.DefaultState.Variables.Add(new VariableSave { Name = "Label.Blue", Type = "int", Value = 0, ExposedAsName = "TintB" });
        ObjectFinder.Self.GumProjectSave!.Components.Add(tinted);
        _owner.Instances.Add(new InstanceSave { Name = "Badge", BaseType = "Tinted", ParentContainer = _owner });
        StateSaveCategory category = CategoryWithState(("Badge.TintR", 1, "int"), ("Badge.TintG", 2, "int"), ("Badge.TintB", 3, "int"));

        ShownNames(category).ShouldBe(new[] { "Badge.Color" });
    }

    [Fact]
    public void BuildCommonMembersCategory_ColorRowSet_ShouldAskToRemoveAllThreeChannels()
    {
        StateSaveCategory category = CategoryWithState(
            ("Box.StrokeRed", 1, "int"), ("Box.StrokeGreen", 2, "int"), ("Box.StrokeBlue", 3, "int"));

        SyntheticCategoryDescriptor? result = CreateSut().BuildCommonMembersCategory(_owner, instance: null, category);
        result!.Members.Single().Set!.Invoke(null);

        _propagationLogic.Verify(x => x.AskRemoveVariablesFromAllStatesInCategory(
            "Box.StrokeColor",
            It.Is<IReadOnlyList<string>>(names => names.SequenceEqual(new[] { "Box.StrokeRed", "Box.StrokeGreen", "Box.StrokeBlue" })),
            category), Times.Once);
    }

    [Fact]
    public void GetCategoriesFor_ShouldReturnSingleEmptyCategory_ForBehaviorAndCategory()
    {
        // Pinning the original (odd, likely-dead) behavior: this always returns a single category
        // header with no members - ported unchanged from the WPF-typed class. See the PR description.
        BehaviorSave behavior = new BehaviorSave { Name = "MyBehavior" };
        StateSaveCategory category = new StateSaveCategory { Name = "Coloring" };

        List<SyntheticCategoryDescriptor> result = StateSaveCategoryDisplayer.GetCategoriesFor(behavior, category);

        result.Single().Name.ShouldBe("Coloring Properties");
        result.Single().Members.ShouldBeEmpty();
    }
}
