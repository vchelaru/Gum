using System;
using System.ComponentModel.Composition;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.DesignTokens;

namespace Gum.Avalonia.Plugins.DesignTokens;

/// <summary>
/// The Tokens tab in the bottom-right area (#9018), always present. Keeps <see cref="TokensTabViewModel"/> on the loaded
/// project's token files and brings the tab forward for the chip menu's Show in Tokens tab.
/// </summary>
[Export(typeof(PluginBase))]
public class TokensTabPlugin : PluginBase
{
    private readonly TokensTabViewModel _viewModel;
    private IPluginTab _tab = null!;

    /// <summary>Creates the plugin over the view model the host exports.</summary>
    [ImportingConstructor]
    public TokensTabPlugin(TokensTabViewModel viewModel)
    {
        _viewModel = viewModel;
    }

    /// <inheritdoc/>
    public override string FriendlyName => "Tokens Tab";

    /// <inheritdoc/>
    public override Version Version => new Version();

    /// <inheritdoc/>
    public override void StartUp()
    {
        _tab = _tabManager.AddControl(_viewModel, "Tokens", TabLocation.RightBottom);
        _tab.TabShown += _viewModel.RefreshIfStale;
        _viewModel.ShowRequested += () =>
        {
            _tab.IsVisible = true;
            _tab.IsSelected = true;
        };

        ProjectLoad += _ => _viewModel.ReactToProjectLoaded();
        // A token file edited outside Gum (the file watcher invalidates the token files first), Save as Token's write,
        // and their undo all change DesignTokenResolution.Generation; the check is a string compare when nothing did.
        ReactToFileChanged += _ => _viewModel.RefreshIfStale();
        VariableSet += (_, _, _, _, _) => _viewModel.RefreshIfStale();
        AfterUndo += _viewModel.RefreshIfStale;
    }

    /// <inheritdoc/>
    public override bool ShutDown(PluginShutDownReason shutDownReason) => true;
}
