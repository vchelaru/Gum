using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Which null values a state applies at runtime (#7662). A null whose variable sets a value and whose type is
/// nullable ("float?") applies null; every other null (a non-nullable type, a state-typed variable, a variable
/// that does not set a value) is skipped and leaves the value an earlier layer set.
/// </summary>
/// <remarks>
/// Layers: Base (Container) default, then Derived (Base) default, then Holder's default assigning Child.* on its
/// Derived instance. Base holds a Text instance named Label and a SizeCategory.
/// </remarks>
public class StateNullValueApplyTests : BaseTestClass
{
    public StateNullValueApplyTests()
    {
        StandardElementsManager.Self.Initialize();
        StandardRuntimeRegistrations.Register();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    #region Skipped nulls (pinning)

    [Fact]
    public void DerivedDefault_NonNullableFloatNull_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s => s.Variables.Add(Var("X", "float", null)));

        child.X.ShouldBe(10f);
    }

    [Fact]
    public void DerivedDefault_NonNullableBoolNull_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("Visible", "bool", false)),
            derivedDefault: s => s.Variables.Add(Var("Visible", "bool", null)));

        child.Visible.ShouldBeFalse();
    }

    [Fact]
    public void DerivedDefault_NonNullableFontScaleNull_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("Label.FontScale", "float", 2f)),
            derivedDefault: s => s.Variables.Add(Var("Label.FontScale", "float", null)));

        ((TextRuntime)child.GetGraphicalUiElementByName("Label")!).FontScale.ShouldBe(2f);
    }

    [Fact]
    public void HolderDefault_NonNullableFloatNull_KeepsInstanceValue()
    {
        GraphicalUiElement child = Build(
            derivedDefault: s => s.Variables.Add(Var("X", "float", 20f)),
            holderDefault: s => s.Variables.Add(Var("Child.X", "float", null)));

        child.X.ShouldBe(20f);
    }

    [Fact]
    public void CategoryState_NonNullableNulls_KeepDefaultValues()
    {
        GraphicalUiElement child = Build(
            baseDefault: s =>
            {
                s.Variables.Add(Var("X", "float", 10f));
                s.Variables.Add(Var("Visible", "bool", false));
                s.Variables.Add(Var("Label.FontScale", "float", 2f));
            },
            sizeState: s =>
            {
                s.Variables.Add(Var("X", "float", null));
                s.Variables.Add(Var("Visible", "bool", null));
                s.Variables.Add(Var("Label.FontScale", "float", null));
            });

        child.ApplyState("SizeCategory", "Size");

        child.X.ShouldBe(10f);
        child.Visible.ShouldBeFalse();
        ((TextRuntime)child.GetGraphicalUiElementByName("Label")!).FontScale.ShouldBe(2f);
    }

    [Fact]
    public void DerivedDefault_NullableNullNotSettingValue_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            derivedDefault: s => s.Variables.Add(Var("MaxHeight", "float?", null, setsValue: false)));

        child.MaxHeight.ShouldBe(100f);
    }

    [Fact]
    public void CategoryState_NullableNullNotSettingValue_KeepsDefaultValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            sizeState: s => s.Variables.Add(Var("MaxHeight", "float?", null, setsValue: false)));

        child.ApplyState("SizeCategory", "Size");

        child.MaxHeight.ShouldBe(100f);
    }

    [Fact]
    public void NullNonNullableWithSetsValueFalse_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s => s.Variables.Add(Var("X", "float", null, setsValue: false)));

        child.X.ShouldBe(10f);
    }

    [Fact]
    public void AbsentVariable_KeepsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            derivedDefault: s => s.Variables.Add(Var("X", "float", 5f)));

        child.MaxHeight.ShouldBe(100f);
    }

    [Fact]
    public void HolderDefault_StateTypedNull_IsSkipped()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s => s.Variables.Add(Var("SizeCategoryState", "SizeCategory", "Size")),
            sizeState: s => s.Variables.Add(Var("X", "float", 50f)),
            holderDefault: s => s.Variables.Add(Var("Child.SizeCategoryState", "SizeCategory", null)));

        child.X.ShouldBe(50f);
    }

    [Fact]
    public void DerivedDefault_StateTypedNull_IsSkipped()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("SizeCategoryState", "SizeCategory", "Size")),
            derivedDefault: s => s.Variables.Add(Var("SizeCategoryState", "SizeCategory", null)),
            sizeState: s => s.Variables.Add(Var("X", "float", 50f)));

        child.X.ShouldBe(50f);
    }

    #endregion

    #region Non-null layering (pinning)

    [Fact]
    public void Layering_EachLaterLayerOverridesTheEarlierOne()
    {
        GraphicalUiElement withHolderValue = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s => s.Variables.Add(Var("X", "float", 20f)),
            holderDefault: s => s.Variables.Add(Var("Child.X", "float", 30f)));
        GraphicalUiElement withoutHolderValue = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s => s.Variables.Add(Var("X", "float", 20f)));

        withHolderValue.X.ShouldBe(30f);
        withoutHolderValue.X.ShouldBe(20f);
    }

    [Fact]
    public void CategoryState_AppliedAfterDefault_OverridesDefaultValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            sizeState: s => s.Variables.Add(Var("MaxHeight", "float?", 40f)));

        child.ApplyState("SizeCategory", "Size");

        child.MaxHeight.ShouldBe(40f);
    }

    #endregion

    #region Nullable nulls apply (#7662)

    [Fact]
    public void DerivedDefault_NullableNull_ClearsBaseValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            derivedDefault: s => s.Variables.Add(Var("MaxHeight", "float?", null)));

        child.MaxHeight.ShouldBeNull();
    }

    [Fact]
    public void HolderDefault_NullableNull_ClearsInstanceValue()
    {
        GraphicalUiElement child = Build(
            derivedDefault: s => s.Variables.Add(Var("MaxHeight", "float?", 100f)),
            holderDefault: s => s.Variables.Add(Var("Child.MaxHeight", "float?", null)));

        child.MaxHeight.ShouldBeNull();
    }

    [Fact]
    public void CategoryState_NullableNull_ClearsDefaultValue()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("Label.MaxWidth", "float?", 100f)),
            sizeState: s => s.Variables.Add(Var("Label.MaxWidth", "float?", null)));

        child.ApplyState("SizeCategory", "Size");

        child.GetGraphicalUiElementByName("Label")!.MaxWidth.ShouldBeNull();
    }

    #endregion

    #region Re-applying build-time states (hot reload)

    [Fact]
    public void Reapply_ContainerValueOverBuildTimeState_IsReasserted()
    {
        GraphicalUiElement child = Build(
            sizeState: s => s.Variables.Add(Var("MaxHeight", "float?", 40f)),
            holderDefault: s =>
            {
                s.Variables.Add(Var("Child.SizeCategoryState", "SizeCategory", "Size"));
                s.Variables.Add(Var("Child.MaxHeight", "float?", 30f));
            });
        child.MaxHeight.ShouldBe(30f);

        child.ElementGueContainingThis!.ReapplyAppliedCategoryStatesRecursive();

        child.MaxHeight.ShouldBe(30f);
    }

    [Fact]
    public void Reapply_ContainerNullableNullOverBuildTimeState_IsReasserted()
    {
        GraphicalUiElement child = Build(
            sizeState: s => s.Variables.Add(Var("MaxHeight", "float?", 40f)),
            holderDefault: s =>
            {
                s.Variables.Add(Var("Child.SizeCategoryState", "SizeCategory", "Size"));
                s.Variables.Add(Var("Child.MaxHeight", "float?", null));
            });
        child.MaxHeight.ShouldBeNull();

        child.ElementGueContainingThis!.ReapplyAppliedCategoryStatesRecursive();

        child.MaxHeight.ShouldBeNull();
    }

    #endregion

    #region The root State variable of a Default state

    // The Forms template's components store a root State in their Default state. Applying the base's Default
    // for it would put X back to 10.
    [Fact]
    public void DerivedDefault_RootStateVariableDefault_ChangesNothing()
    {
        GraphicalUiElement child = Build(
            baseDefault: s => s.Variables.Add(Var("X", "float", 10f)),
            derivedDefault: s =>
            {
                s.Variables.Add(Var("SizeCategoryState", "SizeCategory", "Size"));
                s.Variables.Add(Var("State", "State", "Default"));
                s.Variables.Add(Var("Y", "float", 5f));
            },
            sizeState: s => s.Variables.Add(Var("X", "float", 50f)));

        child.X.ShouldBe(50f);
        child.Y.ShouldBe(5f);
        child.GetAppliedState("SizeCategory").ShouldBe("Size");
    }

    #endregion

    private static VariableSave Var(string name, string type, object? value, bool setsValue = true) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = setsValue };

    // Returns Holder's Child instance (a Derived). A null action leaves that state empty.
    private static GraphicalUiElement Build(
        Action<StateSave>? baseDefault = null,
        Action<StateSave>? derivedDefault = null,
        Action<StateSave>? holderDefault = null,
        Action<StateSave>? sizeState = null)
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string standard in new[] { "Container", "Text" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!);
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
        }

        ComponentSave baseComponent = new ComponentSave { Name = "Base", BaseType = "Container" };
        StateSave baseState = new StateSave { Name = "Default", ParentContainer = baseComponent };
        baseComponent.States.Add(baseState);
        baseComponent.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = baseComponent });
        baseDefault?.Invoke(baseState);
        StateSaveCategory category = new StateSaveCategory { Name = "SizeCategory" };
        StateSave size = new StateSave { Name = "Size", ParentContainer = baseComponent };
        sizeState?.Invoke(size);
        category.States.Add(size);
        baseComponent.Categories.Add(category);
        project.Components.Add(baseComponent);

        ComponentSave derived = new ComponentSave { Name = "Derived", BaseType = "Base" };
        StateSave derivedState = new StateSave { Name = "Default", ParentContainer = derived };
        derived.States.Add(derivedState);
        derivedDefault?.Invoke(derivedState);
        project.Components.Add(derived);

        ComponentSave holder = new ComponentSave { Name = "Holder", BaseType = "Container" };
        StateSave holderState = new StateSave { Name = "Default", ParentContainer = holder };
        holder.States.Add(holderState);
        holder.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Derived", ParentContainer = holder });
        holderDefault?.Invoke(holderState);
        project.Components.Add(holder);

        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;

        GraphicalUiElement holderVisual = holder.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        return holderVisual.GetGraphicalUiElementByName("Child")!;
    }
}
