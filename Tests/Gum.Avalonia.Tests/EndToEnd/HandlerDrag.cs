using System.Drawing;
using System.Numerics;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Services;
using Gum.Undo;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Gum.Wireframe.Editors.Visuals;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Drags the selection with the canvas's own input handlers over the head's real services, with no canvas and so on any
/// machine. The cursor, the handle under it and the drawn objects are stand-ins.
/// </summary>
internal sealed class HandlerDrag : IDisposable
{
    private readonly Mock<IGumCursorState> _cursor = new Mock<IGumCursorState>();
    private readonly Mock<IResizeHandlesVisual> _resizeHandles = new Mock<IResizeHandlesVisual>();
    private readonly Mock<IRotationHandleVisual> _rotationHandle = new Mock<IRotationHandleVisual>();
    private readonly EditorContext _context;
    private readonly IUndoManager _undoManager;
    private readonly SystemManagers? _previousManagers = SystemManagers.Default;

    /// <summary>Takes the currently selected instances, or the selected element when there are none, drawn inside a horizontally flipped parent when asked.</summary>
    public HandlerDrag(bool restrictToUnitValues = false, bool isParentFlipped = false)
    {
        // A polygon's outline needs managers to be created and to change its points.
        SystemManagers.Default = new SystemManagers { Renderer = new Renderer(), ShapeManager = new ShapeManager() };
        SystemManagers.Default.ShapeManager.Managers = SystemManagers.Default;
        SystemManagers.Default.Renderer.AddLayer();

        IServiceProvider services = TestAppBuilder.Services;
        ISelectedState selectedState = services.GetRequiredService<ISelectedState>();
        Mock<IWireframeObjectManager> wireframe = new Mock<IWireframeObjectManager>();
        wireframe.Setup(manager => manager.LayoutWithoutSnapping()).Returns(Mock.Of<IDisposable>());
        _undoManager = services.GetRequiredService<IUndoManager>();
        GraphicalUiElement root = new GraphicalUiElement(new InvisibleRenderable { FlipHorizontal = isParentFlipped }) { Width = 800, Height = 600 };
        wireframe.SetupGet(manager => manager.RootGue).Returns(root);
        List<GraphicalUiElement> selected = new List<GraphicalUiElement>();
        List<InstanceSave> selectedInstances = selectedState.SelectedInstances.ToList();
        if (selectedInstances.Count == 0)
        {
            root.Tag = selectedState.SelectedElement;
            SetVariables(root, "", selectedState.SelectedStateSave!);
            selected.Add(root);
            wireframe.Setup(manager => manager.GetRepresentation(selectedState.SelectedElement!)).Returns(root);
        }
        IEnumerable<InstanceSave> others = selectedState.SelectedElement?.Instances.Except(selectedInstances) ?? Enumerable.Empty<InstanceSave>();
        foreach (InstanceSave instance in selectedInstances.Concat(others))
        {
            GraphicalUiElement visual = CreateVisual(instance, selectedState.SelectedStateSave!);
            root.Children.Add(visual);
            if (selectedInstances.Contains(instance))
            {
                selected.Add(visual);
            }
            wireframe.Setup(manager => manager.GetRepresentation(instance, It.IsAny<List<ElementWithState>?>())).Returns(visual);
        }

        Mock<ISelectionManager> selection = new Mock<ISelectionManager>();
        selection.SetupGet(manager => manager.SelectedGues).Returns(selected);
        selection.SetupGet(manager => manager.SelectedGue).Returns(selected.FirstOrDefault());
        selection.SetupGet(manager => manager.HasSelection).Returns(true);
        selection.SetupGet(manager => manager.IsOverBody).Returns(true);
        _cursor.SetupGet(cursor => cursor.PrimaryDown).Returns(true);
        _resizeHandles.SetupGet(handles => handles.Visible).Returns(true);
        _resizeHandles.SetupGet(handles => handles.HandlesWidth).Returns(() => selected[0].AbsoluteWidth);
        _resizeHandles.SetupGet(handles => handles.HandlesHeight).Returns(() => selected[0].AbsoluteHeight);
        _rotationHandle.SetupGet(handle => handle.HandleVisible).Returns(true);
        _rotationHandle.Setup(handle => handle.HandleHasCursorOver(It.IsAny<float>(), It.IsAny<float>())).Returns(true);

        _context = new EditorContext(selectedState, selection.Object, 
            ActivatorUtilities.CreateInstance<ElementCommands>(services, wireframe.Object),
            services.GetRequiredService<IGuiCommands>(), services.GetRequiredService<IFileCommands>(),
            services.GetRequiredService<ISetVariableLogic>(), _undoManager,
            services.GetRequiredService<IVariableInCategoryPropagationLogic>(), services.GetRequiredService<IHotkeyManager>(),
            wireframe.Object, services.GetRequiredService<IUiSettingsService>(), new Layer(), Color.White, Color.White, new Camera(),
            _cursor.Object, services.GetRequiredService<IPluginManager>(), new CanvasDisplayScale())
        {
            RestrictToUnitValues = restrictToUnitValues,
        };
        _context.SelectedObjects.AddRange(selected);
    }

