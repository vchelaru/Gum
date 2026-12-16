using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Avalonia;
using Gum.Avalonia.Plugins.States;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ViewModels;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The Default state and a category sit at the same tree level, so their icons share one column,
/// whether or not some category has a color dot.
/// </summary>
public class StateTreeIconAlignmentTests
{
    [AvaloniaFact]
    public void DefaultAndCategoryIcons_LineUp_WithAndWithoutAColoredCategory()
    {
        ComponentSave component = new ComponentSave { Name = "Screen1" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory players = new StateSaveCategory { Name = "NumberOfPlayers" };
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        component.Categories.Add(players);
        component.Categories.Add(size);
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(x => x.SelectedStateContainer).Returns(component);
        Mock<IStateTreeViewRightClickService> rightClick = new Mock<IStateTreeViewRightClickService>();
        rightClick.SetupGet(x => x.MenuItems).Returns(System.Array.Empty<ContextMenuItemViewModel>());
        StateTreeViewModel viewModel = new StateTreeViewModel(rightClick.Object, selectedState.Object, Mock.Of<IDialogService>());
        viewModel.RefreshTo(component, selectedState.Object, new ObjectFinder());
        StateTreeKeyboardHandler keyboard = new StateTreeKeyboardHandler(
            rightClick.Object, Mock.Of<IHotkeyManager>(), selectedState.Object, Mock.Of<Gum.Logic.ICopyPasteLogic>());
        Window window = new Window { Width = 300, Height = 400, Content = new AvaloniaStateTreeView(viewModel, rightClick.Object, keyboard) };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        double defaultX = IconX(window, "Default");
        double playersX = IconX(window, "NumberOfPlayers");
        playersX.ShouldBe(defaultX, 0.5, "No category has a color, so no dot slot should push the category icon right.");

        size.ColorName = "Teal";
        viewModel.RefreshTo(component, selectedState.Object, new ObjectFinder());
        Dispatcher.UIThread.RunJobs();

        double coloredDefaultX = IconX(window, "Default");
        double coloredPlayersX = IconX(window, "NumberOfPlayers");
        double coloredSizeX = IconX(window, "Size");
        coloredPlayersX.ShouldBe(coloredSizeX, 0.5, "Colored and uncolored categories share the dot slot.");
        coloredDefaultX.ShouldBe(coloredSizeX, 0.5, "The Default state reserves the same slot as the categories.");
        coloredSizeX.ShouldBeGreaterThan(defaultX, "A colored category makes room for its dot.");

        size.ColorName = null;
        viewModel.RefreshTo(component, selectedState.Object, new ObjectFinder());
        Dispatcher.UIThread.RunJobs();

        IconX(window, "NumberOfPlayers").ShouldBe(defaultX, 0.5, "Clearing the last color drops the slot again.");
        IconX(window, "Default").ShouldBe(defaultX, 0.5);
        window.Close();
    }

    private static double IconX(Window window, string title)
    {
        TreeViewItem item = window.GetVisualDescendants().OfType<TreeViewItem>()
            .First(t => (t.DataContext as StateTreeViewItem)?.Title == title);
        // The row's first icon is the category/state icon (column 1).
        FluentIcon icon = item.GetVisualDescendants().OfType<FluentIcon>()
            .First(i => Grid.GetColumn(i) == 1);
        return icon.TranslatePoint(new Point(0, 0), window)!.Value.X;
    }
}
