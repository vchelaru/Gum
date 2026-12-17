using Gum.Managers;
using Gum.Plugins.BaseClasses;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition.Hosting;
using System.ComponentModel.Composition.Primitives;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace Gum.Plugins;

/// <summary>
/// One file name found more than once under the plugin folder with differing contents, and every
/// path it was found at, in scan order (the first is the copy that loads).
/// </summary>
public sealed record PluginFileDuplicates(string FileName, IReadOnlyList<string> Paths);

/// <summary>
/// Turns the files in the plugin folder into MEF catalogs. The folder holds more than plugins —
/// it is scanned recursively, so it also turns up each plugin's managed dependencies and the
/// native DLLs those ship in <c>runtimes/&lt;rid&gt;/native</c>. Neither can host a plugin, and
/// both fail to load in their own way, so this class reports only the one failure the user can
/// act on — a plugin that will not appear — and stays silent about the rest.
/// </summary>
internal class PluginCatalogFactory
{
    /// <summary>
    /// Cap on how many distinct loader errors are listed. A missing dependency produces one
    /// loader exception per type that referenced it, so the raw list can run to hundreds.
    /// </summary>
    private const int MaxReportedLoaderErrors = 10;

    private readonly IOutputManager _outputManager;
    private readonly List<PluginFileScan> _scans = [];

    public PluginCatalogFactory(IOutputManager outputManager)
    {
        _outputManager = outputManager;
    }

    /// <summary>
    /// One entry per file passed to <see cref="CreateCatalogForFile"/>, for the scan report shown
    /// in the "Manage Plugins" dialog.
    /// </summary>
    public IReadOnlyList<PluginFileScan> Scans => _scans;

    /// <summary>
    /// Loads <paramref name="dllPath"/> and returns a catalog over it, or null if the file holds
    /// no usable types. Reports anything the user could act on to the Output tab.
    /// </summary>
    public ComposablePartCatalog? CreateCatalogForFile(string dllPath)
    {
        return CreateCatalogForFile(dllPath, null);
    }

    /// <summary>As <see cref="CreateCatalogForFile(string)"/>, with a head that can refuse an assembly it cannot run.</summary>
    public ComposablePartCatalog? CreateCatalogForFile(string dllPath, IPluginHostConfiguration? host)
    {
        string fileName = Path.GetFileName(dllPath);
        Assembly assembly;

        try
        {
            assembly = Assembly.LoadFrom(dllPath);
        }
        catch (BadImageFormatException) when (!IsManagedAssembly(dllPath))
        {
            // A native DLL, which a plugin ships alongside itself in runtimes/<rid>/native. It can
            // never load as managed, so it isn't a failure and there is nothing to report.
            _scans.Add(new PluginFileScan(fileName, PluginFileOutcome.NotManagedAssembly, false, null));
            return null;
        }
        catch (Exception exception)
        {
            _scans.Add(new PluginFileScan(fileName, PluginFileOutcome.LoadFailed, false, exception.Message));
            _outputManager.AddError($"Failed to load plugin assembly \"{dllPath}\":\n{exception}");
            return null;
        }
        if (host != null && !host.CanHostExternalAssembly(assembly, out string? reason))
        {
            _scans.Add(new PluginFileScan(fileName, PluginFileOutcome.NotHostable, CouldContainPlugins(assembly), reason));
            _outputManager.AddError($"Skipped plugin assembly \"{fileName}\": {reason}.");
            return null;
        }


        _scans.Add(new PluginFileScan(fileName, PluginFileOutcome.Loaded, CouldContainPlugins(assembly), null));

        return CreateResilientCatalog(assembly, host);
    }

