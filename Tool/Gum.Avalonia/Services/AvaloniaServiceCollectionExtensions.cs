using System;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Commands;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Services;

/// <summary>
/// This head's implementations of every contract in
/// <see cref="GumCoreServiceCollectionExtensions.HeadProvidedContracts"/>, plus the shell.
/// </summary>
public static class AvaloniaServiceCollectionExtensions
{
    /// <summary>Registers the Avalonia head. Call after <see cref="GumCoreServiceCollectionExtensions.AddGumCore"/>.</summary>
    public static IServiceCollection AddGumAvalonia(this IServiceCollection services)
    {
        // Framework seams.
        services.AddSingleton<AvaloniaDispatcher>();
        services.AddSingleton<IDispatcher>(provider => provider.GetRequiredService<AvaloniaDispatcher>());
        services.AddSingleton<IClipboardService, AvaloniaClipboardService>();
        services.AddSingleton<IAppScaleProvider, AvaloniaAppScaleProvider>();
        services.AddSingleton<Gum.Diagnostics.IDiagnosticsEnvironment, AvaloniaDiagnosticsEnvironment>();
        services.AddSingleton<AvaloniaThemingService>();
        services.AddSingleton<IThemingService>(provider => provider.GetRequiredService<AvaloniaThemingService>());
        services.AddSingleton(_ => new AvaloniaModifierKeyState());
        services.AddSingleton<IModifierKeyState>(provider => provider.GetRequiredService<AvaloniaModifierKeyState>());
        services.AddSingleton<IRecycleBinService, AvaloniaRecycleBinService>();
        services.AddSingleton<ISpinnerFactory, AvaloniaSpinnerFactory>();
        services.AddSingleton<IGuiCommands, AvaloniaGuiCommands>();
        services.AddSingleton<ICanvasRedrawScheduler>(provider =>
        {
            CanvasRedrawScheduler scheduler = new CanvasRedrawScheduler(TimeProvider.System);
            // A highlight can change without input reaching a window (focus moved in code).
            provider.GetRequiredService<Gum.ToolStates.IVariableHighlightState>().Changed += scheduler.RequestRedraw;
            return scheduler;
        });
        // Null-safe: a test host or a run without crash reporting registers no ICrashReporter.
        services.AddSingleton(provider => new Gum.Diagnostics.CanvasRenderErrorReporter(provider.GetService<Gum.Diagnostics.ICrashReporter>()));

        // Dialogs.
        services.AddSingleton<DialogViewRegistry>();
        services.AddSingleton<IDialogService, AvaloniaDialogService>();
        services.AddSingleton<IDeleteDialogService, AvaloniaDeleteDialogService>();

        // Plugins: the shared MEF host, configured with this head's built-in plugins and exports.
        services.AddSingleton<IPluginHostConfiguration, AvaloniaPluginHostConfiguration>();
        services.AddSingleton<PluginManager>();
        services.AddSingleton<IPluginManager>(provider => provider.GetRequiredService<PluginManager>());
        services.AddSingleton<IUndoPluginNotifier>(provider => provider.GetRequiredService<PluginManager>());
        services.AddSingleton<IDeletePluginNotifier>(provider => provider.GetRequiredService<PluginManager>());
        services.AddSingleton<ICopyPastePluginNotifier>(provider => provider.GetRequiredService<PluginManager>());
        services.AddSingleton<IRenamePluginNotifier>(provider => provider.GetRequiredService<PluginManager>());

        // The Variables tab's view and editor controls (the grid logic itself is in AddGumCore).
        services.AddSingleton<IVariableGridHead, Plugins.VariableGrid.AvaloniaVariableGridHead>();

        // Element tree: the shared manager over this head's Project panel.
        services.AddSingleton<IElementTreeViewFactory, AvaloniaElementTreeViewFactory>();
        services.AddSingleton<ElementTreeViewManager>();
        services.AddSingleton<IElementTreeRoots>(provider => provider.GetRequiredService<ElementTreeViewManager>());

        // Shell.
        services.AddSingleton<TabViewRegistry>();
        services.AddSingleton<AvaloniaTabManager>();
        services.AddSingleton<ITabManager>(provider => provider.GetRequiredService<AvaloniaTabManager>());
        services.AddSingleton<Gum.Plugins.InternalPlugins.HideShowTools.IToolsVisibility>(provider => provider.GetRequiredService<AvaloniaTabManager>());
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<AvaloniaHeadStartup>();

        return services;
    }
}
