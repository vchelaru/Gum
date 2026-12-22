using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Menus;
using Gum.Plugins.ProjectUpgrade;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Content > Upgrade Project to Version N over a temp project (#9460).</summary>
[Trait("Category", "EndToEnd")]
public class ProjectUpgradeScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(60);

    private static IServiceProvider Services => TestAppBuilder.Services;

    private static GumProjectSave OpenProject => Services.GetRequiredService<IProjectManager>().GumProjectSave!;

    private static MenuItemModel MenuItem => Services.GetRequiredService<MenuModel>().TopLevelItems
        .Single(item => item.Header == "Content").Items.Single(item => item.Header == MainProjectUpgradePlugin.MenuHeader);

    private static ComponentSave OpenAtVersion5(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Title", "Text");
        tree.Project.AddInstance(card, "Extra", "Text");
        card.GetDefaultStateOrThrow().SetValue("Title.Text", "[Wave]Hi[/Wave]", "string");
        tree.Project.Project.Version = 5;
        tree.Project.SaveAndReload();
        return tree.Project.Project.Components.Single();
    }

    [AvaloniaFact]
    public void Upgrade_WarnsAboutTheProject_UpgradesItsFiles_AndDisablesTheItem()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MenuItem.IsEnabled.ShouldBeFalse("a new project is already at the newest version");
        ComponentSave card = OpenAtVersion5(tree);
        MenuItem.IsEnabled.ShouldBeTrue();
        tree.SelectedState.SelectedElement = card;
        tree.Project.AddInstance(card, "Third", "Text");
        tree.SaveAll();
        string shown = "";
        tree.Dialogs.AnswerNextInWindow<ProjectUpgradeDialogViewModel>(window =>
        {
            shown = window.Text();
            window.Click(window.AffirmativeButton);
        });

        tree.PickMainMenu("Content", MainProjectUpgradePlugin.MenuHeader);
        tree.WaitUntil(() => OpenProject.Version == GumProjectSave.NativeVersion && !MenuItem.IsEnabled, AsyncWork, "the upgraded project to open");

        shown.ShouldContain("Card.Title");
        shown.ShouldContain("back up");
        GumProjectSave.Load(tree.Project.ProjectFilePath, out _)!.Version.ShouldBe(GumProjectSave.NativeVersion);
        // The upgrade did not touch Card, so its history carries over to the reopened project.
        ComponentSave reopened = OpenProject.Components.Single();
        tree.SelectedState.SelectedElement = reopened;
        tree.UndoManager.PerformUndo();
        reopened.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Title", "Extra" });
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void Upgrade_AStandardItChanges_CannotBeUndoneToItsOldVariables()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string[] added = StandardElementsManager.Self.GetDefaultStateFor("Circle")!.Variables
            .Where(variable => variable.MinimumGumxVersion > 2).Select(variable => variable.Name).ToArray();
        tree.Project.Standard("Circle").DefaultState!.Variables.RemoveAll(variable => added.Contains(variable.Name));
        tree.Project.Project.Version = 2;
        tree.Project.SaveAndReload();
        StandardElementSave circle = tree.Project.Standard("Circle");
        tree.SelectedState.SelectedElement = circle;
        using (tree.UndoManager.RequestLock())
        {
            circle.DefaultState!.SetValue("Width", 50f, "float");
        }
        tree.SaveAll();
        tree.Dialogs.AnswerNextInWindow<ProjectUpgradeDialogViewModel>(window => window.Click(window.AffirmativeButton));

        tree.PickMainMenu("Content", MainProjectUpgradePlugin.MenuHeader);
        tree.WaitUntil(() => OpenProject.Version == GumProjectSave.NativeVersion && !MenuItem.IsEnabled, AsyncWork, "the upgraded project to open");

        StandardElementSave upgraded = OpenProject.StandardElements.Single(element => element.Name == "Circle");
        tree.SelectedState.SelectedElement = upgraded;
        tree.UndoManager.PerformUndo();
        upgraded.DefaultState!.GetValue("StrokeWidth").ShouldBe(1f);
        upgraded.DefaultState.GetValue("Width").ShouldBe(50f);
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void Upgrade_Canceled_LeavesEveryFileAsItWas()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        OpenAtVersion5(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextInWindow<ProjectUpgradeDialogViewModel>(window => window.Click(window.Find<Button>(button => button.Name == DialogWindow.NegativeButtonName)));

        tree.PickMainMenu("Content", MainProjectUpgradePlugin.MenuHeader);

        tree.SnapshotFiles().ShouldMatch(before, "the upgrade was canceled");
        OpenProject.Version.ShouldBe(5);
        tree.ThrowIfCrashed();
    }
}
