namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// A zoom controller whose wheel steps <see cref="CameraController"/> can animate: it commits a
/// zoom level at once (what the toolbar shows) while the camera eases to it frame by frame.
/// </summary>
public interface IAnimatedZoomController : IZoomController
{
    /// <summary>The zoom (1 = 100%) last committed, where an animation ends.</summary>
    float CommittedZoom { get; }

    /// <summary>Shows <paramref name="zoom"/> on the camera and everything drawn to its scale, leaving the committed zoom alone.</summary>
    void ApplyCameraZoom(float zoom);
}
