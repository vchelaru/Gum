using Gum.Lottie;
using Microsoft.Xna.Framework;
using RenderingLibrary;
using RenderingLibrary.Graphics;

namespace Gum.Renderables;

/// <summary>
/// Plays a Lottie file through Apos.Shapes. The file keeps its own aspect ratio, centered in the element.
/// </summary>
/// <remarks>
/// Derives from <see cref="RenderableShapeBase"/> for its batch participation and blend, like <see cref="Svg"/>. The
/// shape properties that come with it (stroke, gradient, drop shadow) do not apply to a file that carries its own paint.
/// </remarks>
internal class LottieAnimation : RenderableShapeBase, IAnimatable, IAnimatingRenderable, System.ICloneable
{
    private LottiePlayer? _player;
    private LottieShapeDrawer _drawer;

    public LottieAnimation()
    {
        Loops = true;
        _drawer = new LottieShapeDrawer();
    }

    /// <summary>
    /// The file to play, or null to draw nothing. One file can back any number of renderables, each at its own time.
    /// Playback time carries over to another file, as it does on SkiaGum.
    /// </summary>
    public LottieFile? File
    {
        get => _player?.File;
        set
        {
            if (File != value)
            {
                _player = value != null ? new LottiePlayer(value) : null;
            }
        }
    }

    /// <summary>Whether the animation starts over when it ends. Otherwise it stops on its last picture.</summary>
    public bool Loops { get; set; }

    /// <summary>Seconds played since the animation started.</summary>
    public double Time { get; set; }

    /// <summary>The frame of the file that shows at <see cref="Time"/>.</summary>
    internal float Frame
    {
        get
        {
            if (File is not { } file)
            {
                return 0;
            }
            double seconds = Loops ? Time % file.Duration : System.Math.Min(Time, file.Duration);
            return file.FirstFrame + (float)(seconds * file.FrameRate);
        }
    }

    /// <summary>Whether the picture still changes as time passes.</summary>
    public bool IsAnimating => File is { } file && (Loops || Time < file.Duration);

    /// <summary>How many outlines the last draw had to build. 0 while the picture stays the same.</summary>
    internal int RebuiltOutlines => _drawer.RebuiltOutlines;

    /// <inheritdoc/>
    public bool AnimateSelf(double secondDifference)
    {
        float before = Frame;
        Time += secondDifference;
        return before != Frame;
    }

    /// <summary>
    /// Creates a copy for <see cref="Gum.Wireframe.GraphicalUiElement.Clone"/>, which plays the same file on its own.
    /// </summary>
    public object Clone()
    {
        LottieAnimation clone = (LottieAnimation)MemberwiseClone();
        clone._children = new();
        clone._parent = null;
        clone._drawer = new LottieShapeDrawer();
        clone._player = _player != null ? new LottiePlayer(_player.File) : null;
        return clone;
    }

    // The file is cut to its own size, which is never larger than the element.
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        this.GetLocalLayoutBounds(out left, out top, out right, out bottom);
        return true;
    }

    public override void Render(ISystemManagers managers)
    {
        if (_player == null || Width <= 0 || Height <= 0)
        {
            return;
        }

        ShapeRenderer.EnsureBlend(this);

        LottieFile file = _player.File;
        float scale = System.Math.Min(Width / file.Width, Height / file.Height);
        System.Numerics.Matrix3x2 placement =
            System.Numerics.Matrix3x2.CreateTranslation(-file.Width / 2, -file.Height / 2)
            * System.Numerics.Matrix3x2.CreateScale(scale)
            * System.Numerics.Matrix3x2.CreateTranslation(Width / 2, Height / 2)
            * System.Numerics.Matrix3x2.CreateRotation(MathHelper.ToRadians(-this.GetAbsoluteRotation()))
            * System.Numerics.Matrix3x2.CreateTranslation(this.GetAbsoluteLeft(), this.GetAbsoluteTop());

        _drawer.Draw(ShapeRenderer.ShapeBatch, _player, Frame, placement, ContainerAlpha.Current, IsAntialiased);
    }

    protected override ulong MixOwnRedrawFingerprint(ulong hash) =>
        RedrawFingerprint.Mix(RedrawFingerprint.MixIdentity(hash, File), Frame);
}
