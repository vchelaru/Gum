using System.Text.RegularExpressions;
using System.Xml.Linq;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>What only the browser project (<c>gumcli new --platform kniweb</c>) has: its page, its Blazor host and its Gum project under wwwroot.</summary>
public class KniWebProjectTests : NewProjectServiceTestBase
{
    private string SampleFolder => Path.Combine(_checkout, "Samples", "KniGumInCode", "KniGumInCode.BlazorGL");

    private async Task<string> Create()
    {
        NewProjectResult result = await Run(Request("kniweb"));
        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        return Game();
    }

    private static Dictionary<string, string> PackageVersions(string csproj) =>
        XDocument.Load(csproj).Descendants("PackageReference")
            .ToDictionary(element => element.Attribute("Include")!.Value, element => element.Attribute("Version")!.Value);

    [Fact]
    public async Task Create_PutsTheGumProjectUnderWwwroot_WhereTheBrowserCanLoadIt()
    {
        string game = await Create();

        string gumFolder = Path.Combine(game, "wwwroot", "Content", "GumProject");
        File.Exists(Path.Combine(gumFolder, "GumProject.gumj")).ShouldBeTrue();
        Directory.Exists(Path.Combine(game, "Content")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(game, "Game1.cs")).ShouldContain("GumUI.Initialize(this, \"GumProject/GumProject.gumj\");");
        CodeOutputProjectSettings? settings = new CodeOutputProjectSettingsManager(
            new NullLogger(), new FixedProjectDirectoryProvider(gumFolder + Path.DirectorySeparatorChar)).TryLoadSettingsForProject();
        settings!.CsprojPath.ShouldBe("../../../Game.csproj");
        settings.OutputLibrary.ShouldBe(OutputLibrary.GumForms);
    }

    [Fact]
    public async Task Create_WritesAHostThatStartsBlazorAndRunsTheGameFromThePage()
    {
        string game = await Create();

        File.ReadAllText(Path.Combine(game, "Program.cs")).ShouldContain("RootComponents.Add<Game.App>(\"#app\")");
        string app = File.ReadAllText(Path.Combine(game, "App.cs"));
        string page = File.ReadAllText(Path.Combine(game, "wwwroot", "index.html"));
        page.ShouldContain("<title>Game</title>");
        page.ShouldContain("<div id=\"app\">");
        page.ShouldContain("<canvas id=\"theCanvas\">");
        // The names the page and the host call each other by.
        app.ShouldContain("InvokeVoidAsync(\"initRenderJS\"");
        page.ShouldContain("window.initRenderJS =");
        app.ShouldContain("public void TickDotNet()");
        page.ShouldContain("invokeMethod('TickDotNet')");
        page.ShouldContain("import('./decode.min.js')");
        File.Exists(Path.Combine(game, "wwwroot", "decode.min.js")).ShouldBeTrue();
        foreach (string file in Directory.GetFiles(game, "*", SearchOption.TopDirectoryOnly).Append(Path.Combine(game, "wwwroot", "index.html"))
            .Append(Path.Combine(game, "Properties", "launchSettings.json")))
        {
            File.ReadAllText(file).ShouldNotContain("{{", customMessage: file);
        }
    }

    // KNI's scripts carry a version in their file names, so a package update that misses the page leaves it loading files that
    // do not exist. The nightly browser tests run the sample, so matching it keeps the created project working too.
    [Fact]
    public async Task Create_LoadsTheSameKniScriptsAndPackageVersionsAsTheSample()
    {
        string game = await Create();

        string[] ScriptsOf(string page) => Regex.Matches(File.ReadAllText(page), "src=\"(_content/[^\"]+)\"").Select(match => match.Groups[1].Value).ToArray();
        string[] sampleScripts = ScriptsOf(Path.Combine(SampleFolder, "wwwroot", "index.html"));
        sampleScripts.ShouldNotBeEmpty();
        ScriptsOf(Path.Combine(game, "wwwroot", "index.html")).ShouldBe(sampleScripts);

        Dictionary<string, string> sample = PackageVersions(Path.Combine(SampleFolder, "KniGumInCode.BlazorGL.csproj"));
        foreach ((string package, string version) in PackageVersions(Path.Combine(game, "Game.csproj")).Where(entry => entry.Key != "Gum.KNI"))
        {
            sample.GetValueOrDefault(package).ShouldBe(version, package);
        }
    }

    private class NullLogger : ICodeGenLogger
    {
        public void PrintOutput(string message) { }

        public void PrintError(string message) { }
    }
}
