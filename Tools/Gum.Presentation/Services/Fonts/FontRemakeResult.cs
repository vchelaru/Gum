using System.IO;

namespace Gum.Services.Fonts;

/// <summary>What <see cref="IFontManager.RemakeAllFonts"/> did.</summary>
/// <param name="WasReplaced">True when a newer request for the same folder came in while this one waited, so nothing was done.</param>
/// <param name="ClearError">Why the old fonts could not be cleared, in which case no fonts were made; otherwise null.</param>
public readonly record struct FontRemakeResult(bool WasReplaced, IOException? ClearError);
