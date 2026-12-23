using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using GumRuntime;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// A component that derives from a Forms control follows the control's behaviors (the runtime applies the
/// FormsProperty declarations of the whole base chain), so the tool-only references of an inherited
/// behavior drive its design-time preview too.
/// </summary>
public class BehaviorToolOnlyReferencesApplierInheritanceTests : BaseTestClass
{
    private readonly ComponentSave _control;
    private readonly ComponentSave _derived;
    private readonly ScreenSave _screen;
    private readonly StateSave _screenDefault;

    public BehaviorToolOnlyReferencesApplierInheritanceTests()
    {
        GumExpressionService.Initialize();

        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.ToolOnlyVariableReferences.Add("ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"");

        _control = new ComponentSave { Name = "Controls/ButtonStandard", BaseType = "Container" };
        _control.States.Add(new StateSave { Name = "Default", ParentContainer = _control });
        _control.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });

        _derived = new ComponentSave { Name = "Controls/FancyButton", BaseType = _control.Name };
        _derived.States.Add(new StateSave { Name = "Default", ParentContainer = _derived });

        _screen = new ScreenSave { Name = "TestScreen" };
        _screenDefault = new StateSave { Name = "Default", ParentContainer = _screen };
        _screen.States.Add(_screenDefault);

        StandardElementSave containerStandard = new StandardElementSave { Name = "Container" };
        containerStandard.States.Add(new StateSave { Name = "Default", ParentContainer = containerStandard });

        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(containerStandard);
        project.Components.Add(_control);
        project.Components.Add(_derived);
        project.Screens.Add(_screen);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.VariableChangedThroughReference = null;
        base.Dispose();
    }

    [Fact]
    public void Apply_InstanceOfTheControlItself_StillWritesTheCategoryState()
    {
        InstanceSave direct = new InstanceSave { Name = "DirectInstance", BaseType = _control.Name, ParentContainer = _screen };
        _screen.Instances.Add(direct);
        _screenDefault.Variables.Add(new VariableSave { Type = "bool", Name = "DirectInstance.IsEnabled", Value = false, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(_screen, _screenDefault);

        _screenDefault.GetValue("DirectInstance.ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void Apply_InstanceOfAComponentDerivedFromAControl_WritesTheCategoryState()
    {
        InstanceSave fancy = new InstanceSave { Name = "FancyInstance", BaseType = _derived.Name, ParentContainer = _screen };
        _screen.Instances.Add(fancy);
        _screenDefault.Variables.Add(new VariableSave { Type = "bool", Name = "FancyInstance.IsEnabled", Value = false, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(_screen, _screenDefault);

        _screenDefault.GetValue("FancyInstance.ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void Apply_InstanceOfAComponentTwoLevelsFromAControl_WritesTheCategoryState()
    {
        ComponentSave grandchild = new ComponentSave { Name = "Controls/FancierButton", BaseType = _derived.Name };
        grandchild.States.Add(new StateSave { Name = "Default", ParentContainer = grandchild });
        ObjectFinder.Self.GumProjectSave!.Components.Add(grandchild);
        _screen.Instances.Add(new InstanceSave { Name = "FancierInstance", BaseType = grandchild.Name, ParentContainer = _screen });

        BehaviorToolOnlyReferencesApplier.Apply(_screen, _screenDefault);
        _screenDefault.Variables.ShouldBeEmpty("nothing is authored");

        _screenDefault.Variables.Add(new VariableSave { Type = "bool", Name = "FancierInstance.IsEnabled", Value = false, SetsValue = true });
        BehaviorToolOnlyReferencesApplier.Apply(_screen, _screenDefault);

        _screenDefault.GetValue("FancierInstance.ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void Apply_ComponentRelistingItsBasesBehavior_WritesTheCategoryStateOnce()
    {
        _derived.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        StateSave derivedDefault = _derived.DefaultState!;
        derivedDefault.Variables.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = false, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(_derived, derivedDefault);

        // A second write leaves the same variable, so the chain is what shows the behavior applies once.
        FormsBehaviorChain.GetBehaviors(_derived).ShouldHaveSingleItem().Name.ShouldBe("ButtonBehavior");
        derivedDefault.Variables.Select(variable => variable.Name).ShouldBe(new[] { "IsEnabled", "ButtonCategoryState" }, ignoreOrder: true);
        derivedDefault.GetValue("ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void Apply_ComponentDerivedFromAControl_WritesTheCategoryState()
    {
        StateSave derivedDefault = _derived.DefaultState!;
        derivedDefault.Variables.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = false, SetsValue = true });

        BehaviorToolOnlyReferencesApplier.Apply(_derived, derivedDefault);

        derivedDefault.GetValue("ButtonCategoryState").ShouldBe("Disabled");
    }
}
