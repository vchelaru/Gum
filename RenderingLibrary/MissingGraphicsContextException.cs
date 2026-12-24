using System;

namespace RenderingLibrary;

/// <summary>
/// Thrown when a texture or font is created on a thread that has no current OpenGL context. Kept apart from
/// the load failures <see cref="Gum.Wireframe.GraphicalUiElement.MissingFileBehavior"/> covers, so handlers of
/// those rethrow it.
/// </summary>
internal sealed class MissingGraphicsContextException : InvalidOperationException
{
    public MissingGraphicsContextException(string message) : base(message)
    {
    }
}
