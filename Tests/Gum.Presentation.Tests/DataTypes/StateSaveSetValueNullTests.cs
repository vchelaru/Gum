using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests.DataTypes;

/// <summary>
/// #7662: a null written to a non-nullable variable is stored as "inherit" (SetsValue false), never as Value null
/// with SetsValue true. Nullable, state, string and unknown types keep the null as a set value.
/// </summary>
public class StateSaveSetValueNullTests : BaseTestClass
{
    public StateSaveSetValueNullTests()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
    }

    [Theory]
    [InlineData("float")]
    [InlineData("int")]
    [InlineData("bool")]
    [InlineData("double")]
    [InlineData("long")]
    public void SetValue_NullOnNonNullableType_StoresInherit(string type)
    {
        StateSave state = new StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "X", Type = type, Value = null, SetsValue = true });

        state.SetValue("X", null, type);
        VariableSave added = state.SetValue("NewVariable", null, type);

        state.GetVariableSave("X")!.SetsValue.ShouldBeFalse();
        added.SetsValue.ShouldBeFalse();
        added.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("float?")]
    [InlineData("string")]
    [InlineData("SizeCategory")]
    [InlineData(null)]
    public void SetValue_NullOnNullableStringStateOrUnknownType_KeepsSetsValue(string? type)
    {
        StateSave state = new StateSave { Name = "Default" };

        VariableSave variable = state.SetValue("X", null, type);

        variable.SetsValue.ShouldBeTrue();
        variable.Value.ShouldBeNull();
    }

    [Fact]
    public void SetValue_NonNullValueOnInheritingVariable_SetsIt()
    {
        StateSave state = new StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = null, SetsValue = false });

        state.SetValue("X", 5f, "float");

        state.GetVariableSave("X")!.SetsValue.ShouldBeTrue();
        state.GetValue("X").ShouldBe(5f);
    }

    [Fact]
    public void SetValueExtension_NullOnEnumInstanceVariable_StoresInherit()
    {
        // The Variables tab's <None> combo entry writes null through this overload.
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        StateSave containerDefault = new StateSave { Name = "Default", ParentContainer = container };
        containerDefault.Variables.Add(new VariableSave { Name = "XUnits", Type = "PositionUnitType", Value = PositionUnitType.PixelsFromLeft, SetsValue = true });
        container.States.Add(containerDefault);
        ComponentSave hud = new ComponentSave { Name = "Hud", BaseType = "Container" };
        StateSave hudDefault = new StateSave { Name = "Default", ParentContainer = hud };
        hud.States.Add(hudDefault);
        InstanceSave panel = new InstanceSave { Name = "Panel", BaseType = "Container", ParentContainer = hud };
        hud.Instances.Add(panel);
        ObjectFinder.Self.GumProjectSave!.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave.Components.Add(hud);

        StateSaveExtensionMethods.SetValue(hudDefault, "Panel.XUnits", null, panel, "PositionUnitType");

        VariableSave written = hudDefault.GetVariableSave("Panel.XUnits")!;
        written.SetsValue.ShouldBeFalse();
        written.Value.ShouldBeNull();
    }

    [Fact]
    public void SetValueExtension_NullOnStateVariable_KeepsSetsValue()
    {
        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        StateSaveCategory size = new StateSaveCategory { Name = "SizeCategory" };
        size.States.Add(new StateSave { Name = "Big", ParentContainer = button });
        button.Categories.Add(size);
        ComponentSave hud = new ComponentSave { Name = "Hud", BaseType = "Container" };
        StateSave hudDefault = new StateSave { Name = "Default", ParentContainer = hud };
        hud.States.Add(hudDefault);
        InstanceSave okButton = new InstanceSave { Name = "OkButton", BaseType = "Button", ParentContainer = hud };
        hud.Instances.Add(okButton);
        hudDefault.Variables.Add(new VariableSave { Name = "OkButton.SizeCategoryState", Type = "SizeCategory", Value = "Big", SetsValue = true });
        ObjectFinder.Self.GumProjectSave!.Components.Add(button);
        ObjectFinder.Self.GumProjectSave.Components.Add(hud);

        StateSaveExtensionMethods.SetValue(hudDefault, "OkButton.SizeCategoryState", null, okButton, "SizeCategory");

        VariableSave written = hudDefault.GetVariableSave("OkButton.SizeCategoryState")!;
        written.SetsValue.ShouldBeTrue();
        written.Value.ShouldBeNull();
    }
}