    /// <summary>Runs after the push, before the first step of a drag.</summary>
    public Action? BeforeSteps { get; set; }

    /// <summary>Runs after each step of a drag, before the release.</summary>
    public Action? AfterStep { get; set; }

    /// <summary>Whether the drag ends by putting back the state from the push, as Esc does, and not by a release.</summary>
    public bool IsCanceled { get; init; }

    /// <summary>The drawn stand-in of an instance of the selected element.</summary>
    public GraphicalUiElement VisualOf(string instanceName) =>
        _context.WireframeObjectManager.RootGue!.Children!.OfType<GraphicalUiElement>().Single(visual => visual.Name == instanceName);

    /// <inheritdoc/>
    public void Dispose() => SystemManagers.Default = _previousManagers!;

    /// <summary>Drags the body through <paramref name="offsets"/>, each relative to the push, and releases.</summary>
    public void Move(params (float X, float Y)[] offsets) => Drag(new MoveInputHandler(_context), offsets);

    /// <summary>Drags a resize handle.</summary>
    public void Resize(ResizeSide side, params (float X, float Y)[] offsets)
    {
        SetSide(side);
        Drag(new ResizeInputHandler(_context, _resizeHandles.Object), offsets);
    }

    /// <summary>Drags a handle on a polygon's bounding box.</summary>
    public void ScalePolygon(ResizeSide side, params (float X, float Y)[] offsets)
    {
        SetSide(side);
        Drag(new PolygonScaleInputHandler(_context, _resizeHandles.Object), offsets);
    }

    /// <summary>Drags the rotation handle, which starts level with the object's origin and right of it.</summary>
    public void Rotate(params (float X, float Y)[] offsets)
    {
        GraphicalUiElement selected = _context.SelectedObjects[0];
        Drag(new RotationInputHandler(_context, _rotationHandle.Object), offsets, selected.AbsoluteX + 100, selected.AbsoluteY);
    }

    private static GraphicalUiElement CreateVisual(InstanceSave instance, StateSave state)
    {
        IRenderable renderable = new InvisibleRenderable();
        if (state.GetVariableListRecursive($"{instance.Name}.Points")?.ValueAsIList is List<Vector2> points)
        {
            LinePolygon polygon = new LinePolygon();
            polygon.SetPoints(points);
            renderable = polygon;
        }
        GraphicalUiElement visual = new GraphicalUiElement(renderable) { Tag = instance, Name = instance.Name };
        SetVariables(visual, instance.Name + ".", state);
        return visual;
    }

    private static void SetVariables(GraphicalUiElement visual, string prefix, StateSave state)
    {
        foreach (string name in new[] { "X", "Y", "Width", "Height", "Rotation", "XUnits", "YUnits", "WidthUnits", "HeightUnits" })
        {
            // A polygon has no size.
            if (state.GetValueRecursive(prefix + name) is { } value)
            {
                visual.SetProperty(name, value);
            }
        }
    }

    private void SetSide(ResizeSide side) =>
        _resizeHandles.Setup(handles => handles.GetSideOver(It.IsAny<float>(), It.IsAny<float>())).Returns(side);

    private void Drag(InputHandlerBase handler, (float X, float Y)[] offsets, float startX = 0, float startY = 0)
    {
        (float x, float y) = (startX, startY);
        _cursor.SetupGet(cursor => cursor.X).Returns(() => x);
        _cursor.SetupGet(cursor => cursor.Y).Returns(() => y);
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(true);
        handler.UpdateHover(x, y);
        _context.GrabbedState.HandlePush();
        handler.HandlePush(x, y).ShouldBeTrue();
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(false);
        BeforeSteps?.Invoke();
        foreach ((float offsetX, float offsetY) in offsets)
        {
            (float changeX, float changeY) = (startX + offsetX - x, startY + offsetY - y);
            (x, y) = (startX + offsetX, startY + offsetY);
            _cursor.SetupGet(cursor => cursor.XChange).Returns(changeX);
            _cursor.SetupGet(cursor => cursor.YChange).Returns(changeY);
            handler.HandleDrag();
            AfterStep?.Invoke();
        }
        if (IsCanceled)
        {
            _context.GrabbedState.RestoreStates();
            return;
        }
        handler.HandleRelease();
        _undoManager.RecordUndo();
    }
}
