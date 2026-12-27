using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Animations;
using Gum.DataTypes;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Menus;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using GumFormsPlugin.ViewModels;
using ImportFromGumxPlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// End-to-end scenarios on the work the neutral plugins and the staged Forms themes do: New Project
/// with Forms, Content > Add Forms Components, and Content > Import > .gumx. They need the test
/// output's Plugins and Content/FormsThemes folders, which the test project copies from the head's
/// output (Gum.Avalonia.Tests.csproj, StageHeadPlugins).
/// </summary>
[Trait("Category", "EndToEnd")]
public class FormsAndImportScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(60);

    private static IServiceProvider Services => TestAppBuilder.Services;

    #region New project and Forms

    [AvaloniaFact]
    [Trait("Feature", "DLG-004")]
    [Trait("Feature", "FILE-001")]
    public void NewProject_WithFormsAndTheDemoScreen_ImportsTheThemesElements()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        GumProjectSave theme = StagedTheme("Standard");
        tree.Dialogs.AnswerNext<NewProjectDialogViewModel>(dialog =>
        {
            dialog.ThemeSelection.AvailableThemes.ShouldContain("Standard");
            dialog.IsIncludeFormsControls = true;
            dialog.IsIncludeDemoScreenGum = true;
            dialog.ProjectName = "NewlyCreated";
            dialog.Location = tree.Project.ProjectFolder;
            dialog.SelectedFileFormat = NewProjectDialogViewModel.XmlFormat;
            return true;
        });

        tree.PickMainMenu("File", "New Project");
        tree.WaitUntil(() => tree.SelectedState.SelectedScreen?.Name == NewProjectLogic.StartingScreenName, AsyncWork, "the new project's starting screen");

        GumProjectSave project = Services.GetRequiredService<IProjectManager>().GumProjectSave.ShouldNotBeNull();
        new FilePath(project.FullFileName.ShouldNotBeNull()).ShouldBe(new FilePath(Path.Combine(tree.Project.ProjectFolder, "NewlyCreated", "NewlyCreated.gumx")));
        tree.Project.FollowProjectFile(project.FullFileName!);
        theme.Components.Select(component => component.Name).ShouldBeSubsetOf(project.Components.Select(component => component.Name));
        project.Screens.Select(screen => screen.Name).ShouldBe(new[] { "DemoScreenGum", NewProjectLogic.StartingScreenName }, ignoreOrder: true);
        tree.SaveAll();
        foreach (ComponentSave component in project.Components)
        {
            File.Exists(Path.Combine(tree.Project.ProjectFolder, "NewlyCreated", "Components", component.Name + ".gucx")).ShouldBeTrue($"{component.Name} was saved");
        }
        tree.RootNode("Components").Nodes.ShouldNotBeEmpty();

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-021")]
    [Trait("Feature", "CONT-010")]
    [Trait("Feature", "COMBO-032")]
    [Trait("Feature", "EDIT-001")]
    public void AddForms_WithAChosenTheme_ImportsItsComponentsIntoTheProject_AndIsNotOfferedAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        tree.SaveAll();
        tree.Click(tree.NodeFor(ComponentNamed(tree.Project.Project, "Card")));
        tree.Grid.TypeAndEnter("Width", "175");
        GumProjectSave theme = StagedTheme("Bubblegum");
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = "Bubblegum";
            dialog.IsIncludeDemoScreenGum = false;
            return true;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        GumProjectSave project = WaitForTheImportsReload(tree);

        List<string> componentNames = project.Components.Select(component => component.Name).ToList();
        componentNames.ShouldContain("Card");
        theme.Components.Select(component => component.Name).ShouldBeSubsetOf(componentNames);
        project.Screens.ShouldBeEmpty("no demo screen was asked for");
        Directory.GetFiles(Path.Combine(tree.Project.ProjectFolder, "Fonts"), "*.txt")
            .ShouldNotBeEmpty("the theme's font license text comes along with its fonts");
        tree.ChildTexts(tree.RootNode("Components")).ShouldContain("Card");
        MainMenuHeaders("Content").ShouldNotContain("Add Forms Components", "a project that has Forms is not offered them again");
        tree.Click(tree.NodeFor(ComponentNamed(project, "Card")));
        tree.Undo();
        VariableGridHarness.StoredValue(ComponentNamed(project, "Card"), "Width").ShouldBeNull("the edit made before adding Forms is still in Card's history");

        tree.AssertOracles();
    }

    /// <summary>No theme leaves a behavior whose default is a component the project lacks (GUM0054, #9469).</summary>
    [AvaloniaTheory]
    [InlineData("Standard")]
    [InlineData("Base")]
    [InlineData("Bubblegum")]
    [InlineData("DarkPro")]
    [InlineData("Editor")]
    [InlineData("ForestGlade")]
    [InlineData("Hazard")]
    [InlineData("Meadow")]
    [InlineData("Neon")]
    [InlineData("Retro95")]
    public void AddForms_NamesOnlyDefaultComponentsTheProjectHas(string theme)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.AvailableThemes.ShouldContain(theme);
            dialog.ThemeSelection.SelectedTheme = theme;
            dialog.IsIncludeDemoScreenGum = false;
            return true;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        GumProjectSave project = WaitForTheImportsReload(tree);

        project.Behaviors.ShouldNotBeEmpty();
        project.Behaviors
            .Where(behavior => !string.IsNullOrEmpty(behavior.DefaultImplementation)
                && project.Components.All(component => component.Name != behavior.DefaultImplementation))
            .Select(behavior => $"{behavior.Name}: {behavior.DefaultImplementation}")
            .ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void AddForms_IntoAJsonProject_WritesTheThemeInTheProjectsFormat()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness("Harness.gumj");
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = "Bubblegum";
            dialog.IsIncludeDemoScreenGum = true;
            return true;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        GumProjectSave project = WaitForTheImportsReload(tree);

        project.Components.Select(component => component.Name).ShouldContain("Bubblegum/Button");
        project.Screens.Select(screen => screen.Name).ShouldContain("Bubblegum/DemoScreenGum");
        File.Exists(ElementFile(tree, "Components", "Bubblegum/Button", "gucj")).ShouldBeTrue();
        File.Exists(ElementFile(tree, "Components", "Bubblegum/Button", "gucx")).ShouldBeFalse("a JSON project only loads .gucj");
        File.Exists(ElementFile(tree, "Screens", "Bubblegum/DemoScreenGum", "gusj")).ShouldBeTrue();
        File.Exists(ElementFile(tree, "Behaviors", "ButtonBehavior", "behj")).ShouldBeTrue();

        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddForms_WhenAComponentWouldBeOverwritten_PickWhatToImport_ImportsOnlyThePickedItems()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Neon/Button");
        tree.SaveAll();
        tree.Project.Project.FontRanges.Contains("10003").ShouldBeFalse();
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = "Neon";
            dialog.IsIncludeDemoScreenGum = false;
            return true;
        });
        // "Pick what to import" on the prompt about the Button that already exists.
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.IsSourceEditable.ShouldBeFalse();
            dialog.RootNodes.Select(node => node.DisplayName).ShouldNotContain("Standards", "a non-default theme never touches the project's Standards");
            // The conflicting Button is marked and left unchecked; what the project lacks starts checked.
            Leaf(dialog, "Neon/Button").StatusNote.ShouldNotBeNull().ShouldContain("differs");
            Leaf(dialog, "Neon/Button").IsChecked.ShouldBe(false);
            Leaf(dialog, "Neon/CheckBox").IsChecked.ShouldBe(true);
            Leaf(dialog, "Neon/CheckBox").StatusNote.ShouldBeNull();
            dialog.StatusHint.ShouldNotBeNull();
            Leaf(dialog, "Neon/DemoScreenGum").IsChecked.ShouldBe(false, "the demo screen was not asked for in Add Forms");
            return true;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        GumProjectSave project = WaitForTheImportsReload(tree);

        project.Components.Select(component => component.Name).ShouldContain("Neon/CheckBox");
        ComponentNamed(project, "Neon/Button").Instances.ShouldBeEmpty("the Button the user already had was not picked");
        project.Components.Select(component => component.Name).ShouldContain("Neon/ListBox", "what the project lacked was preselected");
        project.Screens.ShouldBeEmpty("the demo screen was not asked for");
        project.Behaviors.Select(behavior => behavior.Name).ShouldContain("CheckBoxBehavior");
        project.FontRanges.Contains("10003").ShouldBeTrue("the theme's prerequisites apply once the picked import goes through");

        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddForms_WhenAStandardTheUserChangedIsInUse_OffersPickWhatToImport_ShowingWhatDiffers()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Title", "Text");
        tree.Project.Standard("Text").DefaultState!.SetValue("FontSize", 99, "int");
        tree.SaveAll();
        GumProjectSave openProject = tree.Project.Project;
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = "Standard";
            dialog.IsIncludeDemoScreenGum = false;
            return true;
        });
        // "Pick what to import" on the prompt that lists the changed Text Standard.
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        bool dialogShown = false;
        List<string> groups = new List<string>();
        bool? textIsCheckable = null;
        bool textHasDiffRows = false;
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            // Read here and asserted below: a failure inside the dialog would be lost.
            groups.AddRange(dialog.RootNodes.Select(node => node.DisplayName));
            ImportTreeNodeViewModel text = Leaf(dialog, "Text");
            // The preview adds what the checked components need on its next pass.
            tree.WaitUntil(() => text.RequiredReason != null, AsyncWork, "the preview to flag the Standard the components use");
            textIsCheckable = text.IsCheckable;
            textHasDiffRows = text.StandardDiffRows != null;
            dialogShown = true;
            return false;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        tree.WaitUntil(() => dialogShown, AsyncWork, "the import dialog to open");

        groups.ShouldContain("Standards");
        textHasDiffRows.ShouldBeTrue("the row shows how the theme's Text differs from the project's");
        textIsCheckable.ShouldBe(false, "the theme's components use it, so it comes with them");
        Services.GetRequiredService<IProjectManager>().GumProjectSave.ShouldBeSameAs(openProject);
        tree.Project.Standard("Text").DefaultState!.GetValue("FontSize").ShouldBe(99, "cancelling leaves the user's Standard alone");
    }

    [AvaloniaFact]
    public void AddForms_WhenThePickedImportIsCancelled_ChangesNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Neon/Button");
        tree.SaveAll();
        GumProjectSave openProject = tree.Project.Project;
        tree.Dialogs.AnswerNext<AddFormsViewModel>(dialog =>
        {
            dialog.ThemeSelection.SelectedTheme = "Neon";
            dialog.IsIncludeDemoScreenGum = false;
            return true;
        });
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        bool dialogShown = false;
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialogShown = true;
            return false;
        });

        tree.PickMainMenu("Content", "Add Forms Components");
        tree.WaitUntil(() => dialogShown, AsyncWork, "the import dialog to open");

        Services.GetRequiredService<IProjectManager>().GumProjectSave.ShouldBeSameAs(openProject);
        openProject.FontRanges.Contains("10003").ShouldBeFalse("cancelling must not leave the theme's font ranges behind");
        openProject.Components.Select(component => component.Name).ShouldBe(new[] { "Neon/Button" });
    }

    #endregion

    #region Import .gumx

    [AvaloniaFact]
    [Trait("Feature", "DLG-022")]
    [Trait("Feature", "CONT-008")]
    public void ImportGumx_OneComponentIntoASubfolder_BringsWhatItDependsOn_UnderThatFolder()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using TempThemeCopy source = new TempThemeCopy("Standard");
        tree.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            tree.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview");
            dialog.DestinationSubfolder = "Imported";
            Leaf(dialog, "Controls/ButtonStandard").IsChecked = true;
            // The preview adds what the pick needs on its next pass, before the user can press Import.
            tree.WaitUntil(() => Leaf(dialog, "ButtonBehavior").IsChecked == true, AsyncWork, "the preview to include the button's behavior");
            return true;
        });

        tree.PickMainMenu("Content", "Import", ".gumx…");
        GumProjectSave project = WaitForTheImportsReload(tree);

        List<string> componentNames = project.Components.Select(component => component.Name).ToList();
        componentNames.ShouldAllBe(name => name.StartsWith("Imported/", StringComparison.Ordinal));
        componentNames.ShouldContain("Imported/Styles", "the button's colors reference Styles");
        componentNames.ShouldNotContain("Imported/Controls/ListBox", "only what the button needs is imported");
        project.Behaviors.Select(behavior => behavior.Name).ShouldContain("ButtonBehavior");
        File.Exists(ElementFile(tree, "Components", "Imported/Controls/ButtonStandard", "gucx")).ShouldBeTrue();
        tree.FolderNode("Components", "Imported/Controls").Nodes.Select(node => node.Text).ShouldContain("ButtonStandard");

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-022")]
    [Trait("Feature", "COMBO-031")]
    public void ImportGumx_AComponentWhoseNameIsTaken_OverwriteAll_ReplacesTheExistingOne()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Controls/ButtonStandard");
        tree.SaveAll();
        using TempThemeCopy source = new TempThemeCopy("Standard");
        tree.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        string? conflictMessage = null;
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            tree.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview");
            dialog.DestinationSubfolder = "";
            Leaf(dialog, "Controls/ButtonStandard").IsChecked = true;
            tree.WaitUntil(() => Leaf(dialog, "ButtonBehavior").IsChecked == true, AsyncWork, "the preview to include the button's behavior");
            return true;
        });
        tree.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
        {
            conflictMessage = dialog.Message;
            dialog.SelectedValue = "Overwrite All";
            return true;
        });

        tree.PickMainMenu("Content", "Import", ".gumx…");
        GumProjectSave project = WaitForTheImportsReload(tree);

        conflictMessage.ShouldNotBeNull().ShouldContain("Controls/ButtonStandard");
        ComponentSave button = project.Components.Single(component => component.Name == "Controls/ButtonStandard");
        button.Instances.ShouldNotBeEmpty("the source's button replaced the empty one");
        ComponentSave saved = (ComponentSave)ElementReference.DeserializeElement<ComponentSave>(
            ElementFile(tree, "Components", "Controls/ButtonStandard", "gucx"), GumProjectSave.NativeVersion);
        saved.Instances.Select(instance => instance.Name).ShouldBe(button.Instances.Select(instance => instance.Name));

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-023")]
    public void ImportGumx_AStandardThatDiffersFromTheProjects_ShowsItsDifferences_AndCancelChangesNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.Standard("Text").GetDefaultStateOrThrow().SetValue("FontSize", 99, "int");
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        using TempThemeCopy source = new TempThemeCopy("Standard");
        tree.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        string title = "";
        string shown = "";
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            tree.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview");
            // Differences are listed for the standards the picked elements bring in.
            Leaf(dialog, "Controls/ButtonStandard").IsChecked = true;
            ImportTreeNodeViewModel text = Leaf(dialog, "Text");
            tree.WaitUntil(() => text.HasStandardDiffRows, AsyncWork, "the preview to list Text's differences");
            // What the row's differences button runs.
            dialog.ShowStandardDiffCommand.Execute(text);
            return false;
        });
        tree.Dialogs.AnswerNextInWindow<StandardDiffDetailsViewModel>(window =>
        {
            title = window.Title ?? "";
            shown = window.Text();
            window.Click(window.AffirmativeButton);
        });

        tree.PickMainMenu("Content", "Import", ".gumx…");

        title.ShouldStartWith("Text");
        shown.ShouldContain("FontSize");
        tree.SnapshotFiles().ShouldMatch(start, "cancelling the import changes no file");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CONT-008")]
    [Trait("Feature", "EDIT-001")]
    [Trait("Feature", "EDIT-002")]
    public void ImportGumx_AfterEditingAnExistingComponent_ThatEditCanStillBeUndoneAndRedone()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        tree.SaveAll();
        tree.Click(tree.NodeFor(ComponentNamed(tree.Project.Project, "Card")));
        tree.Grid.TypeAndEnter("Width", "175");
        using TempThemeCopy source = new TempThemeCopy("Standard");
        tree.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            tree.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview");
            dialog.DestinationSubfolder = "Imported";
            Leaf(dialog, "Controls/ButtonStandard").IsChecked = true;
            tree.WaitUntil(() => Leaf(dialog, "ButtonBehavior").IsChecked == true, AsyncWork, "the preview to include the button's behavior");
            return true;
        });

        tree.PickMainMenu("Content", "Import", ".gumx…");
        GumProjectSave project = WaitForTheImportsReload(tree);
        tree.Click(tree.NodeFor(ComponentNamed(project, "Card")));
        VariableGridHarness.StoredValue(ComponentNamed(project, "Card"), "Width").ShouldBe(175f);

        tree.Undo();
        VariableGridHarness.StoredValue(ComponentNamed(project, "Card"), "Width").ShouldBeNull("the edit made before the import is still in Card's history");

        tree.Redo();
        VariableGridHarness.StoredValue(ComponentNamed(project, "Card"), "Width").ShouldBe(175f);

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-022")]
    [Trait("Feature", "CONT-008")]
    public void ImportGumx_AStandardWithAnimations_ReplacesTheTargetsAnimationsWhole()
    {
        // A Standard replaces the target's Standard whole (#5340), and its animations go with it.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string targetAnimations = Path.Combine(tree.Project.ProjectFolder, "Standards", "TextAnimations.ganx");
        ElementAnimationsSave targetOnly = new ElementAnimationsSave();
        targetOnly.Animations.Add(new AnimationSave { Name = "TargetOnly" });
        tree.Project.WriteAnimations(tree.Project.Standard("Text"), targetOnly);
        using TempThemeCopy source = new TempThemeCopy("Standard");
        string sourceStandards = Path.Combine(Path.GetDirectoryName(source.ProjectFile)!, "Standards");
        SaveAnimations(Path.Combine(sourceStandards, "TextAnimations.ganx"), "Pulse");
        ListAnimationFile(Path.Combine(sourceStandards, "Text." + GumProjectSave.StandardExtension), "Standards/TextAnimations.ganx");
        tree.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        tree.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            tree.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview");
            Leaf(dialog, "Text").IsChecked = true;
            return true;
        });

        tree.PickMainMenu("Content", "Import", ".gumx…");
        WaitForTheImportsReload(tree);

        ElementAnimationsSave.Load(targetAnimations).Animations.Select(animation => animation.Name)
            .ShouldBe(new[] { "Pulse" }, "the source's animations replace the target's, none kept");

        tree.AssertOracles();
    }

    [Fact]
    [Trait("Feature", "CONT-008")]
    [Trait("Feature", "EDIT-001")]
    public void ImportGumx_AStandardWhoseFileIsUnchangedButWhoseAnimationsAreNot_UndoKeepsTheImportedAnimations()
    {
        DeviceTestThread.Run(ImportGumx_AStandardWhoseFileIsUnchangedButWhoseAnimationsAreNot_UndoKeepsTheImportedAnimationsBody);
    }

    private void ImportGumx_AStandardWhoseFileIsUnchangedButWhoseAnimationsAreNot_UndoKeepsTheImportedAnimationsBody()
    {
        // The reload keeps an unchanged element's history (#5339), but the element file alone does
        // not say whether the import replaced its animations (#5345).
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        string targetAnimations = Path.Combine(editor.ProjectFolder, "Standards", "TextAnimations.ganx");
        SaveAnimations(targetAnimations, "Old");
        StandardElementSave text = editor.Project.StandardElements.Single(standard => standard.Name == "Text");
        editor.Select(text);
        editor.StartScenario();
        // The tab adds animations only to screens and components, but renames a Standard's.
        editor.RightClick(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations.Single()));
        editor.Dialogs.AnswerNextUserString("Edited");
        editor.PickContextMenuItem("Rename Animation");
        ElementAnimationsSave.Load(targetAnimations).Animations.Select(animation => animation.Name).ShouldBe(new[] { "Edited" });
        using TempThemeCopy source = new TempThemeCopy("Standard");
        string sourceStandards = Path.Combine(Path.GetDirectoryName(source.ProjectFile)!, "Standards");
        File.Copy(Path.Combine(editor.ProjectFolder, "Standards", "Text." + GumProjectSave.StandardExtension),
            Path.Combine(sourceStandards, "Text." + GumProjectSave.StandardExtension), overwrite: true);
        SaveAnimations(Path.Combine(sourceStandards, "TextAnimations.ganx"), "Pulse");
        editor.Dialogs.AnswerNextOpenFile(source.ProjectFile);
        editor.Dialogs.AnswerNext<ImportFromGumxViewModel>(dialog =>
        {
            dialog.BrowseCommand.Execute(null);
            editor.WaitUntil(() => dialog.IsPreviewLoaded, AsyncWork, "the .gumx preview to load");
            Leaf(dialog, "Text").IsChecked = true;
            return true;
        });

        PickMainMenu("Content", "Import", ".gumx…");
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        editor.WaitUntil(() => projectManager.GumProjectSave != editor.Project, AsyncWork, "the project to reload after the import");
        StandardElementSave reloadedText = projectManager.GumProjectSave!.StandardElements.Single(standard => standard.Name == "Text");
        editor.Select(reloadedText);
        ElementAnimationsSave.Load(targetAnimations).Animations.Select(animation => animation.Name).ShouldBe(new[] { "Pulse" });

        editor.Undo();

        ElementAnimationsSave.Load(targetAnimations).Animations.Select(animation => animation.Name)
            .ShouldBe(new[] { "Pulse" }, "undoing the edit made before the import must not write the pre-import animations back");
    }

    #endregion

    private static void PickMainMenu(params string[] path)
    {
        IEnumerable<MenuItemModel> items = Services.GetRequiredService<MenuModel>().TopLevelItems;
        MenuItemModel? item = null;
        foreach (string header in path)
        {
            item = items.Single(candidate => !candidate.IsSeparator && candidate.Header == header);
            items = item.Items;
        }
        item!.Invoke();
    }

    private static void SaveAnimations(string path, string animationName)
    {
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = animationName });
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        animations.Save(path);
    }

    /// <summary>Lists <paramref name="relativePath"/> in the AnimationFiles of the standard saved at <paramref name="standardFile"/>, as a v11 project the tool saved has it (#7981).</summary>
    private static void ListAnimationFile(string standardFile, string relativePath)
    {
        string text = File.ReadAllText(standardFile);
        File.WriteAllText(standardFile, text.Replace("</StandardElementSave>",
            $"<AnimationFiles><AnimationFile>{relativePath}</AnimationFile></AnimationFiles></StandardElementSave>"));
    }

    private static ComponentSave ComponentNamed(GumProjectSave project, string name) =>
        project.Components.Single(component => component.Name == name);

    /// <summary>The project of a Forms theme as the test output stages it.</summary>
    internal static GumProjectSave StagedTheme(string name)
    {
        string gumx = Path.Combine(AppContext.BaseDirectory, "Content", "FormsThemes", name, "GumProject.gumx");
        return GumProjectSave.Load(gumx, out _) ?? throw new InvalidOperationException($"The staged {name} theme did not load from {gumx}.");
    }

    /// <summary>A staged Forms theme, a complete Gum project, copied to a temp folder to import from.</summary>
    private sealed class TempThemeCopy : IDisposable
    {
        private readonly string _folder;

        public TempThemeCopy(string themeName)
        {
            string from = Path.Combine(AppContext.BaseDirectory, "Content", "FormsThemes", themeName);
            _folder = Path.Combine(Path.GetTempPath(), "GumImportScenarios", Guid.NewGuid().ToString("N"));
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(_folder, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            ProjectFile = Path.Combine(_folder, "GumProject.gumx");
        }

        public string ProjectFile { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A file watcher may still hold it; the temp folder is cleaned up later.
            }
        }
    }

    private static ImportTreeNodeViewModel Leaf(ImportFromGumxViewModel dialog, string fullName)
    {
        IEnumerable<ImportTreeNodeViewModel> Walk(IEnumerable<ImportTreeNodeViewModel> nodes) =>
            nodes.SelectMany(node => Walk(node.Children).Prepend(node));
        return Walk(dialog.RootNodes).SingleOrDefault(node => node.IsLeaf && node.FullName == fullName)
            ?? throw new InvalidOperationException($"The import preview lists no {fullName}.");
    }

    /// <summary>
    /// Waits for the import a dialog started to end: both imports end by saving and reopening the
    /// project, which gives the tool a new project object. Returns that project.
    /// </summary>
    private static GumProjectSave WaitForTheImportsReload(ProjectTreeHarness tree)
    {
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        tree.WaitUntil(() => projectManager.GumProjectSave != tree.Project.Project, AsyncWork, "the project to reload after the import");
        return projectManager.GumProjectSave.ShouldNotBeNull();
    }

    private static List<string> MainMenuHeaders(string topLevel) =>
        Services.GetRequiredService<MenuModel>().GetItem(topLevel)!.Items.Select(item => item.Header ?? "").ToList();

    private static string ElementFile(ProjectTreeHarness tree, string subfolder, string elementName, string extension) =>
        Path.Combine(tree.Project.ProjectFolder, subfolder, elementName.Replace('/', Path.DirectorySeparatorChar) + "." + extension);
}
