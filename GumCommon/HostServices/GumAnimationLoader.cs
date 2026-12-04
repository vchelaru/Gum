using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.IO;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using ToolsUtilities;

// Companion to Gum.GumService / GumServiceSkiaBase (issue #4452 / #4460): the *Animations.ganx/.ganj
// loading logic both host families need. Lives in GumCommon so GumService (MonoGame/Raylib/Silk-partial
// family) and GumServiceSkiaBase (WPF/MAUI/standalone/Silk-on-Skia) share one implementation instead of
// duplicating it. Stateless orchestration over caller-supplied inputs (an IGumFileProvider, a bundle
// flag) rather than an instance you construct and hold, mirroring GumBundleLoader's shape -- unlike
// GumHotReloadManager/WindowFitController, nothing here varies per host at construction time.
namespace Gum;

public static class GumAnimationLoader
{
    /// <summary>
    /// Loads animations for all elements in the currently-loaded project (<see cref="ObjectFinder.GumProjectSave"/>)
    /// by enumerating <c>*Animations.ganx</c> and <c>*Animations.ganj</c> files through <paramref name="fileProvider"/>.
    /// </summary>
    /// <param name="fileProvider">
    /// The file provider produced when the project was loaded (e.g. <c>ProjectResolution.FileProvider</c>),
    /// or <c>null</c> if the project wasn't loaded through a provider-producing path.
    /// </param>
    /// <param name="usedBundle">
    /// Whether the project was loaded from a bundle (<c>.gumpkg</c>). Suppresses the "no animations found"
    /// warning, since bundle mode's in-memory entry list is the manifest and an empty result is unambiguous
    /// there. In loose mode the warning fires only when nothing loaded and the provider reports
    /// <see cref="IGumFileProvider.CanEnumerate"/> false (streaming platforms like Blazor WASM).
    /// </param>
    /// <remarks>
    /// This enumerates once instead of probing <see cref="FileManager.FileExists(string)"/> per element. In bundle
    /// mode the enumeration is an in-memory dictionary scan; in loose mode on a real filesystem it is a
    /// single directory walk, but loose mode on a streaming platform cannot enumerate a directory over
    /// HTTP, so no animations load there — package the project as a <c>.gumpkg</c> to ship animations to
    /// those platforms.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown if a Gum project hasn't been loaded first, or if no project file provider is available
    /// (e.g. the project was injected directly rather than loaded via <c>Initialize(...gumProjectFile...)</c>).
    /// </exception>
    public static void LoadAnimations(IGumFileProvider? fileProvider, bool usedBundle = false)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;

        if (project == null)
        {
            throw new InvalidOperationException(
                "You must first load a project before attempting to load its animations. " +
                "Did you call GumUI.Initialize with a valid .gumx first?");
        }

        if (fileProvider == null)
        {
            throw new InvalidOperationException(
                "No project file provider is available. LoadAnimations enumerates animation files " +
                "through the provider produced when the project is loaded — load the project via " +
                "Initialize(...gumProjectFile...) before calling LoadAnimations.");
        }

        List<string> missingFiles = new List<string>();
        int loaded = LoadAnimationsFromProvider(project, fileProvider, missingFiles);

        foreach (string missingFile in missingFiles)
        {
            Console.WriteLine($"[Gum] Animation file '{missingFile}' is referenced by the project but could not be found.");
        }

        if (project.UsesExplicitAnimationFileReferences)
        {
            // Referenced files are opened by path, so the enumeration warning below does not apply.
            return;
        }

