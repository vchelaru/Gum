using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;

namespace RaylibGum.Tests;

/// <summary>
/// Gum.DesignTokens sets itself up on raylib with no call in game code (#9372). This project imports no package targets,
/// so a test registers the package the way its module initializer does and unregisters it after.
/// </summary>
public class DesignTokensAutoSetupTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "RaylibTokens9372_" + Guid.NewGuid().ToString("N"));

    private string Gumx => Path.Combine(_directory, "Proj.gumx");

    public DesignTokensAutoSetupTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        WriteProject();
        Gum.GumService.Default.Uninitialize();
    }

    public void Dispose()
    {
        Gum.GumService.Default.Uninitialize();
        RuntimeDesignTokens.UnregisterForTests();
        RuntimeDesignTokens.Uninstall();
        TestAssemblyInitialize.ApplyDefaultTestState();
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    [Fact]
    public void Initialize_AfterRegister_ResolvesTokenRows_AndUninitializeRemovesTheResolver()
    {
        RuntimeDesignTokens.Register();

        GumProjectSave project = Gum.GumService.Default.Initialize(Gumx);
        float width = project.Screens[0].ToGraphicalUiElement(SystemManagers.Default, addToManagers: false)
            .GetGraphicalUiElementByName("Box")!.Width;
        Gum.GumService.Default.Uninitialize();

        width.ShouldBe(24f);
        ElementSaveExtensions.CustomResolveDesignTokens.ShouldBeNull();
    }

    [Fact]
    public void Initialize_TokenProject_WithoutThePackage_ThrowsNamingThePackage()
    {
        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() => Gum.GumService.Default.Initialize(Gumx));

        exception.Message.ShouldContain("<PackageReference Include=\"Gum.DesignTokens\"");
    }

    private void WriteProject()
    {
        GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        project.StandardElements.Add(container);
        project.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 33f, SetsValue = true });
        VariableListSave<string> rows = new VariableListSave<string> { Type = "string", Name = "Box.VariableReferences" };
        rows.Value.Add("Width = {Brand:spacing.md}");
        screen.DefaultState.VariableLists.Add(rows);
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });

        project.Save(Gumx, saveElements: true);
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"),
            "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } } } }");
    }
}
