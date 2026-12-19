using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace GumAddOns.Tests;

/// <summary>
/// Referencing Gum.DesignTokens sets it up with no call in game code (#9372): Initialize on a project that lists token
/// files installs the resolver, so token rows apply, and Uninitialize removes it. Without the package the same Initialize
/// fails, naming the package to add.
/// </summary>
public class DesignTokensAutoSetupTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "GumTokens9372_" + Guid.NewGuid().ToString("N"));

    private string Gumx => Path.Combine(_directory, "Project.gumx");

    public DesignTokensAutoSetupTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"),
            "{ \"color\": { \"primary\": { \"$type\": \"color\", \"$value\": \"#336699\" } } }");
        WriteProject();
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
    }

    [Fact]
    public void Initialize_TokenProject_NoSetupCall_AppliesTheTokenColor_AndUninitializeRemovesTheResolver_AndInitializeSetsUpAgain()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
            GumProjectSave project = service.Initialize(host.GraphicsDevice, Gumx)!;
            GraphicalUiElement box = project.Screens[0].ToGraphicalUiElement(service.SystemManagers!, addToManagers: false)
                .GetGraphicalUiElementByName("Box")!;
            RenderingLibrary.Graphics.SolidRectangle rectangle = box.RenderableComponent.ShouldBeAssignableTo<RenderingLibrary.Graphics.SolidRectangle>()!;
            rectangle.Color.R.ShouldBe((byte)0x33);
            rectangle.Color.G.ShouldBe((byte)0x66);
            rectangle.Color.B.ShouldBe((byte)0x99);

            service.Uninitialize();
            ElementSaveExtensions.CustomResolveDesignTokens.ShouldBeNull();
            DesignTokenValues.CustomGetCurrent.ShouldBeNull();

            service.Initialize(host.GraphicsDevice, Gumx);
            ElementSaveExtensions.CustomResolveDesignTokens.ShouldNotBeNull();
        }
        finally
        {
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    [Fact]
    public void Initialize_TokenProject_WithoutThePackage_ThrowsNamingThePackage()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        // Restores only what the module initializer set up, so a missing targets import still fails the other tests.
        bool wasRegistered = AddOnHookOrderTests.HandlerCount(nameof(RuntimeDesignTokens)) > 0;
        RuntimeDesignTokens.UnregisterForTests();
        try
        {
            InvalidOperationException exception = Should.Throw<InvalidOperationException>(() => service.Initialize(host.GraphicsDevice, Gumx));

            exception.Message.ShouldContain("design tokens (Brand)");
            exception.Message.ShouldContain("<PackageReference Include=\"Gum.DesignTokens\" Version=\"");
            // Unity has no NuGet, so the module initializer never runs there.
            exception.Message.ShouldContain("In Unity, call GumRuntime.RuntimeDesignTokens.Register() before GumService.Default.Initialize");
        }
        finally
        {
            if (wasRegistered)
            {
                RuntimeDesignTokens.Register();
            }
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    [Fact]
    public void Register_Twice_AddsEachHandlerOnce()
    {
        // The module initializer registered already; without it this test's own calls would hide that from later tests.
        AddOnHookOrderTests.HandlerCount(nameof(RuntimeDesignTokens)).ShouldBe(2);

        RuntimeDesignTokens.Register();
        RuntimeDesignTokens.Register();

        AddOnHookOrderTests.HandlerCount(nameof(RuntimeDesignTokens)).ShouldBe(2); // ProjectLoading, Uninitializing
    }

    [Fact]
    public void HotReload_ProjectGainsATokenFile_AppliesTheTokenRow()
    {
        WriteProject(withTokens: false);
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        DateTime now = new DateTime(2027, 1, 1);
        try
        {
            GumProjectSave project = service.Initialize(host.GraphicsDevice, Gumx)!;
            GraphicalUiElement screen = project.Screens[0].ToGraphicalUiElement(service.SystemManagers!, addToManagers: false);
            GumHotReloadManager manager = new GumHotReloadManager(_ => { }, GumAnimationLoader.LoadAnimationsFromProvider, _ => { }, () => now);
            manager.Start(Gumx);
            manager.Stop();

            WriteProject(withTokens: true);
            manager.NotifyFileChanged(Gumx);
            manager.NotifyFileChanged(Path.Combine(_directory, "Screens", "MainScreen.gusx"));
            now = now.AddMilliseconds(300);
            manager.Update(new[] { screen });

            screen.GetGraphicalUiElementByName("Box")!.RenderableComponent
                .ShouldBeAssignableTo<RenderingLibrary.Graphics.SolidRectangle>()!.Color.R.ShouldBe((byte)0x33);
        }
        finally
        {
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    private void WriteProject(bool withTokens = true)
    {
        StandardElementsManager.Self.Initialize();
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        foreach (string standard in new[] { "Container", "ColoredRectangle" })
        {
            StandardElementSave standardElement = new StandardElementSave { Name = standard };
            standardElement.States.Add(StandardElementsManager.Self.GetDefaultStateFor(standard)!.Clone());
            standardElement.DefaultState!.ParentContainer = standardElement;
            project.StandardElements.Add(standardElement);
            project.StandardElementReferences.Add(new ElementReference { Name = standard, ElementType = ElementType.Standard });
        }
        if (withTokens)
        {
            project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });
        }

        ScreenSave screen = new ScreenSave { Name = "MainScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "ColoredRectangle", ParentContainer = screen });
        VariableListSave<string> rows = new VariableListSave<string> { Name = "Box.VariableReferences", Type = "string" };
        rows.Value.Add("Color = {Brand:color.primary}");
        if (withTokens)
        {
            screen.DefaultState!.VariableLists.Add(rows);
        }
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        project.Save(Gumx, saveElements: true);
    }
}