    /// <summary>
    /// Reports every file name that appears more than once among <paramref name="dllPaths"/> with
    /// differing contents, naming the copy that loads: the first the scan meets, since the runtime
    /// hands later loads of the same assembly identity that first copy. A stale copy left at the root
    /// of the plugin folder otherwise shows up only as a TypeLoadException deep inside an unrelated
    /// plugin (#4693). Same-named copies with the same content, a dependency each plugin ships in its
    /// own folder, are expected and stay quiet. Call before loading, so the report precedes the failure.
    /// </summary>
    public void ReportMismatchedDuplicates(IEnumerable<string> dllPaths)
    {
        List<(string Path, string ContentHash)> hashed = new();
        foreach (string path in dllPaths)
        {
            if (TryHashFile(path, out string hash))
            {
                hashed.Add((path, hash));
            }
        }

        foreach (PluginFileDuplicates duplicates in FindMismatchedDuplicates(hashed))
        {
            StringBuilder report = new();
            report.AppendLine($"\"{duplicates.FileName}\" appears {duplicates.Paths.Count} times in the plugin folder with differing contents. " +
                "Gum loads only the first copy, so a plugin built against another may fail to load. " +
                "Delete a stale copy, or ship the same build of the file with every plugin that needs it:");
            foreach (string path in duplicates.Paths)
            {
                report.AppendLine("    " + path);
            }
            _outputManager.AddError(report.ToString());
        }
    }

