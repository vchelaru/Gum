using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Moq;
using Moq.AutoMock;
using Shouldly;

namespace Gum.Presentation.Tests.Logic;

/// <summary>
/// #8477: a variable whose type is Component (ListBox's FrameworkElementTemplate FormsProperty) holds a component
/// name, so renaming or deleting that component finds it like a ContainedType value, in any state.
/// </summary>
public class ComponentVariableReferenceTests : BaseTestClass
{
    private readonly ReferenceFinder _referenceFinder;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _itemRow;
    private readonly ScreenSave _screen;
    private readonly StateSave _categoryState;

    public ComponentVariableReferenceTests()
    {
        AutoMocker mocker = new AutoMocker();
        _project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = _project;
        mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(_project);
        _referenceFinder = mocker.CreateInstance<ReferenceFinder>();

        BehaviorSave behavior = new BehaviorSave { Name = "ListBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "FrameworkElementTemplate", Type = "Component" });
        _project.Behaviors.Add(behavior);

        ComponentSave listBox = new ComponentSave { Name = "Controls/ListBox", BaseType = "Container" };
        listBox.States.Add(new StateSave { Name = "Default", ParentContainer = listBox });
        listBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ListBoxBehavior" });
        _project.Components.Add(listBox);

        _itemRow = new ComponentSave { Name = "ItemRow", BaseType = "Container" };
        _itemRow.States.Add(new StateSave { Name = "Default", ParentContainer = _itemRow });
        _project.Components.Add(_itemRow);

        _screen = new ScreenSave { Name = "MainScreen" };
        _screen.States.Add(new StateSave { Name = "Default", ParentContainer = _screen });
        _screen.Instances.Add(new InstanceSave { Name = "ListBoxInstance", BaseType = "Controls/ListBox", ParentContainer = _screen });
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        _categoryState = new StateSave { Name = "Compact", ParentContainer = _screen };
        category.States.Add(_categoryState);
        _screen.Categories.Add(category);
        _project.Screens.Add(_screen);
    }

    [Fact]
    public void GetReferencesToElement_TemplateValueInACategoryState_IsFoundThroughTheDeclaration()
    {
        // The stored variable carries no type; the FormsProperty declaration on the instance's component says Component.
        VariableSave template = new VariableSave { Name = "ListBoxInstance.FrameworkElementTemplate", Value = "ItemRow", SetsValue = true };
        _categoryState.Variables.Add(template);

        ElementReferences changes = _referenceFinder.GetReferencesToElement(_itemRow, elementName: "ItemRow");

        changes.ComponentVariableReferences.ShouldBe(new[] { ((ElementSave)_screen, template) });
        changes.GetDeleteImpactDetails().ShouldContain("ListBoxInstance.FrameworkElementTemplate in MainScreen");
    }

    [Fact]
    public void GetReferencesToElement_StringVariableWithTheSameValue_IsNotAReference()
    {
        _screen.DefaultState!.Variables.Add(new VariableSave { Name = "ListBoxInstance.ToolTip", Type = "string", Value = "ItemRow", SetsValue = true });

        ElementReferences changes = _referenceFinder.GetReferencesToElement(_itemRow, elementName: "ItemRow");

        changes.ComponentVariableReferences.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyElementReferences_RenamedTemplateComponent_UpdatesTheValue()
    {
        VariableSave template = new VariableSave { Name = "ListBoxInstance.FrameworkElementTemplate", Value = "ItemRow", SetsValue = true };
        _categoryState.Variables.Add(template);
        ElementReferences changes = _referenceFinder.GetReferencesToElement(_itemRow, elementName: "ItemRow");
        _itemRow.Name = "Rows/ItemRow";
        HashSet<ElementSave> changed = new HashSet<ElementSave>();

        new Gum.ProjectServices.Editing.RenameReferenceApplier().ApplyElementReferences(changes, _itemRow, "ItemRow", changed);

        template.Value.ShouldBe("Rows/ItemRow");
        changed.ShouldContain(_screen);
    }

    [Fact]
    public void DisplayReferencesDialog_TemplateValueInACategoryState_IsListed()
    {
        // The tool saves the template with Type "string"; only the FormsProperty declaration says Component.
        VariableSave template = new VariableSave { Name = "ListBoxInstance.FrameworkElementTemplate", Type = "string", Value = "ItemRow", SetsValue = true };
        _categoryState.Variables.Add(template);
        Gum.Dialogs.DisplayReferencesDialog dialog = new Gum.Dialogs.DisplayReferencesDialog(new Mock<Gum.ToolStates.ISelectedState>().Object);

        dialog.ElementSave = _itemRow;

        TypedElementReference reference = dialog.References.Single(item => item.ReferencingObject == template);
        reference.ReferenceType.ShouldBe(ReferenceType.ComponentVariable);
        reference.OwnerOfReferencingObject.ShouldBe(_screen);
        reference.StateSave.ShouldBe(_categoryState);
    }
}
