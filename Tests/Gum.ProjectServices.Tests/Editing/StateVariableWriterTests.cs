using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class StateVariableWriterTests : BaseTestClass
{
    [Fact]
    public void SetVariable_UnsetInstanceVariable_TakesTheTypeFromTheRootStandard()
    {
        Project.StandardElements.Single(item => item.Name == "Text").DefaultState!.Variables
            .Add(new VariableSave { Name = "FontSize", Type = "int", Value = 18 });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave counter = new InstanceSave { Name = "Counter1", BaseType = "Text", ParentContainer = hud };
        hud.Instances.Add(counter);
        StateVariableWriter writer = new StateVariableWriter();

        writer.ResolveVariableType(hud, hud.DefaultState!, "Counter1.FontSize").ShouldBe("int");
        writer.SetVariable(hud, hud.DefaultState!, "Counter1.FontSize", 30, counter, fallbackType: null);

        VariableSave written = hud.DefaultState!.GetVariableSave("Counter1.FontSize")!;
        written.Value.ShouldBe(30);
        written.Type.ShouldBe("int");
    }

    [Fact]
    public void SetVariable_ExposedVariableInANamedState_KeepsTheExposedName()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.Instances.Add(new InstanceSave { Name = "Counter1", BaseType = "Text", ParentContainer = hud });
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Counter1.Text", Type = "string", ExposedAsName = "Counter1Text", SetsValue = false });
        StateSave big = new StateSave { Name = "Big", ParentContainer = hud };
        hud.States.Add(big);

        new StateVariableWriter().SetVariable(hud, big, "Counter1.Text", "Hi", hud.Instances[0], fallbackType: null);

        big.GetVariableSave("Counter1.Text")!.ExposedAsName.ShouldBe("Counter1Text");
    }

    [Fact]
    public void SetVariable_FilePathWithBackslashes_IsStoredWithForwardSlashes()
    {
        // gumcli edit setVariable writes through this; a path typed on Windows uses backslashes.
        StandardElementSave? sprite = Project.StandardElements.SingleOrDefault(item => item.Name == "Sprite");
        if (sprite == null)
        {
            sprite = new StandardElementSave { Name = "Sprite" };
            sprite.States.Add(new StateSave { Name = "Default", ParentContainer = sprite });
            Project.StandardElements.Add(sprite);
        }
        sprite.DefaultState!.Variables.RemoveAll(item => item.Name == "SourceFile");
        sprite.DefaultState!.Variables.Add(new VariableSave { Name = "SourceFile", Type = "string", IsFile = true });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave icon = new InstanceSave { Name = "Icon", BaseType = "Sprite", ParentContainer = hud };
        hud.Instances.Add(icon);

        new StateVariableWriter().SetVariable(hud, hud.DefaultState!, "Icon.SourceFile", "Images\\Hero.png", icon, fallbackType: null);

        hud.DefaultState!.GetVariableSave("Icon.SourceFile")!.Value.ShouldBe("Images/Hero.png");
    }

    [Fact]
    public void SetVariable_NullOnAnEnumVariable_LeavesItInheriting()
    {
        // #7662: the Variables tab's <None> combo entry writes null; on an enum it means "inherit".
        Project.StandardElements.Single(item => item.Name == "Text").DefaultState!.Variables
            .Add(new VariableSave { Name = "HorizontalAlignment", Type = "HorizontalAlignment", Value = global::RenderingLibrary.Graphics.HorizontalAlignment.Left });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave label = EditingTestProject.AddInstance(hud, "Label", "Text");
        hud.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Label.HorizontalAlignment", Type = "HorizontalAlignment", Value = global::RenderingLibrary.Graphics.HorizontalAlignment.Center, SetsValue = true
        });

        new StateVariableWriter().SetVariable(hud, hud.DefaultState!, "Label.HorizontalAlignment", null, label, fallbackType: null);

        VariableSave written = hud.DefaultState!.GetVariableSave("Label.HorizontalAlignment")!;
        written.Value.ShouldBeNull();
        written.SetsValue.ShouldBeFalse();
    }

    // #9470: the tool's rows write through this with no fallback type, and gumcli edit stores the declared type.
    [Theory]
    [InlineData("double", 10.0)]
    [InlineData("double?", 10.0)]
    [InlineData("int?", 3)]
    [InlineData("Orientation?", global::Gum.Forms.Controls.Orientation.Horizontal)]
    [InlineData("Component", "Hud")]
    public void SetVariable_UnsetFormsProperty_TakesTheTypeItsBehaviorDeclares(string declaredType, object value)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ControlBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "Setting", Type = declaredType });
        Project.Behaviors.Add(behavior);
        ComponentSave control = EditingTestProject.AddComponent(Project, "Control");
        control.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ControlBehavior" });
        ComponentSave derived = EditingTestProject.AddComponent(Project, "Derived", "Control");
        ComponentSave twiceDerived = EditingTestProject.AddComponent(Project, "TwiceDerived", "Derived");
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave instance = EditingTestProject.AddInstance(hud, "Inner", "TwiceDerived");
        StateSave categoryState = EditingTestProject.AddCategory(hud, "Sizes", "Big").States[0];
        StateVariableWriter writer = new StateVariableWriter();

        writer.SetVariable(twiceDerived, twiceDerived.DefaultState!, "Setting", value, null, fallbackType: null);
        writer.SetVariable(hud, categoryState, "Inner.Setting", value, instance, fallbackType: null);

        twiceDerived.DefaultState!.GetVariableSave("Setting")!.Type.ShouldBe(declaredType);
        categoryState.GetVariableSave("Inner.Setting")!.Type.ShouldBe(declaredType);
        categoryState.GetVariableSave("Inner.Setting")!.Value.ShouldBe(value);
    }

    [Theory]
    [InlineData("Orientation", global::Gum.Forms.Controls.Orientation.Horizontal)]
    [InlineData("double?", 5.0)]
    public void SetVariable_ExposedFormsPropertyInACategoryState_HasTheDeclaredType(string declaredType, object value)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ControlBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "Setting", Type = declaredType });
        Project.Behaviors.Add(behavior);
        ComponentSave control = EditingTestProject.AddComponent(Project, "Control");
        control.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ControlBehavior" });
        ComponentSave wrapper = EditingTestProject.AddComponent(Project, "Wrapper");
        EditingTestProject.AddInstance(wrapper, "Inner", "Control");
        wrapper.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.Setting", Type = declaredType, ExposedAsName = "InnerSetting" });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave instance = EditingTestProject.AddInstance(hud, "Wrapped", "Wrapper");
        StateSave categoryState = EditingTestProject.AddCategory(hud, "Sizes", "Big").States[0];

        new StateVariableWriter().SetVariable(hud, categoryState, "Wrapped.InnerSetting", value, instance, fallbackType: null);

        categoryState.GetVariableSave("Wrapped.InnerSetting")!.Type.ShouldBe(declaredType);
    }

    [Fact]
    public void SetValue_DoubleThatNothingDeclares_IsStoredAsDouble()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");

        hud.DefaultState!.SetValue("Speed", 1.5, instanceSave: null);

        hud.DefaultState!.GetVariableSave("Speed")!.Type.ShouldBe("double");
    }

    [Theory]
    [InlineData("double")]
    [InlineData("System.Double")]
    public void SetVariable_NullOnADouble_LeavesItInheriting_UnderEitherStoredName(string storedType)
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Speed", Type = storedType, Value = 2.0, SetsValue = true });

        new StateVariableWriter().SetVariable(hud, hud.DefaultState!, "Speed", null, null, fallbackType: null);

        hud.DefaultState!.GetVariableSave("Speed")!.SetsValue.ShouldBeFalse();
    }

    // A base type change removes the values whose variable the new type does not define.
    [Fact]
    public void GetIfVariableIsDefinedByType_ADoubleStoredAsSystemDouble_IsDefined()
    {
        ComponentSave control = EditingTestProject.AddComponent(Project, "Control");
        control.DefaultState!.Variables.Add(new VariableSave { Name = "Speed", Type = "double", Value = 2.0, SetsValue = true, IsCustomVariable = true });

        new VariableDefinedByTypeLogic().GetIfVariableIsDefinedByType("Speed", "System.Double", control).ShouldBeTrue();
    }
}