        // Loose mode relies on directory enumeration, which streaming platforms (Blazor WASM)
        // can't do over HTTP — there the enumeration silently returns nothing. Surface that once
        // so a developer who expected animations isn't left guessing. Bundle mode never has this
        // problem (the in-memory entry list is the manifest), and a provider that can enumerate
        // returning nothing just means the project has no animations, so both stay quiet.
        if (ShouldWarnEnumerationUnavailable(fileProvider, usedBundle, loaded))
        {
            Console.WriteLine(
                "[Gum] No animation (*Animations.ganx/*Animations.ganj) files were loaded because the project " +
                "directory could not be enumerated (it doesn't exist on the file system). Loose-mode animation " +
                "loading needs directory enumeration, which is unavailable on browser/streaming platforms " +
                "(e.g. Blazor WASM) — package the project as a .gumpkg to load animations on those platforms.");
        }
    }

    internal static bool ShouldWarnEnumerationUnavailable(IGumFileProvider fileProvider, bool usedBundle, int loaded)
    {
        return !usedBundle && loaded == 0 && !fileProvider.CanEnumerate;
    }

    /// <inheritdoc cref="LoadAnimationsFromProvider(GumProjectSave, IGumFileProvider, ICollection{string}?)"/>
    public static int LoadAnimationsFromProvider(GumProjectSave project, IGumFileProvider provider) =>
        LoadAnimationsFromProvider(project, provider, missingFiles: null);

    /// <summary>
    /// Loads each animation file into <paramref name="project"/>'s <see cref="GumProjectSave.ElementAnimations"/>
    /// and returns the number loaded. A project at <see cref="GumProjectSave.GumxVersions.ExplicitAnimationFileReferences"/>
    /// or newer loads the files its elements list in <see cref="ElementSave.AnimationFiles"/>; a referenced file the
    /// provider does not have is added to <paramref name="missingFiles"/>. Older projects enumerate
    /// <c>*Animations.ganx</c> and <c>*Animations.ganj</c> files and derive the element name from the file's path,
    /// not from the (stale) value serialized inside the file.
    /// </summary>
    public static int LoadAnimationsFromProvider(GumProjectSave project, IGumFileProvider provider, ICollection<string>? missingFiles)
    {
        if (project.UsesExplicitAnimationFileReferences)
        {
            return LoadReferencedAnimations(project, provider, missingFiles);
        }

        // Filename-only pattern (no '/'): GlobMatcher matches it against the file name regardless of
        // directory depth, so nested component folders (Components/Buttons/MyButtonAnimations.ganx)
        // are found. A "**/*Animations.ganx" pattern would NOT work — GlobMatcher has no recursive
        // '**' support and would only match files exactly one folder deep.
        int loaded = 0;
        foreach (string pattern in new[] { "*Animations.ganx", "*Animations.ganj" })
        {
            foreach (string path in provider.EnumerateFiles(pattern))
            {
                ElementAnimationsSave animation = ReadAnimationFile(provider, path);
                animation.ElementName = ElementNameFromPath(path);
                project.ElementAnimations.Add(animation);
                loaded++;
            }
        }
        return loaded;
    }

    private static int LoadReferencedAnimations(GumProjectSave project, IGumFileProvider provider, ICollection<string>? missingFiles)
    {
        int loaded = 0;
        foreach (ElementSave element in project.AllElements)
        {
            foreach (string reference in element.AnimationFiles)
            {
                string path = reference.Replace('\\', '/');
                if (!provider.Exists(path))
                {
                    missingFiles?.Add(path);
                    continue;
                }
                ElementAnimationsSave animation = ReadAnimationFile(provider, path);
                animation.ElementName = element.Name;
                project.ElementAnimations.Add(animation);
                loaded++;
            }
        }
        return loaded;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Deserializes ElementAnimationsSave, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\") under Gum.StateAnimation.SaveClasses.*.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
    private static ElementAnimationsSave ReadAnimationFile(IGumFileProvider provider, string path)
    {
        using Stream stream = provider.OpenRead(path);
        if (path.EndsWith("." + ElementAnimationsSave.JsonFileExtension, StringComparison.OrdinalIgnoreCase))
        {
            using StreamReader reader = new StreamReader(stream);
            return Gum.DataTypes.Serialization.Json.GumAnimationJsonFileSerializer.DeserializeElementAnimations(reader.ReadToEnd());
        }
        return FileManager.XmlDeserializeFromStream<ElementAnimationsSave>(stream);
    }

    /// <summary>
    /// Maps an animation file path back to its element name — the inverse of the
    /// <c>{categoryFolder}/{element.Name}Animations.ganx</c> (or <c>.ganj</c>) convention. Strips the
    /// <c>Animations.ganx</c>/<c>Animations.ganj</c> suffix and any leading category folder so a nested
    /// component path like <c>Components/Buttons/MyButtonAnimations.ganx</c> resolves to
    /// <c>Buttons/MyButton</c>.
    /// </summary>
    internal static string ElementNameFromPath(string path)
    {
        string normalized = path.Replace('\\', '/');

        string withoutSuffix = normalized;
        foreach (string suffix in AnimationFileSuffixes)
        {
            if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                withoutSuffix = normalized.Substring(0, normalized.Length - suffix.Length);
                break;
            }
        }

        foreach (string categoryFolder in AnimationCategoryFolders)
        {
            if (withoutSuffix.StartsWith(categoryFolder, StringComparison.OrdinalIgnoreCase))
            {
                return withoutSuffix.Substring(categoryFolder.Length);
            }
        }

        return withoutSuffix;
    }

    private static readonly string[] AnimationFileSuffixes =
        { ElementAnimationsSave.GetFileNameSuffix(isJsonFormat: false), ElementAnimationsSave.GetFileNameSuffix(isJsonFormat: true) };

    // The folders the tool saves element files (and their animation sidecars) under.
    private static readonly string[] AnimationCategoryFolders =
    {
        ElementReference.ScreenSubfolder + "/",
        ElementReference.ComponentSubfolder + "/",
        ElementReference.StandardSubfolder + "/"
    };
}
