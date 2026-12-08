using System;
using System.Collections.Generic;
using System.Linq;

namespace RenderingLibrary.Content;

/// <summary>
/// Owns the texture/content cache and the active <see cref="IContentLoader"/> shared by every
/// GumCommon-based runtime (MonoGameGum, RaylibGum, SkiaGum, KniGum, FnaGum) and the Gum tool.
/// Callers use <see cref="LoadContent{T}"/> / <see cref="TryLoadContent{T}"/>, which delegate to
/// <see cref="ContentLoader"/>.
/// </summary>
/// <remarks>
/// <c>RenderingLibrary/Content/LoaderManager.cs</c> is a deliberate duplicate of this file (same
/// namespace/type name, never compiled together): it's compiled only via
/// <c>GumCoreShared.projitems</c>, whose sole consumer is FRB1 (FlatRedBall). See that file's
/// remarks and https://github.com/vchelaru/Gum/issues/3566 for why <see cref="CacheTextures"/>
/// defaults differently there.
/// </remarks>
public class LoaderManager
{
    #region Enums

    /// <summary>
    /// Controls what happens when content is added to the cache under a name that already exists.
    /// </summary>
    public enum ExistingContentBehavior
    {
        /// <summary>
        /// Throw an exception if content is already cached under the same name.
        /// </summary>
        ThrowException,

        /// <summary>
        /// Replace the existing cached content with the new content.
        /// </summary>
        Replace
    }

    #endregion

    #region Fields

    static LoaderManager? mSelf;


    #endregion

    #region Properties

    /// <summary>
    /// The shared singleton instance.
    /// </summary>
    public static LoaderManager Self
    {
        get
        {
            mSelf ??= new LoaderManager();
            return mSelf;
        }
    }

    /// <summary>
    /// The active content-loading strategy that <see cref="LoadContent{T}"/> and
    /// <see cref="TryLoadContent{T}"/> delegate to. Assign your own <see cref="IContentLoader"/> to
    /// customize asset resolution. Null until the runtime is initialized.
    /// </summary>
    public IContentLoader? ContentLoader
    {
        get;
        set;
    }

    /// <summary>
    /// Decoders for image formats Gum does not load on its own (for example WebP), asked in order
    /// before the built-in loading. Register them before <c>GumService.Initialize</c> loads a project,
    /// or the project's first textures go through the built-in path. XNB content-pipeline loads skip them.
    /// </summary>
    public ImageDecoderChain ImageDecoders { get; } = new ImageDecoderChain();

    // Defaults to true here (unlike the RenderingLibrary/Content/LoaderManager.cs duplicate, which
    // defaults false): this class's consumers mostly ride the built-in ContentLoader, which checks
    // this flag before consulting the cache. See issue #3566 for the full explanation.
    bool mCacheTextures = true;
    Dictionary<string, IDisposable> mCachedDisposables = new Dictionary<string, IDisposable>(StringComparer.OrdinalIgnoreCase);

    // Content is loaded from more than one thread (for example sprites applying cached pixel data), and a
    // Dictionary corrupted by concurrent writes throws on every later call. Every access below takes this lock.
    readonly object mCacheLock = new object();

    /// <summary>
    /// The currently cached content, keyed by standardized (case-insensitive) file path. Read-only;
    /// use <see cref="AddDisposable"/> / <see cref="Dispose(string)"/> to modify the cache. Enumerating it
    /// is not synchronized with concurrent loads.
    /// </summary>
    public IReadOnlyDictionary<string, IDisposable> CachedDisposables => mCachedDisposables;

    /// <summary>
    /// Whether loaded textures are cached and reused. When set to <c>false</c>, the entire cache is
    /// immediately disposed and cleared, so any still-referenced textures become invalid. Defaults to
    /// <c>true</c>.
    /// </summary>
    public bool CacheTextures
    {
        get { return mCacheTextures; }
        set
        {
            mCacheTextures = value;

            if (!mCacheTextures)
            {
                DisposeAndClear();
            }
        }
    }