    /// <summary>
    /// The groups of same-named files (name compared without case) among <paramref name="files"/>
    /// whose contents differ, each with its paths in the order given. Same-named files with the same
    /// hash are one copy for this purpose and are not returned, and neither is anything under a
    /// <c>runtimes</c> folder: a plugin's per-platform native libraries share a name by design.
    /// </summary>
    internal IReadOnlyList<PluginFileDuplicates> FindMismatchedDuplicates(IEnumerable<(string Path, string ContentHash)> files)
    {
        return files
            .Where(file => !IsUnderRuntimesFolder(file.Path))
            .GroupBy(file => Path.GetFileName(file.Path), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(file => file.ContentHash).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(group => new PluginFileDuplicates(Path.GetFileName(group.First().Path), group.Select(file => file.Path).ToList()))
            .ToList();
    }

    private static bool IsUnderRuntimesFolder(string path) =>
        path.Split('\\', '/').Any(segment => string.Equals(segment, "runtimes", StringComparison.OrdinalIgnoreCase));

    private static bool TryHashFile(string path, out string hash)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            hash = Convert.ToHexString(SHA256.HashData(stream));
            return true;
        }
        catch (Exception)
        {
            // An unreadable file cannot be compared; the load step reports it in its own terms.
            hash = "";
            return false;
        }
    }

    /// <summary>
    /// Whether the file at <paramref name="path"/> carries a CLI header, which is what separates a
    /// native DLL from a managed assembly that failed to load for some other reason (a truncated
    /// or corrupted plugin, say). Without this check a damaged plugin would be dismissed as native
    /// and vanish silently — the exact failure this scan exists to expose.
    /// </summary>
    internal static bool IsManagedAssembly(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using PEReader peReader = new(stream);

            return peReader.HasMetadata;
        }
        catch (Exception)
        {
            // Unreadable or not a PE file at all. Treat as unmanaged; the caller stays quiet, and a
            // file Gum can't even open is not a diagnosis anyone can act on.
            return false;
        }
    }

    /// <summary>
    /// Returns a catalog over <paramref name="assembly"/>, falling back to only its loadable types
    /// (reporting the rest) if type enumeration fails. Returns null if nothing loadable remains.
    /// </summary>
    /// <remarks>
    /// <see cref="AssemblyCatalog"/> enumerates types lazily during composition, so an assembly
    /// holding a type that can't be reflection-loaded would throw a
    /// <see cref="ReflectionTypeLoadException"/> later, outside any per-file try/catch, and take
    /// down every plugin. Enumerating here surfaces that eagerly so it can be contained.
    /// </remarks>
    public ComposablePartCatalog? CreateResilientCatalog(Assembly assembly)
    {
        return CreateResilientCatalog(assembly, null);
    }

    /// <summary>
    /// As <see cref="CreateResilientCatalog(Assembly)"/>. When a skipped type is missing from one of
    /// <paramref name="host"/>'s own assemblies, the report adds that the plugin was built against
    /// another build of the tool, a backstop for a plugin the head's up-front check let through.
    /// </summary>
    public ComposablePartCatalog? CreateResilientCatalog(Assembly assembly, IPluginHostConfiguration? host)
    {
        try
        {
            assembly.GetTypes();
            return new AssemblyCatalog(assembly);
        }
        catch (ReflectionTypeLoadException exception)
        {
            IEnumerable<string> toolAssemblyNames = host?.InternalPluginAssemblies
                .Select(toolAssembly => toolAssembly.GetName().Name)
                .OfType<string>() ?? [];
            return CreateCatalogForLoadableTypes(assembly.FullName ?? assembly.ToString(), exception,
                CouldContainPlugins(assembly), toolAssemblyNames);
        }
    }

    /// <summary>
    /// Whether <paramref name="assembly"/> could hold a plugin at all. A plugin exports
    /// <see cref="PluginBase"/>, so it must reference the assembly declaring that type; a
    /// dependency sitting in the same folder does not.
    /// </summary>
    internal bool CouldContainPlugins(Assembly assembly)
    {
        string? pluginBaseAssemblyName = typeof(PluginBase).Assembly.GetName().Name;

        return assembly.GetReferencedAssemblies()
            .Any(x => string.Equals(x.Name, pluginBaseAssemblyName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Reports the types that couldn't be loaded and returns a catalog over the ones that could.
    /// Without the report, a plugin among the skipped types just silently never appears.
    /// </summary>
    internal ComposablePartCatalog? CreateCatalogForLoadableTypes(string assemblyName,
        ReflectionTypeLoadException exception, bool couldContainPlugins, IEnumerable<string>? toolAssemblyNames = null)
    {
        Type[] loadableTypes = exception.Types.OfType<Type>().ToArray();

        // Only worth reporting when a plugin could have been among the skipped types. An assembly
        // that can't hold one has nothing the user can act on, now or ever - Vortice.Direct3D12 is
        // the standing example, with two types that can never load and no MEF parts.
        if (couldContainPlugins)
        {
            int skippedCount = exception.Types.Length - loadableTypes.Length;
            _outputManager.AddError(BuildReport(assemblyName, exception, skippedCount, exception.Types.Length,
                toolAssemblyNames ?? []));
        }

        return loadableTypes.Length > 0 ? new TypeCatalog(loadableTypes) : null;
    }

    private static string BuildReport(string assemblyName, ReflectionTypeLoadException exception,
        int skippedCount, int totalCount, IEnumerable<string> toolAssemblyNames)
    {
        StringBuilder report = new();
        report.AppendLine($"Plugin assembly \"{assemblyName}\" loaded, but {skippedCount} of its " +
            $"{totalCount} types could not be loaded and were skipped. Any plugin among them will " +
            "not appear in Gum:");

        // Deduplicated - a missing dependency reports the same message once per referencing type.
        List<string> messages = (exception.LoaderExceptions ?? [])
            .OfType<Exception>()
            .Select(x => x.Message)
            .Distinct()
            .ToList();

        foreach (string message in messages.Take(MaxReportedLoaderErrors))
        {
            report.AppendLine("    " + message);
        }

        if (messages.Count > MaxReportedLoaderErrors)
        {
            report.AppendLine($"    ...and {messages.Count - MaxReportedLoaderErrors} more.");
        }

        // TypeLoadException carries the assembly only in its message, as "from assembly 'Name, Version=...'".
        bool missesToolType = (exception.LoaderExceptions ?? [])
            .OfType<TypeLoadException>()
            .Any(loadException => toolAssemblyNames.Any(name =>
                loadException.Message.Contains($"from assembly '{name},", StringComparison.OrdinalIgnoreCase)));
        if (missesToolType)
        {
            report.AppendLine("It uses types this Gum tool does not have, so it was built against a different build " +
                "of the Gum tool (for example the WPF tool) and needs to be rebuilt for this one.");
        }

        return report.ToString();
    }
}
