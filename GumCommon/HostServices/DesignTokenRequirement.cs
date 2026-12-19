using System;
using System.Linq;
using System.Reflection;
using Gum.DataTypes;
using GumRuntime;

namespace Gum;

/// <summary>
/// Design tokens live in the optional Gum.DesignTokens package (#9372). A project that lists token files, loaded with
/// nothing to resolve them, would silently show its baked values, so GumService fails at load instead and names the
/// package to add.
/// </summary>
internal static class DesignTokenRequirement
{
    internal const string PackageId = "Gum.DesignTokens";

    /// <summary>Throws when <paramref name="project"/> lists token files and no design token resolver is set.</summary>
    internal static void ThrowIfUnresolved(GumProjectSave project)
    {
        if (project.DesignTokenFiles.Count > 0 && ElementSaveExtensions.CustomResolveDesignTokens == null)
        {
            throw new InvalidOperationException(GetMessage(project));
        }
    }

    internal static string GetMessage(GumProjectSave project)
    {
        string aliases = string.Join(", ", project.DesignTokenFiles.Select(file => file.Alias));
        // Every Gum package in a release has the same version, so GumCommon's is the one to reference.
        string version = GetPackageVersion();
        return $"This Gum project uses design tokens ({aliases}), which need the {PackageId} NuGet package. " +
            "Add it to the game project:" + Environment.NewLine +
            $"<PackageReference Include=\"{PackageId}\" Version=\"{version}\" />" + Environment.NewLine +
            "A game that references Gum source instead adds a ProjectReference to Runtimes/GumDesignTokens/GumDesignTokens.csproj " +
            "and imports Runtimes/GumDesignTokens/build/Gum.DesignTokens.targets." + Environment.NewLine +
            "In Unity, call GumRuntime.RuntimeDesignTokens.Register() before GumService.Default.Initialize (GumRenderer does this).";
    }

    // The package version GumCommon was packed with (InformationalVersion, without the "+commit" SourceLink appends).
    private static string GetPackageVersion()
    {
        Assembly assembly = typeof(DesignTokenRequirement).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(informational))
        {
            return assembly.GetName().Version?.ToString() ?? "*";
        }
        int plus = informational!.IndexOf('+');
        return plus < 0 ? informational : informational.Substring(0, plus);
    }
}
