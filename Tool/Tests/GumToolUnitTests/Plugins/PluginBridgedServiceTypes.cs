// Usings mirror Gum.Plugins.PluginManager so the bridged-service typeofs below resolve against the same
// symbols PluginManager.LoadPlugins uses.
using System;
using Gum.Wireframe;
using Gum.ToolStates;
using Gum.Managers;
using Gum.Services;
using Gum.Reflection;
using Gum.ToolCommands;
using Gum.Commands;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Services.Dialogs;
using Gum.Dialogs;
using Gum.SelectionHistory;
using Gum.Undo;
using Gum.Localization;
using Gum.Services.Fonts;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Controls;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.InternalPlugins.Hotkey.ViewModels;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.PropertyGridHelpers;
using Gum.ViewModels;
using Gum.Plugins;
using Gum.Menus;
using GumFormsPlugin;

namespace GumToolUnitTests.Plugins;

/// <summary>
/// The full set of services <see cref="Gum.Plugins.PluginManager"/>.LoadPlugins bridges into the plugin
/// <c>CompositionContainer</c>, in source order. Single source of truth shared by
/// <see cref="AllPluginsCompositionTests"/> (which supplies stubs for them to MEF) and
/// <see cref="ServiceProviderCompositionSpikeTests"/> (which resolves them from the real container).
///
/// This hand-duplicates the list inside <c>LoadPlugins</c>. The intended end state is to extract an internal
/// <c>ComposePlugins(...)</c> from <c>LoadPlugins</c> so both the production code and these tests share one
/// list and this array disappears — tracked as a FOLLOW-UP PR. Until then, a drain that bridges a new
/// service in <c>LoadPlugins</c> must add it here too, or the composition test goes red.
/// </summary>
internal static class PluginBridgedServiceTypes
{
    internal static readonly Type[] All =
    {
        // PluginManager's own [ImportingConstructor] dep (#3880) - bridged because PluginManager itself
        // is an implicit MEF part (see its ctor's comment), not because it's a plugin.
        typeof(IPluginEnablementStore),
        typeof(ISelectedState),
        typeof(IElementCommands),
        typeof(IUndoManager),
        typeof(IUndoContext),
        typeof(ISelectionHistory),
        typeof(IProjectManager),

        typeof(IGuiCommands),
        typeof(IFileCommands),
        typeof(ITabManager),
        typeof(MenuStripManager),
        typeof(IDialogService),

        typeof(IWireframeCommands),
        typeof(IFontManager),
        typeof(IProjectState),
        typeof(IVariableHighlightState),
        typeof(IImportLogic),
        typeof(IFileWatchManager),
        typeof(IFileWatchIgnoreList),

        typeof(InheritanceLogic),
        typeof(IFavoriteComponentManager),
        typeof(IProjectRestrictions),

        typeof(MainPanelViewModel),
        typeof(Gum.Plugins.InternalPlugins.HideShowTools.IToolsVisibility),
        typeof(PropertyGridManager),
        typeof(IVariableReferenceLogic),
        typeof(IErrorChecker),
        typeof(IClipboardService),
        typeof(IFileSystemRevealService),
        typeof(IMessenger),
        typeof(FileWatchLogic),
        typeof(PeriodicUiTimer),

        typeof(IDeleteLogic),
        typeof(HotkeyViewModel),
        typeof(Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels.AlignmentViewModel),
        typeof(MainOutputViewModel),

        typeof(IDispatcher),
        typeof(Gum.Managers.IProjectFontWarmUp),
        typeof(Gum.Managers.IProjectChangeVersion),
        typeof(IWireframeObjectManager),

        typeof(ISetVariableLogic),
        typeof(IHotkeyManager),
        typeof(Gum.SettingsWindow.ISettingsPageRegistry),
        typeof(Gum.SettingsWindow.ISettingsWindowService),
        typeof(IEditCommands),
        typeof(ICopyPasteLogic),
        typeof(IVariableInCategoryPropagationLogic),

        typeof(ElementTreeViewManager),
        typeof(IUserProjectSettingsManager),
        typeof(IOutputManager),

        typeof(INameVerifier),
        typeof(ITypeManager),
        typeof(LocalizationService),
        typeof(IRetryService),

        // MainEditorTabPlugin drain (#3331). WireframeCommands is the concrete (BackgroundManager's ctor
        // takes it), distinct from the IWireframeCommands interface bridged above though it resolves to the
        // same singleton.
        typeof(IReorderLogic),
        typeof(IAddInstanceLogic),
        typeof(FileLocations),
        typeof(IUiSettingsService),
        typeof(IThemingService),
        typeof(IDragDropManager),
        typeof(WireframeCommands),

        // EditingManager drain (#3338): ICircularReferenceManager is bridged for the EditingManager that
        // MainEditorTabPlugin constructs (its other drained dep, IFavoriteComponentManager, is above).
        typeof(ICircularReferenceManager),

        // Animation undo (#3406): MainStateAnimationPlugin injects this to register itself as the live
        // IAnimationUndoProvider with UndoManager/ElementUndoStrategy.
        typeof(IAnimationUndoProviderRegistrar),

        // MainWindowPlugin ctor drain (#3753): updates the main window title on project load/save.
        typeof(MainWindowViewModel),

        // MainGumFormsPlugin ctor drain (#4404): GumFormsLogic is DI-built now that new-project
        // creation imports the default theme through the same services, outside the plugin.
        typeof(GumFormsLogic),

        // PluginManager self-injection drain (#3753): re-investigated the "cycle smell" assumption and
        // found no real construction cycle (see LoadPlugins for the reasoning). IPluginManager feeds
        // MainEditorTabPlugin/MainBehaviorsPlugin/MainPropertiesWindowPlugin — all three now take the
        // interface after widening it with the six methods that used to be concrete-only.
        typeof(IPluginManager),
        typeof(Gum.Menus.StandardMenuModelBuilder),
        // Phase 40 of the Avalonia migration: the WPF head exports the framework-neutral menu model
        // (WpfPluginHostConfiguration.AddHeadExports) so plugins can add entries without WPF types.
        typeof(MenuModel),
    };
}
