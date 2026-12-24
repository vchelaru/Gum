using System.ComponentModel.Composition;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Services;
using Gum.Commands;
using Gum.Diagnostics;
using Gum.Dialogs;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using TextureCoordinateSelectionPlugin;
using TextureCoordinateSelectionPlugin.Views;

namespace Gum.Avalonia.Plugins.TextureCoordinates;

/// <summary>
/// The Avalonia head's texture-coordinates tab: <see cref="TextureCoordinatePluginBase"/> with
/// <see cref="TextureCoordinateView"/> as its view.
/// </summary>
[Export(typeof(PluginBase))]
public class AvaloniaTextureCoordinatePlugin : TextureCoordinatePluginBase
{
    private readonly ICanvasRedrawScheduler _canvasRedrawScheduler;
    private readonly CanvasRenderErrorReporter _canvasRenderErrorReporter;
    private readonly AvaloniaModifierKeyState _modifierKeyState;

    [ImportingConstructor]
    public AvaloniaTextureCoordinatePlugin(
        ISelectedState selectedState,
        IWireframeCommands wireframeCommands,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        ITabManager tabManager,
        IHotkeyManager hotkeyManager,
        IProjectManager projectManager,
        IFileWatchManager fileWatchManager,
        IMessenger messenger,
        IThemingService themingService,
        ICanvasRedrawScheduler canvasRedrawScheduler,
        IPluginManager pluginManager,
        IWireframeObjectManager wireframeObjectManager,
        CanvasRenderErrorReporter canvasRenderErrorReporter,
        AvaloniaModifierKeyState modifierKeyState)
        : base(selectedState, wireframeCommands, undoManager, guiCommands, fileCommands, setVariableLogic,
            tabManager, hotkeyManager, projectManager, fileWatchManager, messenger, themingService, pluginManager, wireframeObjectManager)
    {
        _canvasRedrawScheduler = canvasRedrawScheduler;
        _canvasRenderErrorReporter = canvasRenderErrorReporter;
        _modifierKeyState = modifierKeyState;
    }

    /// <inheritdoc/>
    protected override ITextureCoordinateView CreateView()
    {
        TextureCoordinateView view = new TextureCoordinateView(_canvasRedrawScheduler, _modifierKeyState);
        view.CanvasErrorOccurred += _canvasRenderErrorReporter.Report;
        return view;
    }
}
