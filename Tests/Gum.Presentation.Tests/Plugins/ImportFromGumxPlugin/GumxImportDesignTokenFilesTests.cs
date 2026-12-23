using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using ImportFromGumxPlugin.Services;
using ImportFromGumxPlugin.ViewModels;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Fakes = Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin.GumxImportAnimationChainTextureTests;

namespace Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin;

/// <summary>
/// Imported elements whose VariableReferences rows read design tokens bring the source project's token file entries
/// they use into the destination .gumx, pointing at the same file (#8975).
/// </summary>
public class GumxImportDesignTokenFilesTests : IDisposable
{
    private readonly string _root;
    private readonly string _projectDir;
    private readonly string _sourceDir;
    private readonly GumProjectSave _destination;
    private readonly GumxImportService _sut;

    public GumxImportDesignTokenFilesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"GumTokenImportTests_{Guid.NewGuid():N}");
        _projectDir = Path.Combine(_root, "dest");
        _sourceDir = Path.Combine(_root, "source");
        Directory.CreateDirectory(_projectDir);
        Directory.CreateDirectory(_sourceDir);

        _destination = new GumProjectSave
        {
            FullFileName = Path.Combine(_projectDir, "Test.gumx"),
            Version = (int)GumProjectSave.GumxVersions.DesignTokens,
        };
        _sut = new GumxImportService(
            new Fakes.FakeImportLogic(_projectDir),
            new Fakes.FakeProjectState(_projectDir, _destination),
            new Fakes.FakeFileCommands(),
            new GumxSourceService(),
            new ImportVersionGate(),
            Mock.Of<Gum.Managers.IProjectManager>(),
            new Mock<IFileWatchIgnoreList>().Object,
            new Mock<IFileWatchManager>().Object);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task ImportAsync_RowReadsToken_AddsUsedEntryPointingAtSameFileWithoutCopying()
    {
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"), ("Unused", "Tokens/Unused.tokens.json"));

        ImportResult result = await Import(source, _sourceDir, "Color = {Brand:color.primary}");

        _destination.DesignTokenFiles.Select(f => (f.Alias, f.Path))
            .ShouldBe(new[] { ("Brand", "../source/Tokens/Brand.tokens.json") });
        Directory.GetFiles(_projectDir, "*.tokens.json", SearchOption.AllDirectories).ShouldBeEmpty();
        result.SkippedElements.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_TokenFileForAReadOnlyProject_FailsTheImport()
    {
        // Listed already, so only the token file needs the project file.
        _destination.Components.Add(new ComponentSave { Name = "Holder" });
        File.WriteAllText(_destination.FullFileName!, "old");
        File.SetAttributes(_destination.FullFileName!, FileAttributes.ReadOnly);
        try
        {
            ImportFailedException failure = await Should.ThrowAsync<ImportFailedException>(
                () => Import(Source(("Brand", "Tokens/Brand.tokens.json")), _sourceDir, "Color = {Brand:color.primary}"));

            failure.Message.ShouldStartWith("\"Test.gumx\" could not be saved");
            File.ReadAllText(_destination.FullFileName!).ShouldBe("old");
        }
        finally
        {
            File.SetAttributes(_destination.FullFileName!, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task ImportAsync_AliasInDestinationForDifferentFile_IsReportedAndNotOverwritten()
    {
        _destination.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Mine.tokens.json" });
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"));

        ImportResult result = await Import(source, _sourceDir, "Color = {Brand:color.primary}");

        _destination.DesignTokenFiles.Select(f => (f.Alias, f.Path)).ShouldBe(new[] { ("Brand", "Mine.tokens.json") });
        result.DescribeSkipped().ShouldHaveSingleItem().ShouldContain("Brand");
    }

    [Fact]
    public async Task ImportAsync_AliasInDestinationForSameFile_IsLeftAlone()
    {
        _destination.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "../source/Tokens/../Tokens/Brand.tokens.json" });
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"));

        ImportResult result = await Import(source, _sourceDir, "Width = {Brand:spacing.md} * 2");

        _destination.DesignTokenFiles.Select(f => (f.Alias, f.Path))
            .ShouldBe(new[] { ("Brand", "../source/Tokens/../Tokens/Brand.tokens.json") });
        result.SkippedElements.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_AliasNotListedInSource_IsReported()
    {
        GumProjectSave source = Source();

        ImportResult result = await Import(source, _sourceDir, "Color = {Brand:color.primary}");

        _destination.DesignTokenFiles.ShouldBeEmpty();
        result.DescribeSkipped().ShouldHaveSingleItem().ShouldContain("Brand");
    }

    [Fact]
    public async Task ImportAsync_WebSource_ReportsTokenFilesNotBroughtAlong()
    {
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"));

        ImportResult result = await Import(source, "https://example.invalid/project/", "Color = {Brand:color.primary}");

        _destination.DesignTokenFiles.ShouldBeEmpty();
        result.DescribeSkipped().ShouldHaveSingleItem().ShouldContain("Brand");
    }

    [Fact]
    public async Task ImportAsync_DestinationBelowDesignTokensVersion_ReportsAndAddsNothing()
    {
        _destination.Version = (int)GumProjectSave.GumxVersions.DesignTokens - 1;
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"));
        source.Version = _destination.Version;

        ImportResult result = await Import(source, _sourceDir, "Color = {Brand:color.primary}");

        _destination.DesignTokenFiles.ShouldBeEmpty();
        result.DescribeSkipped().ShouldHaveSingleItem().ShouldContain("version");
    }

    [Fact]
    public async Task ImportAsync_NoTokenRows_AddsNothing()
    {
        GumProjectSave source = Source(("Brand", "Tokens/Brand.tokens.json"));

        ImportResult result = await Import(source, _sourceDir, "Text = \"{Brand:color.primary}\"");

        _destination.DesignTokenFiles.ShouldBeEmpty();
        result.SkippedElements.ShouldBeEmpty();
    }

    private static GumProjectSave Source(params (string Alias, string Path)[] tokenFiles)
    {
        GumProjectSave source = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
        foreach ((string alias, string path) in tokenFiles)
        {
            source.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = alias, Path = path });
        }
        return source;
    }

    private async Task<ImportResult> Import(GumProjectSave source, string sourceBase, string row)
    {
        ComponentSave component = new ComponentSave { Name = "Holder" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        state.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = new List<string> { row } });
        component.States.Add(state);
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { component },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };
        return await _sut.ImportAsync(selections, source, sourceBase, destinationSubfolder: "");
    }
}
