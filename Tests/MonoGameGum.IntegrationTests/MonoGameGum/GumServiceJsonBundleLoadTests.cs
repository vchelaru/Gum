using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// A game that embeds its <c>.gumpkg</c> has no project file on disk at all: the host's own
/// <see cref="FileManager.CustomGetStreamFromFile"/> hook serves the bundle and returns null for anything else.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceJsonBundleLoadTests : BaseTestClass
{
    private readonly string _directory;
    private readonly Func<string, Stream>? _hookBefore;

    public GumServiceJsonBundleLoadTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumJsonBundle_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _hookBefore = FileManager.CustomGetStreamFromFile;
    }

    public override void Dispose()
    {
        FileManager.CustomGetStreamFromFile = _hookBefore;
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        base.Dispose();
    }

    [Fact]
    public void Initialize_WithJsonBundleServedOnlyByTheHostHook_LoadsAndBuildsItsElements()
    {
        using ServiceTestGame game = new();
        game.Start();
        Gum.GumService service = game.CreateService();
        byte[] bundle = PackProject();
        string bundlePath = Path.Combine(_directory, "Project.gumpkg");
        string loosePath = Path.Combine(_directory, "loose.txt");
        File.WriteAllText(loosePath, "on disk");
        List<string> askedOfHost = new();
        Func<string, Stream> hostHook = path =>
        {
            askedOfHost.Add(Path.GetFileName(path));
            return Path.GetFileName(path) == "Project.gumpkg" ? new MemoryStream(bundle) : null!;
        };
        FileManager.CustomGetStreamFromFile = hostHook;

        service.Initialize(game, bundlePath);

        service.LastLoadResult!.ErrorMessage.ShouldBeNullOrEmpty();
        service.LastLoadResult.MissingFiles.ShouldBeEmpty();
        ScreenSave? screen = ObjectFinder.Self.GetScreen("MainScreen");
        screen.ShouldNotBeNull();
        GraphicalUiElement built = screen.ToGraphicalUiElement();
        ((TextRuntime)built.GetGraphicalUiElementByName("Title")!).Text.ShouldBe("Hello");
        ComponentSave? card = ObjectFinder.Self.GetComponent("Card");
        card.ShouldNotBeNull();
        card.ToGraphicalUiElement().GetGraphicalUiElementByName("Fill")!.Width.ShouldBe(30);

        using (StreamReader reader = new(FileManager.GetStreamForFile(loosePath)))
        {
            reader.ReadToEnd().ShouldBe("on disk");
        }
        askedOfHost.ShouldContain("loose.txt", "a file the bundle lacks is asked of the host's hook before the disk");

        service.Uninitialize();

        FileManager.CustomGetStreamFromFile.ShouldBe(hostHook);
    }

    private static byte[] PackProject()
    {
        ScreenSave screen = new() { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = screen });
        screen.DefaultState.SetValue("Title.Text", "Hello", "string");
        ComponentSave card = new() { Name = "Card", BaseType = "Container" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Fill", BaseType = "ColoredRectangle", ParentContainer = card });
        card.DefaultState.SetValue("Fill.Width", 30f, "float");

        GumProjectSave project = new();
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
        project.ComponentReferences.Add(new ElementReference { Name = card.Name, ElementType = ElementType.Component });
        List<(string, byte[])> entries = new()
        {
            ("Screens/MainScreen.gusj", Encoding.UTF8.GetBytes(GumJsonFileSerializer.SerializeElement(screen))),
            ("Components/Card.gucj", Encoding.UTF8.GetBytes(GumJsonFileSerializer.SerializeElement(card))),
        };
        foreach (string name in new[] { "Container", "Text", "ColoredRectangle" })
        {
            StandardElementSave standard = new() { Name = name };
            StateSave state = StandardElementsManager.Self.GetDefaultStateFor(name)!.Clone();
            state.ParentContainer = standard;
            standard.States.Add(state);
            project.StandardElementReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Standard });
            entries.Add(($"Standards/{name}.gutj", Encoding.UTF8.GetBytes(GumJsonFileSerializer.SerializeElement(standard))));
        }
        entries.Insert(0, ("Project.gumj", Encoding.UTF8.GetBytes(GumJsonFileSerializer.SerializeProject(project))));

        using MemoryStream stream = new();
        GumBundleWriter.Write(stream, entries);
        return stream.ToArray();
    }
}
