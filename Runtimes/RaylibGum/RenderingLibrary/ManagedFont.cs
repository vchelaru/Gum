using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RenderingLibrary;

/// <summary>
/// Wrapper of raylib Font that implements IDisposable for proper resource management.
/// </summary>
public class ManagedFont : IDisposable
{
    /// <summary>
    /// Gets the font used to render text within the control.
    /// </summary>
    public Font Font { get; private set; }
    private bool disposed = false;

    /// <summary>
    /// Initializes a new instance of the ManagedFont class using the specified font.
    /// </summary>
    /// <param name="font">The Font object to be managed. Cannot be null.</param>
    public ManagedFont(Font font)
    {
        Font = font;
    }

    /// <summary>
    /// Releases all resources used by the current instance.
    /// </summary>
    /// <remarks>Call this method when you are finished using the object to free unmanaged resources
    /// associated with it. After calling <see cref="Dispose"/>, the object should not be used.</remarks>
    public void Dispose()
    {
        if (!disposed)
        {
            if (RaylibFontOwnerRegistry.TryGet(Font, out IDisposable? owner))
            {
                owner!.Dispose();
                disposed = true;
                return;
            }

            // Drop any recorded line metrics first — raylib may reuse this texture id after UnloadFont,
            // and a stale entry would hand the next font the wrong line height.
            RaylibFontMetricsRegistry.Remove(Font.Texture.Id);
            RaylibFontOutlineRegistry.Remove(Font.Texture.Id);

            // Unload the drop-shadow companion font (#4057), if this font had one, so its GPU texture
            // doesn't leak — RaylibFontShadowRegistry only tracks the association, not the font's lifetime.
            if (RaylibFontShadowRegistry.Remove(Font.Texture.Id, out Raylib_cs.Font shadowFont))
            {
                // Shadows built from .fnt text (stream hook, KernSmith) register metrics for their own texture.
                RaylibFontMetricsRegistry.Remove(shadowFont.Texture.Id);
                Raylib_cs.Raylib.UnloadFont(shadowFont);
            }

            Raylib_cs.Raylib.UnloadFont(Font);
            disposed = true;
        }
    }
}

/// <summary>
/// A font the native TTF fallback loaded because no font creator produced one. The font cache replaces it
/// once a creator is wired, as it replaces an empty placeholder.
/// </summary>
internal sealed class NativeFallbackManagedFont : ManagedFont
{
    public NativeFallbackManagedFont(Font font) : base(font)
    {
    }
}
