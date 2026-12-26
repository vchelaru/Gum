using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.AlignmentButtons;
using Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>What each button of the Alignment tab writes, with a dock margin of 5.</summary>
public class AlignmentButtonValuesTests
{
    [Theory]
    [InlineData(nameof(AlignmentViewModel.TopLeftButton_Click), "X=5 XOrigin=Left XUnits=PixelsFromLeft Y=5 YOrigin=Top YUnits=PixelsFromTop")]
    [InlineData(nameof(AlignmentViewModel.TopButton_Click), "X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=5 YOrigin=Top YUnits=PixelsFromTop")]
    [InlineData(nameof(AlignmentViewModel.TopRightButton_Click), "X=-5 XOrigin=Right XUnits=PixelsFromRight Y=5 YOrigin=Top YUnits=PixelsFromTop")]
    [InlineData(nameof(AlignmentViewModel.MiddleLeftButton_Click), "X=5 XOrigin=Left XUnits=PixelsFromLeft Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.MiddleMiddleButton_Click), "X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.MiddleRightButton_Click), "X=-5 XOrigin=Right XUnits=PixelsFromRight Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.BottomLeftButton_Click), "X=5 XOrigin=Left XUnits=PixelsFromLeft Y=-5 YOrigin=Bottom YUnits=PixelsFromBottom")]
    [InlineData(nameof(AlignmentViewModel.BottomMiddleButton_Click), "X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=-5 YOrigin=Bottom YUnits=PixelsFromBottom")]
    [InlineData(nameof(AlignmentViewModel.BottomRightButton_Click), "X=-5 XOrigin=Right XUnits=PixelsFromRight Y=-5 YOrigin=Bottom YUnits=PixelsFromBottom")]
    [InlineData(nameof(AlignmentViewModel.AnchorCenterHorizontally_Click), "X=0 XOrigin=Center XUnits=PixelsFromCenterX")]
    [InlineData(nameof(AlignmentViewModel.AnchorCenterVertically_Click), "Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.DockTopButton_Click), "Width=-10 WidthUnits=RelativeToParent X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=5 YOrigin=Top YUnits=PixelsFromTop")]
    [InlineData(nameof(AlignmentViewModel.DockLeftButton_Click), "Height=-10 HeightUnits=RelativeToParent X=5 XOrigin=Left XUnits=PixelsFromLeft Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.DockFillButton_Click), "Height=-10 HeightUnits=RelativeToParent Width=-10 WidthUnits=RelativeToParent X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.DockRightButton_Click), "Height=-10 HeightUnits=RelativeToParent X=-5 XOrigin=Right XUnits=PixelsFromRight Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.DockBottomButton_Click), "Width=-10 WidthUnits=RelativeToParent X=0 XOrigin=Center XUnits=PixelsFromCenterX Y=-5 YOrigin=Bottom YUnits=PixelsFromBottom")]
    [InlineData(nameof(AlignmentViewModel.DockFillHorizontallyButton_Click), "Width=-10 WidthUnits=RelativeToParent X=0 XOrigin=Center XUnits=PixelsFromCenterX")]
    [InlineData(nameof(AlignmentViewModel.DockFillVerticallyButton_Click), "Height=-10 HeightUnits=RelativeToParent Y=0 YOrigin=Center YUnits=PixelsFromCenterY")]
    [InlineData(nameof(AlignmentViewModel.SizeToChildren_Click), "Height=10 HeightUnits=RelativeToChildren Width=10 WidthUnits=RelativeToChildren")]
    public void Button_WritesItsValues(string button, string expected)
    {
        ComponentSave element = new ComponentSave { Name = "Card" };
        InstanceSave instance = new InstanceSave { Name = "Panel", ParentContainer = element };
        element.Instances.Add(instance);
        StateSave state = new StateSave { ParentContainer = element };
        element.States.Add(state);
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(item => item.SelectedInstances).Returns(new[] { instance });
        selectedState.Setup(item => item.SelectedElement).Returns(element);
        selectedState.Setup(item => item.SelectedStateSave).Returns(state);
        CommonControlLogic logic = new CommonControlLogic(selectedState.Object, Mock.Of<IWireframeCommands>(), Mock.Of<IGuiCommands>(),
            Mock.Of<IFileCommands>(), Mock.Of<ISetVariableLogic>(), Mock.Of<IPluginManager>());
        AlignmentViewModel viewModel = new AlignmentViewModel(logic, selectedState.Object, Mock.Of<IUndoManager>(),
            Mock.Of<IStateEditingIndicatorService>(), Mock.Of<IOutputManager>()) { DockMarginText = "5" };

        typeof(AlignmentViewModel).GetMethod(button)!.Invoke(viewModel, null);

        string written = string.Join(" ", state.Variables.OrderBy(item => item.Name)
            .Select(item => $"{item.Name.Replace("Panel.", "")}={item.Value}"))
            // The obsolete name of the same value, which ToString picks.
            .Replace("RelativeToContainer", "RelativeToParent");
        written.ShouldBe(expected);
    }
}
