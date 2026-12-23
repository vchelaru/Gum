using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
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
