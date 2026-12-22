using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Plugins.ImportPlugin.Services;

public class GumxSourceService : IGumxSourceService
{
    private static readonly HttpClient _httpClient = new HttpClient();

    /// <inheritdoc/>
    public async Task<GumProjectSave?> LoadProjectAsync(string pathOrUrl, IProgress<(int loaded, int total)>? progress = null)
    {
        GumProjectSave? gps;
        if (IsUrl(pathOrUrl))
        {
            pathOrUrl = NormalizeGitHubUrl(pathOrUrl);
            gps = await LoadProjectFromUrlAsync(pathOrUrl, progress);
        }
        else
        {
            gps = GumProjectSave.Load(pathOrUrl, out _);
        }

        if (gps != null)
        {
            FixEnumerationsOnAllElements(gps);
            // As the project load does, or a unit stored with another type looks like a difference.
            UnitVariableTypes.UseDeclaredTypes(gps);
        }

        return gps;
    }

    /// <summary>
    /// Coerces int-on-disk enum values to their CLR enum types on every loaded element's
    /// states. The main tool load path does this via <c>GumProjectSave.Initialize()</c>; the
    /// import pipeline deserializes elements directly and must apply the same fix-up so that
    /// downstream XML-string comparisons (e.g. <c>StandardComparer</c>) don't see a typed-enum
    /// destination drift from an int source for semantically identical values. See issue #2810.
    /// </summary>
    private static void FixEnumerationsOnAllElements(GumProjectSave gps)
    {
        foreach (var element in gps.StandardElements.Cast<ElementSave>()
            .Concat(gps.Components)
            .Concat(gps.Screens))
        {
            foreach (var state in element.AllStates)
            {
                state.FixEnumerations();
            }
        }
    }

    /// <inheritdoc/>
    public async Task<string?> FetchElementTextAsync(string relativeElementPath, string sourceBase)
    {
        if (IsUrl(sourceBase))
        {
            var url = sourceBase.TrimEnd('/') + "/" + relativeElementPath.Replace('\\', '/');
            try
            {
                return await _httpClient.GetStringAsync(url);
            }
            catch (HttpRequestException)
            {
                return null;
            }
        }
        else
        {
            // A source saved on Windows can use backslashes, which are file-name characters on
            // macOS/Linux.
            var path = Path.Combine(sourceBase, relativeElementPath.Replace('\\', Path.DirectorySeparatorChar));
            return File.Exists(path) ? await File.ReadAllTextAsync(path) : null;
        }
    }

    /// <inheritdoc/>
    public string NormalizeGitHubUrl(string url)
    {
        // Only transform github.com blob URLs
        if (url.Contains("github.com") && url.Contains("/blob/"))
        {
            url = url.Replace("https://github.com/", "https://raw.githubusercontent.com/");
            url = url.Replace("/blob/", "/");
        }
        return url;
    }

    /// <inheritdoc/>
    public string GetSourceBase(string pathOrUrl)
    {
        if (IsUrl(pathOrUrl))
        {
            int lastSlash = pathOrUrl.LastIndexOf('/');
            return lastSlash >= 0 ? pathOrUrl[..(lastSlash + 1)] : pathOrUrl;
        }
        else
        {
            return FileManager.GetDirectory(pathOrUrl);
        }
    }

    /// <inheritdoc/>
    public async Task<byte[]?> FetchBinaryAsync(string relativePath, string sourceBase)
    {
        if (IsUrl(sourceBase))
        {
            var url = sourceBase.TrimEnd('/') + "/" + relativePath.Replace('\\', '/');
            try
            {
                return await _httpClient.GetByteArrayAsync(url);
            }
            catch (HttpRequestException)
            {
                return null;
            }
        }
        else
        {
            var path = Path.Combine(sourceBase, relativePath.Replace('\\', Path.DirectorySeparatorChar));
            return File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
        }
    }

