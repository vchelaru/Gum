using Gum.ProjectServices.Editing;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Gum.Logic;
using CommunityToolkit.Mvvm.Messaging;
using GumRuntime;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// A behavior (or an element's Forms values) reloaded from disk after an external edit must re-apply the
/// behavior's tool-only references to the components that implement it and to the elements holding
/// instances of those components. The tool stores a reference's result as a materialized value in the
/// default state, so the reload alone leaves it at what the old reference produced.
/// </summary>
public class FileChangeReloadBehaviorTests : BaseTestClass
{
    private const string BehaviorName = "ButtonBehavior";
    private const string ButtonName = "Controls/ButtonStandard";
    private const string OtherButtonName = "Controls/OtherButton";
    private const string ScreenName = "MenuScreen";
    private const string CategoryReference = "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"";
    private const string EditedCategoryReference = "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Greyed\"";

    private readonly string _tempDirectory;
    private GumProjectSave _project = null!;
    private FileChangeReactionLogic _reaction = null!;
    private VariableReferenceLogic _referenceLogic = null!;
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<IWireframeObjectManager> _wireframe = new();
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly Mock<IPluginManager> _pluginManager = new();
    private IUndoManager _undo = new Mock<IUndoManager>().Object;
    private ElementSave? _selected;

    public FileChangeReloadBehaviorTests()
    {
        GumExpressionService.Initialize();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumReloadBehavior_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try { Directory.Delete(_tempDirectory, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    private string BehaviorFile => Path.Combine(_tempDirectory, "Behaviors", BehaviorName + ".behj");

    private static BehaviorSave BuildBehavior(params string[] references)
    {
        BehaviorSave behavior = new BehaviorSave { Name = BehaviorName };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.ToolOnlyVariableReferences.AddRange(references);
        return behavior;
    }

    private static ComponentSave BuildButton(string name, bool implementsBehavior, bool isEnabled = false)
    {
        ComponentSave button = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = button };
        defaultState.Variables.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = isEnabled, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Type = "string", Name = "ButtonCategoryState", Value = isEnabled ? "Enabled" : "Disabled", SetsValue = true });
        button.States.Add(defaultState);
        if (implementsBehavior)
        {
            button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = BehaviorName });
        }
        return button;
    }

    /// <summary>A screen with a disabled instance of each button, holding the value the old reference produced.</summary>
    private static ScreenSave BuildScreen(params string[] buttonNames)
    {
        ScreenSave screen = new ScreenSave { Name = ScreenName };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        foreach (string buttonName in buttonNames)
        {
            string instanceName = "Play" + buttonName.Substring(buttonName.IndexOf('/') + 1);
            screen.Instances.Add(new InstanceSave { Name = instanceName, BaseType = buttonName, ParentContainer = screen });
            defaultState.Variables.Add(new VariableSave { Type = "bool", Name = instanceName + ".IsEnabled", Value = false, SetsValue = true });
            defaultState.Variables.Add(new VariableSave { Type = "string", Name = instanceName + ".ButtonCategoryState", Value = "Disabled", SetsValue = true });
        }
        return screen;
    }

    /// <summary>Saves the project and the behavior, then loads them back the way the tool does.</summary>
    private void Arrange(params ElementSave[] elements)
    {
        GumProjectSave authored = new GumProjectSave { FullFileName = Path.Combine(_tempDirectory, "Project.gumj") };
        foreach (ElementSave element in elements)
        {
            if (element is ScreenSave screen)
            {
                authored.Screens.Add(screen);
                authored.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
            }
            else
            {
                authored.Components.Add((ComponentSave)element);
                authored.ComponentReferences.Add(new ElementReference { Name = element.Name, ElementType = ElementType.Component });
            }
        }
        authored.BehaviorReferences.Add(new BehaviorReference { Name = BehaviorName });
        authored.Behaviors.Add(BuildBehavior(CategoryReference));
        ObjectFinder.Self.GumProjectSave = authored;
        authored.Initialize();
        authored.Save(authored.FullFileName, saveElements: true);
        Directory.CreateDirectory(Path.GetDirectoryName(BehaviorFile)!);
        authored.Behaviors[0].Save(BehaviorFile);

        _project = GumProjectSave.Load(authored.FullFileName);
        ObjectFinder.Self.GumProjectSave = _project;
        _project.Initialize();

        _fileCommands.Setup(f => f.ProjectDirectory).Returns(new FilePath(_tempDirectory + Path.DirectorySeparatorChar));
        Mock<IProjectState> projectState = new();
        projectState.Setup(p => p.GumProjectSave).Returns(_project);
        _wireframe.Setup(w => w.AllIpsos).Returns(new List<GraphicalUiElement>());

        VariableReferenceLogic referenceLogic = new VariableReferenceLogic(
            _guiCommands.Object,
            new Mock<IWireframeCommands>().Object,
            new Mock<IDialogService>().Object,
            _fileCommands.Object,
            new VariableReferenceValidator(), new VariableReferenceCascade(),
            new Mock<IDispatcher>().Object,
            _wireframe.Object);

        _referenceLogic = referenceLogic;
        _reaction = new FileChangeReactionLogic(
            _selectedState.Object,
            new Mock<IWireframeCommands>().Object,
            _guiCommands.Object,
            _fileCommands.Object,
            new Mock<IOutputManager>().Object,
            _wireframe.Object,
            projectState.Object,
            new Mock<IStandardElementsManagerGumTool>().Object,
            _pluginManager.Object,
            new Mock<IDialogService>().Object,
            new UnsavedChangesTracker(),
            referenceLogic,
            _undo);
    }

    private void EditBehaviorOnDisk(params string[] references) =>
        BuildBehavior(references.Length > 0 ? references : new[] { EditedCategoryReference }).Save(BehaviorFile);

    private void ReloadBehavior() => _reaction.ReactToFileChanged(new FilePath(BehaviorFile));

    private string ElementFile(string name) => Path.Combine(_tempDirectory, name == ScreenName ? "Screens" : "Components", name + (name == ScreenName ? ".gusj" : ".gucj"));

    private object? GetValue(string elementName, string variableName)
    {
        ElementSave? element = ObjectFinder.Self.GetElementSave(elementName);
        element.ShouldNotBeNull(elementName);
        return element.DefaultState.Variables.FirstOrDefault(v => v.Name == variableName)?.Value;
    }

    private void VerifySaved(string elementName, Times times) =>
        _fileCommands.Verify(f => f.TryAutoSaveElement(It.Is<ElementSave>(e => e.Name == elementName)), times);

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldReapplyItsReferencesToTheImplementingComponent()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true));
        EditBehaviorOnDisk();

        ReloadBehavior();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldReapplyItsReferencesToInstancesOfTheImplementingComponent()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        EditBehaviorOnDisk();

        ReloadBehavior();

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Greyed");
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldSaveTheElementsItChanged()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true));
        EditBehaviorOnDisk();

        ReloadBehavior();

        VerifySaved(ButtonName, Times.AtLeastOnce());
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldSaveTheElementsHoldingInstancesOfTheComponent()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        EditBehaviorOnDisk();

        ReloadBehavior();

        VerifySaved(ScreenName, Times.AtLeastOnce());
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldRefreshTheCanvasAndTheVariablesTab()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        EditBehaviorOnDisk();

        ReloadBehavior();

        _wireframe.Verify(w => w.RefreshAll(It.IsAny<bool>(), It.IsAny<bool>()), Times.AtLeastOnce());
        _guiCommands.Verify(g => g.RefreshVariables(true), Times.AtLeastOnce());
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFile_ShouldLeaveElementsThatDoNotUseTheBehaviorAlone()
    {
        Arrange(
            BuildButton(ButtonName, implementsBehavior: true, isEnabled: true),
            BuildButton(OtherButtonName, implementsBehavior: false, isEnabled: true),
            BuildScreen(OtherButtonName));
        EditBehaviorOnDisk();

        ReloadBehavior();

        GetValue(OtherButtonName, "ButtonCategoryState").ShouldBe("Enabled");
        GetValue(ScreenName, "PlayOtherButton.ButtonCategoryState").ShouldBe("Disabled");
        VerifySaved(OtherButtonName, Times.Never());
        VerifySaved(ScreenName, Times.Never());
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFileWithNothingNewToApply_ShouldNotSaveAnything()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));

        ReloadBehavior();

        _fileCommands.Verify(f => f.TryAutoSaveElement(It.IsAny<ElementSave>()), Times.Never());
    }

    [Fact]
    public void DeferDependentUpdates_BehaviorFile_ShouldApplyOnceTheScopeCloses()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        EditBehaviorOnDisk();

        using (_reaction.DeferDependentUpdates())
        {
            ReloadBehavior();

            GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Disabled");
            _fileCommands.Verify(f => f.TryAutoSaveElement(It.IsAny<ElementSave>()), Times.Never());
        }

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Greyed");
        VerifySaved(ScreenName, Times.AtLeastOnce());
    }

    [Fact]
    public void ReactToFileChanged_ComponentFile_ShouldReapplyTheBehaviorReferencesToTheReloadedComponent()
    {
        // The class of the behavior case: a Forms value edited outside the tool changes what the
        // component's behavior derives from it.
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true));
        string file = ElementFile(ButtonName);
        string text = File.ReadAllText(file);
        Regex isEnabled = new(@"(""Name"": ""IsEnabled"",\s*""Type"": ""bool"",\s*""SetsValue"": true,\s*""ValueAsBool"": )true");
        isEnabled.IsMatch(text).ShouldBeTrue("the saved file should hold IsEnabled");
        File.WriteAllText(file, isEnabled.Replace(text, "${1}false"));

        _reaction.ReactToFileChanged(new FilePath(file));

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Disabled");
    }

    private void EditIsEnabledOnDisk(string elementName, bool from, bool to)
    {
        string file = ElementFile(elementName);
        string text = File.ReadAllText(file);
        Regex isEnabled = new(@"(""Name"": ""IsEnabled"",\s*""Type"": ""bool"",\s*""SetsValue"": true,\s*""ValueAsBool"": )" + from.ToString().ToLowerInvariant());
        isEnabled.IsMatch(text).ShouldBeTrue("the saved file should hold IsEnabled");
        File.WriteAllText(file, isEnabled.Replace(text, "${1}" + to.ToString().ToLowerInvariant()));
    }

    [Fact]
    public void ReactToFileChanged_ComponentFileWithIsEnabledBackToTrue_ShouldResetTheDerivedValueItHeld()
    {
        // The component stored "Disabled" because IsEnabled was false. IsEnabled now decides again, and the
        // reference resolves to the resting value, which must replace the stale "Disabled".
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false));
        EditIsEnabledOnDisk(ButtonName, from: false, to: true);

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Enabled");
    }

    // ButtonStandard is disabled and implements the behavior; OtherButton is enabled, implements it, and the
    // screen holds a disabled instance of it (an instance equal to its component's value stores nothing).
    private void ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother(ComponentSave? otherButton = null) =>
        Arrange(
            BuildButton(ButtonName, implementsBehavior: true, isEnabled: false),
            otherButton ?? BuildButton(OtherButtonName, implementsBehavior: true, isEnabled: true),
            BuildScreen(OtherButtonName));

    private const string InstanceCategory = "PlayOtherButton.ButtonCategoryState";
    private const string InstanceLabel = "PlayOtherButton.ButtonLabelState";
    private const string LabelReference = "ButtonLabelState = IsEnabled ? \"On\" : \"Off\"";

    [Fact]
    public void ReactToFileChanged_BehaviorFileThatNowResolvesToTheRestingValue_ShouldResetTheComponentAndItsInstances()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        EditBehaviorOnDisk("ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Enabled\"");

        ReloadBehavior();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Enabled");
        // The instance override equals what its component resolves to now, so it is gone.
        GetValue(ScreenName, InstanceCategory).ShouldBeNull();
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFileWithALineRemoved_ShouldRemoveTheValuesItMaterialized()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        EditBehaviorOnDisk("// no references left");

        ReloadBehavior();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBeNull();
        GetValue(ScreenName, InstanceCategory).ShouldBeNull();
        VerifySaved(ButtonName, Times.AtLeastOnce());
        VerifySaved(ScreenName, Times.AtLeastOnce());
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFileWithOneOfTwoLinesRemoved_ShouldKeepTheOtherLinesValue()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        EditBehaviorOnDisk(CategoryReference, LabelReference);
        ReloadBehavior();
        GetValue(ButtonName, "ButtonLabelState").ShouldBe("Off");
        GetValue(ScreenName, InstanceLabel).ShouldBe("Off");

        EditBehaviorOnDisk(CategoryReference);
        ReloadBehavior();

        GetValue(ButtonName, "ButtonLabelState").ShouldBeNull();
        GetValue(ScreenName, InstanceLabel).ShouldBeNull();
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Disabled");
        GetValue(ScreenName, InstanceCategory).ShouldBe("Disabled");
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFileWithALineAdded_ShouldMaterializeItOnTheComponentAndItsInstances()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        EditBehaviorOnDisk(CategoryReference, LabelReference);

        ReloadBehavior();

        GetValue(ButtonName, "ButtonLabelState").ShouldBe("Off");
        GetValue(ScreenName, InstanceLabel).ShouldBe("Off");
    }

    [Fact]
    public void ReactToFileChanged_ComponentFileThatNoLongerImplementsTheBehavior_ShouldRemoveTheValuesItMaterialized()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        BuildButton(ButtonName, implementsBehavior: false, isEnabled: false).Save(ElementFile(ButtonName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

        GetValue(ButtonName, "ButtonCategoryState").ShouldBeNull();
    }

    [Fact]
    public void ReactToFileChanged_ComponentFileThatNoLongerImplementsTheBehavior_ShouldRemoveTheValuesItsInstancesHold()
    {
        ArrangeDisabledButtonAndScreenWithDisabledInstanceOfAnother();
        BuildButton(OtherButtonName, implementsBehavior: false, isEnabled: true).Save(ElementFile(OtherButtonName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(OtherButtonName)));

        GetValue(ScreenName, InstanceCategory).ShouldBeNull();
    }

    [Fact]
    public void ReactToFileChanged_BehaviorFileWhenReadersFormALoop_ShouldFinish()
    {
        // The button's Background.Red reads Other.Primary.FillRed, which reads the button's Background.Red.
        ComponentSave button = BuildButton(ButtonName, implementsBehavior: true, isEnabled: false);
        button.Instances.Add(new InstanceSave { Name = "Background", BaseType = "NineSlice", ParentContainer = button });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Background.Red", Type = "int", Value = 1, SetsValue = true });
        ComponentSave other = BuildButton(OtherButtonName, implementsBehavior: false, isEnabled: true);
        other.Instances.Add(new InstanceSave { Name = "Primary", BaseType = "Rectangle", ParentContainer = other });
        other.DefaultState.Variables.Add(new VariableSave { Name = "Primary.FillRed", Type = "int", Value = 2, SetsValue = true });
        button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Background.VariableReferences", Type = "string",
            Value = new List<string> { "Red = " + ElementReference.GetQualifiedName(other, other.Name) + ".Primary.FillRed" },
        });
        other.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Primary.VariableReferences", Type = "string",
            Value = new List<string> { "FillRed = " + ElementReference.GetQualifiedName(button, button.Name) + ".Background.Red" },
        });
        Arrange(button, other);
        EditBehaviorOnDisk();

        System.Threading.Tasks.Task reload = System.Threading.Tasks.Task.Run(ReloadBehavior);

        reload.Wait(TimeSpan.FromSeconds(20)).ShouldBeTrue("the reload should finish even when elements read each other");
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
    }

    [Fact]
    public void ReactToFileChanged_ScreenFileWithAWrongDerivedValue_ShouldReplaceItAndSaveOnce()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        ScreenSave edited = BuildScreen(ButtonName);
        edited.DefaultState!.SetValue("PlayButtonStandard.ButtonCategoryState", "Pushed", "string");
        edited.Save(ElementFile(ScreenName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ScreenName)));

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Disabled");
        VerifySaved(ScreenName, Times.Once());
    }

    [Fact]
    public void ReactToFileChanged_ScreenFileWithADerivedValueButNoFormsProperty_ShouldRemoveItAndSaveOnce()
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        ScreenSave edited = BuildScreen(ButtonName);
        edited.DefaultState!.Variables.RemoveAll(item => item.Name == "PlayButtonStandard.IsEnabled");
        edited.Save(ElementFile(ScreenName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ScreenName)));

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBeNull();
        VerifySaved(ScreenName, Times.Once());
    }

    // A screen's button of an enabled component. ownIsEnabled is what the screen sets for it, stored the state it stores (#9746).
    [Theory]
    [InlineData(null, "Enabled")]
    [InlineData(null, "Disabled")]
    [InlineData(null, "Pushed")]
    [InlineData(true, "Pushed")]
    [InlineData(false, "Pushed")]
    [InlineData(false, "Disabled")]
    public void ReactToFileChanged_ComponentFileDisabledAndEnabledAgain_ShouldNotTouchWhatItsInstancesStore(bool? ownIsEnabled, string stored)
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreenStoring(ownIsEnabled, stored));

        foreach (bool to in new[] { false, true })
        {
            EditIsEnabledOnDisk(ButtonName, from: !to, to);
            _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

            GetValue(ButtonName, "IsEnabled").ShouldBe(to);
            GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe(stored);
        }
        VerifySaved(ScreenName, Times.Never());
    }

    // The screen's file was edited outside too, so both are reloaded. storedBefore is what it stored before that.
    [Theory]
    [InlineData(null, null, "Pushed")]
    [InlineData(null, "Pushed", "Pushed")]
    [InlineData(true, "Pushed", "Pushed")]
    [InlineData(false, "Pushed", "Pushed")]
    public void DeferDependentUpdates_ScreenAndComponentFiles_ShouldKeepTheStateTheScreenFileStores(bool? ownIsEnabled, string? storedBefore, string stored)
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreenStoring(ownIsEnabled, storedBefore));
        ScreenSave edited = BuildScreenStoring(ownIsEnabled, stored);
        edited.DefaultState!.SetValue("PlayButtonStandard.X", 5f, "float");
        edited.Save(ElementFile(ScreenName));
        EditIsEnabledOnDisk(ButtonName, from: true, to: false);

        using (_reaction.DeferDependentUpdates())
        {
            _reaction.ReactToFileChanged(new FilePath(ElementFile(ScreenName)));
            _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));
        }

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe(stored);
        VerifySaved(ScreenName, Times.Never());
    }

    // The value a line wrote follows the component; one the user stored does not.
    [Theory]
    [InlineData("Disabled", "Loud")]
    [InlineData("Pushed", "Pushed")]
    public void ReactToFileChanged_ComponentFileThatChangesWhatALineGives_ShouldUpdateOnlyTheValueTheLineWrote(string stored, string expected)
    {
        ComponentSave button = BuildButton(ButtonName, implementsBehavior: true, isEnabled: true);
        button.DefaultState!.SetValue("IsLoud", false, "bool");
        Arrange(button, BuildScreenStoring(false, stored));
        EditBehaviorOnDisk("ButtonCategoryState = IsEnabled ? \"Enabled\" : (IsLoud ? \"Loud\" : \"Disabled\")");
        ReloadBehavior();
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe(stored);
        ComponentSave loud = BuildButton(ButtonName, implementsBehavior: true, isEnabled: true);
        loud.DefaultState!.SetValue("IsLoud", true, "bool");
        loud.Save(ElementFile(ButtonName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReactToFileChanged_LineRemoved_ShouldKeepAStateTheLineDidNotWrite(bool isBehaviorFile)
    {
        Arrange(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreenStoring(null, "Pushed"));
        if (isBehaviorFile)
        {
            EditBehaviorOnDisk("// no references left");
            ReloadBehavior();
        }
        else
        {
            BuildButton(ButtonName, implementsBehavior: false, isEnabled: true).Save(ElementFile(ButtonName));
            _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));
        }

        GetValue(ButtonName, "ButtonCategoryState").ShouldBeNull();
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Pushed");
        VerifySaved(ScreenName, Times.Never());
    }

    // The holder's own Width reads the button, so the reload changes the holder itself.
    [Fact]
    public void ReactToFileChanged_ComponentFileThatAHolderReads_ShouldKeepTheStateTheHoldersInstanceStores()
    {
        ComponentSave button = BuildButton(ButtonName, implementsBehavior: true, isEnabled: true);
        button.DefaultState!.SetValue("Width", 10f, "float");
        ComponentSave holder = new ComponentSave { Name = OtherButtonName, BaseType = "Container" };
        StateSave holderDefault = new StateSave { Name = "Default", ParentContainer = holder };
        holder.States.Add(holderDefault);
        holder.Instances.Add(new InstanceSave { Name = "Play", BaseType = ButtonName, ParentContainer = holder });
        holderDefault.SetValue("Width", 10f, "float");
        holderDefault.SetValue("Play.ButtonCategoryState", "Pushed", "string");
        holderDefault.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string",
            Value = new List<string> { "Width = " + ElementReference.GetQualifiedName(button, button.Name) + ".Width" },
        });
        Arrange(button, holder);
        ComponentSave edited = BuildButton(ButtonName, implementsBehavior: true, isEnabled: false);
        edited.DefaultState!.SetValue("Width", 20f, "float");
        edited.Save(ElementFile(ButtonName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

        GetValue(OtherButtonName, "Width").ShouldBe(20f);
        GetValue(OtherButtonName, "Play.ButtonCategoryState").ShouldBe("Pushed");
    }

    private const string DerivedName = "Controls/DerivedCheck";
    private const string CheckReference = "ButtonCategoryState = IsEnabled ? (IsChecked ? \"EnabledOn\" : \"EnabledOff\") : (IsChecked ? \"DisabledOn\" : \"DisabledOff\")";

    private static BehaviorSave BuildCheckBehavior(string disabledPrefix)
    {
        BehaviorSave behavior = BuildBehavior(CheckReference.Replace("Disabled", disabledPrefix));
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsChecked", Value = false });
        return behavior;
    }

    private static ComponentSave BuildCheck(string name, string baseType, bool? isEnabled)
    {
        ComponentSave check = new ComponentSave { Name = name, BaseType = baseType };
        check.States.Add(new StateSave { Name = "Default", ParentContainer = check });
        if (isEnabled != null)
        {
            check.DefaultState!.SetValue("IsEnabled", isEnabled.Value, "bool");
        }
        if (name == ButtonName)
        {
            check.DefaultState!.SetValue("ButtonCategoryState", isEnabled == false ? "DisabledOff" : "EnabledOff", "string");
            check.Behaviors.Add(new ElementBehaviorReference { BehaviorName = BehaviorName });
        }
        return check;
    }

    /// <summary>Checked instances of the component and of one derived from it with the state their line gives, and one the user gave another.</summary>
    private static ScreenSave BuildScreenOfChecks(string checkedState)
    {
        ScreenSave screen = new ScreenSave { Name = ScreenName };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        foreach ((string name, string type) in new[] { ("Check", ButtonName), ("Derived", DerivedName), ("Chosen", DerivedName) })
        {
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = screen });
            screen.DefaultState!.SetValue(name + ".IsChecked", true, "bool");
            screen.DefaultState.SetValue(name + ".ButtonCategoryState", name == "Chosen" ? "Pushed" : checkedState, "string");
        }
        return screen;
    }

    private void VerifyChecks(string checkedState, string because)
    {
        GetValue(ScreenName, "Check.ButtonCategoryState").ShouldBe(checkedState, because);
        GetValue(ScreenName, "Derived.ButtonCategoryState").ShouldBe(checkedState, because);
        GetValue(ScreenName, "Chosen.ButtonCategoryState").ShouldBe("Pushed", because);
        GetValue(DerivedName, "ButtonCategoryState").ShouldBeNull(because);
    }

    private void ReloadTogether(bool isReversed, params string[] files)
    {
        using (_reaction.DeferDependentUpdates())
        {
            foreach (string file in isReversed ? files.Reverse() : files)
            {
                _reaction.ReactToFileChanged(new FilePath(file));
            }
        }
    }

    // The screen's file no longer checks its instances and still stores the states the line gave checked ones.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeferDependentUpdates_ComponentAndScreenFile_ShouldReplaceTheStatesALineWrote(bool isScreenFirst)
    {
        Arrange(BuildCheck(ButtonName, "Container", true), BuildCheck(DerivedName, ButtonName, null), BuildScreenOfChecks("EnabledOn"));
        BuildCheckBehavior("Disabled").Save(BehaviorFile);
        ReloadBehavior();
        BuildCheck(ButtonName, "Container", false).Save(ElementFile(ButtonName));
        ScreenSave screen = BuildScreenOfChecks("EnabledOn");
        screen.DefaultState!.Variables.RemoveAll(item => item.Name.EndsWith(".IsChecked", StringComparison.Ordinal));
        screen.Save(ElementFile(ScreenName));

        ReloadTogether(isScreenFirst, ElementFile(ButtonName), ElementFile(ScreenName));

        GetValue(ScreenName, "Check.ButtonCategoryState").ShouldBeNull();
        GetValue(ScreenName, "Derived.ButtonCategoryState").ShouldBe("DisabledOff");
        GetValue(ScreenName, "Chosen.ButtonCategoryState").ShouldBe("Pushed");
    }

    // Both files change in one batch, whichever comes first.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DeferDependentUpdates_ComponentAndDerivedComponentOrBehaviorFile_ShouldUpdateTheStatesALineWrote(bool isBehavior, bool isOtherFirst)
    {
        Arrange(BuildCheck(ButtonName, "Container", true), BuildCheck(DerivedName, ButtonName, null), BuildScreenOfChecks("EnabledOn"));
        BuildCheckBehavior("Disabled").Save(BehaviorFile);
        ReloadBehavior();
        VerifyChecks("EnabledOn", "before");

        foreach (bool isEnabled in new[] { false, true, false })
        {
            BuildCheck(ButtonName, "Container", isEnabled).Save(ElementFile(ButtonName));
            if (isBehavior)
            {
                BuildCheckBehavior(isEnabled ? "Faded" : "Greyed").Save(BehaviorFile);
            }
            else
            {
                BuildCheck(DerivedName, ButtonName, isEnabled).Save(ElementFile(DerivedName));
            }

            ReloadTogether(isOtherFirst, ElementFile(ButtonName), isBehavior ? BehaviorFile : ElementFile(DerivedName));

            string after = isEnabled ? "EnabledOn" : isBehavior ? "GreyedOn" : "DisabledOn";
            VerifyChecks(after, $"IsEnabled {isEnabled}");
        }
    }

    private const string LeafName = "Controls/LeafCheck";
    private const string DerivedScreenName = "DerivedMenuScreen";

    /// <summary>An element with one checked instance of <paramref name="type"/>, storing the state its line gives, and one the user gave another.</summary>
    private static ElementSave FillWithChecks(ElementSave container, string type)
    {
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        foreach ((string name, string stored) in new[] { ("Check", "EnabledOn"), ("Chosen", "Pushed") })
        {
            container.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = container });
            container.DefaultState!.SetValue(name + ".IsChecked", true, "bool");
            container.DefaultState.SetValue(name + ".ButtonCategoryState", stored, "string");
        }
        return container;
    }

    // Nothing but the derived components has an instance of, or inherits directly from, the changed one.
    [Theory]
    [InlineData(DerivedName, false)]
    [InlineData(DerivedName, true)]
    [InlineData(LeafName, false)]
    [InlineData(LeafName, true)]
    public void ReactToFileChanged_BaseComponentFile_ShouldUpdateAnElementThatOnlyUsesADerivedComponent(string usedType, bool isInComponent)
    {
        ElementSave container = isInComponent ? new ComponentSave { Name = HolderName, BaseType = "Container" } : new ScreenSave { Name = ScreenName };
        Arrange(BuildCheck(ButtonName, "Container", true), BuildCheck(DerivedName, ButtonName, null), BuildCheck(LeafName, DerivedName, null),
            FillWithChecks(container, usedType));
        BuildCheckBehavior("Disabled").Save(BehaviorFile);
        ReloadBehavior();
        _fileCommands.Invocations.Clear();

        foreach ((bool isEnabled, string expected) in new[] { (false, "DisabledOn"), (true, "EnabledOn") })
        {
            BuildCheck(ButtonName, "Container", isEnabled).Save(ElementFile(ButtonName));

            _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

            GetValue(container.Name, "Check.ButtonCategoryState").ShouldBe(expected);
            GetValue(container.Name, "Chosen.ButtonCategoryState").ShouldBe("Pushed");
        }
        VerifySaved(container.Name, Times.AtLeast(2));
    }

    // The derived screen checks the instance itself and inherits whether it is enabled.
    [Fact]
    public void ReactToFileChanged_BaseScreenFile_ShouldUpdateTheStateALineWroteInADerivedScreen()
    {
        ScreenSave BuildBaseScreen(bool isEnabled)
        {
            ScreenSave screen = new ScreenSave { Name = ScreenName };
            screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
            screen.Instances.Add(new InstanceSave { Name = "Check", BaseType = ButtonName, ParentContainer = screen });
            screen.DefaultState!.SetValue("Check.IsEnabled", isEnabled, "bool");
            return screen;
        }
        ScreenSave derived = new ScreenSave { Name = DerivedScreenName, BaseType = ScreenName };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.Instances.Add(new InstanceSave { Name = "Check", BaseType = ButtonName, ParentContainer = derived, DefinedByBase = true });
        derived.DefaultState!.SetValue("Check.IsChecked", true, "bool");
        derived.DefaultState.SetValue("Check.ButtonCategoryState", "EnabledOn", "string");
        Arrange(BuildCheck(ButtonName, "Container", true), BuildBaseScreen(true), derived);
        BuildCheckBehavior("Disabled").Save(BehaviorFile);
        ReloadBehavior();
        BuildBaseScreen(false).Save(ElementFile(ScreenName));

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ScreenName)));

        GetValue(DerivedScreenName, "Check.ButtonCategoryState").ShouldBe("DisabledOn");
    }

    // The watcher reports a file that is gone as deleted, or as changed when it goes away just after the event.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReactToFileChanged_ComponentFileDeletedAndRestoredDisabled_ShouldUpdateTheStatesALineWrote(bool isReportedAsDeleted)
    {
        Arrange(BuildCheck(ButtonName, "Container", true), BuildCheck(DerivedName, ButtonName, null), BuildScreenOfChecks("EnabledOn"));
        BuildCheckBehavior("Disabled").Save(BehaviorFile);
        ReloadBehavior();
        FilePath file = new FilePath(ElementFile(ButtonName));
        _fileCommands.Invocations.Clear();
        File.Delete(file.FullPath);

        using (_reaction.DeferDependentUpdates())
        {
            if (isReportedAsDeleted)
            {
                _reaction.ReactToFileDeleted(file);
            }
            else
            {
                _reaction.ReactToFileChanged(file);
            }
        }

        if (isReportedAsDeleted)
        {
            VerifyChecks("EnabledOn", "while the file is gone");
            VerifySaved(ScreenName, Times.Never());
        }
        ObjectFinder.Self.GetElementSave(ButtonName)!.IsSourceFileMissing.ShouldBeTrue();

        BuildCheck(ButtonName, "Container", false).Save(file.FullPath);
        _reaction.ReactToFileChanged(file);

        VerifyChecks("DisabledOn", "after the restore");
    }

    private const string HolderName = "Controls/Holder";
    private const string DerivedHolderName = "Controls/DerivedHolder";

    /// <summary>A holder of one enabled button storing <paramref name="stored"/>, and a holder derived from it that stores nothing but <paramref name="derivedIsEnabled"/>.</summary>
    private static ElementSave[] BuildHolders(string stored, bool? derivedIsEnabled)
    {
        ComponentSave holder = BuildCheck(HolderName, "Container", null);
        holder.Instances.Add(new InstanceSave { Name = "Play", BaseType = ButtonName, ParentContainer = holder });
        holder.DefaultState!.SetValue("Play.IsEnabled", true, "bool");
        holder.DefaultState.SetValue("Play.ButtonCategoryState", stored, "string");
        ComponentSave derived = BuildCheck(DerivedHolderName, HolderName, null);
        derived.Instances.Add(new InstanceSave { Name = "Play", BaseType = ButtonName, ParentContainer = derived, DefinedByBase = true });
        if (derivedIsEnabled != null)
        {
            derived.DefaultState!.SetValue("Play.IsEnabled", derivedIsEnabled.Value, "bool");
        }
        return new ElementSave[] { holder, derived };
    }

    [Theory]
    [InlineData("Highlighted")]
    [InlineData("Enabled")]
    [InlineData("Disabled")]
    public void ReactToFileChanged_ComponentFileDisabledAndEnabledAgain_ShouldStoreNothingInAHolderThatInheritsTheState(string stored)
    {
        Arrange(BuildHolders(stored, derivedIsEnabled: null).Prepend(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true)).ToArray());

        foreach (bool to in new[] { false, true, false })
        {
            EditIsEnabledOnDisk(ButtonName, from: !to, to);
            _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

            GetValue(HolderName, "Play.ButtonCategoryState").ShouldBe(stored);
            GetValue(DerivedHolderName, "Play.ButtonCategoryState").ShouldBeNull();
        }
        VerifySaved(DerivedHolderName, Times.Never());
    }

    // The holder's own IsEnabled decides over the state it inherits.
    [Theory]
    [InlineData("Highlighted")]
    [InlineData("Enabled")]
    public void ReactToFileChanged_ComponentFile_ShouldStoreTheStateOfAHolderThatSetsIsEnabledItself(string stored)
    {
        Arrange(BuildHolders(stored, derivedIsEnabled: false).Prepend(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false)).ToArray());
        EditIsEnabledOnDisk(ButtonName, from: false, to: true);

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));

        GetValue(DerivedHolderName, "Play.ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void PerformUndo_InAHolderThatInheritsAStoredState_ShouldStoreNothing()
    {
        ArrangeWithRealUndo(BuildHolders("Highlighted", derivedIsEnabled: null)
            .Prepend(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false)).ToArray());
        StateSave state = Select(DerivedHolderName).DefaultState!;
        _undo.RecordState();
        state.SetValue("Width", 80f, "float");
        _undo.RecordUndo();

        _undo.PerformUndo();

        GetValue(DerivedHolderName, "Width").ShouldBeNull();
        GetValue(DerivedHolderName, "Play.ButtonCategoryState").ShouldBeNull();
    }

    private static ScreenSave BuildScreenStoring(bool? ownIsEnabled, string? stored)
    {
        ScreenSave screen = BuildScreen(ButtonName);
        screen.DefaultState!.Variables.Clear();
        if (ownIsEnabled != null)
        {
            screen.DefaultState.SetValue("PlayButtonStandard.IsEnabled", ownIsEnabled.Value, "bool");
        }
        if (stored != null)
        {
            screen.DefaultState.SetValue("PlayButtonStandard.ButtonCategoryState", stored, "string");
        }
        return screen;
    }

    /// <summary>A file saved before its behavior had the line stores no derived value.</summary>
    [Fact]
    public void ReactToFileChanged_UnchangedFileWithoutItsDerivedValue_ShouldSaveNothing_UntilAFileChanges()
    {
        ComponentSave button = BuildButton(ButtonName, implementsBehavior: true);
        button.DefaultState!.Variables.RemoveAll(item => item.Name == "ButtonCategoryState");
        Arrange(button);

        _reaction.ReactToFileChanged(new FilePath(ElementFile(ButtonName)));
        ReloadBehavior();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBeNull();
        VerifySaved(ButtonName, Times.Never());

        EditBehaviorOnDisk();
        ReloadBehavior();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
        VerifySaved(ButtonName, Times.AtLeastOnce());
    }

    // The undo tests use the real UndoManager, selecting the element they edit.
    private void ArrangeWithRealUndo(params ElementSave[] elements)
    {
        _selectedState.Setup(x => x.SelectedElement).Returns(() => _selected);
        _selectedState.Setup(x => x.SelectedComponent).Returns(() => _selected as ComponentSave);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(() => _selected?.DefaultState);
        Mock<IReferenceFinderProjectProvider> projectProvider = new();
        projectProvider.Setup(x => x.GumProjectSave).Returns(() => ObjectFinder.Self.GumProjectSave);
        _undo = new UndoManager(_selectedState.Object, new Mock<IUndoRenameLogic>().Object, _guiCommands.Object,
            _fileCommands.Object, new Mock<IMessenger>().Object, new Mock<IUndoPluginNotifier>().Object,
            new Mock<IAnimationUndoProvider>().Object, projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => _referenceLogic), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        Arrange(elements);
    }

    private ElementSave Select(string elementName)
    {
        _selected = ObjectFinder.Self.GetElementSave(elementName);
        _selected.ShouldNotBeNull(elementName);
        return _selected;
    }

    // What typing the variable does: the edit, the tool-only references it feeds, one history entry.
    private void Type(string variableName, string type, object value)
    {
        ElementSave element = _selected!;
        _undo.RecordState();
        VariableSave? variable = element.DefaultState.Variables.FirstOrDefault(item => item.Name == variableName);
        if (variable == null)
        {
            variable = new VariableSave { Name = variableName, Type = type };
            element.DefaultState.Variables.Add(variable);
        }
        variable.Value = value;
        variable.SetsValue = true;
        BehaviorToolOnlyReferencesApplier.Apply(element, element.DefaultState);
        _undo.RecordUndo();
    }

    // Every save of the selected element, so a stale value that reaches the file is seen.
    private List<object?> RecordSavedValues(string variableName)
    {
        List<object?> saved = new List<object?>();
        _fileCommands.Setup(f => f.TryAutoSaveCurrentElement()).Callback(() =>
            saved.Add(_selected!.DefaultState.Variables.FirstOrDefault(v => v.Name == variableName)?.Value));
        return saved;
    }

    [Fact]
    public void PerformUndo_OfAnEarlierEditAfterABehaviorReload_ShouldKeepTheReappliedValue()
    {
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false));
        Select(ButtonName);
        Type("Width", "float", 80f);
        EditBehaviorOnDisk();
        ReloadBehavior();
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
        List<object?> saved = RecordSavedValues("ButtonCategoryState");

        _undo.PerformUndo();

        GetValue(ButtonName, "Width").ShouldBeNull();
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
        saved.ShouldAllBe(value => (string?)value == "Greyed");
    }

    [Fact]
    public void PerformRedo_OfATypedIsEnabledEditAfterABehaviorReload_ShouldGiveTheReappliedValue()
    {
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true));
        Select(ButtonName);
        Type("IsEnabled", "bool", false);
        Type("Width", "float", 80f);
        EditBehaviorOnDisk();
        ReloadBehavior();
        List<object?> saved = RecordSavedValues("ButtonCategoryState");

        _undo.PerformUndo();
        _undo.PerformUndo();
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Enabled");
        _undo.PerformRedo();

        GetValue(ButtonName, "IsEnabled").ShouldBe(false);
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
        saved.ShouldNotContain("Disabled");
    }

    [Fact]
    public void PerformRedo_AfterABehaviorReloadWhileUndone_ShouldGiveTheReappliedValue()
    {
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true));
        Select(ButtonName);
        Type("IsEnabled", "bool", false);
        _undo.PerformUndo();
        EditBehaviorOnDisk();
        ReloadBehavior();

        _undo.PerformRedo();

        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
    }

    [Fact]
    public void PerformUndo_OfATypedIsEnabledEditWhoseOldValueTheReloadReplaced_ShouldGiveTheReappliedValue()
    {
        // The reload changes what a disabled button derives while the button is enabled, so nothing stored
        // on the element changes, and the edit's undo snapshot still holds the old derived value.
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false));
        Select(ButtonName);
        Type("IsEnabled", "bool", true);
        EditBehaviorOnDisk();
        ReloadBehavior();
        List<object?> saved = RecordSavedValues("ButtonCategoryState");

        _undo.PerformUndo();

        GetValue(ButtonName, "IsEnabled").ShouldBe(false);
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Greyed");
        saved.ShouldNotContain("Disabled");
    }

    [Fact]
    public void PerformUndo_OfATypedInstanceIsEnabledEditAfterABehaviorReload_ShouldGiveTheReappliedValue()
    {
        // A screen holds the derived value of its disabled instance.
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreen(ButtonName));
        Select(ScreenName);
        Type("PlayButtonStandard.IsEnabled", "bool", true);
        EditBehaviorOnDisk();
        ReloadBehavior();
        List<object?> saved = RecordSavedValues("PlayButtonStandard.ButtonCategoryState");

        _undo.PerformUndo();

        GetValue(ScreenName, "PlayButtonStandard.IsEnabled").ShouldBe(false);
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Greyed");
        saved.ShouldNotContain("Disabled");
        _undo.PerformRedo();
        GetValue(ScreenName, "PlayButtonStandard.IsEnabled").ShouldBe(true);
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBeNull();
    }

    // Undo gives back what the edit took away, and leaves the other button's state alone (#9746).
    [Fact]
    public void PerformUndo_OfAnInstancesStateSetToDefault_WithADisabledComponent_ShouldRestoreItAndKeepTheOthers()
    {
        ScreenSave screen = BuildScreenStoring(null, "Enabled");
        screen.Instances.Add(new InstanceSave { Name = "Other", BaseType = ButtonName, ParentContainer = screen });
        screen.DefaultState!.SetValue("Other.ButtonCategoryState", "Pushed", "string");
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: false), screen);
        StateSave state = Select(ScreenName).DefaultState!;
        _undo.RecordState();
        state.Variables.RemoveAll(item => item.Name == "PlayButtonStandard.ButtonCategoryState");
        _undo.RecordUndo();

        _undo.PerformUndo();

        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Enabled");
        GetValue(ScreenName, "Other.ButtonCategoryState").ShouldBe("Pushed");
        _undo.PerformRedo();
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBeNull();
        GetValue(ScreenName, "Other.ButtonCategoryState").ShouldBe("Pushed");
    }

    [Fact]
    public void PerformUndo_OfAnInstancesIsEnabled_ShouldRestoreTheStateItStoredBefore()
    {
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true), BuildScreenStoring(null, "Pushed"));
        Select(ScreenName);
        Type("PlayButtonStandard.IsEnabled", "bool", false);
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Disabled");

        _undo.PerformUndo();

        GetValue(ScreenName, "PlayButtonStandard.IsEnabled").ShouldBeNull();
        GetValue(ScreenName, "PlayButtonStandard.ButtonCategoryState").ShouldBe("Pushed");
    }

    [Fact]
    public void PerformUndo_OfATypedIsEnabledEditAfterABehaviorReload_ShouldGiveTheEnabledValue()
    {
        ArrangeWithRealUndo(BuildButton(ButtonName, implementsBehavior: true, isEnabled: true));
        Select(ButtonName);
        Type("IsEnabled", "bool", false);
        EditBehaviorOnDisk();
        ReloadBehavior();

        _undo.PerformUndo();

        GetValue(ButtonName, "IsEnabled").ShouldBe(true);
        GetValue(ButtonName, "ButtonCategoryState").ShouldBe("Enabled");
    }
}
