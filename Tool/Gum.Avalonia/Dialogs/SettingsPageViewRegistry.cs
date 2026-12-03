using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using CodeOutputPlugin;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Dialogs.Views;
using Gum.Avalonia.Panels;
using Gum.Avalonia.Settings;
using Gum.Dialogs;
using Gum.Plugins.FontsPlugin;
using Gum.Plugins.InternalPlugins.Hotkey.ViewModels;
using Gum.Plugins.PropertiesWindowPlugin;
using Gum.Services.Dialogs;
using Gum.SettingsWindow;

namespace Gum.Avalonia.Dialogs;

/// <summary>
/// Maps the view model a <see cref="SettingsPage"/> shows to the Avalonia view that presents it, the
/// settings counterpart of <see cref="DialogViewRegistry"/> and the tab registry. A page's view fills
/// the area to the right of the Settings window's page list; a short view is scrolled by the host, a
/// tall one (a grid) scrolls itself.
/// </summary>
public class SettingsPageViewRegistry
{
    private readonly Dictionary<Type, Func<Control>> _factories;
    private readonly HashSet<Type> _scrollsItself;

    /// <summary>Creates the registry with every page view this head has.</summary>
    public SettingsPageViewRegistry()
    {
        _factories = new Dictionary<Type, Func<Control>>();
        _scrollsItself = new HashSet<Type>();

        Register<GeneralSettingsViewModel>(() => new GeneralSettingsView());
        Register<ThemingDialogViewModel>(() => new AppearanceSettingsPageView());
        Register<PluginsDialogViewModel>(() => new PluginsSettingsPageView());
        Register<ProjectPropertiesPageViewModel>(() => new ProjectPropertiesPageView());
        Register<FontsViewModel>(() => new FontsSettingsPageView());
        Register<HotkeyViewModel>(() => new HotkeyView());
        Register<CodeGenerationSettingsViewModel>(() => new CodeGenerationSettingsPageView());
        Register<CrashReportingRows>(() => new SettingsRowsPageView());
    }

    /// <summary>The view-model types with a registered page view.</summary>
    public IReadOnlyCollection<Type> RegisteredViewModelTypes => _factories.Keys;

    /// <summary>
    /// Registers (or replaces) the view for <typeparamref name="TViewModel"/>. A page view is plain
    /// content: the window scrolls it, with its title, as one page. Pass <paramref name="scrollsItself"/>
    /// only for a reused view that has scrollers of its own; it is then given the window's bounded
    /// height under a title that stays put.
    /// </summary>
    public void Register<TViewModel>(Func<Control> factory, bool scrollsItself = false) where TViewModel : class
    {
        _factories[typeof(TViewModel)] = factory;
        if (scrollsItself)
        {
            _scrollsItself.Add(typeof(TViewModel));
        }
        else
        {
            _scrollsItself.Remove(typeof(TViewModel));
        }
    }

    /// <summary>True when the view for <paramref name="viewModelType"/> scrolls itself rather than being scrolled by the window.</summary>
    public bool ScrollsItself(Type viewModelType)
    {
        for (Type? type = viewModelType; type != null; type = type.BaseType)
        {
            if (_factories.ContainsKey(type))
            {
                return _scrollsItself.Contains(type);
            }
        }
        return false;
    }

    /// <summary>True when <paramref name="viewModelType"/> or one of its base types has a registered view.</summary>
    public bool HasView(Type viewModelType) => FindFactory(viewModelType) != null;

    /// <summary>Creates the view for <paramref name="content"/> with its DataContext set.</summary>
    public Control CreateView(object content)
    {
        Control view = FindFactory(content.GetType())?.Invoke() ?? new TextBlock
        {
            Text = $"No Avalonia view is registered for {content.GetType().Name}.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
        };
        view.DataContext = content;
        return view;
    }

    private Func<Control>? FindFactory(Type viewModelType)
    {
        for (Type? type = viewModelType; type != null; type = type.BaseType)
        {
            if (_factories.TryGetValue(type, out Func<Control>? factory))
            {
                return factory;
            }
        }
        return null;
    }
}
