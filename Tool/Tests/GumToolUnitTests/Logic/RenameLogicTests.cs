using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.AutoMock;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;

namespace GumToolUnitTests.Logic;

public class RenameLogicTests : BaseTestClass
{
    private readonly AutoMocker _mocker;
    private readonly RenameLogic _renameLogic;
    private readonly GumProjectSave _project;

    public RenameLogicTests()
    {
        _mocker = new AutoMocker();

        _project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = _project;

        _mocker.GetMock<IProjectState>()
            .Setup(x => x.GumProjectSave)
            .Returns(_project);

        // IReferenceFinder is now injected into RenameLogic; set up default returns
        // so that tests which call rename methods work through the delegation.
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToElement(It.IsAny<ElementSave>(), It.IsAny<string>()))
            .Returns(new ElementReferences());
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToInstance(It.IsAny<ElementSave>(), It.IsAny<InstanceSave>(), It.IsAny<string>()))
            .Returns(new InstanceReferences());
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToState(It.IsAny<StateSave>(), It.IsAny<string>(), It.IsAny<IStateContainer>(), It.IsAny<StateSaveCategory>()))
            .Returns(new StateReferences());
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToStateCategory(It.IsAny<IStateContainer>(), It.IsAny<StateSaveCategory>(), It.IsAny<string>()))
            .Returns(new CategoryReferences());
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToBehavior(It.IsAny<BehaviorSave>(), It.IsAny<string>()))
            .Returns(new BehaviorReferences());
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToVariable(It.IsAny<IStateContainer>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(new VariableChangeResponse());

        _renameLogic = _mocker.CreateInstance<RenameLogic>();
    }

    [Fact]
    public void ApplyElementReferences_ElementBaseType_IsUpdated()
    {
        // After apply, an element whose BaseType matched oldName should be updated to the new name.
        ComponentSave button = new ComponentSave { Name = "ButtonNew" };

        ScreenSave screen = new ScreenSave { Name = "TestScreen", BaseType = "Button" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });

        ElementReferences changes = new ElementReferences();
        changes.ElementsWithBaseTypeReference.Add(screen);

        _renameLogic.ApplyElementReferences(changes, button, oldName: "Button");

        screen.BaseType.ShouldBe("ButtonNew");
    }

    [Fact]
    public void ApplyElementReferences_InstanceBaseType_IsUpdated()
    {
        // After apply, an instance whose BaseType matched oldName should be updated to the new name.
        ComponentSave button = new ComponentSave { Name = "ButtonNew" };

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "myButton", BaseType = "Button", ParentContainer = screen };
        screen.Instances.Add(instance);

        ElementReferences changes = new ElementReferences();
        changes.InstancesWithBaseTypeReference.Add((screen, instance));

        _renameLogic.ApplyElementReferences(changes, button, oldName: "Button");

        instance.BaseType.ShouldBe("ButtonNew");
    }

    [Fact]
    public void ReactToInstanceNameChange_UpdatesRenderTargetTextureSourceValue_WhenReferencedInstanceRenamed()
    {
        // A Sprite's RenderTargetTextureSource stores the name of a sibling render-target Container.
        // Renaming that Container must rewrite the stored value, the same way Parent references are
        // maintained — otherwise the reference goes stale and silently resolves to nothing.
        ComponentSave element = new ComponentSave { Name = "MainComponent" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(defaultState);

        InstanceSave spriteInstance = new InstanceSave { Name = "SpriteInstance", BaseType = "Sprite", ParentContainer = element };
        InstanceSave renderTargetContainer = new InstanceSave { Name = "RenderTargetContainer", BaseType = "Container", ParentContainer = element };
        element.Instances.Add(spriteInstance);
        element.Instances.Add(renderTargetContainer);

        defaultState.Variables.Add(new VariableSave
        {
            Name = "SpriteInstance.RenderTargetTextureSource",
            Value = "RenderTargetContainer",
            SetsValue = true,
            Type = "string",
        });

        // ReactToInstanceNameChange notifies plugins at the end; a stub plugin notifier makes that a no-op.
        IRenamePluginNotifier pluginManager = new Mock<IRenamePluginNotifier>().Object;
        renderTargetContainer.Name = "RenamedContainer";
        defaultState.ReactToInstanceNameChange(renderTargetContainer, "RenderTargetContainer", "RenamedContainer", pluginManager);

        VariableSave variable = defaultState.GetVariableSave("SpriteInstance.RenderTargetTextureSource");
        (variable.Value as string).ShouldBe("RenamedContainer");
    }

    [Fact]
    public void ApplyElementReferences_VariableReferenceEntry_StringIsUpdated()
    {
        // After apply, a VariableReferences list entry whose right side referenced
        // "Components/Button.SomeProperty" should be rewritten with the new element name.
        ComponentSave button = new ComponentSave { Name = "ButtonNew" };

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        VariableListSave<string> varRefList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varRefList.Value.Add("SomeVar = Components/Button.SomeProperty");
        defaultState.VariableLists.Add(varRefList);

        ElementReferences changes = new ElementReferences();
        changes.VariableReferenceChanges.Add(new VariableReferenceChange
        {
            Container = screen,
            VariableReferenceList = varRefList,
            LineIndex = 0,
            ChangedSide = SideOfEquals.Right,
            Names = { ("SomeVar = Components/".Length, "Button") }
        });

        _renameLogic.ApplyElementReferences(changes, button, oldName: "Button");

        varRefList.Value[0].ShouldBe("SomeVar = Components/ButtonNew.SomeProperty");
    }

    // Pins whether HandleRename correctly survives a rename that changes ONLY the casing of the
    // element's folder segment (the cascading rename RenameFolderDialogViewModel triggers per
    // element when a Screens/Components folder is case-renamed - see the folder-rename fix in
    // FileCommands/RenameFolderDialogViewModel). RenameXml saves the element under its NEW path
    // (elementSave.Name already reflects the new casing) and then deletes the OLD path if it
    // Exists(). Since the physical folder hasn't been renamed yet at this point, old and new paths
    // are the SAME physical file on a case-insensitive filesystem (Windows/macOS) - so the
    // delete-old step risks deleting the file that was just saved.
    [Fact]
    public void HandleRename_WhenElementNameChangesOnlyByFolderCase_ShouldNotDeleteTheJustSavedFile()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "GumRenameLogicCaseTest_" + Guid.NewGuid());
        string screensFolder = Path.Combine(tempRoot, "Screens");
        string oldElementDir = Path.Combine(screensFolder, "GameMenuScreens");
        Directory.CreateDirectory(oldElementDir);
        string oldFilePath = Path.Combine(oldElementDir, "DialogueScreen.gusx");
        File.WriteAllText(oldFilePath, "<ScreenSave />");

        try
        {
            _project.FullFileName = Path.Combine(tempRoot, "Project.gumx");

            // RenameLogic reads the project through its own IRenameProjectProvider mock; the
            // static Locator-based GetFullPathXmlFile lookups go through IProjectManager instead,
            // so both need to see the same GumProjectSave.
            _mocker.GetMock<IRenameProjectProvider>()
                .Setup(x => x.GumProjectSave).Returns(_project);
            _mocker.GetMock<IProjectManager>()
                .Setup(x => x.GumProjectSave).Returns(_project);
            var services = new ServiceCollection();
            services.AddSingleton(_mocker.GetMock<IProjectManager>().Object);
            Locator.Register(services.BuildServiceProvider());

            // RenameXml now resolves file paths through IFileCommands rather than calling the
            // GetFullPathXmlFile extension method directly; forward to that same extension method
            // (which reads the IProjectManager mock registered with Locator above) so this test still
            // exercises real path/file-move behavior.
            _mocker.GetMock<IFileCommands>()
                .Setup(x => x.GetFullPathXmlFile(It.IsAny<ElementSave>(), It.IsAny<string>()))
                .Returns<ElementSave, string>((element, name) => element.GetFullPathXmlFile(name));
            _mocker.GetMock<IFileCommands>()
                .Setup(x => x.GetFullFileName(It.IsAny<ElementSave>()))
                .Returns<ElementSave>(element => element.GetFullPathXmlFile()!);

            ScreenSave screen = new ScreenSave { Name = "GameMenuScreens/DialogueScreen" };
            _project.Screens.Add(screen);

            string? whyNotValid = null;
            _mocker.GetMock<INameVerifier>()
                .Setup(x => x.IsElementNameValid(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<ElementSave?>(), out whyNotValid))
                .Returns(true);

            // Simulate a real save: write the element's content to its current (new) path,
            // exactly like FileCommands.TryAutoSaveElement would via ElementSave.Save.
            _mocker.GetMock<IFileCommands>()
                .Setup(x => x.TryAutoSaveObject(It.IsAny<object>()))
                .Callback<object>(obj =>
                {
                    var element = (ElementSave)obj;
                    var path = element.GetFullPathXmlFile()!.FullPath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, "<ScreenSave />");
                });

            // RenameFolderDialogViewModel sets the element's new (case-updated) Name BEFORE
            // calling HandleRename - replicate that here.
            string oldName = screen.Name;
            screen.Name = "gamemenuscreens/DialogueScreen";

            string newFilePath = Path.Combine(screensFolder, "gamemenuscreens", "DialogueScreen.gusx");

            var result = _renameLogic.HandleRename(screen, (InstanceSave?)null, oldName, NameChangeAction.Move, askAboutRename: false);

            result.Succeeded.ShouldBeTrue();
            File.Exists(newFilePath).ShouldBeTrue("the renamed screen's file should still exist on disk after the rename");
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    #region State rename

    [Fact]
    public void RenameState_UpdatesStateName()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        StateSaveCategory category = new StateSaveCategory { Name = "Visibility" };
        StateSave shownState = new StateSave { Name = "Shown", ParentContainer = button };
        category.States.Add(shownState);
        button.Categories.Add(category);
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        _project.Components.Add(button);

        string? outValue = null;
        _mocker.GetMock<INameVerifier>()
            .Setup(x => x.IsStateNameValid(It.IsAny<string>(), It.IsAny<StateSaveCategory>(), It.IsAny<StateSave>(), out outValue))
            .Returns(true);

        _renameLogic.RenameState(shownState, category, "Visible");

        shownState.Name.ShouldBe("Visible");
    }

    [Fact]
    public void RenameState_UpdatesVariableValueInReferencingElement()
    {
        // Button has a "Visibility" category with state "Shown".
        // A screen has an instance of Button with a variable "myButton.VisibilityState = Shown".
        // After renaming "Shown" to "Visible", the variable value should update.
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        StateSaveCategory visibilityCategory = new StateSaveCategory { Name = "Visibility" };
        StateSave shownState = new StateSave { Name = "Shown", ParentContainer = button };
        visibilityCategory.States.Add(shownState);
        button.Categories.Add(visibilityCategory);
        _project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave screenDefault = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenDefault);
        InstanceSave instance = new InstanceSave { Name = "myButton", BaseType = "Button", ParentContainer = screen };
        screen.Instances.Add(instance);
        VariableSave stateVar = new VariableSave { Name = "myButton.VisibilityState", Value = "Shown" };
        screenDefault.Variables.Add(stateVar);
        _project.Screens.Add(screen);

        StateReferences stateChanges = new StateReferences();
        stateChanges.VariablesToUpdate.Add((screen, stateVar));
        _mocker.GetMock<IReferenceFinder>()
            .Setup(x => x.GetReferencesToState(shownState, "Shown", button, visibilityCategory))
            .Returns(stateChanges);

        string? outValue = null;
        _mocker.GetMock<INameVerifier>()
            .Setup(x => x.IsStateNameValid(It.IsAny<string>(), It.IsAny<StateSaveCategory>(), It.IsAny<StateSave>(), out outValue))
            .Returns(true);

        _renameLogic.RenameState(shownState, visibilityCategory, "Visible");

        stateVar.Value.ShouldBe("Visible");
    }

    [Fact]
    public void ApplyStateReferences_UpdatesVariableValue()
    {
        var button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        _project.Components.Add(button);

        var screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        _project.Screens.Add(screen);

        var stateVar = new VariableSave { Name = "myButton.VisibilityState", Value = "Shown" };
        var renamedState = new StateSave { Name = "Visible", ParentContainer = button };

        var changes = new StateReferences();
        changes.VariablesToUpdate.Add((screen, stateVar));

        _renameLogic.ApplyStateReferences(changes, renamedState);

        stateVar.Value.ShouldBe("Visible");
    }

    #endregion

    #region Category rename

    [Fact]
    public void AskToRenameStateCategory_UpdatesCategoryName()
    {
        var button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        var category = new StateSaveCategory { Name = "Visibility" };
        button.Categories.Add(category);
        _project.Components.Add(button);

        _mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.GetBehaviorsNeedingCategory(It.IsAny<StateSaveCategory>(), It.IsAny<ComponentSave>()))
            .Returns(new List<BehaviorSave>());
        _mocker.GetMock<IDialogService>()
            .Setup(x => x.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Returns("Appearance");

        _renameLogic.AskToRenameStateCategory(category, button);

        category.Name.ShouldBe("Appearance");
    }

    [Fact]
    public void AskToRenameStateCategory_UpdatesVariableTypeInOwnerStates()
    {
        // Button has a "Visibility" category. Its default state has a variable of type
        // "VisibilityState" (a self-referencing state variable). After renaming the
        // category to "Appearance", the variable's Name and Type should update.
        var button = new ComponentSave { Name = "Button" };
        var defaultState = new StateSave { Name = "Default", ParentContainer = button };
        var stateVar = new VariableSave { Name = "VisibilityState", Type = "VisibilityState" };
        defaultState.Variables.Add(stateVar);
        button.States.Add(defaultState);
        var category = new StateSaveCategory { Name = "Visibility" };
        button.Categories.Add(category);
        _project.Components.Add(button);

        _mocker.GetMock<IDeleteLogic>()
            .Setup(x => x.GetBehaviorsNeedingCategory(It.IsAny<StateSaveCategory>(), It.IsAny<ComponentSave>()))
            .Returns(new List<BehaviorSave>());
        _mocker.GetMock<IDialogService>()
            .Setup(x => x.GetUserString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<GetUserStringOptions>()))
            .Returns("Appearance");

        _renameLogic.AskToRenameStateCategory(category, button);

        stateVar.Type.ShouldBe("AppearanceState");
        stateVar.Name.ShouldBe("AppearanceState");
    }

    #endregion

    #region Instance rename

    [Fact]
    public void ApplyInstanceReferences_VariableReferenceRightSide_IsUpdated()
    {
        // "Width = ChildA.Width" should become "Width = NewName.Width".
        var componentA = new ComponentSave { Name = "ComponentA" };
        var defaultState = new StateSave { Name = "Default", ParentContainer = componentA };
        componentA.States.Add(defaultState);
        _project.Components.Add(componentA);

        var varRefList = new VariableListSave<string> { Type = "string", Name = "ChildB.VariableReferences" };
        varRefList.Value.Add("Width = ChildA.Width");
        defaultState.VariableLists.Add(varRefList);

        var changes = new InstanceReferences();
        changes.VariableReferenceChanges.Add(new VariableReferenceChange
        {
            Container = componentA,
            VariableReferenceList = varRefList,
            LineIndex = 0,
            ChangedSide = SideOfEquals.Right,
            Names = { ("Width = ".Length, "ChildA") }
        });

        _renameLogic.ApplyInstanceReferences(changes, "NewName", "ChildA", new HashSet<ElementSave>());

        varRefList.Value[0].ShouldBe("Width = NewName.Width");
    }

    [Fact]
    public void ApplyInstanceReferences_ParentVariableInOtherElement_IsUpdated()
    {
        // An InstanceReferences with a ParentVariablesInOtherElements entry whose value is
        // "componentInstance.BeforeRename" should have that value updated to
        // "componentInstance.AfterRename" after applying the changes.
        var screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        _project.Screens.Add(screen);

        var parentVar = new VariableSave { Name = "OtherContainer.Parent", Value = "componentInstance.BeforeRename" };
        screen.DefaultState.Variables.Add(parentVar);

        var changes = new InstanceReferences();
        changes.ParentVariablesInOtherElements.Add((screen, parentVar));

        _renameLogic.ApplyInstanceReferences(changes, "AfterRename", "BeforeRename", new HashSet<ElementSave>());

        parentVar.Value.ShouldBe("componentInstance.AfterRename");
    }

    [Fact]
    public void ApplyInstanceReferences_AddsContainerToElementsToSave()
    {
        var componentA = new ComponentSave { Name = "ComponentA" };
        var defaultState = new StateSave { Name = "Default", ParentContainer = componentA };
        componentA.States.Add(defaultState);
        _project.Components.Add(componentA);

        var varRefList = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        varRefList.Value.Add("Width = ChildA.Width");
        defaultState.VariableLists.Add(varRefList);

        var changes = new InstanceReferences();
        changes.VariableReferenceChanges.Add(new VariableReferenceChange
        {
            Container = componentA,
            VariableReferenceList = varRefList,
            LineIndex = 0,
            ChangedSide = SideOfEquals.Right,
            Names = { ("Width = ".Length, "ChildA") }
        });

        var elementsToSave = new HashSet<ElementSave>();
        _renameLogic.ApplyInstanceReferences(changes, "NewName", "ChildA", elementsToSave);

        elementsToSave.ShouldContain(componentA);
    }

    #endregion

    [Fact]
    public void ApplyVariableRenameChanges_InstanceVariableRename_PreservesValue()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        _project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "myButton", BaseType = "Button", ParentContainer = screen };
        screen.Instances.Add(instance);
        VariableSave instanceVar = new VariableSave { Name = "myButton.Color", Value = "Red" };
        screen.DefaultState.Variables.Add(instanceVar);
        _project.Screens.Add(screen);

        VariableChangeResponse changes = new VariableChangeResponse();
        changes.VariableChanges.Add(new VariableChange
        {
            Container = screen,
            State = screen.DefaultState,
            Variable = instanceVar
        });
        _renameLogic.ApplyVariableRenameChanges(changes, "Color", "BackgroundColor", new HashSet<ElementSave>());

        instanceVar.Name.ShouldBe("myButton.BackgroundColor");
        instanceVar.Value.ShouldBe("Red");
    }

    [Fact]
    public void ApplyVariableRenameChanges_ExposedVariableRenameInInheritingComponent_PreservesNameAndValue()
    {
        // Button exposes an internal variable as "ButtonColor".
        // ButtonChild inherits from Button and re-exposes the same variable with the same alias.
        // When Button renames the alias, ButtonChild's alias should update too,
        // but the underlying variable Name and Value should be unchanged.
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        _project.Components.Add(button);

        ComponentSave buttonChild = new ComponentSave { Name = "ButtonChild", BaseType = "Button" };
        buttonChild.States.Add(new StateSave { Name = "Default", ParentContainer = buttonChild });
        VariableSave childVar = new VariableSave
        {
            Name = "InnerSprite.Color",
            ExposedAsName = "ButtonColor",
            Value = "Blue"
        };
        buttonChild.DefaultState.Variables.Add(childVar);
        _project.Components.Add(buttonChild);

        VariableChangeResponse changes = new VariableChangeResponse();
        changes.VariableChanges.Add(new VariableChange
        {
            Container = buttonChild,
            State = buttonChild.DefaultState,
            Variable = childVar
        });
        _renameLogic.ApplyVariableRenameChanges(changes, "ButtonColor", "BgColor", new HashSet<ElementSave>());

        childVar.ExposedAsName.ShouldBe("BgColor");
        childVar.Name.ShouldBe("InnerSprite.Color");
        childVar.Value.ShouldBe("Blue");
    }

    #region GetDeleteImpactDetails

    [Fact]
    public void BehaviorReferences_GetDeleteImpactDetails_ListsReferencingElements()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        ElementBehaviorReference reference = new ElementBehaviorReference { BehaviorName = "Focusable" };

        BehaviorReferences changes = new BehaviorReferences();
        changes.ElementsWithBehaviorReference.Add((button, reference));

        string details = changes.GetDeleteImpactDetails();

        details.ShouldNotBeNullOrEmpty();
        details.ShouldContain("Button");
    }

    [Fact]
    public void BehaviorReferences_GetDeleteImpactDetails_NoReferences_ReturnsEmpty()
    {
        BehaviorReferences changes = new BehaviorReferences();

        string details = changes.GetDeleteImpactDetails();

        details.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void CategoryReferences_GetDeleteImpactDetails_ListsAffectedVariables()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        VariableSave stateVar = new VariableSave { Name = "VisibilityState", Type = "VisibilityState" };

        CategoryReferences changes = new CategoryReferences();
        changes.VariableChanges.Add(new VariableChange
        {
            Container = button,
            Variable = stateVar
        });

        string details = changes.GetDeleteImpactDetails();

        details.ShouldNotBeNullOrEmpty();
        details.ShouldContain("VisibilityState");
        details.ShouldContain("Button");
    }

    [Fact]
    public void CategoryReferences_GetDeleteImpactDetails_NoReferences_ReturnsEmpty()
    {
        CategoryReferences changes = new CategoryReferences();

        string details = changes.GetDeleteImpactDetails();

        details.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void InstanceReferences_GetDeleteImpactDetails_DefaultChildContainerChange_IncludesWarning()
    {
        InstanceReferences changes = new InstanceReferences();
        changes.DefaultChildContainerWillChange = true;

        string details = changes.GetDeleteImpactDetails();

        details.ShouldNotBeNullOrEmpty();
        details.ShouldContain("DefaultChildContainer");
    }

    [Fact]
    public void InstanceReferences_GetDeleteImpactDetails_NoOrphans_ReturnsEmpty()
    {
        InstanceReferences changes = new InstanceReferences();

        string details = changes.GetDeleteImpactDetails();

        details.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void InstanceReferences_GetDeleteImpactDetails_ParentVariablesInOtherElements_ListsContainerNames()
    {
        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        VariableSave parentVar = new VariableSave { Name = "child.Parent", Value = "container.deletedInstance" };

        InstanceReferences changes = new InstanceReferences();
        changes.ParentVariablesInOtherElements.Add((screen, parentVar));

        string details = changes.GetDeleteImpactDetails();

        details.ShouldNotBeNullOrEmpty();
        details.ShouldContain("MainScreen");
    }

    [Fact]
    public void StateReferences_GetDeleteImpactDetails_ListsAffectedVariables()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        VariableSave stateVar = new VariableSave { Name = "myButton.VisibilityState", Value = "Shown" };

        StateReferences changes = new StateReferences();
        changes.VariablesToUpdate.Add((button, stateVar));

        string details = changes.GetDeleteImpactDetails();

        details.ShouldNotBeNullOrEmpty();
        details.ShouldContain("myButton.VisibilityState");
        details.ShouldContain("Button");
    }

    [Fact]
    public void StateReferences_GetDeleteImpactDetails_NoReferences_ReturnsEmpty()
    {
        StateReferences changes = new StateReferences();

        string details = changes.GetDeleteImpactDetails();

        details.ShouldBeNullOrEmpty();
    }

    #endregion

    [Fact]
    public void ApplyVariableRenameChanges_InstanceVariableRename_AddsElementToNeedingSave()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        _project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        InstanceSave instance = new InstanceSave { Name = "myButton", BaseType = "Button", ParentContainer = screen };
        screen.Instances.Add(instance);
        VariableSave colorVar = new VariableSave { Name = "myButton.Color", Value = "Red" };
        screen.DefaultState.Variables.Add(colorVar);
        _project.Screens.Add(screen);

        HashSet<ElementSave> elementsNeedingSave = new HashSet<ElementSave>();
        VariableChangeResponse changes = new VariableChangeResponse();
        changes.VariableChanges.Add(new VariableChange
        {
            Container = screen,
            State = screen.DefaultState,
            Variable = colorVar
        });
        _renameLogic.ApplyVariableRenameChanges(changes, "Color", "BackgroundColor", elementsNeedingSave);

        elementsNeedingSave.ShouldContain(screen);
    }
}