    #endregion


    /// <summary>
    /// Loads content of type <typeparamref name="T"/> by delegating to the active
    /// <see cref="ContentLoader"/>.
    /// </summary>
    /// <remarks>
    /// This method does not cache; it forwards to <see cref="ContentLoader"/>. Caching is the loader's
    /// responsibility (it calls <see cref="GetDisposable"/> before loading and <see cref="AddDisposable"/>
    /// after), because each backend's caching and disposal model differs and only the loader knows which
    /// applies.
    /// </remarks>
    public T? LoadContent<T>(string contentName)
    {
        return GetRequiredContentLoader().LoadContent<T>(contentName);
    }

    /// <summary>
    /// Attempts to load content of type <typeparamref name="T"/> by delegating to
    /// <see cref="ContentLoader"/>, returning <c>default(T)</c> instead of throwing when the content
    /// cannot be loaded. As with <see cref="LoadContent{T}"/>, caching is handled by the loader.
    /// </summary>
    public T? TryLoadContent<T>(string contentName)
    {
        return GetRequiredContentLoader().TryLoadContent<T>(contentName);
    }

    private IContentLoader GetRequiredContentLoader()
    {
        return ContentLoader ?? throw new InvalidOperationException(
            "The content loader is null - you must set it prior to loading content. " +
            "If you haven't yet, you must first initialize Gum.");
    }

    /// <summary>
    /// Returns the cached asset of type <typeparamref name="T"/> stored under <paramref name="contentName"/>,
    /// or <c>default(T)</c> if none is cached. Unlike <see cref="LoadContent{T}"/>, this never loads from disk.
    /// </summary>
    public T? TryGetCachedDisposable<T>(string contentName)
    {
        lock (mCacheLock)
        {
            if (mCachedDisposables.TryGetValue(contentName, out IDisposable? cached))
            {
                return (T)cached;
            }
        }

        return default(T);
    }

    /// <summary>
    /// Returns the cached asset stored under <paramref name="name"/>, or <c>null</c> if none is cached.
    /// Called by <see cref="IContentLoader"/> implementations to check the cache before loading.
    /// </summary>
    public IDisposable? GetDisposable(string name)
    {
        lock (mCacheLock)
        {
            return mCachedDisposables.TryGetValue(name, out IDisposable? cached) ? cached : null;
        }
    }

    /// <summary>
    /// Adds a loaded, disposable asset to the cache under the given (standardized) name. Called by
    /// <see cref="IContentLoader"/> implementations after a successful load.
    /// </summary>
    /// <param name="name">The cache key, typically a standardized absolute file path.</param>
    /// <param name="disposable">The loaded asset to cache.</param>
    /// <param name="existingContentBehavior">Whether to throw or replace when <paramref name="name"/> is already cached.</param>
    public void AddDisposable(string name, IDisposable disposable, ExistingContentBehavior existingContentBehavior = ExistingContentBehavior.ThrowException)
    {
        lock (mCacheLock)
        {
#if FULL_DIAGNOSTICS
            if (existingContentBehavior == ExistingContentBehavior.ThrowException &&
                mCachedDisposables.TryGetValue(name, out IDisposable? existing))
            {
                throw new ArgumentException($"The cached disposable already contains an entry for {name}:{existing}");
            }
#endif
            if (existingContentBehavior == ExistingContentBehavior.ThrowException)
            {
                mCachedDisposables.Add(name, disposable);
            }
            else
            {
                mCachedDisposables[name] = disposable;
            }
        }
    }

    /// <summary>
    /// Disposes every cached asset and empties the cache.
    /// </summary>
    /// <remarks>
    /// There is one cache for every <c>GumService</c> in the process, so this unloads content for all of them.
    /// Gum calls it when the last service uninitializes, not when one of several does.
    /// </remarks>
    public void DisposeAndClear()
    {
        lock (mCacheLock)
        {
            foreach (var item in mCachedDisposables.Values)
            {
                item.Dispose();
            }

            mCachedDisposables.Clear();
        }
    }

