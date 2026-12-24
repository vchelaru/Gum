using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.ComponentModel.Composition.Hosting;
using System.Linq;
using System.Reflection;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Input;
using Gum.Managers;
using Gum.Menus;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.HideShowTools;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Services;

/// <summary>
/// The Avalonia head's contribution to the plugin host: its own built-in plugins plus the ones it
/// shares with the WPF head in Gum.Presentation, its shell
/// services and menu model as exports, and a filter that keeps WPF/WinForms plugin assemblies out
/// since they cannot run here.
/// </summary>
public class AvaloniaPluginHostConfiguration : IPluginHostConfiguration
{
    private static readonly string[] WindowsOnlyAssemblies =
    {
        "PresentationFramework", "PresentationCore", "WindowsBase", "System.Windows.Forms", "System.Xaml",
    };

    private readonly IServiceProvider _services;

    /// <summary>
    /// Creates the configuration. Shell services are resolved when exports are added, not here:
    /// the plugin host is constructed early and several shell services depend on it.
    /// </summary>
    public AvaloniaPluginHostConfiguration(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    /// <remarks>This head's assembly, the built-in plugins shared by both heads (Gum.Presentation), and
    /// the neutral element-tree assembly.</remarks>
    public IEnumerable<Assembly> InternalPluginAssemblies => new[]
    {
        typeof(AvaloniaPluginHostConfiguration).Assembly,
        typeof(CorePriorityPlugin).Assembly,
        typeof(ElementTreeViewManager).Assembly,
    };

    /// <inheritdoc/>
    public void AddHeadExports(CompositionBatch batch)
    {
        batch.AddExportedValue<MenuModel>(_services.GetRequiredService<MenuModel>());
        batch.AddExportedValue<ShellViewModel>(_services.GetRequiredService<ShellViewModel>());
        batch.AddExportedValue<AvaloniaTabManager>(_services.GetRequiredService<AvaloniaTabManager>());
        batch.AddExportedValue<ElementTreeViewManager>(_services.GetRequiredService<ElementTreeViewManager>());
        batch.AddExportedValue<IToolsVisibility>(_services.GetRequiredService<AvaloniaTabManager>());
        batch.AddExportedValue<ICanvasRedrawScheduler>(_services.GetRequiredService<ICanvasRedrawScheduler>());
        batch.AddExportedValue<Gum.Diagnostics.CanvasRenderErrorReporter>(_services.GetRequiredService<Gum.Diagnostics.CanvasRenderErrorReporter>());
        batch.AddExportedValue<AvaloniaModifierKeyState>(_services.GetRequiredService<AvaloniaModifierKeyState>());
        // Only this head has the Tokens tab (#9018); the WPF head is frozen.
        batch.AddExportedValue<Gum.Plugins.InternalPlugins.DesignTokens.TokensTabViewModel>(
            _services.GetRequiredService<Gum.Plugins.InternalPlugins.DesignTokens.TokensTabViewModel>());
    }

    /// <inheritdoc/>
    public bool CanHostExternalAssembly(Assembly assembly, out string? reason)
    {
        string? windowsOnly = assembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .FirstOrDefault(name => name != null && WindowsOnlyAssemblies.Contains(name));
        if (windowsOnly != null)
        {
            reason = $"references {windowsOnly}, which only exists on Windows; this plugin needs an Avalonia build";
            return false;
        }

        // A plugin built against the WPF head references its Gum assembly, which binds to this
        // head's (same name) and then fails on the WPF-only types. Location is empty for an
        // assembly loaded from bytes; there is no file to read and the loader reports it instead.
        MissingToolType? missing = string.IsNullOrEmpty(assembly.Location)
            ? null
            : ToolTypeReferenceChecker.FindMissingToolType(assembly.Location, InternalPluginAssemblies);
        if (missing != null)
        {
            reason = $"was built against another build of the Gum tool, likely the WPF tool: it uses {missing.TypeName} " +
                $"from {missing.AssemblyName}, which this tool does not have; this plugin needs an Avalonia build";
            return false;
        }

        reason = null;
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Matches WpfPluginHostConfiguration.CursorState: both heads feed the same
    /// InputLibrary.Cursor.Self singleton through their own IInputHostControl adapter, so this
    /// resolves the singleton rather than needing a head-specific instance.</remarks>
    public IGumCursorState? CursorState => InputLibrary.Cursor.Self;
}
