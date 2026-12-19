#pragma warning disable xUnit1031 // The helpers create projects synchronously; nothing here can deadlock (no synchronization context).
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>The generated host initializes exactly the recommended packages the csproj was given, even when later steps fail.</summary>
public class NewProjectRecommendedPackagesHostTests : NewProjectServiceTestBase
{
    [Theory]
    [MemberData(nameof(PlatformNames), MemberType = typeof(NewProjectServiceTestBase))]
    public async Task Execute_WithRecommendedPackages_InitializesExactlyThePackagesTheCsprojWasGiven(string platformName)
    {
        HostPlatform platform = NewProjectPlatforms.MainNames.First(entry => entry.Name == platformName).Platform;
        if (platform == HostPlatform.KniSkia)
        {
            return; // Always source-linked, which refuses packages (#7328), and it has none to add anyway.
        }

        NewProjectResult result = await Run(Request(platformName, packages: true, channel: WorkingChannel(platformName)));

        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        string host = File.ReadAllText(Path.Combine(Game(), NewProjectLayout.WritesGame1(platform) ? "Game1.cs" : "Program.cs"));
        IReadOnlyList<string> added = RecommendedPackages.For(platform, WorkingChannel(platformName));
        _calls.Where(call => call.StartsWith("add ")).Select(call => call.Substring(4)).ShouldBe(added);

        // Gum.Shapes, KernSmith and Gum.Expressions set themselves up on every platform (#9366).
        host.ShouldNotContain("UseExpressions");
        host.ShouldNotContain("UseKernSmith");
        host.ShouldNotContain("UseShapes");
        // The MonoGame and KNI ShadowDusk packages set themselves up (#9367); the others still need the call.
        host.Contains(".UseShadowDusk();").ShouldBe(added.Any(package =>
            package.EndsWith(".ShadowDusk") && package is not ("Gum.MonoGame.ShadowDusk" or "Gum.KNI.ShadowDusk")));
    }

    // Apos.Shapes needs the HiDef graphics profile; on KNI it throws "Reach profile does not support 32 bit indices" without it (#7812).
    [Theory]
    [MemberData(nameof(PlatformNames), MemberType = typeof(NewProjectServiceTestBase))]
    public async Task Execute_WithRecommendedPackages_SetsTheHiDefProfileExactlyWhenTheShapesPackageIsAdded(string platformName)
    {
        HostPlatform platform = NewProjectPlatforms.MainNames.First(entry => entry.Name == platformName).Platform;
        if (platform == HostPlatform.KniSkia)
        {
            return; // Always source-linked, which refuses packages (#7328), and it has none to add anyway.
        }

        NewProjectResult result = await Run(Request(platformName, packages: true, channel: WorkingChannel(platformName)));

        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        string host = File.ReadAllText(Path.Combine(Game(), NewProjectLayout.WritesGame1(platform) ? "Game1.cs" : "Program.cs"));
        bool addsShapes = RecommendedPackages.For(platform, WorkingChannel(platformName)).Any(package => package.StartsWith("Gum.Shapes."));

        host.Contains("_graphics.GraphicsProfile = GraphicsProfile.HiDef;").ShouldBe(addsShapes);
        host.Contains("using Microsoft.Xna.Framework.Graphics;").ShouldBe(addsShapes);
    }

    [Fact]
    public async Task Execute_WithoutRecommendedPackages_LeavesTheGraphicsProfileAlone()
    {
        NewProjectResult result = await Run(Request("kni", packages: false));

        result.Files.Success.ShouldBeTrue(result.Files.ErrorMessage);
        File.ReadAllText(Path.Combine(Game(), "Game1.cs")).ShouldNotContain("GraphicsProfile");
    }

    [Fact]
    public async Task Execute_WhenRestoreFailsAfterThePackagesWereAdded_TheHostStillInitializesThem()
    {
        NewProjectService service = CreateService(restore: new FailingRestore());

        NewProjectResult result = await service.ExecuteAsync(
            Request("monogame", packages: true, restore: true), null, CancellationToken.None);

        result.Restore!.Status.ShouldBe(RestoreStatus.Failed);
        // Gum.Shapes' HiDef line: the host was rewritten for the added packages.
        File.ReadAllText(Path.Combine(Game(), "Game1.cs")).ShouldContain("GraphicsProfile.HiDef");
        File.Exists(Path.Combine(Game(), "Game.csproj")).ShouldBeTrue();
    }

    [Fact]
    public async Task Execute_WhenCodegenFailsAfterThePackagesWereAdded_KeepsThePackageInitAndTheRuntimeLoadedScreen()
    {
        _codegen.Fail = true;

        NewProjectResult result = await Run(Request("monogame", packages: true, restore: true, generate: true));

        result.Codegen!.Success.ShouldBeFalse();
        string host = File.ReadAllText(Path.Combine(Game(), "Game1.cs"));
        host.ShouldContain("GraphicsProfile.HiDef");
        host.ShouldContain("ObjectFinder.Self.GetElementSave(\"DemoScreenGum\")");
        host.ShouldNotContain("new DemoScreenGum()");
    }
}
