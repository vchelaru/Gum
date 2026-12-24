using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Several reference lines for one variable of one instance (#9618): the most specific one wins when the game builds the
/// instance and after a later change of a value any of the lines reads. From most to least specific: the element that holds
/// the instance (the derived one before its base), the instance's type (its picked state before its Default), that type's base.
/// </summary>
public class OwnLineOverInheritedLineTests : BaseTestClass
{
    public OwnLineOverInheritedLineTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LineOfTheComponent_OwnLineWinsAfterEitherSourceChanges(bool useExpressions)
    {
        UseExpressions(useExpressions);
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        AddInstance(card, "Other", "Container");
        SetFloat(card, "Other.Width", 100);
        AddLine(card, "One.VariableReferences", "Width = Other.Width");

        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = visual.GetGraphicalUiElementByName("One")!;
        one.Width.ShouldBe(100);

        one.Height = 60;
        one.Width.ShouldBe(100, "the inherited line's source changed");

        visual.GetGraphicalUiElementByName("Other")!.Width = 150;
        one.Width.ShouldBe(150, "the own line's source changed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LineOfTheBaseComponent_OwnLineWinsAfterEitherSourceChanges(bool useExpressions)
    {
        UseExpressions(useExpressions);
        GumProjectSave project = CreateProject();
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Container");
        AddInstance(card, "Source", "Container");
        AddInstance(card, "Other", "Container");
        SetFloat(card, "Source.Width", 44);
        SetFloat(card, "Other.Width", 100);
        AddLine(card, "One.VariableReferences", "Width = Source.Width");
        ComponentSave derived = AddComponent(project, "Derived", "Card");
        foreach (InstanceSave instance in card.Instances)
        {
            AddInstance(derived, instance.Name, instance.BaseType).DefinedByBase = true;
        }
        AddLine(derived, "One.VariableReferences", "Width = Other.Width");

        GraphicalUiElement visual = Build(project, derived);
        GraphicalUiElement one = visual.GetGraphicalUiElementByName("One")!;
        one.Width.ShouldBe(100);

        visual.GetGraphicalUiElementByName("Source")!.Width = 60;
        one.Width.ShouldBe(100, "the inherited line's source changed");

        visual.GetGraphicalUiElementByName("Other")!.Width = 150;
        one.Width.ShouldBe(150, "the own line's source changed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoLevelsOfDerivedComponents_MostDerivedLineWins(bool useExpressions)
    {
        UseExpressions(useExpressions);
        GumProjectSave project = CreateProject();
        ComponentSave first = AddSources(AddComponent(project, "First", "Container"), ("A", 10), ("B", 20), ("C", 30));
        AddInstance(first, "One", "Container");
        AddLine(first, "One.VariableReferences", "Width = A.Width");
        ComponentSave second = AddDerived(project, "Second", first);
        AddLine(second, "One.VariableReferences", "Width = B.Width");
        ComponentSave third = AddDerived(project, "Third", second);
        ComponentSave fourth = AddDerived(project, "Fourth", third);
        AddLine(fourth, "One.VariableReferences", "Width = C.Width");

        GraphicalUiElement inherits = Build(project, third);
        Child(inherits, "One").Width.ShouldBe(20);
        Child(inherits, "A").Width = 11;
        Child(inherits, "One").Width.ShouldBe(20, "the farthest base's source changed");
        Child(inherits, "B").Width = 21;
        Child(inherits, "One").Width.ShouldBe(21);

        GraphicalUiElement overrides = fourth.ToGraphicalUiElement();
        Child(overrides, "One").Width.ShouldBe(30);
        Child(overrides, "A").Width = 12;
        Child(overrides, "B").Width = 22;
        Child(overrides, "One").Width.ShouldBe(30, "the bases' sources changed");
        Child(overrides, "C").Width = 31;
        Child(overrides, "One").Width.ShouldBe(31);
    }

    [Fact]
    public void OwnLineOnOneOfTwoVariables_TheOtherKeepsFollowingItsInheritedLine()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height", "X = Height");
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Other.Width");

        GraphicalUiElement one = Child(Build(project, card), "One");
        one.Height = 60;

        one.Width.ShouldBe(100);
        one.X.ShouldBe(60);
    }

    [Fact]
    public void LineReadingTheOverriddenVariable_FollowsTheOwnLinesValue()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height", "X = Width");
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Other.Width");

        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = Child(visual, "One");
        one.X.ShouldBe(100);

        one.Height = 60;
        one.X.ShouldBe(100);

        Child(visual, "Other").Width = 150;
        one.X.ShouldBe(150);
    }

    [Theory]
    [InlineData("SetProperty")]
    [InlineData("CategoryAndName")]
    [InlineData("Name")]
    [InlineData("State")]
    public void CategoryStateLine_WinsWhileAppliedAndTheDefaultLineWorksAgainAfter(string howApplied)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        GraphicalUiElement visual = Build(project, icon);
        visual.Width.ShouldBe(44);

        Apply(visual, "Unique", howApplied);
        visual.Width.ShouldBe(100, "the state also sets the Height the Default line reads");

        visual.Height = 60;
        visual.Width.ShouldBe(100, "the Default line's source changed");
        Child(visual, "Other").Width = 150;
        visual.Width.ShouldBe(150, "the state line's source changed");

        Apply(visual, "Plain", howApplied);
        visual.Height = 70;
        visual.Width.ShouldBe(70, "the state with the line is no longer applied");
        Child(visual, "Other").Width = 160;
        visual.Width.ShouldBe(70);
    }

    [Fact]
    public void PickedStateOfAnInstance_WinsOverItsDefaultAndLosesToTheContainersLine()
    {
        GumProjectSave project = CreateProject();
        AddStyledIcon(project);
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Outside", 300));
        AddInstance(card, "Picks", "Icon");
        AddInstance(card, "Overrides", "Icon");
        foreach (string name in new[] { "Picks", "Overrides" })
        {
            card.DefaultState!.Variables.Add(new VariableSave { Name = name + ".StyleState", Type = "Style", Value = "Unique", SetsValue = true });
        }
        AddLine(card, "Overrides.VariableReferences", "Width = Outside.Width");

        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement picks = Child(visual, "Picks");
        GraphicalUiElement overrides = Child(visual, "Overrides");
        picks.Width.ShouldBe(100);
        overrides.Width.ShouldBe(300);

        foreach (GraphicalUiElement icon in new[] { picks, overrides })
        {
            icon.Height = 60;
            Child(icon, "Other").Width = 150;
        }
        picks.Width.ShouldBe(150);
        overrides.Width.ShouldBe(300);

        Child(visual, "Outside").Width = 310;
        overrides.Width.ShouldBe(310);
    }

    [Fact]
    public void ContainersCategoryStateLine_WinsOverTheTypesLineWhileApplied()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddCategory(card, "Mode", ("Wide", "One.VariableReferences", "Width = Other.Width"), ("Plain", null, null));

        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = Child(visual, "One");
        visual.SetProperty("ModeState", "Wide");
        one.Width.ShouldBe(100);

        one.Height = 60;
        one.Width.ShouldBe(100);
        Child(visual, "Other").Width = 150;
        one.Width.ShouldBe(150);

        visual.SetProperty("ModeState", "Plain");
        one.Height = 70;
        one.Width.ShouldBe(70);
    }

    // The load applies an element's default state over a state that default state picks, so its lines do too.
    [Fact]
    public void StatePickedByTheElementsOwnDefaultState_DefaultLineWinsAsAtLoad()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        icon.DefaultState!.Variables.Add(new VariableSave { Name = "StyleState", Type = "Style", Value = "Unique", SetsValue = true });

        GraphicalUiElement visual = Build(project, icon);
        visual.Width.ShouldBe(44);

        visual.Height = 60;
        visual.Width.ShouldBe(60);
    }

    [Fact]
    public void LineOnAnExposedVariable_WinsOverTheLineInsideTheComponent()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        card.DefaultState!.Variables.Add(new VariableSave { Name = "One.Width", Type = "float", ExposedAsName = "IconWidth" });
        ComponentSave screen = AddSources(AddComponent(project, "Page", "Container"), ("Other", 100));
        AddInstance(screen, "Card1", "Card");
        AddLine(screen, "Card1.VariableReferences", "IconWidth = Other.Width");

        GraphicalUiElement visual = Build(project, screen);
        GraphicalUiElement one = Child(Child(visual, "Card1"), "One");
        one.Width.ShouldBe(100);

        one.Height = 60;
        one.Width.ShouldBe(100);
        Child(visual, "Other").Width = 150;
        one.Width.ShouldBe(150);
    }

    [Fact]
    public void DesignTokenLineWithoutAResolver_KeepsItsStoredValueOverTheInheritedLine()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        SetFloat(card, "One.Width", 100);
        AddLine(card, "One.VariableReferences", "Width = {Brand:spacing.lg}");

        GraphicalUiElement one = Child(Build(project, card), "One");
        one.Height = 60;

        one.Width.ShouldBe(100);
    }

    [Fact]
    public void ApplyAllVariableReferencesAndRefreshStyles_OwnLineStillWins()
    {
        GumProjectSave project = CreateProject();
        ComponentSave styles = AddComponent(project, "Styles", "Container");
        SetFloat(styles, "Width", 44);
        SetFloat(styles, "Height", 100);
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        AddLine(icon, "VariableReferences", "Width = Components/Styles.Width");
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Components/Styles.Height");
        GraphicalUiElement visual = Build(project, card);

        styles.DefaultState!.GetVariableSave("Width")!.Value = 60f;
        styles.DefaultState!.GetVariableSave("Height")!.Value = 150f;
        project.ApplyAllVariableReferences();
        visual.RefreshStyles();

        Child(visual, "One").Width.ShouldBe(150);
    }

    [Fact]
    public void RefreshStyles_AfterAStateWithALine_DefaultLineWorksAgain()
    {
        GumProjectSave project = CreateProject();
        GraphicalUiElement visual = Build(project, AddStyledIcon(project));
        visual.SetProperty("StyleState", "Unique");

        // Applies the default state over the category state.
        visual.RefreshStyles();
        visual.Width.ShouldBe(44);

        visual.Height = 60;
        visual.Width.ShouldBe(60);
    }

    [Fact]
    public void ValueSetFromCode_IsReplacedOnlyWhenTheOwnLineRunsAgain()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Other.Width");
        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = Child(visual, "One");

        one.Width = 7;
        one.Height = 60;
        one.Width.ShouldBe(7);

        Child(visual, "Other").Width = 150;
        one.Width.ShouldBe(150);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HotReload_OwnLineAndAppliedStateLineKeepWinning(bool useExpressions)
    {
        UseExpressions(useExpressions);
        GumProjectSave before = CreateHotReloadProject(iconHeight: 44);
        GraphicalUiElement visual = Build(before, before.Components.Find(item => item.Name == "Card")!);
        GraphicalUiElement one = Child(visual, "One");
        GraphicalUiElement styled = Child(visual, "Styled");
        styled.SetProperty("StyleState", "Unique");

        GumProjectSave after = CreateHotReloadProject(iconHeight: 50);
        GumHotReloadManager.ApplyDiff(new[] { visual }, after, RenderingLibrary.SystemManagers.Default, before);

        one.Width.ShouldBe(100);
        styled.Width.ShouldBe(100);

        one.Height = 60;
        styled.Height = 60;
        one.Width.ShouldBe(100);
        styled.Width.ShouldBe(100);

        Child(visual, "Other").Width = 150;
        one.Width.ShouldBe(150);

        styled.SetProperty("StyleState", "Plain");
        styled.Height = 70;
        styled.Width.ShouldBe(70);
    }

    [Fact]
    public void VisualFromCodeWithoutAnElement_AppliesAStateWithALineByItsValue()
    {
        Gum.GueDeriving.ContainerRuntime visual = new Gum.GueDeriving.ContainerRuntime();
        StateSaveCategory category = new StateSaveCategory { Name = "Style" };
        StateSave state = new StateSave { Name = "Unique" };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 44f, SetsValue = true });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        list.Value.Add("Width = Height");
        state.VariableLists.Add(list);
        category.States.Add(state);
        visual.AddCategory(category);

        visual.SetProperty("StyleState", "Unique");
        visual.Height = 60;

        visual.Width.ShouldBe(44);
    }

    // Both states set Height 50, so nothing the default line reads changes when Plain replaces Unique.
    [Theory]
    [InlineData(false, 50)]
    [InlineData(true, 44)]
    public void StateLineEnds_DefaultLineRunsUnlessTheNewStateStoresTheValue(bool storesWidth, float expectedWidth)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        StateSave plain = icon.Categories[0].States[1];
        plain.GetVariableSave("Height")!.Value = 50f;
        if (storesWidth)
        {
            plain.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 44f, SetsValue = true });
        }
        GraphicalUiElement visual = Build(project, icon);
        visual.SetProperty("StyleState", "Unique");

        visual.SetProperty("StyleState", "Plain");

        visual.Width.ShouldBe(expectedWidth);
    }

    [Fact]
    public void ContainersStateLineEnds_TheTypesOwnLineRuns()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddCategory(card, "Mode", ("Wide", "One.VariableReferences", "Width = Other.Width"), ("Plain", null, null));
        GraphicalUiElement visual = Build(project, card);
        visual.SetProperty("ModeState", "Wide");

        visual.SetProperty("ModeState", "Plain");

        Child(visual, "One").Width.ShouldBe(44);
    }

    // Generated Fully In Code setters set a state's values themselves and then record it.
    [Fact]
    public void RecordAppliedState_StateWithALine_ReplacesTheDefaultLine()
    {
        GumProjectSave project = CreateProject();
        GraphicalUiElement visual = Build(project, AddStyledIcon(project));

        visual.Height = 50;
        visual.Width = 100;
        visual.RecordAppliedState("Style", "Unique");
        visual.Height = 60;
        visual.Width.ShouldBe(100);
    }

    // The default line runs over the stored value while the setter sets the source it reads.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecordAppliedState_StateWithALineStoresTheDefaultLinesSource_KeepsItsStoredValue(bool isAfterByName)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 50), ("A", 100), ("B", 200));
        AddLine(icon, "VariableReferences", "Width = Source.Width");
        AddCategory(icon, "Style", ("LinedA", "VariableReferences", "Width = A.Width"), ("LinedB", "VariableReferences", "Width = B.Width"));
        StateSave linedB = icon.Categories[0].States[1];
        linedB.Variables.Clear();
        linedB.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 200f, SetsValue = true });
        linedB.Variables.Add(new VariableSave { Name = "Source.Width", Type = "float", Value = 33f, SetsValue = true });
        GraphicalUiElement visual = Build(project, icon);
        if (isAfterByName)
        {
            visual.ApplyState("Style", "LinedA");
        }

        SetLikeGeneratedCode(visual, "Style", linedB);
        visual.Width.ShouldBe(200);

        Child(visual, "A").Width = 110;
        Child(visual, "Source").Width = 60;
        visual.Width.ShouldBe(200);
    }

    [Theory]
    [InlineData("Z")]
    [InlineData("Root")]
    public void RecordAppliedState_EventHandlerSetsTheVariable_KeepsItsValue(string raisedBy)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 50), ("A", 100), ("Z", 10));
        AddLine(icon, "VariableReferences", "Width = Source.Width");
        AddCategory(icon, "Style", ("LinedA", "VariableReferences", "Width = A.Width"));
        StateSave linedA = icon.Categories[0].States[0];
        linedA.Variables.Clear();
        linedA.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 100f, SetsValue = true });
        linedA.Variables.Add(new VariableSave { Name = "Z.Width", Type = "float", Value = 20f, SetsValue = true });
        GraphicalUiElement visual = Build(project, icon);
        GraphicalUiElement raiser = raisedBy == "Z" ? Child(visual, "Z") : visual;
        bool hasRun = false;
        raiser.SizeChanged += (_, _) =>
        {
            if (!hasRun)
            {
                hasRun = true;
                visual.Width = 999;
            }
        };

        SetLikeGeneratedCode(visual, "Style", linedA);

        hasRun.ShouldBeTrue();
        visual.Width.ShouldBe(999);
    }

    [Theory]
    [InlineData("SourceChanges")]
    [InlineData("EndsByName")]
    [InlineData("EndsInCode")]
    public void RecordAppliedState_StateWithALine_WinsOverAnotherCategorysEarlierState(string next)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 50), ("T", 300), ("B", 200));
        AddLine(icon, "VariableReferences", "Width = Source.Width");
        AddCategory(icon, "Tone", ("T1", "VariableReferences", "Width = T.Width"), ("T0", null, null));
        AddCategory(icon, "Style", ("LinedB", "VariableReferences", "Width = B.Width"));
        StateSave linedB = icon.Categories[1].States[0];
        linedB.Variables.Clear();
        linedB.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 200f, SetsValue = true });
        GraphicalUiElement visual = Build(project, icon);
        visual.ApplyState("Tone", "T1");
        SetLikeGeneratedCode(visual, "Style", linedB);

        switch (next)
        {
            case "SourceChanges":
                Child(visual, "T").Width = 310;
                break;
            case "EndsByName":
                visual.ApplyState("Tone", "T0");
                break;
            default:
                SetLikeGeneratedCode(visual, "Tone", icon.Categories[0].States[1]);
                break;
        }

        visual.Width.ShouldBe(200);
    }

    // The constructor of a derived generated class records the state its Default picks after the base class finished.
    [Fact]
    public void RecordAppliedState_StateTheDefaultPicks_LeavesTheDefaultLineOnUntilItIsSetAgain()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        GraphicalUiElement visual = Build(project, icon);
        icon.DefaultState!.Variables.Add(new VariableSave { Name = "StyleState", Type = "Style", Value = "Unique", SetsValue = true });

        visual.RecordAppliedState("Style", "Unique");
        visual.Height = 60;
        visual.Width.ShouldBe(60);

        visual.Width = 100;
        visual.RecordAppliedState("Style", "Unique");
        visual.Height = 70;
        visual.Width.ShouldBe(100);
    }

    private static void SetLikeGeneratedCode(GraphicalUiElement visual, string category, StateSave state)
    {
        foreach (VariableSave variable in state.Variables)
        {
            visual.SetProperty(variable.Name, variable.Value);
        }
        visual.RecordAppliedState(category, state.Name);
    }

    // A Forms control applies a state by name on a generated visual, and the game sets the next one in code.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordAppliedState_AfterAStateAppliedByName_DefaultLineRuns(bool plainStoresWidth)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        if (plainStoresWidth)
        {
            icon.Categories[0].States[1].Variables.Insert(0, new VariableSave { Name = "Width", Type = "float", Value = 44f, SetsValue = true });
        }
        GraphicalUiElement visual = Build(project, icon);
        visual.SetProperty("StyleState", "Unique");

        foreach (VariableSave variable in icon.Categories[0].States[1].Variables)
        {
            visual.SetProperty(variable.Name, variable.Value);
        }
        visual.RecordAppliedState("Style", "Plain");
        visual.Width.ShouldBe(45);

        visual.Height = 60;
        visual.Width.ShouldBe(60);
    }

    // Generated code sets the state's values, then records it. Source holds sourceBefore, the state stores 33 for it.
    [Theory]
    [InlineData("Source.Width", 33, 44)]
    [InlineData("Source.Width", 60, 33)]
    [InlineData("SourceWidth", 33, 44)]
    [InlineData("SourceWidth", 60, 33)]
    public void RecordAppliedState_StoresTheVariableAndTheLinesSource_DefaultLineRunsOnlyIfTheSourceChanged(
        string storedSource, float sourceBefore, float expectedWidth)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 70), ("Other", 100));
        icon.DefaultState!.GetVariableSave("Source.Width")!.ExposedAsName = "SourceWidth";
        AddLine(icon, "VariableReferences", "Width = Source.Width");
        AddCategory(icon, "Style", ("Lined", "VariableReferences", "Width = Other.Width"), ("Plain", null, null));
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 44f, SetsValue = true });
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = storedSource, Type = "float", Value = 33f, SetsValue = true });
        GraphicalUiElement visual = Build(project, icon);
        visual.ApplyState("Style", "Lined");
        Child(visual, "Source").Width = sourceBefore;

        Child(visual, "Source").Width = 33;
        visual.Width = 44;
        visual.RecordAppliedState("Style", "Plain");

        visual.Width.ShouldBe(expectedWidth);
    }

    // The variables that report only a write that changes the value, set to it twice for the unchanged case.
    [Theory]
    [InlineData("X", "float", 33f, 44f)]
    [InlineData("Y", "float", 33f, 44f)]
    [InlineData("Height", "float", 33f, 44f)]
    [InlineData("Rotation", "float", 33f, 44f)]
    [InlineData("Visible", "bool", false, true)]
    public void RecordAppliedState_EachTypedVariable_DefaultLineRunsOnlyIfTheSourceChanged(
        string variable, string type, object sourceValue, object storedValue)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 70), ("Other", 100));
        AddLine(icon, "VariableReferences", variable + " = Source." + variable);
        AddCategory(icon, "Style", ("Lined", "VariableReferences", variable + " = Other." + variable), ("Plain", null, null));
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = variable, Type = type, Value = storedValue, SetsValue = true });
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = "Source." + variable, Type = type, Value = sourceValue, SetsValue = true });

        foreach (bool changes in new[] { false, true })
        {
            GraphicalUiElement visual = Build(project, icon);
            visual.ApplyState("Style", "Lined");
            if (!changes)
            {
                visual.SetProperty("Source." + variable, sourceValue);
            }

            visual.SetProperty("Source." + variable, sourceValue);
            visual.SetProperty(variable, storedValue);
            visual.RecordAppliedState("Style", "Plain");

            visual.TryGetProperty(variable, out object? result).ShouldBeTrue();
            result.ShouldBe(changes ? sourceValue : storedValue, changes ? "the state changed the source" : "the source had the value");
        }
    }

    // Nest is a Leaf, which exposes its Source.Width as LeafW; Icon exposes Nest.LeafW as NestW.
    [Theory]
    [InlineData("Nest.LeafW", false)]
    [InlineData("NestW", false)]
    [InlineData("Components/Icon.NestW", false)]
    [InlineData("Own.Width", false)]
    [InlineData("OwnW", false)]
    [InlineData("Nest.LeafW", true)]
    [InlineData("NestW", true)]
    [InlineData("Components/Icon.NestW", true)]
    [InlineData("Own.Width", true)]
    [InlineData("OwnW", true)]
    public void StateLineEnds_DefaultLineReadsTheLiveValueHoweverItNamesTheSource(string source, bool useExpressions)
    {
        UseExpressions(useExpressions);
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddIconWithNamedSources(project, source);
        GraphicalUiElement visual = Build(project, icon);
        GraphicalUiElement changed = source.Contains("Own") ? Child(visual, "Own") : Child(Child(visual, "Nest"), "Source");
        visual.ApplyState("Style", "Lined");
        changed.Width = 70;

        visual.ApplyState("Style", "Empty");
        visual.Width.ShouldBe(70);

        changed.Width = 80;
        visual.Width.ShouldBe(80);
    }

    [Theory]
    [InlineData("Nest.LeafW", "NestW")]
    [InlineData("NestW", "Nest.LeafW")]
    [InlineData("Own.Width", "OwnW")]
    [InlineData("OwnW", "Own.Width")]
    public void RecordAppliedState_LineAndStateNameTheSourceDifferently_DefaultLineRunsOnlyIfTheSourceChanged(string source, string stored)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddIconWithNamedSources(project, source);
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 44f, SetsValue = true });
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = stored, Type = "float", Value = 33f, SetsValue = true });

        foreach (bool changes in new[] { false, true })
        {
            GraphicalUiElement visual = Build(project, icon);
            GraphicalUiElement changed = source.Contains("Own") ? Child(visual, "Own") : Child(Child(visual, "Nest"), "Source");
            visual.ApplyState("Style", "Lined");
            changed.Width = changes ? 60 : 33;

            changed.Width = 33;
            visual.Width = 44;
            visual.RecordAppliedState("Style", "Empty");

            visual.Width.ShouldBe(changes ? 33 : 44);
        }
    }

    [Fact]
    public void LineAddedBetweenTwoStates_IsFollowedByTheSecond()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Source", 50));
        AddLine(icon, "VariableReferences", "X = Source.X");
        AddCategory(icon, "Style", ("Wide", null, null), ("Wider", null, null));
        icon.Categories[0].States[0].Variables.Add(new VariableSave { Name = "Source.Width", Type = "float", Value = 60f, SetsValue = true });
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = "Source.Width", Type = "float", Value = 70f, SetsValue = true });
        GraphicalUiElement visual = Build(project, icon);
        visual.ApplyState("Style", "Wide");

        ((VariableListSave<string>)icon.DefaultState!.VariableLists[0]).Value.Add("Width = Source.Width");
        visual.ApplyState("Style", "Wider");

        visual.Width.ShouldBe(70);
    }

    // Default: Width = source. Lined: Width = Other.Width. Empty: nothing.
    private static ComponentSave AddIconWithNamedSources(GumProjectSave project, string source)
    {
        ComponentSave leaf = AddSources(AddComponent(project, "Leaf", "Container"), ("Source", 50));
        leaf.DefaultState!.GetVariableSave("Source.Width")!.ExposedAsName = "LeafW";
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Own", 50), ("Other", 100));
        icon.DefaultState!.GetVariableSave("Own.Width")!.ExposedAsName = "OwnW";
        AddInstance(icon, "Nest", "Leaf");
        SetFloat(icon, "Nest.LeafW", 50);
        icon.DefaultState!.GetVariableSave("Nest.LeafW")!.ExposedAsName = "NestW";
        SetFloat(icon, "Width", 50);
        AddLine(icon, "VariableReferences", "Width = " + source);
        AddCategory(icon, "Style", ("Lined", "VariableReferences", "Width = Other.Width"), ("Empty", null, null));
        return icon;
    }

    [Fact]
    public void RecordAppliedState_OfTheStateAppliedByName_KeepsItsLine()
    {
        GumProjectSave project = CreateProject();
        GraphicalUiElement visual = Build(project, AddStyledIcon(project));

        // Generated by-name setters do this when they apply the state object.
        visual.ApplyState(visual.Categories["Style"].States[0]);
        visual.RecordAppliedState("Style", "Unique");
        visual.Height = 60;

        visual.Width.ShouldBe(100);
    }

    [Theory]
    [InlineData("Animation")]
    [InlineData("InterpolateBetween")]
    public void CombinedStatesReplacingAStateWithALine_DefaultLineWorksAgain(string howReplaced)
    {
        GumProjectSave project = CreateProject();
        GraphicalUiElement visual = Build(project, AddStyledIcon(project));
        visual.SetProperty("StyleState", "Unique");

        if (howReplaced == "Animation")
        {
            CreateUniqueToPlain().ApplyAtTimeTo(1, visual);
        }
        else
        {
            List<StateSave> states = visual.Categories["Style"].States;
            visual.InterpolateBetween(states[0], states[1], 1);
        }
        visual.Height = 60;

        visual.Width.ShouldBe(60);
    }

    [Fact]
    public void ContainersAnimationPlaysAnInstancesAnimation_TheInstancesDefaultLineWorksAgain()
    {
        GumProjectSave project = CreateProject();
        AddStyledIcon(project);
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = Child(visual, "One");
        one.SetProperty("StyleState", "Unique");
        AnimationRuntime animation = new AnimationRuntime { Name = "Outer" };
        animation.Keyframes.Add(new KeyframeRuntime { AnimationName = "One.Show", SubAnimation = CreateUniqueToPlain(), Time = 0 });

        animation.ApplyAtTimeTo(1, visual);
        one.Height = 60;

        one.Width.ShouldBe(60);
    }

    [Fact]
    public void ContainersAnimationLoopsBackBeforeAnInstancesAnimation_TheStateAppliedToTheInstanceKeepsItsLine()
    {
        GumProjectSave project = CreateProject();
        AddStyledIcon(project);
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        GraphicalUiElement visual = Build(project, card);
        GraphicalUiElement one = Child(visual, "One");
        AnimationRuntime animation = new AnimationRuntime { Name = "Outer", Loops = true };
        animation.Keyframes.Add(new KeyframeRuntime { AnimationName = "One.Show", SubAnimation = CreateUniqueToPlain(), Time = 1 });
        animation.ApplyAtTimeTo(1.5, visual);
        one.SetProperty("StyleState", "Unique");

        // Half a second into the second loop, before the instance's animation starts again.
        animation.ApplyAtTimeTo(2.5, visual);
        one.Height = 60;

        one.Width.ShouldBe(100);
    }

    [Fact]
    public void ContainersLineReadsAMissingInstance_InheritedLineKeepsWorking()
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddComponent(project, "Icon", "Container");
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Gone.Width");
        GraphicalUiElement one = Child(Build(project, card), "One");

        one.Height = 60;

        one.Width.ShouldBe(60);
    }

    // Both states store the Width and neither changes what the default line reads, so no line runs.
    [Theory]
    [InlineData("ByName", true)]
    [InlineData("ByName", false)]
    [InlineData("OnAnInstance", true)]
    [InlineData("OnAnInstance", false)]
    [InlineData("Recorded", true)]
    [InlineData("Recorded", false)]
    public void ChangingStates_LinesAllocateNothing(string howApplied, bool hasLine)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        foreach (StateSave style in icon.Categories[0].States)
        {
            style.Variables.Clear();
            style.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 45f, SetsValue = true });
        }
        if (!hasLine)
        {
            icon.Categories[0].States[0].VariableLists.Clear();
        }
        ComponentSave card = AddComponent(project, "Card", "Container");
        AddInstance(card, "One", "Icon");
        // A state that applies another visual's state.
        AddCategory(card, "Mode", ("Unique", hasLine ? "VariableReferences" : null, "X = Y"), ("Plain", null, null));
        foreach (StateSave mode in card.Categories[0].States)
        {
            mode.Variables.Add(new VariableSave { Name = "One.StyleState", Type = "Style", Value = mode.Name, SetsValue = true });
        }
        GraphicalUiElement visual = howApplied == "OnAnInstance" ? Build(project, card) : Build(project, icon);
        string property = howApplied == "OnAnInstance" ? "ModeState" : "StyleState";
        bool isUnique = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                isUnique = !isUnique;
                string stateName = isUnique ? "Unique" : "Plain";
                if (howApplied == "Recorded")
                {
                    visual.Width = isUnique ? 100 : 45;
                    visual.RecordAppliedState("Style", stateName);
                }
                else
                {
                    visual.SetProperty(property, stateName);
                }
            },
            warmupIterations: 50,
            measuredIterations: 300);

        // Applying a state from inside another one allocates 32 bytes without lines too.
        result.BytesPerIteration.ShouldBe(howApplied == "OnAnInstance" ? 32 : 0);
    }

    private static AnimationRuntime CreateUniqueToPlain()
    {
        AnimationRuntime animation = new AnimationRuntime { Name = "Show" };
        animation.Keyframes.Add(new KeyframeRuntime { StateName = "Style/Unique", Time = 0 });
        animation.Keyframes.Add(new KeyframeRuntime { StateName = "Style/Plain", Time = 1 });
        return animation;
    }

    private static GumProjectSave CreateHotReloadProject(float iconHeight)
    {
        GumProjectSave project = CreateProject();
        ComponentSave icon = AddStyledIcon(project);
        icon.DefaultState!.GetVariableSave("Height")!.Value = iconHeight;
        ComponentSave card = AddSources(AddComponent(project, "Card", "Container"), ("Other", 100));
        AddInstance(card, "One", "Icon");
        AddInstance(card, "Styled", "Icon");
        AddLine(card, "One.VariableReferences", "Width = Other.Width");
        return project;
    }

    // Default: Width = Height. Unique: Height 50 and Width = Other.Width (100). Plain: Height 45, no line.
    private static ComponentSave AddStyledIcon(GumProjectSave project)
    {
        ComponentSave icon = AddSources(AddComponent(project, "Icon", "Container"), ("Other", 100));
        SetFloat(icon, "Height", 44);
        AddLine(icon, "VariableReferences", "Width = Height");
        AddCategory(icon, "Style", ("Unique", "VariableReferences", "Width = Other.Width"), ("Plain", null, null));
        icon.Categories[0].States[0].Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 50f, SetsValue = true });
        icon.Categories[0].States[1].Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 45f, SetsValue = true });
        return icon;
    }

    private static void Apply(GraphicalUiElement visual, string stateName, string howApplied)
    {
        switch (howApplied)
        {
            case "SetProperty":
                visual.SetProperty("StyleState", stateName);
                break;
            case "CategoryAndName":
                visual.ApplyState("Style", stateName);
                break;
            case "Name":
                visual.ApplyState(stateName);
                break;
            default:
                visual.ApplyState(visual.Categories["Style"].States.Find(state => state.Name == stateName)!);
                break;
        }
    }

    private static GraphicalUiElement Child(GraphicalUiElement visual, string name) => visual.GetGraphicalUiElementByName(name)!;

    private static ComponentSave AddSources(ComponentSave component, params (string Name, float Width)[] sources)
    {
        foreach ((string name, float width) in sources)
        {
            AddInstance(component, name, "Container");
            SetFloat(component, name + ".Width", width);
        }
        return component;
    }

    private static ComponentSave AddDerived(GumProjectSave project, string name, ComponentSave baseComponent)
    {
        ComponentSave derived = AddComponent(project, name, baseComponent.Name);
        foreach (InstanceSave instance in baseComponent.Instances)
        {
            AddInstance(derived, instance.Name, instance.BaseType).DefinedByBase = true;
        }
        return derived;
    }

    private static void AddCategory(ComponentSave component, string name, params (string Name, string? List, string? Line)[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        foreach ((string stateName, string? listName, string? line) in states)
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = component };
            if (listName != null)
            {
                VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
                list.Value.Add(line!);
                state.VariableLists.Add(list);
            }
            category.States.Add(state);
        }
        component.Categories.Add(category);
    }

    private static void UseExpressions(bool useExpressions)
    {
        if (useExpressions)
        {
            GumExpressionService.Initialize();
        }
    }

    private static GumProjectSave CreateProject()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!);
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        return project;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static InstanceSave AddInstance(ComponentSave component, string name, string baseType)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = baseType, ParentContainer = component };
        component.Instances.Add(instance);
        return instance;
    }

    private static void SetFloat(ComponentSave component, string name, float value) =>
        component.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = "float", Value = value, SetsValue = true });

    private static void AddLine(ComponentSave component, string listName, params string[] lines)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.AddRange(lines);
        component.DefaultState!.VariableLists.Add(list);
    }

    // As GumService does before the first build: every line's value is stored, then the visual is made.
    private static GraphicalUiElement Build(GumProjectSave project, ComponentSave component)
    {
        ObjectFinder.Self.GumProjectSave = project;
        StandardRuntimeRegistrations.Register();
        project.ApplyAllVariableReferences();
        return component.ToGraphicalUiElement();
    }
}
