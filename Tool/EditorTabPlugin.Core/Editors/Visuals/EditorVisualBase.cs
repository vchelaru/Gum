using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System.Collections.Generic;

namespace Gum.Wireframe.Editors.Visuals;

/// <summary>
/// Base class for visual components providing common functionality.
/// </summary>
public abstract class EditorVisualBase : IEditorVisual
{
    protected EditorContext Context { get; }
    protected Layer OverlayLayer { get; }

    private bool _visible = true;

    protected EditorVisualBase(EditorContext context)
    {
        Context = context;
        OverlayLayer = context.OverlayLayer;
    }

    public virtual bool Visible
    {
        get => _visible;
        set
        {
            if (_visible != value)
            {
                _visible = value;
                OnVisibilityChanged(value);
            }
        }
    }

    /// <summary>
    /// Called when visibility changes. Override to update child shape visibility.
    /// </summary>
    protected virtual void OnVisibilityChanged(bool isVisible) { }

    public virtual void Update() { }

    public virtual void UpdateToSelection(ICollection<GraphicalUiElement> selectedObjects) { }

    public abstract void Destroy();

    #region Helper Methods

    /// <summary>
    /// Converts an overlay size in device-independent pixels to world units, so it stays the same
    /// on-screen size at any zoom and matches the OS display scale. Sizes only, never positions.
    /// </summary>
    protected float ToWorldOverlaySize(float overlaySize) => Context.ToWorldOverlaySize(overlaySize);

    /// <summary>
    /// The FontScale for a guide's measurement text (the dimension and gradient guides): the same
    /// on-screen size at any editor zoom, following the UI font size but not the global font scale.
    /// </summary>
    protected float GetGuideTextScale()
    {
        // Adjust the Font size based on the UI's scale. Instead of the Editors zoom level.
        // This should have ZERO affect for anyone not using UI level zoom
        float scaleFactor = (float)(Context.UiSettingsService.BaseFontSize / 12);
        float decreasedScaleFactor = scaleFactor * 0.75f;
        // divide by the global font scale - we don't want the guide text to be affected by global
        // font scale
        float finalizedScaleFactor = (decreasedScaleFactor < 1 ? 1 : decreasedScaleFactor) / GraphicalUiElement.GlobalFontScale;

        // Keeps the text the same on-screen size at any editor zoom, scaled by the OS display scale.
        return ToWorldOverlaySize(finalizedScaleFactor);
    }

    /// <summary>Creates a guide's measurement text in the tool font, added to <paramref name="layer"/>.</summary>
    internal static Text CreateGuideText(SystemManagers systemManagers, Layer layer, IToolFontService toolFontService, string name, float z)
    {
        Text text = new Text(systemManagers)
        {
            RenderBoundary = false,
            Width = null,
            Height = 0,
            Name = name,
            BitmapFont = toolFontService.ToolFont,
            Z = z,
        };
        systemManagers.TextManager.Add(text, layer);
        return text;
    }

    #endregion
}
