using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8477: a Component-typed variable (ListBox's FrameworkElementTemplate) naming a component the project does not
/// have is GUM0049, the error that stands in for a deleted template component; an existing one is not an error.
/// </summary>
public class MissingComponentVariableErrorTests : BaseTestClass
{
    private ScreenSave CreateScreen(string templateValue)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ListBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "FrameworkElementTemplate", Type = "Component" });
        Project.Behaviors.Add(behavior);

        ComponentSave listBox = new ComponentSave { Name = "Controls/ListBox", BaseType = "Container" };
        listBox.States.Add(new StateSave { Name = "Default", ParentContainer = listBox });
        listBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ListBoxBehavior" });
        Project.Components.Add(listBox);

        ComponentSave itemRow = new ComponentSave { Name = "ItemRow", BaseType = "Container" };
        itemRow.States.Add(new StateSave { Name = "Default", ParentContainer = itemRow });
        Project.Components.Add(itemRow);

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "ListBoxInstance", BaseType = "Controls/ListBox", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "ListBoxInstance.FrameworkElementTemplate", Type = "Component", Value = templateValue, SetsValue = true
        });
        Project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = Project;
        return screen;
    }

    [Fact]
    public void GetErrorsFor_TemplateNamingAMissingComponent_ReportsGum0049()
    {
        ScreenSave screen = CreateScreen("DeletedRow");

        var errors = new HeadlessErrorChecker(new Moq.Mock<ITypeResolver>().Object).GetErrorsFor(screen, Project);

        var error = errors.Single(item => item.Code == "GUM0049");
        error.Message.ShouldContain("DeletedRow");
        errors.ShouldNotContain(item => item.Code == "GUM0028");
    }

    [Fact]
    public void GetErrorsFor_TemplateNamingAnExistingOrNoComponent_ReportsNothing()
    {
        ScreenSave screen = CreateScreen("ItemRow");
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "ListBoxInstance.ToolTip", Type = "string", Value = "Nope", SetsValue = true });

        var errors = new HeadlessErrorChecker(new Moq.Mock<ITypeResolver>().Object).GetErrorsFor(screen, Project);

        errors.ShouldNotContain(item => item.Code == "GUM0049" || item.Code == "GUM0028");
    }
}
