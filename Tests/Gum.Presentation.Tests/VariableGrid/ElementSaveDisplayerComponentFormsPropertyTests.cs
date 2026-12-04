using Microsoft.Extensions.DependencyInjection;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.PropertyGridHelpers;
using Gum.ToolStates;
using Moq;
using Moq.AutoMock;
using Shouldly;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>
/// #8477: a FormsProperty declared with Type="Component" (ListBox's FrameworkElementTemplate) shows as a
/// dropdown of the project's components, with an empty entry to clear it.
/// </summary>
public class ElementSaveDisplayerComponentFormsPropertyTests : BaseTestClass
{
    private readonly AutoMocker _mocker = new();
    private readonly ElementSaveDisplayer _displayer;
    private readonly GumProjectSave _project;

    public ElementSaveDisplayerComponentFormsPropertyTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);

        ObjectFinder.Self.GumProjectSave = _project;

        _mocker.Use(StandardElementsManager.Self);

        var typeManager = new Gum.Reflection.TypeManager();
        typeManager.Initialize();
        _mocker.Use(typeManager);

        _mocker.GetMock<IPluginManager>()
            .Setup(x => x.GetAttributesFor(It.IsAny<VariableSave>()))
            .Returns(new List<Attribute>());

        _mocker.Use<IVariableSaveLogic>(_mocker.CreateInstance<VariableSaveLogic>());

        _mocker.GetMock<IProjectState>()
            .Setup(x => x.GumProjectSave)
            .Returns(_project);

        _displayer = _mocker.CreateInstance<ElementSaveDisplayer>();
    }

    [Fact]
    public void GetCategories_ComponentTypedFormsProperty_ListsEmptyThenEveryComponent()
    {
        var behavior = new BehaviorSave { Name = "ListBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "FrameworkElementTemplate", Type = "Component" });
        _project.Behaviors.Add(behavior);

        var listBox = new ComponentSave { Name = "Controls/ListBox", BaseType = "Container" };
        listBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ListBoxBehavior" });
        var listBoxDefault = new StateSave { Name = "Default", ParentContainer = listBox };
        listBox.States.Add(listBoxDefault);
        _project.Components.Add(listBox);

        var itemRow = new ComponentSave { Name = "Controls/ItemRow", BaseType = "Container" };
        itemRow.States.Add(new StateSave { Name = "Default", ParentContainer = itemRow });
        _project.Components.Add(itemRow);

        _mocker.GetMock<ISelectedState>().Setup(x => x.SelectedStateSave).Returns(listBoxDefault);
        _mocker.GetMock<ISelectedState>().Setup(x => x.SelectedElement).Returns(listBox);

        var categories = _displayer.GetCategories(listBox, null, listBoxDefault, null);
        var entry = categories.SelectMany(c => c.Members).FirstOrDefault(m => m.Name == "FrameworkElementTemplate");

        entry.ShouldNotBeNull();
        entry.GetValueType(listBox).ShouldBe(typeof(string));
        entry.CustomOptions.ShouldNotBeNull();
        entry.CustomOptions.ShouldBe(new object[] { "", "Controls/ListBox", "Controls/ItemRow" });
    }

    [Fact]
    public void GetTypeConverter_ComponentTypedVariable_ListsEmptyThenEveryComponent()
    {
        // Without the Component branch the type falls through to ITypeManager, which cannot resolve "Component".
        var typeManager = new Gum.Reflection.TypeManager();
        typeManager.Initialize();
        Gum.Services.Locator.Register(new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddSingleton<Gum.Reflection.ITypeManager>(typeManager).BuildServiceProvider());
        var itemRow = new ComponentSave { Name = "Controls/ItemRow", BaseType = "Container" };
        _project.Components.Add(itemRow);
        var screen = new ScreenSave { Name = "MainScreen" };
        var variable = new VariableSave { Name = "ListBoxInstance.FrameworkElementTemplate", Type = "Component", Value = "Controls/ItemRow" };

        var converter = Should.NotThrow(() => variable.GetTypeConverter(screen));

        var values = converter.GetStandardValues(null);
        values.ShouldNotBeNull("a Component variable lists the project's components");
        values.Cast<object>().ShouldBe(new object[] { "", "Controls/ItemRow" });
    }
}
