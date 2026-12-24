using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Startup;
using GumFormsPlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Element and behavior files written again with the bytes they had, as a git checkout and back does: the reload
/// writes no file and adds no undo step. A component whose file did change leaves what its instances store alone (#9746).
/// </summary>
[Trait("Category", "EndToEnd")]
public class UnchangedFileReloadScenarioTests : IDisposable
{
    private readonly Func<VariableSave, bool>? _originalEnumFixups = VariableSaveExtensionMethods.CustomFixEnumerations;

    // The test app does not run the startup sequence, and a saved Orientation reads as an int without this.
    public UnchangedFileReloadScenarioTests() => GumStartupSequence.WireEnumFixups();

    public void Dispose() => VariableSaveExtensionMethods.CustomFixEnumerations = _originalEnumFixups;

    private static ProjectTreeHarness BuildWithForms(string theme)
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = theme;
            dialog.IsIncludeDemoScreenGum = true;
            return true;
        });
        tree.PickMainMenu("Content", "Add Forms Components");
        IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        tree.WaitUntil(() => projectManager.GumProjectSave != tree.Project.Project, TimeSpan.FromSeconds(60), "the project to reload after the import");
        tree.Project.FollowProjectFile(tree.Project.ProjectFilePath);
        return tree;
    }

    /// <summary>Reloads every element and behavior file in one batch, as the file watcher's flush does.</summary>
    private static int ReloadAllFiles(ProjectTreeHarness tree)
    {
        FileChangeReactionLogic fileChanges = TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>();
        List<string> files = Directory.EnumerateFiles(tree.Project.ProjectFolder, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".gusx" or ".gucx" or ".gutx" or ".behx")
            .Order(StringComparer.Ordinal).ToList();
        using (fileChanges.DeferDependentUpdates())
        {
            foreach (string file in files)
            {
                fileChanges.ReactToFileChanged(new FilePath(file));
            }
        }
        tree.ThrowIfCrashed();
        return files.Count;
    }

    private static string ComponentFile(ProjectTreeHarness tree, string name) =>
        Path.Combine(tree.Project.ProjectFolder, "Components", name + ".gucx");

    private static object? Stored(ProjectTreeHarness tree, string component, string variable) =>
        tree.Project.Project.Components.Single(item => item.Name == component).DefaultState!
            .Variables.FirstOrDefault(item => item.Name == variable)?.Value;

    [AvaloniaTheory]
    [InlineData("Standard")]
    [InlineData("DarkPro")]
    [InlineData("Retro95")]
    public void ReloadingEveryTemplateFileUnchanged_WritesNothingAndAddsNoStep(string theme)
    {
        using ProjectTreeHarness tree = BuildWithForms(theme);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count();

        ReloadAllFiles(tree).ShouldBeGreaterThan(70);

        tree.SnapshotFiles().ShouldMatch(start, "nothing changed on disk");
        tree.UndoManager.History.Actions.Count().ShouldBe(steps);
    }

    // One file with a real change makes the reload derive the behavior values of every reloaded element again.
    [AvaloniaTheory]
    [InlineData("Standard", "Controls/ButtonClose")]
    [InlineData("DarkPro", "DarkPro/Button")]
    [InlineData("Retro95", "Retro95/Button")]
    public void ReloadingEveryTemplateFileWithOneChanged_WritesNoOtherFile(string theme, string changedComponent)
    {
        using ProjectTreeHarness tree = BuildWithForms(theme);
        string file = ComponentFile(tree, changedComponent);
        string text = File.ReadAllText(file);
        string changed = text.Replace("<Name>Default</Name>",
            "<Name>Default</Name><Variable Type=\"float\" Name=\"MinWidth\" SetsValue=\"true\"><Value xsi:type=\"xsd:float\">13</Value></Variable>",
            StringComparison.Ordinal);
        changed.ShouldNotBe(text);
        File.WriteAllText(file, changed);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        ReloadAllFiles(tree);

        Stored(tree, changedComponent, "MinWidth").ShouldBe(13f);
        tree.SnapshotFiles().ShouldMatch(start, "no value the behaviors derive changed");
    }

    [AvaloniaFact]
    public void ReloadingABaseWithTwoDerivedLevels_WritesOnlyWhatARealChangeReaches()
    {
        using ProjectTreeHarness tree = BuildWithForms("Standard");
        tree.Project.AddComponent("BaseButton", "Controls/ButtonStandard");
        tree.Project.AddComponent("MiddleButton", "BaseButton");
        tree.Project.AddComponent("TopButton", "MiddleButton");
        ComponentSave holder = tree.Project.AddComponent("Holder");
        tree.Project.AddInstance(holder, "Play", "TopButton");
        // The instance's stored state is the one IsEnabled gives by default.
        holder.DefaultState!.SetValue("Play.ButtonCategoryState", "Enabled", "string");
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count();

        ReloadAllFiles(tree);

        tree.SnapshotFiles().ShouldMatch(start, "nothing changed on disk");
        tree.UndoManager.History.Actions.Count().ShouldBe(steps);

        // Disabled in the base file: the base stores the state, and both derived levels inherit it.
        string file = ComponentFile(tree, "BaseButton");
        File.WriteAllText(file, File.ReadAllText(file).Replace("<Name>Default</Name>",
            "<Name>Default</Name><Variable Type=\"bool\" Name=\"IsEnabled\" SetsValue=\"true\"><Value xsi:type=\"xsd:boolean\">false</Value></Variable>",
            StringComparison.Ordinal));
        string[] derivedBefore = new[] { "MiddleButton", "TopButton" }.Select(name => File.ReadAllText(ComponentFile(tree, name))).ToArray();

        ReloadAllFiles(tree);

        Stored(tree, "BaseButton", "ButtonCategoryState").ShouldBe("Disabled");
        File.ReadAllText(file).ShouldContain(">Disabled<", Case.Sensitive, "the derived value is saved");
        new[] { "MiddleButton", "TopButton" }.Select(name => File.ReadAllText(ComponentFile(tree, name))).ShouldBe(derivedBefore);
        tree.UndoManager.History.Actions.Count().ShouldBe(steps);
    }

    // What each file stores for a button of ButtonStandard or of a component derived from it, with and without an IsEnabled of its own.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisablingABaseOnDisk_AndEnablingItAgain_WritesNoOtherFile(bool isEveryFileWritten)
    {
        using ProjectTreeHarness tree = BuildWithForms("Standard");
        ScreenSave menu = AddUsersOfTheButtons(tree);
        tree.Click(tree.NodeFor(menu));
        string file = ComponentFile(tree, "Controls/ButtonStandard");
        string enabled = File.ReadAllText(file);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count();
        string[] others = OtherFiles(tree, file);
        string[] before = others.Select(File.ReadAllText).ToArray();

        File.WriteAllText(file, Disable(enabled));
        Reload(tree, isEveryFileWritten ? null : file);

        Stored(tree, "Controls/ButtonStandard", "IsEnabled").ShouldBe(false);
        for (int i = 0; i < others.Length; i++)
        {
            File.ReadAllText(others[i]).ShouldBe(before[i], others[i]);
        }

        File.WriteAllText(file, enabled);
        Reload(tree, isEveryFileWritten ? null : file);

        tree.SnapshotFiles().ShouldMatch(start, "the base is as it was");
        tree.UndoManager.History.Actions.Count().ShouldBe(steps);
    }

    [AvaloniaFact]
    public void UndoingAScreenEdit_AfterItsBaseWasDisabledOnDisk_KeepsTheStatesTheScreenStores()
    {
        using ProjectTreeHarness tree = BuildWithForms("Standard");
        ScreenSave menu = AddUsersOfTheButtons(tree);
        string file = ComponentFile(tree, "Controls/ButtonStandard");
        File.WriteAllText(file, Disable(File.ReadAllText(file)));
        Reload(tree, file);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(menu.Instances.Single(item => item.Name == "None")));
        tree.Grid.TypeAndEnter("X", "70");

        tree.Undo();

        tree.SnapshotFiles().ShouldMatch(start, "only X was edited");
    }

    private static string Disable(string componentFile) => componentFile.Replace("<Name>Default</Name>",
        "<Name>Default</Name><Variable Type=\"bool\" Name=\"IsEnabled\" SetsValue=\"true\"><Value xsi:type=\"xsd:boolean\">false</Value></Variable>",
        StringComparison.Ordinal);

    private static string[] OtherFiles(ProjectTreeHarness tree, string file) =>
        Directory.EnumerateFiles(tree.Project.ProjectFolder, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".gusx" or ".gucx" && new FilePath(path) != new FilePath(file)).ToArray();

    private static void Reload(ProjectTreeHarness tree, string? file)
    {
        if (file == null)
        {
            ReloadAllFiles(tree);
            return;
        }
        FileChangeReactionLogic fileChanges = TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>();
        using (fileChanges.DeferDependentUpdates())
        {
            fileChanges.ReactToFileChanged(new FilePath(file));
        }
        tree.ThrowIfCrashed();
    }

    /// <summary>
    /// A Menu screen, a Row component with a button, and a Later screen with a Row, whose buttons store category states:
    /// the one IsEnabled gives by default, others, and one beside an IsEnabled of its own.
    /// </summary>
    private static ScreenSave AddUsersOfTheButtons(ProjectTreeHarness tree)
    {
        tree.Project.AddComponent("BaseButton", "Controls/ButtonStandard");
        tree.Project.AddComponent("TopButton", "BaseButton");
        ComponentSave row = tree.Project.AddComponent("Row");
        tree.Project.AddInstance(row, "Play", "Controls/ButtonStandard");
        Store(row, "Play", "Highlighted");
        ScreenSave later = tree.Project.AddScreen("Later");
        tree.Project.AddInstance(later, "Row1", "Row");
        Store(later, "Row1.Play", "Pushed");
        ScreenSave menu = tree.Project.AddScreen("Menu");
        foreach (string button in new[] { "Controls/ButtonStandard", "BaseButton", "TopButton" })
        {
            string prefix = button.Replace("Controls/", "", StringComparison.Ordinal);
            foreach (ElementSave user in new ElementSave[] { menu, later })
            {
                tree.Project.AddInstance(user, prefix + "Enabled", button);
                Store(user, prefix + "Enabled", "Enabled");
                tree.Project.AddInstance(user, prefix + "Highlighted", button);
                Store(user, prefix + "Highlighted", "Highlighted");
                tree.Project.AddInstance(user, prefix + "Disabled", button);
                Store(user, prefix + "Disabled", "Disabled");
                tree.Project.AddInstance(user, prefix + "OwnValue", button);
                user.DefaultState!.SetValue(prefix + "OwnValue.IsEnabled", false, "bool");
                Store(user, prefix + "OwnValue", "Pushed");
                tree.Project.AddInstance(user, prefix + "OwnDefault", button);
                user.DefaultState!.SetValue(prefix + "OwnDefault.IsEnabled", true, "bool");
                Store(user, prefix + "OwnDefault", "Highlighted");
            }
        }
        tree.Project.AddInstance(menu, "None", "Controls/ButtonStandard");
        tree.SaveAll();
        return menu;
    }

    private static void Store(ElementSave element, string instance, string state) =>
        element.DefaultState!.SetValue(instance + ".ButtonCategoryState", state, "ButtonCategory");
}