    /// <summary>
    /// Disposes the cached asset stored under <paramref name="name"/> and removes it from the cache.
    /// Does nothing if no asset is cached under that name.
    /// </summary>
    public void Dispose(string name)
    {
        lock (mCacheLock)
        {
            if (mCachedDisposables.TryGetValue(name, out IDisposable? cached))
            {
                cached.Dispose();
                mCachedDisposables.Remove(name);
            }
        }
    }

    /// <summary>
    /// Loads <paramref name="contentName"/> from its file again while the cache keeps the copy it holds, so
    /// hot reload can write a changed image's pixels into the cached texture without disposing it. The new
    /// copy goes through the active <see cref="ContentLoader"/>, so it gets the same fix-up as any load
    /// (premultiplied alpha, edge bleeding). The caller owns <paramref name="freshEntry"/> and disposes it.
    /// </summary>
    /// <param name="contentName">The name the game loads the file by.</param>
    /// <param name="isEntryFor">True when a cache entry is the one holding the loaded value (a backend
    /// may cache a wrapper around what <see cref="LoadContent{T}"/> returns).</param>
    /// <param name="cachedEntry">The cache entry, still cached afterwards.</param>
    /// <param name="freshEntry">The entry the new load produced; not cached.</param>
    /// <returns>False when caching is off or nothing was cached for the file; the cache is left as it was.</returns>
    public bool TryLoadBesideCache<T>(string contentName, Func<IDisposable, T, bool> isEntryFor,
        out IDisposable? cachedEntry, out IDisposable? freshEntry)
    {
        cachedEntry = null;
        freshEntry = null;
        if (!CacheTextures)
        {
            return false;
        }

        // The cache keys belong to the loader, so the cached entry is found by loading the name: an entry
        // that was not cached before that load is one nobody holds, and is dropped again.
        HashSet<IDisposable> cachedBefore;
        lock (mCacheLock)
        {
            cachedBefore = new HashSet<IDisposable>(mCachedDisposables.Values);
        }
        T? current = LoadContent<T>(contentName);
        string? key = null;
        lock (mCacheLock)
        {
            if (current != null)
            {
                foreach (KeyValuePair<string, IDisposable> entry in mCachedDisposables)
                {
                    if (isEntryFor(entry.Value, current))
                    {
                        key = entry.Key;
                        cachedEntry = entry.Value;
                        break;
                    }
                }
            }
            if (key != null && !cachedBefore.Contains(cachedEntry!))
            {
                mCachedDisposables.Remove(key);
                cachedEntry!.Dispose();
                cachedEntry = null;
                return false;
            }
            if (key == null)
            {
                return false;
            }
            mCachedDisposables.Remove(key);
        }

        try
        {
            LoadContent<T>(contentName);
        }
        finally
        {
            lock (mCacheLock)
            {
                if (mCachedDisposables.TryGetValue(key, out IDisposable? loaded) && !ReferenceEquals(loaded, cachedEntry))
                {
                    freshEntry = loaded;
                }
                mCachedDisposables[key] = cachedEntry!;
            }
        }
        return freshEntry != null;
    }

    /// <summary>
    /// Removes the given asset from the cache without disposing it. Useful for long-lived assets (such
    /// as a default font) that should survive a cache clear and remain owned by the caller.
    /// </summary>
    public void RemoveWithoutDisposing(IDisposable disposable)
    {
        lock (mCacheLock)
        {
            var kvp = mCachedDisposables.FirstOrDefault(item => item.Value == disposable);

            if (kvp.Value == disposable)
            {
                mCachedDisposables.Remove(kvp.Key);
            }
        }
    }
}
