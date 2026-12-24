using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Services;
using Gum.Avalonia.Shell;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Clicks shorter than one canvas frame, and Shift let go before the frame, through the real window input,
/// canvas input adapter, cursor, modifier keys and <see cref="SelectionManager"/> (#9819).
/// </summary>
public class CanvasQuickClickTests
{
    [AvaloniaTheory]
    // F = canvas frame, D/U = left button down/up, S/s = Shift key down/up
    [InlineData("S F D F U F s F", "One,Two")]
    [InlineData("S F D U F s F", "One,Two")]
    [InlineData("S F D F U s F", "One,Two")]
    [InlineData("S D F U s F", "One,Two")]
    [InlineData("D F U F", "Two")]
    [InlineData("D U F", "Two")]
    [InlineData("S D U s F", "One,Two")]
    public void Click_OnTwo_WhileOneIsSelected(string script, string expected)
    {
        ComponentSave component = new ComponentSave { Name = "Check" };
        InstanceSave one = new InstanceSave { Name = "One", BaseType = "ColoredRectangle", ParentContainer = component };
        InstanceSave two = new InstanceSave { Name = "Two", BaseType = "ColoredRectangle", ParentContainer = component };
        component.Instances.Add(one);
        component.Instances.Add(two);
        GraphicalUiElement root = new GraphicalUiElement(new InvisibleRenderable()) { Name = "Check", Tag = component, Width = 300, Height = 300 };
        GraphicalUiElement Box(InstanceSave instance, float x) => new GraphicalUiElement(new InvisibleRenderable())
        {
            Name = instance.Name, Tag = instance, X = x, Y = 10, Width = 50, Height = 50, Parent = root, ElementGueContainingThis = root,
        };
        List<GraphicalUiElement> all = new List<GraphicalUiElement> { root, Box(one, 10), Box(two, 100) };

        List<InstanceSave> selected = new List<InstanceSave> { one };
        Mock<ISelectedState> state = new Mock<ISelectedState>();
        state.SetupGet(s => s.SelectedElement).Returns(component);
        state.SetupGet(s => s.SelectedInstances).Returns(() => selected);
        state.SetupSet(s => s.SelectedInstances = It.IsAny<IEnumerable<InstanceSave>>()).Callback<IEnumerable<InstanceSave>>(v => selected = v.ToList());
        state.SetupGet(s => s.SelectedInstance).Returns(() => selected.FirstOrDefault());
        state.SetupSet(s => s.SelectedInstance = It.IsAny<InstanceSave?>()).Callback<InstanceSave?>(v => selected = v == null ? new List<InstanceSave>() : new List<InstanceSave> { v });
        state.Setup(s => s.GetTopLevelElementStack()).Returns(() => new List<ElementWithState> { new ElementWithState(component) });

        Mock<IWireframeObjectManager> wireframe = new Mock<IWireframeObjectManager>();
        wireframe.SetupGet(w => w.AllIpsos).Returns(all);
        wireframe.Setup(w => w.IsRepresentation(It.IsAny<IPositionedSizedObject>())).Returns((IPositionedSizedObject i) => all.Contains(i));
        wireframe.Setup(w => w.GetSelectedRepresentations()).Returns(() => all.Where(g => selected.Contains(g.Tag)).ToArray());
        wireframe.Setup(w => w.GetRepresentation(It.IsAny<InstanceSave>(), It.IsAny<List<ElementWithState>>())).Returns((InstanceSave i, List<ElementWithState> _) => all.Single(g => g.Tag == i));

        AvaloniaModifierKeyState modifiers = new AvaloniaModifierKeyState();
        KeyCombination shift = KeyCombination.Shift();
        Mock<IHotkeyManager> hotkeys = new Mock<IHotkeyManager>();
        hotkeys.SetupGet(h => h.MultiSelect).Returns(shift);
        hotkeys.Setup(h => h.IsPressedInControl(It.Is<KeyCombination>(c => c.IsShiftDown && c.Key == null))).Returns(() => modifiers.IsShiftDown);
        Mock<IPreciseHitTester> hit = new Mock<IPreciseHitTester>();
        hit.Setup(h => h.HasCursorOver(It.IsAny<GraphicalUiElement>(), It.IsAny<float>(), It.IsAny<float>())).Returns((GraphicalUiElement g, float x, float y) => g.HasCursorOver(x, y));
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        SelectionManager manager = new SelectionManager(state.Object, Mock.Of<IUndoManager>(), Mock.Of<IContextMenuState>(), dialogs.Object, hotkeys.Object,
            wireframe.Object, Mock.Of<IGuiCommands>(), Mock.Of<IWireframeEditorFactory>(), Mock.Of<INineSliceCoordinateRefresher>(), hit.Object, Mock.Of<IMessenger>());

        Border canvas = new Border { Width = 300, Height = 200, Focusable = true, Background = global::Avalonia.Media.Brushes.Red };
        Window window = new Window { Width = 400, Height = 300, Content = new global::Avalonia.Controls.Canvas { Children = { canvas } } };
        AppWideWindowInput.RouteHotkeys(window, hotkeys.Object, modifiers);
        window.Show();
        window.UpdateLayout();
        canvas.Focus();
        InputLibrary.Cursor cursor = new InputLibrary.Cursor();
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(canvas, modifiers);
        cursor.Initialize(adapter, new CanvasDisplayScale());
        manager.Initialize(new Layer(), new Camera(), cursor, Mock.Of<ISelectionRectangleVisual>(), Mock.Of<IHighlightOutlineVisual>(), Mock.Of<IHighlightOverlayVisual>(), new CanvasDisplayScale());

        double time = 0;
        void Frame()
        {
            time += 1 / 30.0;
            adapter.HandlePointerSamples(() =>
            {
                cursor.Activity(time);
                manager.Activity(forceNoHighlight: false);
                manager.LateActivity();
            });
        }
        Point onTwo = new Point(125, 35);
        RawInputModifiers held = RawInputModifiers.None;
        window.MouseMove(onTwo);
        Frame();
        foreach (string step in script.Split(' '))
        {
            switch (step)
            {
                case "F": Frame(); break;
                case "D": window.MouseDown(onTwo, MouseButton.Left, held); break;
                case "U": window.MouseUp(onTwo, MouseButton.Left, held); break;
                case "S": held = RawInputModifiers.Shift; window.KeyPress(Key.LeftShift, held, PhysicalKey.ShiftLeft, null); break;
                case "s": held = RawInputModifiers.None; window.KeyRelease(Key.LeftShift, held, PhysicalKey.ShiftLeft, null); break;
            }
        }
        window.Close();
        dialogs.Invocations.Select(i => i.ToString()).ShouldBeEmpty();
        string.Join(",", selected.Select(i => i.Name)).ShouldBe(expected);
    }
}
