using System;
using System.Collections.Generic;

namespace Gum.ProjectServices;

/// <summary>
/// The NuGet add-ons the setup docs (<c>docs/code/getting-started/setup/adding-initializing-gum</c>) recommend per platform,
/// which New Project adds to the code project when asked. Only packages that exist on nuget.org are listed; a source-linked project uses <see cref="ForSourceLinked"/> instead.
/// </summary>
public static class RecommendedPackages
{
    private const string Expressions = "Gum.Expressions";
    private const string DesignTokens = "Gum.DesignTokens";

    /// <summary>
    /// The packages for <paramref name="platform"/>, in the order the docs list them. Empty for KNI with Skia, which is always
    /// source-linked and has no setup page. Never lists <c>KernSmith.Rasterizers.StbTrueType</c> (web only) or
    /// <c>Gum.FNA.ShadowDusk</c> (FNA is not a New Project platform).
    /// </summary>
    public static IReadOnlyList<string> For(HostPlatform platform) => For(platform, NewProjectPackageChannel.Stable);

    /// <summary>
    /// The packages for <paramref name="platform"/> on <paramref name="channel"/>. Stable and Preview share one list: every listed
    /// package has a stable version, which the Preview csproj's <c>*-*</c> float also resolves. Local source links
    /// projects instead (<see cref="ForSourceLinked"/>), so it gets the stable list here.
    /// </summary>
    public static IReadOnlyList<string> For(HostPlatform platform, NewProjectPackageChannel channel) => ForStable(platform);

    private static IReadOnlyList<string> ForStable(HostPlatform platform) => platform switch
    {
        // monogame-kni-fna/README.md, MonoGame tab.
        HostPlatform.MonoGame => new[] { "Gum.Shapes.MonoGame", "KernSmith.MonoGameGum", "Gum.MonoGame.ShadowDusk", Expressions, DesignTokens },
        // monogame-kni-fna/README.md, KNI tab.
        HostPlatform.Kni => new[] { "Gum.Shapes.KNI", "KernSmith.KniGum", "Gum.KNI.ShadowDusk", Expressions, DesignTokens },
        // The same, without ShadowDusk: its shader compiler adds tens of megabytes to the download.
        HostPlatform.KniWeb => new[] { "Gum.Shapes.KNI", "KernSmith.KniGum", Expressions, DesignTokens },
        // raylib-raylib-cs.md.
        HostPlatform.Raylib => new[] { "KernSmith.RaylibGum", "Gum.raylib.ShadowDusk", Expressions, DesignTokens },
        // silk.net.md: Skia-based, so no Gum.Shapes. The Silk.NET packages are already in the host template.
        HostPlatform.SilkNet => new[] { "Gum.SkiaSharp.ShadowDusk", Expressions, DesignTokens },
        // stride.md: no Shapes (Skia-based).
        HostPlatform.Stride => new[] { "Gum.SkiaSharp.ShadowDusk", Expressions, DesignTokens },
        // brutal.md: no Shapes (Skia-based). The BRUTAL window package is already in the host template.
        HostPlatform.Brutal => new[] { "Gum.SkiaSharp.ShadowDusk", Expressions, DesignTokens },
        // No setup page lists add-ons for it, and a source-linked project would pull in a second Gum from NuGet ones.
        HostPlatform.KniSkia => Array.Empty<string>(),
        _ => Array.Empty<string>()
    };

    /// <summary>
    /// The add-ons a source-linked project links for <paramref name="platform"/> instead of adding packages, as package ids so the
    /// host's init lines stay one table. It matches <see cref="For"/>: each NuGet add-on is the project of the same name in the checkout.
    /// Over-linking is deliberate: source-linking is an advanced path, and an unwanted reference is easy to remove.
    /// </summary>
    public static IReadOnlyList<string> ForSourceLinked(HostPlatform platform) => ForStable(platform);

    /// <summary>
    /// The project of <paramref name="packageId"/> inside a Gum checkout, relative to the checkout's root (the
    /// <see cref="System.IO.Path.DirectorySeparatorChar"/> separates segments).
    /// </summary>
    public static string GetSourceProject(string packageId) => packageId switch
    {
        "Gum.Shapes.MonoGame" => Combine("Runtimes", "GumShapes", "MonoGameGumShapes.csproj"),
        "Gum.Shapes.KNI" => Combine("Runtimes", "GumShapes", "KniGumShapes.csproj"),
        "Gum.MonoGame.ShadowDusk" => Combine("Runtimes", "GumShadowDusk", "MonoGameGum.ShadowDusk.csproj"),
        "Gum.KNI.ShadowDusk" => Combine("Runtimes", "GumShadowDusk", "KniGum.ShadowDusk.csproj"),
        "Gum.raylib.ShadowDusk" => Combine("Runtimes", "RaylibGum.ShadowDusk", "RaylibGum.ShadowDusk.csproj"),
        "Gum.SkiaSharp.ShadowDusk" => Combine("Runtimes", "SkiaGum.ShadowDusk", "SkiaGum.ShadowDusk.csproj"),
        "KernSmith.MonoGameGum" => Combine("Integrations", "KernSmith", "KernSmith.MonoGameGum", "KernSmith.MonoGameGum.csproj"),
        "KernSmith.KniGum" => Combine("Integrations", "KernSmith", "KernSmith.KniGum", "KernSmith.KniGum.csproj"),
        "KernSmith.RaylibGum" => Combine("Integrations", "KernSmith", "KernSmith.RaylibGum", "KernSmith.RaylibGum.csproj"),
        Expressions => Combine("Runtimes", "GumExpressions", "GumExpressions.csproj"),
        DesignTokens => Combine("Runtimes", "GumDesignTokens", "GumDesignTokens.csproj"),
        _ => throw new ArgumentOutOfRangeException(nameof(packageId), packageId, "No source project is known for this package.")
    };

    /// <summary>
    /// The targets file a source-linked project imports for <paramref name="packageId"/>, relative to the checkout's root, or null.
    /// A ProjectReference does not import a package's buildTransitive targets, so a package that sets itself up through them
    /// (ShadowDusk, #9367; Gum.Shapes, KernSmith and Gum.Expressions, #9366; Gum.DesignTokens, #9372) needs the import written into
    /// the game's csproj.
    /// </summary>
    public static string? GetSourceImport(string packageId) => packageId switch
    {
        "Gum.MonoGame.ShadowDusk" or "Gum.KNI.ShadowDusk" or "Gum.raylib.ShadowDusk" or "Gum.SkiaSharp.ShadowDusk" =>
            Combine("Runtimes", "GumShadowDusk", "build", "GumShadowDusk.AutoRegister.targets"),
        "Gum.Shapes.MonoGame" or "Gum.Shapes.KNI" => Combine("Runtimes", "GumShapes", "build", "GumShapes.AutoRegister.targets"),
        "KernSmith.MonoGameGum" or "KernSmith.KniGum" or "KernSmith.RaylibGum" =>
            Combine("Integrations", "KernSmith", "build", "KernSmithGum.AutoRegister.targets"),
        Expressions => Combine("Runtimes", "GumExpressions", "build", "Gum.Expressions.targets"),
        DesignTokens => Combine("Runtimes", "GumDesignTokens", "build", "Gum.DesignTokens.targets"),
        _ => null
    };

    private static string Combine(params string[] segments) => System.IO.Path.Combine(segments);
}
