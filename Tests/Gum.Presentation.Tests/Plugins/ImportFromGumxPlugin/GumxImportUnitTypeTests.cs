using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using ImportFromGumxPlugin.Services;
using ImportFromGumxPlugin.ViewModels;
using Moq;
using Shouldly;
using static Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin.GumxImportAnimationChainTextureTests;

namespace Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin;

/// <summary>
/// #9510: the source and the destination of an import are compared by unit, not by which unit type each file stores.
/// </summary>
public class GumxImportUnitTypeTests : BaseTestClass
{
    private readonly string _folder;
    private readonly GumxSourceService _sourceService;

    public GumxImportUnitTypeTests()
    {
        _folder = Directory.CreateTempSubdirectory("GumxImportUnitTypeTests").FullName;
        _sourceService = new GumxSourceService();
    }

    public override void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        base.Dispose();
    }

    [Theory]
    [InlineData("PositionUnitType", 5, true)]
    [InlineData("GeneralUnitType", 1, true)]
    [InlineData("PositionUnitType", 1, false)]
    public async Task ReimportedComponent_IsIdenticalWhenItsUnitIs(string destinationType, int destinationValue, bool isIdentical)
    {
        string sourcePath = WriteProject("Source", "GeneralUnitType", 1);
        string destinationPath = WriteProject("Destination", destinationType, destinationValue);
        GumProjectSave destination = GumProjectSave.Load(destinationPath);
        ObjectFinder.Self.GumProjectSave = destination;
        destination.Initialize();
        GumProjectSave source = (await _sourceService.LoadProjectAsync(sourcePath)).ShouldNotBeNull();
        string destinationFolder = Path.GetDirectoryName(destinationPath)!;
        GumxImportService service = CreateService(destinationFolder, destination);

        ImportDestinationStatus status = service.GetDestinationStatus(source, destinationSubfolder: "");

        ImportItemKey hud = new ImportItemKey(ElementItemType.Component, "Hud");
        (isIdentical ? status.Identical : status.Differing).ShouldContain(hud);
    }

    // Outer's Inner.PanelUnits is declared by Hud, which one of the projects does not have.
    [Theory]
    [InlineData("Destination", "", 1, true)]
    [InlineData("Destination", "Sub", 1, true)]
    [InlineData("Destination", "", 2, false)]
    [InlineData("Destination", "Sub", 2, false)]
    [InlineData("Source", "", 1, true)]
    [InlineData("Source", "Sub", 1, true)]
    [InlineData("Source", "", 2, false)]
    [InlineData("Source", "Sub", 2, false)]
    public async Task ComponentWhoseInstanceTypeIsMissing_IsIdenticalWhenItsUnitIs(
        string projectWithoutHud, string subfolder, int destinationValue, bool isIdentical)
    {
        string prefix = subfolder == "" ? "" : subfolder + "/";
        string sourcePath = WriteNestedProject("Source", "Outer", "Hud", 1, hasHud: projectWithoutHud != "Source");
        // Only a type the source has gets the subfolder.
        string destinationHud = projectWithoutHud == "Source" ? "Hud" : prefix + "Hud";
        string destinationPath = WriteNestedProject(
            "Destination", prefix + "Outer", destinationHud, destinationValue, hasHud: projectWithoutHud != "Destination");
        GumProjectSave destination = GumProjectSave.Load(destinationPath);
        ObjectFinder.Self.GumProjectSave = destination;
        destination.Initialize();
        GumProjectSave source = (await _sourceService.LoadProjectAsync(sourcePath)).ShouldNotBeNull();
        GumxImportService service = CreateService(Path.GetDirectoryName(destinationPath)!, destination);

        ImportDestinationStatus status = service.GetDestinationStatus(source, subfolder);

        ImportItemKey outer = new ImportItemKey(ElementItemType.Component, "Outer");
        (isIdentical ? status.Identical : status.Differing).ShouldContain(outer);
    }

    // Each project's Hud declares the custom MyUnits with the type that project's Outer stores.
    [Theory]
    [InlineData("PositionUnitType", 0, "DimensionUnitType", 7, false)]
    [InlineData("PositionUnitType", 4, "DimensionUnitType", 10, false)]
    [InlineData("PositionUnitType", 0, "DimensionUnitType", 4, false)]
    [InlineData("DimensionUnitType", 1, "PositionUnitType", 1, false)]
    [InlineData("DimensionUnitType", 1, "GeneralUnitType", 1, false)]
    [InlineData("DimensionUnitType", 4, "PositionUnitType", 4, false)]
    [InlineData("GeneralUnitType", 0, "DimensionUnitType", 7, false)]
    [InlineData("PositionUnitType", 0, "DimensionUnitType", 7, true)]
    [InlineData("DimensionUnitType", 1, "PositionUnitType", 1, true)]
    public Task CustomUnitsDeclaredWithDifferentTypes_AreDifferent(
        string sourceType, int sourceValue, string destinationType, int destinationValue, bool isDerived) =>
        OuterWithCustomUnits_ShouldBeDifferent(sourceType, sourceValue, sourceHasHud: true,
            destinationType, destinationValue, destinationHasHud: true, isDerived);

    // A size unit has no position unit that means the same, so the only declaration is not used on it.
    [Theory]
    [InlineData("PositionUnitType", 0, true, "DimensionUnitType", 7, false)]
    [InlineData("DimensionUnitType", 1, true, "PositionUnitType", 1, false)]
    [InlineData("DimensionUnitType", 7, false, "PositionUnitType", 0, true)]
    [InlineData("PositionUnitType", 1, false, "DimensionUnitType", 1, true)]
    public Task CustomUnitsDeclaredInOneProject_AreDifferentWhenTheUnitWouldBeLost(
        string sourceType, int sourceValue, bool sourceHasHud, string destinationType, int destinationValue, bool destinationHasHud) =>
        OuterWithCustomUnits_ShouldBeDifferent(sourceType, sourceValue, sourceHasHud,
            destinationType, destinationValue, destinationHasHud, isDerived: false);

    [Fact]
    public async Task SourceStandard_StoredWithAnotherUnitType_IsNotADifferentStandard()
    {
        string path = WriteProject("Source", "GeneralUnitType", 1);
        GumProjectSave destination = GumProjectSave.Load(path);
        ObjectFinder.Self.GumProjectSave = destination;
        destination.Initialize();
        GumProjectSave source = (await _sourceService.LoadProjectAsync(path)).ShouldNotBeNull();

        StandardComparisonResult result = new StandardComparer().Compare(
            source.StandardElements.Single(item => item.Name == "Sprite"),
            destination.StandardElements.Single(item => item.Name == "Sprite"));

        result.VariableDifferences.Select(item => item.VariableName).ShouldBeEmpty();
    }

    private async Task OuterWithCustomUnits_ShouldBeDifferent(string sourceType, int sourceValue, bool sourceHasHud,
        string destinationType, int destinationValue, bool destinationHasHud, bool isDerived)
    {
        string sourcePath = WriteCustomUnitsProject("Source", sourceType, sourceValue, sourceHasHud, isDerived);
        string destinationPath = WriteCustomUnitsProject("Destination", destinationType, destinationValue, destinationHasHud, isDerived);
        GumProjectSave destination = GumProjectSave.Load(destinationPath);
        ObjectFinder.Self.GumProjectSave = destination;
        destination.Initialize();
        GumProjectSave source = (await _sourceService.LoadProjectAsync(sourcePath)).ShouldNotBeNull();
        GumxImportService service = CreateService(Path.GetDirectoryName(destinationPath)!, destination);

        ImportDestinationStatus status = service.GetDestinationStatus(source, destinationSubfolder: "");

        status.Differing.ShouldContain(new ImportItemKey(ElementItemType.Component, "Outer"));
    }

    // Outer sets MyUnits on its Hud instance, or on itself when it derives from Hud.
    private string WriteCustomUnitsProject(string name, string type, int value, bool hasHud, bool isDerived)
    {
        ComponentSave hud = new ComponentSave { Name = "Hud", BaseType = "Container" };
        hud.States.Add(new StateSave { Name = "Default" });
        hud.DefaultState!.Variables.Add(new VariableSave
            { Name = "MyUnits", Type = type, Value = 0, SetsValue = true, IsCustomVariable = true });
        ComponentSave outer = new ComponentSave { Name = "Outer", BaseType = isDerived ? "Hud" : "Container" };
        outer.States.Add(new StateSave { Name = "Default" });
        if (!isDerived)
        {
            outer.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Hud" });
        }
        outer.DefaultState!.Variables.Add(new VariableSave
            { Name = isDerived ? "MyUnits" : "Inner.MyUnits", Type = type, Value = value, SetsValue = true });
        return WriteComponents(name, hasHud ? new[] { hud, outer } : new[] { outer });
    }

    private string WriteComponents(string name, ComponentSave[] components)
    {
        string path = Path.Combine(_folder, name, name + ".gumx");
        new ProjectCreator().Create(path);
        GumProjectSave project = GumProjectSave.Load(path);
        foreach (ComponentSave component in components)
        {
            project.Components.Add(component);
            project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });
        }
        project.Save(path, saveElements: true);
        return path;
    }

    private GumxImportService CreateService(string destinationFolder, GumProjectSave destination) =>
        new GumxImportService(new FakeImportLogic(destinationFolder),
            new FakeProjectState(destinationFolder, destination), new FakeFileCommands(), _sourceService,
            new ImportVersionGate(), Mock.Of<IProjectManager>(), new Mock<IFileWatchIgnoreList>().Object,
            new Mock<IFileWatchManager>().Object);

    // Hud exposes Panel.YUnits as PanelUnits, and Outer sets it on its Hud instance, stored as GeneralUnitType. Without
    // Hud its file is gone but Outer still uses it.
    private string WriteNestedProject(string name, string outerName, string hudName, int value, bool hasHud)
    {
        ComponentSave hud = new ComponentSave { Name = hudName, BaseType = "Container" };
        hud.States.Add(new StateSave { Name = "Default" });
        hud.Instances.Add(new InstanceSave { Name = "Panel", BaseType = "Sprite" });
        hud.DefaultState!.Variables.Add(new VariableSave
            { Name = "Panel.YUnits", ExposedAsName = "PanelUnits", Type = "GeneralUnitType", Value = 1, SetsValue = true });
        ComponentSave outer = new ComponentSave { Name = outerName, BaseType = "Container" };
        outer.States.Add(new StateSave { Name = "Default" });
        outer.Instances.Add(new InstanceSave { Name = "Inner", BaseType = hudName });
        outer.DefaultState!.Variables.Add(new VariableSave
            { Name = "Inner.PanelUnits", Type = "GeneralUnitType", Value = value, SetsValue = true });
        return WriteComponents(name, hasHud ? new[] { hud, outer } : new[] { outer });
    }

    // The component's Panel.YUnits and the Sprite standard's own YUnits are stored with the given type and number.
    private string WriteProject(string name, string type, int value)
    {
        string path = Path.Combine(_folder, name, name + ".gumx");
        new ProjectCreator().Create(path);
        GumProjectSave project = GumProjectSave.Load(path);
        ObjectFinder.Self.GumProjectSave = project;
        project.Initialize();
        ComponentSave hud = new ComponentSave { Name = "Hud", BaseType = "Container" };
        hud.States.Add(new StateSave { Name = "Default" });
        hud.Instances.Add(new InstanceSave { Name = "Panel", BaseType = "Sprite" });
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Panel.YUnits", Type = type, Value = value, SetsValue = true });
        project.Components.Add(hud);
        project.ComponentReferences.Add(new ElementReference { Name = "Hud", ElementType = ElementType.Component });
        VariableSave standardUnits = project.StandardElements.Single(item => item.Name == "Sprite").DefaultState!.GetVariableSave("YUnits")!;
        standardUnits.Type = type;
        standardUnits.Value = value;
        project.Save(path, saveElements: true);
        return path;
    }
}
