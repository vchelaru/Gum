using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Panels;
using Gum.Avalonia.Tests.Harness;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.Undos;
using Gum.ToolStates;
using Gum.Undo;
using Moq;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The History tab after edits to two components, one of them an edit that changed both, with Card selected, at base
/// font sizes 9, 12, 16 and 24.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class HistoryTabScreenshotTests
{
    [Fact]
    public void HistoryTab() => PrScreenshot.Run(() =>
    {
        ElementSave? selected = null;
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(x => x.SelectedElement).Returns(() => selected);
        selectedState.Setup(x => x.SelectedStateSave).Returns(() => selected?.DefaultState);
        GumProjectSave project = new GumProjectSave();
        Mock<IReferenceFinderProjectProvider> projectProvider = new Mock<IReferenceFinderProjectProvider>();
        projectProvider.Setup(x => x.GumProjectSave).Returns(project);
        UndoManager undoManager = new UndoManager(selectedState.Object, new Mock<IUndoRenameLogic>().Object,
            new Mock<IGuiCommands>().Object, new Mock<IFileCommands>().Object, new Mock<IMessenger>().Object,
            new Mock<IUndoPluginNotifier>().Object, new Mock<IAnimationUndoProvider>().Object, projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        ComponentSave card = AddComponent(project, "Card");
        ComponentSave button = AddComponent(project, "Button");
        void Select(ElementSave element)
        {
            selected = element;
            undoManager.RecordState();
        }

        Select(card);
        using (undoManager.RequestLock())
        {
            card.DefaultState.SetValue("X", 10f, "float");
        }
        Select(button);
        using (undoManager.RequestLock())
        {
            button.DefaultState.SetValue("Width", 120f, "float");
        }
        using (undoManager.RequestLock(card))
        {
            button.DefaultState.SetValue("Height", 40f, "float");
            card.DefaultState.SetValue("Height", 40f, "float");
        }
        Select(card);
        using (undoManager.RequestLock())
        {
            card.DefaultState.SetValue("Y", 5f, "float");
        }

        UndosViewModel viewModel = new UndosViewModel(selectedState.Object, undoManager, new UndoContext(undoManager));
        undoManager.BroadcastUndosChanged();
        HistoryTabView view = new HistoryTabView { DataContext = viewModel };
        using ScreenshotWindow window = PrScreenshot.Show(view, 520, 200, ThemeVariant.Dark);
        Dispatcher.UIThread.RunJobs();
        PrScreenshot.SaveContactSheet(window.Window, "history-tab");
    });

    private static ComponentSave AddComponent(GumProjectSave project, string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }
}