    private static bool IsUrl(string pathOrUrl)
    {
        return pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<GumProjectSave?> LoadProjectFromUrlAsync(string url, IProgress<(int loaded, int total)>? progress = null)
    {
        string content;
        try
        {
            content = await _httpClient.GetStringAsync(url);
        }
        catch (HttpRequestException)
        {
            return null;
        }

        // Deserialize just the project save (references only, not element files)
        GumProjectSave? gps;
        try
        {
            bool isCompact = GumProjectSave.IsGumxCompactFormat(content);
            var deserializer = isCompact
                ? GumFileSerializer.GetGumProjectCompactSerializer()
                : FileManager.GetXmlSerializer(typeof(GumProjectSave));
            gps = deserializer.Deserialize(new StringReader(content)) as GumProjectSave;
        }
        catch (Exception)
        {
            return null;
        }

        if (gps is null)
        {
            return null;
        }

        gps.FullFileName = url;

        // Compute base URL (directory of the .gumx URL)
        int lastSlash = url.LastIndexOf('/');
        string baseUrl = lastSlash >= 0 ? url[..(lastSlash + 1)] : url;

        // Set up progress reporting
        int total = gps.ScreenReferences.Count
            + gps.ComponentReferences.Count
            + gps.StandardElementReferences.Count
            + (gps.BehaviorReferences?.Count ?? 0);
        int[] loaded = { 0 };
        Action? onFileLoaded = progress != null
            ? () => progress.Report((Interlocked.Increment(ref loaded[0]), total))
            : null;

        // Populate element lists from references by fetching element files over HTTP in parallel
        await Task.WhenAll(
            PopulateScreensFromReferencesAsync(gps, baseUrl, onFileLoaded),
            PopulateComponentsFromReferencesAsync(gps, baseUrl, onFileLoaded),
            PopulateStandardsFromReferencesAsync(gps, baseUrl, onFileLoaded),
            PopulateBehaviorsFromReferencesAsync(gps, baseUrl, onFileLoaded));

        return gps;
    }

    private async Task PopulateScreensFromReferencesAsync(GumProjectSave gps, string baseUrl, Action? onFileLoaded = null)
    {
        gps.Screens.Clear();
        var tasks = gps.ScreenReferences.Select(async reference =>
        {
            reference.ElementType = ElementType.Screen;
            string relativePath = $"Screens/{reference.Name}.{GumProjectSave.ScreenExtension}";
            var elementText = await FetchElementTextAsync(relativePath, baseUrl);
            onFileLoaded?.Invoke();
            if (elementText == null) return null;
            var screen = DeserializeElementFromText<ScreenSave>(elementText, gps.Version);
            if (screen != null) screen.Name = reference.Name;
            return screen;
        }).ToList();

        foreach (var screen in await Task.WhenAll(tasks))
        {
            if (screen != null)
                gps.Screens.Add(screen);
        }
    }

    private async Task PopulateComponentsFromReferencesAsync(GumProjectSave gps, string baseUrl, Action? onFileLoaded = null)
    {
        gps.Components.Clear();
        var tasks = gps.ComponentReferences.Select(async reference =>
        {
            reference.ElementType = ElementType.Component;
            string relativePath = $"Components/{reference.Name}.{GumProjectSave.ComponentExtension}";
            var elementText = await FetchElementTextAsync(relativePath, baseUrl);
            onFileLoaded?.Invoke();
            if (elementText == null) return null;
            var component = DeserializeElementFromText<ComponentSave>(elementText, gps.Version);
            if (component != null) component.Name = reference.Name;
            return component;
        }).ToList();

        foreach (var component in await Task.WhenAll(tasks))
        {
            if (component != null)
                gps.Components.Add(component);
        }
    }

    private async Task PopulateStandardsFromReferencesAsync(GumProjectSave gps, string baseUrl, Action? onFileLoaded = null)
    {
        gps.StandardElements.Clear();
        var tasks = gps.StandardElementReferences.Select(async reference =>
        {
            reference.ElementType = ElementType.Standard;
            string relativePath = $"Standards/{reference.Name}.{GumProjectSave.StandardExtension}";
            var elementText = await FetchElementTextAsync(relativePath, baseUrl);
            onFileLoaded?.Invoke();
            if (elementText == null) return null;
            var standard = DeserializeElementFromText<StandardElementSave>(elementText, gps.Version);
            if (standard != null) standard.Name = reference.Name;
            return standard;
        }).ToList();

        foreach (var standard in await Task.WhenAll(tasks))
        {
            if (standard != null)
                gps.StandardElements.Add(standard);
        }
    }

    private async Task PopulateBehaviorsFromReferencesAsync(GumProjectSave gps, string baseUrl, Action? onFileLoaded = null)
    {
        gps.Behaviors.Clear();
        if (gps.BehaviorReferences == null) return;
        var tasks = gps.BehaviorReferences.Select(async reference =>
        {
            string relativePath = reference.GetRelativeFilePath();
            var elementText = await FetchElementTextAsync(relativePath, baseUrl);
            onFileLoaded?.Invoke();
            if (elementText == null) return null;
            var behavior = DeserializeBehaviorFromText(elementText, gps.Version);
            if (behavior != null) behavior.Name = reference.Name;
            return behavior;
        }).ToList();

        foreach (var behavior in await Task.WhenAll(tasks))
        {
            if (behavior != null)
                gps.Behaviors.Add(behavior);
        }
    }

    private static T? DeserializeElementFromText<T>(string content, int projectVersion) where T : ElementSave, new()
    {
        try
        {
            return GumFileSerializer.DeserializeElementSave<T>(content, projectVersion);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static BehaviorSave? DeserializeBehaviorFromText(string content, int projectVersion)
    {
        try
        {
            return GumFileSerializer.DeserializeBehaviorSave(content, projectVersion);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
