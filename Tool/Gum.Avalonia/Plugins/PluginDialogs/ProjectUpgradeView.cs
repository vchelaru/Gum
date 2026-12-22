using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;
using Gum.Avalonia.Themes;
using Gum.Plugins.ProjectUpgrade;

namespace Gum.Avalonia.Plugins.PluginDialogs;

/// <summary>The Upgrade Project confirmation: what changes in this project, then what every upgrade needs.</summary>
public sealed class ProjectUpgradeView : StackPanel
{
    /// <summary>Builds the view.</summary>
    public ProjectUpgradeView()
    {
        Spacing = 12;
        MaxWidth = 520;

        Children.Add(CreateText(nameof(ProjectUpgradeDialogViewModel.Message)));

        StackPanel findings = new StackPanel { Spacing = 6 };
        findings.Children.Add(CreateText(nameof(ProjectUpgradeDialogViewModel.FindingsHeading)));
        ItemsControl warnings = new ItemsControl
        {
            ItemTemplate = new FuncDataTemplate<string>((warning, _) => new TextBlock
            {
                Text = "• " + warning,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            }.WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Error"))
        };
        warnings.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(ProjectUpgradeDialogViewModel.Warnings)));
        ScrollViewer scroll = new ScrollViewer { Content = warnings, MaxHeight = 320 };
        scroll.Bind(IsVisibleProperty, new Binding(nameof(ProjectUpgradeDialogViewModel.HasWarnings)));
        findings.Children.Add(scroll);
        TextBlock fullListNote = CreateText(nameof(ProjectUpgradeDialogViewModel.FullListNote));
        fullListNote.Bind(IsVisibleProperty, new Binding(nameof(ProjectUpgradeDialogViewModel.HasFullListNote)));
        findings.Children.Add(fullListNote);
        TextBlock uncheckedNote = CreateText(nameof(ProjectUpgradeDialogViewModel.UncheckedNote));
        uncheckedNote.Bind(IsVisibleProperty, new Binding(nameof(ProjectUpgradeDialogViewModel.HasUncheckedNote)));
        findings.Children.Add(uncheckedNote);
        Children.Add(findings);

        Children.Add(CreateText(nameof(ProjectUpgradeDialogViewModel.Requirements)));

        HyperlinkButton docs = new HyperlinkButton
        {
            Content = new TextBlock { Text = "What each version changes", TextDecorations = TextDecorations.Underline },
            Padding = new Thickness(0),
        };
        docs.Bind(Button.CommandProperty, new Binding(nameof(ProjectUpgradeDialogViewModel.OpenDocsCommand)));
        Children.Add(docs);
    }

    private static TextBlock CreateText(string propertyName)
    {
        TextBlock text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.TextProperty, new Binding(propertyName));
        return text;
    }
}
