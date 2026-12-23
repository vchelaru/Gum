using System.IO;

namespace Gum.Services.Fonts;

/// <summary>What <see cref="IFontManager.RemakeAllFonts"/> did.</summary>
/// <param name="WasSkipped">True when no fonts were made because, while this waited, a newer request came in or another project was opened.</param>
/// <param name="ClearError">Why the old fonts could not be cleared, in which case no fonts were made; otherwise null.</param>
public readonly record struct FontRemakeResult(bool WasSkipped, IOException? ClearError)
{
    /// <summary>True when the cache was cleared and the fonts were made again.</summary>
    public bool WasMade => !WasSkipped && ClearError == null;
}
