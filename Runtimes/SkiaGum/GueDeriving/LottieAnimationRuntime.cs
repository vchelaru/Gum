#nullable enable
using Gum.Wireframe;
#if SKIA
using SkiaGum.Renderables;
using SkiaSharp.Skottie;
#else
using Gum.Content;
using Gum.Lottie;
using Gum.Renderables;
#endif

#if FRB
#if SKIA
namespace SkiaGum.GueDeriving;
#else
namespace MonoGameGum.GueDeriving;
#endif
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// Runtime that plays a Lottie file, keeping the file's aspect ratio inside the element. SkiaGum plays it with Skottie,
/// and MonoGame and KNI (the Gum.Shapes packages) draw it with Apos.Shapes. SkiaGum is the canonical home of this file,
/// linked into the Apos csprojs from <c>Runtimes/GumShapes/Directory.Build.props</c>.
/// </summary>
/// <remarks>
/// The animation advances when Gum updates, like a Sprite's, so it stands still while Gum isn't updated and while the
/// element or a parent is hidden.
/// </remarks>
public class LottieAnimationRuntime : InteractiveGue
{
    LottieAnimation? mContainedLottieAnimation;
    LottieAnimation ContainedLottieAnimation
    {
        get
        {
            mContainedLottieAnimation ??= this.RenderableComponent as LottieAnimation
                ?? throw new System.InvalidOperationException(
                    $"{nameof(LottieAnimationRuntime)} has no LottieAnimation renderable. Construct it with fullInstantiation: true or call SetContainedObject first.");
            return mContainedLottieAnimation;
        }
    }

    string? sourceFile;

    /// <summary>
    /// Path to the Lottie .json file to play. A file is read once however many runtimes play it. A missing or unreadable
    /// file follows <see cref="GraphicalUiElement.MissingFileBehavior"/> like a Sprite's <c>SourceFile</c>.
    /// </summary>
    public string? SourceFile
    {
        // eventually we may want to store this off somehow
        get => sourceFile;
        set
        {
            if (sourceFile != value)
            {
#if SKIA
                Animation? loaded = global::SkiaGum.Content.SourceFileLoading.Load<Animation>(value, this, nameof(LottieAnimation));
                Animation = loaded;
#else
                LottieFile? loaded = LottieFileLoader.Load(value, this);
                ContainedLottieAnimation.File = loaded;
#endif
                // The path is recorded only for a file that loaded (or none), so assigning the same path again after
                // a failed load retries it once the file is fixed.
                if (loaded != null || string.IsNullOrEmpty(value))
                {
                    sourceFile = value;
                    // The getter returns the path, which TryGetProperty cannot recover from the animation.
                    ReportTypedPropertyChanged(nameof(SourceFile), value);
                }
            }
        }
    }

#if SKIA
    public Animation? Animation
    {
        get => ContainedLottieAnimation.Animation;
        set => ContainedLottieAnimation.Animation = value;
    }
#endif

    /// <summary>Whether the animation starts over when it ends. Otherwise it stops on its last picture. Defaults to true.</summary>
    public bool Loops
    {
        get => ContainedLottieAnimation.Loops;
        set => ContainedLottieAnimation.Loops = value;
    }

    /// <summary>Plays the animation from its start.</summary>
    public void Restart() => ContainedLottieAnimation.Time = 0;

    /// <summary>
    /// Initializes a new LottieAnimationRuntime. Pass false for <paramref name="fullInstantiation"/> only when the
    /// renderable is set up separately.
    /// </summary>
    public LottieAnimationRuntime(bool fullInstantiation = true)
    {
        if (fullInstantiation)
        {
            SetContainedObject(new LottieAnimation());
            this.Visible = true;
            Width = 100;
            Height = 100;
        }
    }

    public override GraphicalUiElement Clone()
    {
        var toReturn = (LottieAnimationRuntime)base.Clone();

        toReturn.mContainedLottieAnimation = null;

        return toReturn;
    }
}
