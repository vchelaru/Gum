using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Cli.Commands;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The shared oracles pass on a project nobody edited, and each one fails on the damage it exists
/// to catch, so a green scenario means the checks ran rather than that they cannot fail.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ProjectOracleTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    [AvaloniaFact]
    public void OpenedProject_PassesEveryOracle()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();

        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void ATabAScenarioLeftShowing_IsHiddenAgainWhenTheHarnessIsDisposed()
    {
        AvaloniaTabManager tabs = (AvaloniaTabManager)Services.GetRequiredService<ITabManager>();
        AvaloniaPluginTab animations = tabs.AllTabs.Single(tab => tab.Title == "Animations");
        animations.Hide();

        using (ProjectTreeHarness tree = new ProjectTreeHarness())
        {
            ComponentSave button = tree.Project.AddComponent("Button");
            File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Components", "ButtonAnimations.ganx"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ElementAnimationsSave>\r\n  <Animations />\r\n</ElementAnimationsSave>");
            tree.Click(tree.RootNode("Components"));
            tree.Click(tree.NodeFor(button));
            animations.IsVisible.ShouldBeTrue("selecting an element with an animation file shows the tab");
        }

        animations.IsVisible.ShouldBeFalse("the tab outlives the test, and showing would break the next one's View Animations");
    }

    [AvaloniaFact]
    public void ATabATestLeftShowingWithoutTheTreeHarness_IsHiddenWhenTheNextHarnessStarts()
    {
        ToolStartup.EnsureInitialized();
        AvaloniaTabManager tabs = (AvaloniaTabManager)Services.GetRequiredService<ITabManager>();
        AvaloniaPluginTab animations = tabs.AllTabs.Single(tab => tab.Title == "Animations");
        try
        {
            // A test on the bare fixture selects an element with an animation file, which shows the tab.
            using (ToolProjectFixture fixture = new ToolProjectFixture("GumProjectOracles"))
            {
                ComponentSave button = fixture.AddComponent("Button");
                fixture.SelectedState.SelectedElement = null;
                File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Components", "ButtonAnimations.ganx"),
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ElementAnimationsSave>\r\n  <Animations />\r\n</ElementAnimationsSave>");
                fixture.SelectedState.SelectedElement = button;
                animations.IsVisible.ShouldBeTrue("selecting an element with an animation file shows the tab");
            }

            using ProjectTreeHarness tree = new ProjectTreeHarness();
            animations.IsVisible.ShouldBeFalse("every harness starts with the head's tabs as the tool starts them");
            tree.PickMainMenu("View", "View Animations");
            animations.IsVisible.ShouldBeTrue();
        }
        finally
        {
            animations.Hide();
        }
    }

    [AvaloniaFact]
    [Trait("Feature", "FILE-001")]
    public void NewProject_ReloadResavesUnchanged()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumProjectOracles");
        Services.GetRequiredService<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        ProjectFileSnapshot created = ProjectFileSnapshot.Take(fixture.ProjectFolder);

        fixture.SaveAndReload();

        ProjectFileSnapshot.Take(fixture.ProjectFolder).ShouldMatch(created, "saving a reopened new project changed it");
    }

    [AvaloniaFact]
    public void AJsonProjectGumcliResaved_OpensUnchanged_AndSaveAllWritesGumclisBytes()
    {
        using EnumFixups fixups = new EnumFixups();
        using ToolProjectFixture fixture = new ToolProjectFixture("GumProjectOracles", "Harness.gumj");
        WriteFormsProject(fixture.ProjectFilePath);
        ResaveWithGumcli(fixture.ProjectFilePath);
        ProjectFileSnapshot resaved = TakeWithoutUserSettings(fixture);
        using ToolExceptionWatch watch = new ToolExceptionWatch();

        fixture.OpenProject(fixture.ProjectFilePath);

        Services.GetRequiredService<IProjectManager>().HaveErrorsOccurredLoadingProject.ShouldBeFalse();
        watch.OutputWritten.ShouldNotContain("Re-saving");
        TakeWithoutUserSettings(fixture).ShouldMatch(resaved, "opening what gumcli resave wrote changed it");

        Services.GetRequiredService<IFileCommands>().SaveAll();

        TakeWithoutUserSettings(fixture).ShouldMatch(resaved, "the tool's Save All and gumcli resave write different bytes");
        watch.AssertClean();
        StateSave main = fixture.Project.Screens.Single(item => item.Name == "Main").DefaultState!;
        main.GetValue("Item2.Target1.NameText.Text").ShouldBe("Hello");
        main.GetValue("Icon.MyPluginId").ShouldBe(7);
    }

    [AvaloniaFact]
    public void AJsonElementFileWrittenByAnotherTool_TheToolsSaveAndGumclisResaveAgree()
    {
        using EnumFixups fixups = new EnumFixups();
        using ToolProjectFixture fixture = new ToolProjectFixture("GumProjectOracles", "Harness.gumj");
        WriteFormsProject(fixture.ProjectFilePath);
        ResaveWithGumcli(fixture.ProjectFilePath);
        string componentFile = Path.Combine(fixture.ProjectFolder, "Components", "Leaf.gucj");
        string foreign = RewriteAsAnotherTool(File.ReadAllText(componentFile));
        File.WriteAllText(componentFile, foreign);

        fixture.OpenProject(fixture.ProjectFilePath);
        Services.GetRequiredService<IFileCommands>().SaveAll();
        ProjectFileSnapshot savedByTool = TakeWithoutUserSettings(fixture);
        File.ReadAllText(componentFile).ShouldNotBe(foreign);

        File.WriteAllText(componentFile, foreign);
        ResaveWithGumcli(fixture.ProjectFilePath);

        TakeWithoutUserSettings(fixture).ShouldMatch(savedByTool, "gumcli resave and the tool's Save All write different bytes");
    }

    // A Forms project plus what the template lacks: a category with no states, values stored two instances
    // deep, values no type declares, a variable that sets nothing, a file outside the project, a slot and a lock.
    private static void WriteFormsProject(string projectPath)
    {
        new FormsTemplateCreator().Create(projectPath);
        GumProjectSave project = GumProjectSave.Load(projectPath, out _)!;

        ComponentSave leaf = new ComponentSave { Name = "Leaf", BaseType = "Container" };
        StateSave leafState = AddDefaultState(leaf);
        AddInstance(leaf, "NameText", "Text");
        leafState.SetValue("NameText.Text", "Say \"hi\" & <go>", "string");
        leafState.SetValue("NameText.X", 4f, "float");
        leafState.Variables.Add(new VariableSave { Name = "NameText.Y", Type = "float", Value = 0f, SetsValue = false });
        ComponentSave row = new ComponentSave { Name = "Row", BaseType = "Container" };
        AddDefaultState(row);
        AddInstance(row, "Target1", "Leaf").IsSlot = true;
        ScreenSave main = new ScreenSave { Name = "Main" };
        StateSave mainState = AddDefaultState(main);
        main.Categories.Add(new StateSaveCategory { Name = "Mode" });
        AddInstance(main, "Item2", "Row");
        AddInstance(main, "Icon", "Sprite").Locked = true;
        mainState.SetValue("Item2.Target1.NameText.Text", "Hello", "string");
        mainState.SetValue("Icon.MyPluginId", 7, "int");
        mainState.SetValue("Icon.MyPluginName", "Icon_A", "string");
        mainState.SetValue("Icon.SourceFile", "../Content/a.png", "string");

        project.Components.Add(leaf);
        project.Components.Add(row);
        project.Screens.Add(main);
        project.ComponentReferences.Add(new ElementReference { Name = leaf.Name, ElementType = ElementType.Component });
        project.ComponentReferences.Add(new ElementReference { Name = row.Name, ElementType = ElementType.Component });
        project.ScreenReferences.Add(new ElementReference { Name = main.Name, ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
    }

    private static StateSave AddDefaultState(ElementSave element)
    {
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        return state;
    }

    private static InstanceSave AddInstance(ElementSave element, string name, string type)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = type, ParentContainer = element };
        element.Instances.Add(instance);
        return instance;
    }

    // The first variable moved last, characters Gum escapes left as they are, a wider indent and LF line ends.
    private static string RewriteAsAnotherTool(string json)
    {
        JsonNode element = JsonNode.Parse(json)!;
        JsonArray variables = element["States"]![0]!["Variables"]!.AsArray();
        variables.Count.ShouldBeGreaterThan(1);
        JsonNode first = variables[0]!;
        variables.RemoveAt(0);
        variables.Add(first);
        return element.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            IndentSize = 4,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    private static void ResaveWithGumcli(string projectPath)
    {
        // Loading a project points the global finder at it; the tool's must come back.
        GumProjectSave? toolProject = ObjectFinder.Self.GumProjectSave;
        try
        {
            ResaveCommand.Create().Invoke(new[] { projectPath }).ShouldBe(0);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = toolProject;
        }
    }

    // The tool keeps the user's own settings for a project beside it; gumcli does not write them.
    private static ProjectFileSnapshot TakeWithoutUserSettings(ToolProjectFixture fixture)
    {
        File.Delete(Path.ChangeExtension(fixture.ProjectFilePath, ".user.setj"));
        return ProjectFileSnapshot.Take(fixture.ProjectFolder);
    }

    [AvaloniaFact]
    public void AnEditTheToolDidNotSave_FailsTheSaveOracle()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");

        button.DefaultState!.SetValue("Width", 321f, "float");

        Should.Throw<ShouldAssertException>(tree.AssertOracles).Message.ShouldContain("had not auto-saved");
    }

    [AvaloniaFact]
    public void AFileThatChanged_FailsTheFileComparison()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ProjectFileSnapshot before = tree.SnapshotFiles();

        File.AppendAllText(tree.Project.ProjectFilePath, "<!-- edited -->");

        Should.Throw<ShouldAssertException>(() => tree.SnapshotFiles().ShouldMatch(before, "nothing was edited"))
            .Message.ShouldContain("changed: " + Path.GetFileName(tree.Project.ProjectFilePath));
    }

    [AvaloniaFact]
    public void AnInstanceOfAMissingType_FailsTheCheckOracle()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        button.Instances.Add(new InstanceSave { Name = "Ghost", BaseType = "NoSuchComponent", ParentContainer = button });
        tree.SaveAll();

        Should.Throw<ShouldAssertException>(() => ProjectOracles.AssertCheckClean(tree.Project.ProjectFilePath))
            .Message.ShouldContain("Button");
        ObjectFinder.Self.GumProjectSave.ShouldBeSameAs(tree.Project.Project);
    }

    [AvaloniaFact]
    public void AReferenceToAMissingComponent_FailsTheCheckOracle()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Width = Components/NoSuchStyles.Width");
        button.DefaultState!.VariableLists.Add(references);
        tree.SaveAll();

        Should.Throw<ShouldAssertException>(() => ProjectOracles.AssertCheckClean(tree.Project.ProjectFilePath))
            .Message.ShouldContain("Components/NoSuchStyles");
        ObjectFinder.Self.GumProjectSave.ShouldBeSameAs(tree.Project.Project);
    }

    [AvaloniaFact]
    public void ATreeMissingANode_FailsTheTreeOracle()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");

        tree.RootNode("Components").Nodes.Remove(tree.NodeFor(button));

        Should.Throw<ShouldAssertException>(() => ProjectOracles.AssertTreeMatchesSavedProject(tree.TreeManager, tree.Project.ProjectFilePath))
            .Message.ShouldContain("Components/Button");
        tree.TreeManager.RefreshUi();
    }

    [AvaloniaFact]
    public void AnOutputErrorOrAUiThreadException_FailsTheExceptionWatch()
    {
        using ToolExceptionWatch outputWatch = new ToolExceptionWatch();
        Services.GetRequiredService<IOutputManager>().AddError("Something broke");
        Should.Throw<ShouldAssertException>(outputWatch.AssertClean).Message.ShouldContain("Something broke");

        using ToolExceptionWatch crashWatch = new ToolExceptionWatch();
        Dispatcher.UIThread.Post(() => throw new InvalidOperationException("A posted job threw"));
        Dispatcher.UIThread.RunJobs();
        Should.Throw<ShouldAssertException>(crashWatch.ThrowIfCrashed).Message.ShouldContain("A posted job threw");
    }
}
