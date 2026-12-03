using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Gum.Cli.Tests;

// The same project built three ways: by reference (the game loads the .gumx), FullyInCode (the
// generated class builds everything) and FindByName (the generated class wraps what the .gumx built).
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedScreenBuildModeTests : GeneratedFormsConstructionHarness
{
    public GeneratedScreenBuildModeTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Fact]
    public void FullyInCode_BuildsTheTreeTheProjectDescribes_AndTheHandWrittenHalfWorks()
    {
        Assembly generated = GenerateAndCompile(editProject: AddHomeScreen, afterCodegen: WriteHandWrittenHalf);
        object screen = Construct(generated, "HomeScreen");
        string fullyInCode = DescribeTree((global::Gum.Wireframe.GraphicalUiElement)Get(screen, "Visual")!);
        LoadProjectForFindByName();
        string byReference = DescribeTree(BuildByNameWithoutGeneratedClasses(generated, HomeScreenName));

        fullyInCode.ShouldBe(byReference, "FullyInCode and loading the .gumx should show the same tree");
        byReference.ShouldContain("Heading: 0,0 140x");
        byReference.ShouldContain("Text=Welcome Red=200");
        byReference.ShouldContain("Card1: 12,0 130x");
        byReference.ShouldContain("Text=Card title Red=10");
        byReference.ShouldContain("StartButton: 0,50 100x");
        ShouldHandleClicksAndBindingContext(screen, generated);
    }

    [Fact]
    public void FindByName_WrapsTheTreeTheProjectBuilt_AndTheHandWrittenHalfWorks()
    {
        Assembly generated = GenerateAndCompile(
            OutputLibrary.GumForms, ObjectInstantiationType.FindByName, editProject: AddHomeScreen, afterCodegen: WriteHandWrittenHalf);
        // The generated type registers itself from its module initializer, which runs on first use.
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();

        global::Gum.Wireframe.GraphicalUiElement visual = BuildByReference(HomeScreenName);
        string before = DescribeTree(visual);
        // The generated screen registered itself, so the loaded visual already has it as its Forms control.
        object screen = Get(visual, "FormsControlAsObject")!;
        screen.GetType().ShouldBe(TypeNamed(generated, "HomeScreen"));

        Get(screen, "Heading").ShouldBeSameAs(visual.GetGraphicalUiElementByName("Heading"));
        Get(screen, "Card1.Visual").ShouldBeSameAs(visual.GetGraphicalUiElementByName("Card1"));
        Get(screen, "StartButton.Visual").ShouldBeSameAs(visual.GetGraphicalUiElementByName("StartButton"));
        DescribeTree(visual).ShouldBe(before, "wrapping the tree should not change it");
        ShouldHandleClicksAndBindingContext(screen, generated);
    }

    // #8682: a generated screen does not claim the cursor over its empty area; its children still get events.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void GeneratedScreen_VisualHasEventsFalse_AndExposesChildrenEvents(ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType, editProject: AddHomeScreen);
        object visual;
        if (instantiationType == ObjectInstantiationType.FullyInCode)
        {
            visual = Get(Construct(generated, "HomeScreen"), "Visual")!;
        }
        else
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
            LoadProjectForFindByName();
            visual = BuildByReference(HomeScreenName);
        }

        Get(visual, "HasEvents").ShouldBe(false);
        Get(visual, "ExposeChildrenEvents").ShouldBe(true);
    }

    // #8682: a legacy FullyInCode screen whose base is an InteractiveGue (here through DefaultScreenBase) also
    // stops claiming the cursor. The default GraphicalUiElement base, which has no HasEvents, still compiles.
    [Theory]
    [InlineData("global::Gum.GueDeriving.ContainerRuntime")]
    [InlineData("")]
    public void LegacyMonoGameFullyInCodeScreen_InteractiveBase_HasEventsFalse(string defaultScreenBase)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode,
            editProject: AddHomeScreen, editSettings: settings => settings.DefaultScreenBase = defaultScreenBase);

        object screen = Activator.CreateInstance(TypeNamed(generated, "HomeScreenRuntime"), true, true)!;

        if (defaultScreenBase.Length > 0)
        {
            Get(screen, "HasEvents").ShouldBe(false);
            Get(screen, "ExposeChildrenEvents").ShouldBe(true);
        }
        else
        {
            screen.GetType().GetProperty("HasEvents").ShouldBeNull();
        }
    }

    // #8750: false is only the screen's default, so a modal screen can turn HasEvents back on from its file
    // or from CustomInitialize.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode, true)]
    [InlineData(ObjectInstantiationType.FindByName, true)]
    [InlineData(ObjectInstantiationType.FullyInCode, false)]
    [InlineData(ObjectInstantiationType.FindByName, false)]
    public void GeneratedScreen_HasEventsSetByScreen_IsKept(ObjectInstantiationType instantiationType, bool setInFile)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType,
            editProject: project =>
            {
                AddHomeScreen(project);
                if (setInFile)
                {
                    SetValue(project.Screens.Single(item => item.Name == HomeScreenName), "HasEvents", "bool", true);
                }
            },
            afterCodegen: setInFile ? null : WriteCustomInitializeTurningOnHasEvents);
        object visual;
        if (instantiationType == ObjectInstantiationType.FullyInCode)
        {
            visual = Get(Construct(generated, "HomeScreen"), "Visual")!;
        }
        else
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
            LoadProjectForFindByName();
            visual = BuildByReference(HomeScreenName);
        }

        Get(visual, "HasEvents").ShouldBe(true);
    }

    private void WriteCustomInitializeTurningOnHasEvents()
    {
        string custom = Directory.GetFiles(TempDirectory, "HomeScreen.cs", SearchOption.AllDirectories).Single();
        File.WriteAllText(custom,
            "namespace MyGame.Screens.Screens;\n" +
            "partial class HomeScreen\n{\n" +
            "    partial void CustomInitialize() => Visual.HasEvents = true;\n" +
            "}\n");
    }

    private const string HomeScreenName = "Screens/HomeScreen";

    // A screen a beginner builds: a heading, a card component and a button, with sizes, text and color set.
    private static void AddHomeScreen(GumProjectSave project)
    {
        ComponentSave card = AddComponent(project, "Elements/Card", "Container", ("Title", "Text"));
        SetValue(card, "Width", "float", 120f);
        SetValue(card, "Title.Text", "string", "Card title");
        SetValue(card, "Title.Red", "int", 10);

        ScreenSave screen = AddScreen(project, HomeScreenName, null, ("Heading", "Text"));
        screen.Instances.Add(new InstanceSave { Name = "Card1", BaseType = "Elements/Card", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "StartButton", BaseType = "Controls/ButtonStandard", ParentContainer = screen });
        SetValue(screen, "Heading.Text", "string", "Welcome");
        SetValue(screen, "Heading.Red", "int", 200);
        SetValue(screen, "Heading.Width", "float", 140f);
        SetValue(screen, "Card1.X", "float", 12f);
        SetValue(screen, "Card1.Width", "float", 130f);
        SetValue(screen, "StartButton.Width", "float", 100f);
        SetValue(screen, "StartButton.Y", "float", 50f);
    }

    // The hand-written half a beginner adds: a click handler and a binding on generated instances.
    private void WriteHandWrittenHalf()
    {
        string custom = Directory.GetFiles(TempDirectory, "HomeScreen.cs", SearchOption.AllDirectories).Single();
        File.WriteAllText(custom,
            "namespace MyGame.Screens.Screens;\n" +
            "public class HomeVm { public string Label { get; set; } = \"\"; }\n" +
            "partial class HomeScreen\n{\n" +
            "    public int Clicks { get; set; }\n" +
            "    partial void CustomInitialize()\n    {\n" +
            "        StartButton.Click += (sender, args) => Clicks++;\n" +
            "        StartButton.SetBinding(nameof(StartButton.Text), nameof(HomeVm.Label));\n" +
            "    }\n}\n");
    }

    private static void ShouldHandleClicksAndBindingContext(object screen, Assembly generated)
    {
        object button = Get(screen, "StartButton")!;
        button.GetType().GetMethod("PerformClick")!.Invoke(button, new object?[] { null });
        Get(screen, "Clicks").ShouldBe(1, "the hand-written Click handler on the generated button");

        object viewModel = Activator.CreateInstance(TypeNamed(generated, "HomeVm"))!;
        viewModel.GetType().GetProperty("Label")!.SetValue(viewModel, "Start game");
        screen.GetType().GetProperty("BindingContext")!.SetValue(screen, viewModel);
        Get(button, "Text").ShouldBe("Start game", "the binding the hand-written half set on the generated button");
    }
}
