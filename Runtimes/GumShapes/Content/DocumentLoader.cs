using Gum.Wireframe;
using RenderingLibrary.Content;
using System;
using System.IO;
using ToolsUtilities;

namespace Gum.Content;

/// <summary>
/// Cache entry for a parsed document. A document is plain geometry with no GPU or native resource behind it, so this
/// exists only so <see cref="LoaderManager"/> can hold it under its IDisposable-keyed cache API.
/// </summary>
internal sealed class ManagedDocument<T> : IDisposable where T : class
{
    public T Document { get; }
    public ManagedDocument(T document) { Document = document; }
    public void Dispose() { /* nothing to release - the document is plain managed geometry */ }
}

/// <summary>
/// Loads and caches the vector documents (SVG, Lottie) a runtime's <c>SourceFile</c> names, with the failure handling
/// of a Sprite's image.
/// </summary>
/// <remarks>
/// Documents are cached in <see cref="LoaderManager"/> alongside textures so they inherit its lifetime:
/// <c>CacheTextures = false</c> and <c>GumService.Uninitialize()</c>'s <see cref="LoaderManager.DisposeAndClear"/>
/// both evict them with no extra teardown hook.
///
/// This bypasses <see cref="IContentLoader.LoadContent{T}"/> on purpose. The XNA family's
/// <see cref="ContentLoader"/> lives in <c>RenderingLibrary/</c>, which is source-shared into
/// GumCommon <i>and</i> FlatRedBall, so giving it branches for these documents would pull an
/// Apos.Shapes reference into core.
/// </remarks>
internal static class DocumentLoader
{
    /// <summary>
    /// Returns the document in <paramref name="fileName"/>, parsing it on the first request. A failure follows
    /// <see cref="GraphicalUiElement.MissingFileBehavior"/>: <c>ThrowException</c> throws a
    /// <see cref="FileNotFoundException"/> naming the file, otherwise this returns null and raises
    /// <c>PropertyAssignmentError</c>. A failure is never cached.
    /// </summary>
    /// <param name="fileName">A path, or a URL.</param>
    /// <param name="owner">Named (by its Tag) in a failure message.</param>
    /// <param name="elementType">The element type for the failure message, such as "Svg".</param>
    /// <param name="format">The file format with its article for the failure message, such as "an SVG".</param>
    /// <param name="parse">Reads the document. Null and an exception both mean the content is not one.</param>
    /// <param name="onParsed">Called once for a newly parsed document.</param>
    public static T? Load<T>(
        string? fileName, GraphicalUiElement? owner, string elementType, string format, Func<Stream, T?> parse,
        Action<T>? onParsed = null)
        where T : class
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        // Same key derivation the texture cache uses, so a relative path resolves against
        // FileManager.RelativeDirectory and two spellings of one file share a cache entry.
        string key = ContentLoader.StandardizeCaseSensitive(fileName);

        if (LoaderManager.Self.CacheTextures
            && LoaderManager.Self.GetDisposable(key) is ManagedDocument<T> cached)
        {
            return cached.Document;
        }

        // The key has its slashes flipped to the OS separator, which breaks a URL, so download
        // from the original string.
        T? loaded = LoadFromFile(FileManager.IsUrl(fileName) ? fileName : key, parse, out Exception? failure);

        if (loaded == null)
        {
            ReportLoadFailure(fileName, owner, elementType, format, failure);
            return null;
        }

        if (LoaderManager.Self.CacheTextures)
        {
            LoaderManager.Self.AddDisposable(key, new ManagedDocument<T>(loaded),
                LoaderManager.ExistingContentBehavior.Replace);
        }
        onParsed?.Invoke(loaded);

        return loaded;
    }

    private static T? LoadFromFile<T>(string standardizedFileName, Func<Stream, T?> parse, out Exception? failure)
        where T : class
    {
        failure = null;

        // Routed through FileManager.GetStreamForFile rather than File.OpenRead so the
        // FileManager.CustomGetStreamFromFile hook is honored — .gumpkg bundles, the
        // GumFromZipFile sample, mobile TitleContainer redirection, and any in-memory asset store
        // serve files that have no loose copy on disk (the same reason raylib's loader routes
        // through it — issue #3033). That rules out a File.Exists fast path, so a missing file
        // costs one first-chance exception; unlike texture loads this happens per SourceFile
        // assignment rather than per wireframe rebuild, so it isn't on a hot path.
        try
        {
            using Stream stream = FileManager.IsUrl(standardizedFileName)
                ? DownloadUrl(standardizedFileName)
                : FileManager.GetStreamForFile(standardizedFileName);

            return parse(stream);
        }
        catch (Exception ex)
        {
            failure = ex;
            return null;
        }
    }

    // Mirrors the Sprite SourceFile failure in Gum/Wireframe/CustomSetPropertyOnRenderable.cs.
    private static void ReportLoadFailure(
        string fileName, GraphicalUiElement? owner, string elementType, string format, Exception? failure)
    {
        string message = $"Error setting SourceFile on {elementType}";
        if (owner?.Tag != null)
        {
            message += $" in {owner.Tag}";
        }
        message += $"\n{fileName}";
        message += $"\nThe file is missing or is not {format} that Gum can read.";
        message += "\nCheck if the file exists. If necessary, set FileManager.RelativeDirectory";
        message += "\nThe current relative directory is:\n" + FileManager.RelativeDirectory;

        if (GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ThrowException)
        {
            throw new FileNotFoundException(message, failure);
        }

        Gum.Wireframe.CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
            failure != null ? message + "\n" + failure : message);
    }

    // Blocking, like the texture loader's URL path. The URL needs no extension; the content
    // is what gets parsed. Some hosts (Wikimedia) refuse a request with no User-Agent.
    private static Stream DownloadUrl(string url)
    {
        using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GumUI (https://github.com/vchelaru/Gum)");
        byte[] data = client.GetByteArrayAsync(url).GetAwaiter().GetResult();

        return new MemoryStream(data);
    }
}
