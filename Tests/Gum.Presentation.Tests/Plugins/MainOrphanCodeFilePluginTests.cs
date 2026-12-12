using System;
using System.Collections.Generic;
using System.IO;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.Menus;
using Gum.Messages;
using Gum.Plugins.InternalPlugins.OrphanCodeFiles;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests.Plugins;

public class MainOrphanCodeFilePluginTests : BaseTestClass
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "GumOrphanPluginTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ProjectLoad_PostsTheScan_AndDropsItWhenClosedFirst()
    {
        List<Action> posted = new List<Action>();
        Mock<IDispatcher> dispatcher = new Mock<IDispatcher>();
        dispatcher.Setup(d => d.Post(It.IsAny<Action>())).Callback<Action>(posted.Add);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        GumProjectSave project = new GumProjectSave();
        projectState.Setup(p => p.GumProjectSave).Returns(project);

        MainOrphanCodeFilePlugin plugin = CreatePlugin(projectState.Object, dispatcher.Object, Mock.Of<IDialogService>(), new WeakReferenceMessenger());
        plugin.StartUp();

        plugin.CallProjectLoad(project);
        posted.Count.ShouldBe(1);

        projectState.Setup(p => p.GumProjectSave).Returns((GumProjectSave?)null);
        Should.NotThrow(() => posted[0]());
        posted.Count.ShouldBe(1);
    }

    // The header message's previous settings reach the rewriter: a file written in InCustomCode starts its
    // list with the base, so moving the base to generated code leaves it stale. Read in the new mode it is not.
    [Fact]
    public void CustomCodeHeadersChanged_ReadsTheFilesInThePreviousInheritanceMode()
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components", "Controls"));
        File.WriteAllText(Path.Combine(_tempDirectory, "Components", "Controls", "ButtonClose.cs"),
            "namespace MyGame.Components.Controls;\n\npartial class ButtonClose : IFoo\n{\n}\n");
        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(_tempDirectory, "Game.gumx") };
        ComponentSave component = new ComponentSave { Name = "Controls/ButtonClose", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.Setup(p => p.GumProjectSave).Returns(project);
        projectState.Setup(p => p.ProjectDirectory).Returns(_tempDirectory + Path.DirectorySeparatorChar);
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        WeakReferenceMessenger messenger = new WeakReferenceMessenger();
        MainOrphanCodeFilePlugin plugin = CreatePlugin(projectState.Object, Mock.Of<IDispatcher>(), dialogs.Object, messenger);
        plugin.StartUp();
        CodeOutputProjectSettings previous = CreateSettings(InheritanceLocation.InCustomCode);

        messenger.Send(new CustomCodeHeadersChangedMessage(CreateSettings(InheritanceLocation.InGeneratedCode), "Inheritance Location", previous));

        dialogs.Verify(d => d.ShowMessage(It.Is<string>(m => m.Contains("ButtonClose.cs")), "Update Custom Code", It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    private static CodeOutputProjectSettings CreateSettings(InheritanceLocation inheritanceLocation) => new CodeOutputProjectSettings
    {
        CodeProjectRoot = "./",
        RootNamespace = "MyGame",
        AppendFolderToNamespace = true,
        OutputLibrary = OutputLibrary.GumForms,
        InheritanceLocation = inheritanceLocation
    };

    private static MainOrphanCodeFilePlugin CreatePlugin(IProjectState projectState, IDispatcher dispatcher, IDialogService dialogs, IMessenger messenger)
    {
        Mock<INameVerifier> nameVerifier = new Mock<INameVerifier>();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        return new MainOrphanCodeFilePlugin(
            nameVerifier.Object, new LocalizationService(), projectState,
            Mock.Of<IOutputManager>(), Mock.Of<IFileCommands>(), dialogs,
            messenger, dispatcher, Mock.Of<IGuiCommands>(),
            Mock.Of<IRetryService>(), TestProjectRestrictions.Create())
        {
            Menu = new MenuModel(),
        };
    }

    public override void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        base.Dispose();
    }
}
