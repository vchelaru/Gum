using System;
using Gum.Content.AnimationChain;

#nullable enable

#if MONOGAME || KNI || XNA4
using Texture2D = Microsoft.Xna.Framework.Graphics.Texture2D;
#elif RAYLIB
using Texture2D = Raylib_cs.Texture2D;
#elif SKIA
using Texture2D = SkiaSharp.SKBitmap;
#elif SOKOL
using Texture2D = SokolGum.Texture2D;
#endif

using System.Xml.Serialization;

namespace Gum.Graphics.Animation
{

    /// <summary>
    /// Stores information about one frame in a texture-flipping animation.
    /// </summary>
    /// <remarks>
    /// Includes
    /// information about which Texture2D to show, whether the Texture2D should be flipped,
    /// the length of time to show the Texture2D for, texture coordinates (for sprite sheets), and
    /// relative positioning.
    /// </remarks>
    public class AnimationFrame : IEquatable<AnimationFrame>
    {
        #region Fields

        #region XML Docs
        /// <summary>
        /// Empty AnimationFrame.
        /// </summary>
        #endregion
        public static AnimationFrame? Empty;

        // No #if guard needed: this file only ever compiles into MonoGameGum, KniGum,
        // FnaGum, RaylibGum, SkiaGum, or SokolGum, each of which defines exactly one of
        // MONOGAME/KNI/XNA4/RAYLIB/SKIA/SOKOL, so the Texture2D alias above always resolves.
        /// <summary>
        /// The texture that the AnimationFrame will show.
        /// </summary>
        [XmlIgnore]
        public Texture2D? Texture;

        /// <summary>
        /// Whether the texture should be flipped horizontally.
        /// </summary>
        public bool FlipHorizontal;

        #region XML Docs
        /// <summary>
        /// Whether the texture should be flipped on the vertidally.
        /// </summary>
        #endregion
        public bool FlipVertical;

        /// <summary>
        /// Whether the texture should be flipped diagonally (reflected across its main diagonal).
        /// Only produces an undistorted result when the frame's source rectangle is square.
        /// </summary>
        public bool FlipDiagonal;

        /// <summary>
        /// The alpha (0-255) to scale the frame's render alpha by. Null means the frame doesn't
        /// author an alpha and playback should leave the current alpha unchanged.
        /// </summary>
        public int? Alpha;

        /// <summary>
        /// The red channel (0-255) of the frame's per-frame color. Only applied when
        /// <see cref="ColorOperation"/> is <see cref="AnimationFrameColorOperation.Multiply"/>;
        /// null (the identity, 255) if unset.
        /// </summary>
        public int? Red;

        /// <summary>The green channel (0-255) of the frame's per-frame color. See <see cref="Red"/>.</summary>
        public int? Green;

        /// <summary>The blue channel (0-255) of the frame's per-frame color. See <see cref="Red"/>.</summary>
        public int? Blue;

        /// <summary>
        /// How <see cref="Red"/>/<see cref="Green"/>/<see cref="Blue"/> combine with the texture, or
        /// null if the frame doesn't author a per-frame color. Both cases write the sprite's own
        /// Color; the operation picks how it is read. <see cref="AnimationFrameColorOperation.Multiply"/>
        /// selects <c>ColorOperation.Modulate</c> and <see cref="AnimationFrameColorOperation.Add"/>
        /// selects <c>ColorOperation.Add</c>, which draws an extra additive pass. An authored value
        /// here wins over <see cref="RenderColorOperation"/>, since both target the same field.
        /// </summary>
        public AnimationFrameColorOperation? ColorOperation;

        /// <summary>
        /// Which rendering technique the frame's sprite should use — <c>Modulate</c> (normal tinted
        /// texture, the default) or <c>ColorTextureAlpha</c> (a flat-color silhouette that uses the
        /// texture only as an alpha mask) — or null if the frame doesn't author one, leaving the
        /// sprite's current technique unchanged. Distinct from <see cref="ColorOperation"/> above -
        /// that's FlatRedBall's Multiply/Add per-frame tint; this is Gum's own render-technique
        /// selector (#4822), which <c>SpriteRuntime.ColorOperation</c> (MonoGame/KNI/FNA, #4792 Gap 1)
        /// exposes. Applied by <c>Sprite.ApplyAnimationFrame</c> on MonoGame/KNI/FNA, raylib and Skia;
        /// NineSlice doesn't apply it yet.
        /// </summary>
        public global::RenderingLibrary.Graphics.ColorOperation? RenderColorOperation;

        #region XML Docs
        /// <summary>
        /// Used in XML Serialization of AnimationChains - this should
        /// not explicitly be set by the user.
        /// </summary>
        #endregion
        public string? TextureName;

        #region XML Docs
        /// <summary>
        /// The amount of time in seconds the AnimationFrame should be shown for.
        /// </summary>
        #endregion
        public float FrameLength;

        /// <summary>
        /// The left coordinate in texture coordinates of the AnimationFrame.  Default is 0. 
        /// This value is in texture coordinates, not pixels. A value of 1 represents the right-side
        /// of the texture.
        /// </summary>
        public float LeftCoordinate;

        /// <summary>
        /// The right coordinate in texture coordinates of the AnimationFrame.  Default is 1.
        /// This value is in texture coordinates, not pixels. A value of 1 represents the right-side
        /// of the texture.
        /// </summary>
        public float RightCoordinate = 1;

        /// <summary>
        /// The top coordinate in texture coordinates of the AnimationFrame.  Default is 0.
        /// This value is in texture coordinates, not pixels. A value of 1 represents the bottom
        /// of the texture;
        /// </summary>
        public float TopCoordinate;

        /// <summary>
        /// The bottom coordinate in texture coordinates of the AnimationFrame.  Default is 1.
        /// This value is in texture coordinates, not pixels. A value of 1 represents the bottom
        /// of the texture;
        /// </summary>
        public float BottomCoordinate = 1;

        #region XML Docs
        /// <summary>
        /// The relative X position of the object that is using this AnimationFrame.  This
        /// is only applied if the IAnimationChainAnimatable's UseAnimationRelativePosition is
        /// set to true.
        /// </summary>
        #endregion
        public float RelativeX;

        #region XML Docs
        /// <summary>
        /// The relative Y position of the object that is using this AnimationFrame.  This
        /// is only applied if the IAnimationChainAnimatable's UseAnimationRelativePosition is
        /// set to true.
        /// </summary>
        #endregion
        public float RelativeY;

        /// <summary>
        /// Trimmed-atlas data: the untrimmed frame's width in texels, or null when the frame is not trimmed.
        /// Set all four of <see cref="OriginalWidth"/>, <see cref="OriginalHeight"/>, <see cref="TrimX"/> and
        /// <see cref="TrimY"/> or none; a partial set is ignored. A Sprite showing a trimmed frame lays out at
        /// the original size and draws the packed pixels (the frame's coordinates) at the trim offset inside it,
        /// scaled with the Sprite. NineSlice ignores the trim.
        /// </summary>
        public int? OriginalWidth;

        /// <summary>The untrimmed frame's height in texels, or null. See <see cref="OriginalWidth"/>.</summary>
        public int? OriginalHeight;

        /// <summary>Texels from the original frame's left edge to the packed pixels' left edge, or null. See <see cref="OriginalWidth"/>.</summary>
        public int? TrimX;

        /// <summary>Texels from the original frame's top edge to the packed pixels' top edge (Y down), or null. See <see cref="OriginalWidth"/>.</summary>
        public int? TrimY;

        /// <summary>
        /// The frame's trim, when all four trim fields are set and the original size is positive.
        /// </summary>
        internal bool TryGetTrim(out global::RenderingLibrary.Graphics.FrameTrim trim) =>
            global::RenderingLibrary.Graphics.FrameTrim.TryCreate(OriginalWidth, OriginalHeight, TrimX, TrimY, out trim);

        /// <summary>
        /// When true the frame is not an offset keyframe: its own <see cref="RelativeX"/>/
        /// <see cref="RelativeY"/> and offset curve are ignored. See <see cref="KeyframeEvaluator"/>.
        /// </summary>
        public bool SkipOffsetKeyframe;

        /// <summary>
        /// When true the frame is not a color keyframe: its own color channels and color curve are
        /// ignored. See <see cref="KeyframeEvaluator"/>.
        /// </summary>
        public bool SkipColorKeyframe;

        /// <summary>The offset curve type name as read from the file; null, "Instant" or an unknown name snaps.</summary>
        public string? OffsetInterpolation;

        /// <summary>Easing (In, Out, InOut) for <see cref="OffsetInterpolation"/>; null or unknown means Out.</summary>
        public string? OffsetEasing;

        /// <summary>The color curve type name as read from the file; null, "Instant" or an unknown name snaps.</summary>
        public string? ColorInterpolation;

        /// <summary>Easing (In, Out, InOut) for <see cref="ColorInterpolation"/>; null or unknown means Out.</summary>
        public string? ColorEasing;

        // The names are parsed on demand and cached against the strings they came from, so a frame
        // edited at runtime is re-parsed and an evaluation allocates nothing.
        string? _parsedOffsetInterpolation;
        string? _parsedOffsetEasing;
        KeyframeCurve _offsetCurve;
        bool _hasOffsetCurve;
        string? _parsedColorInterpolation;
        string? _parsedColorEasing;
        KeyframeCurve _colorCurve;
        bool _hasColorCurve;

        /// <summary>The curve from this frame's offset to the next offset keyframe's.</summary>
        [XmlIgnore]
        public KeyframeCurve OffsetCurve
        {
            get
            {
                if (!_hasOffsetCurve
                    || !ReferenceEquals(_parsedOffsetInterpolation, OffsetInterpolation)
                    || !ReferenceEquals(_parsedOffsetEasing, OffsetEasing))
                {
                    _offsetCurve = KeyframeCurve.Parse(OffsetInterpolation, OffsetEasing);
                    _parsedOffsetInterpolation = OffsetInterpolation;
                    _parsedOffsetEasing = OffsetEasing;
                    _hasOffsetCurve = true;
                }
                return _offsetCurve;
            }
        }

        /// <summary>The curve from this frame's color to the next color keyframe's.</summary>
        [XmlIgnore]
        public KeyframeCurve ColorCurve
        {
            get
            {
                if (!_hasColorCurve
                    || !ReferenceEquals(_parsedColorInterpolation, ColorInterpolation)
                    || !ReferenceEquals(_parsedColorEasing, ColorEasing))
                {
                    _colorCurve = KeyframeCurve.Parse(ColorInterpolation, ColorEasing);
                    _parsedColorInterpolation = ColorInterpolation;
                    _parsedColorEasing = ColorEasing;
                    _hasColorCurve = true;
                }
                return _colorCurve;
            }
        }

        #endregion

        #region Properties

        //public List<Instruction> Instructions
        //{
        //    get;
        //    private set;
        //}

        #endregion

        #region Methods

        #region Constructors

        #region XML Docs
        /// <summary>
        /// Creates a new AnimationFrame.
        /// </summary>
        #endregion
        public AnimationFrame()
        {
            //Instructions = new List<Instruction>();
        }


#if MONOGAME || KNI || XNA4
        /// <summary>
        /// Creates a new AnimationFrame.
        /// </summary>
        /// <param name="texture">The Texture2D to use for this AnimationFrame.</param>
        /// <param name="frameLength">The amount of time in seconds that this AnimationFrame will display for when 
        /// it is used in an AnimationChain.</param>
        public AnimationFrame(Texture2D texture, float frameLength)
        {
            Texture = texture;
            FrameLength = frameLength;
            FlipHorizontal = false;
            FlipVertical = false;

            //Instructions = new List<Instruction>();

            if (texture != null)
            {
                TextureName = texture.Name;
            }
        }
#endif


        #endregion

        #region Public Methods

        #region XML Docs
        /// <summary>
        /// Creates a new AnimationFrame with identical properties.  The new AnimationFrame
        /// will not belong to the AnimationChain that this AnimationFrameBelongs to unless manually
        /// added.
        /// </summary>
        /// <returns>The new AnimationFrame instance.</returns>
        #endregion
        public AnimationFrame Clone()
        {
            AnimationFrame animationFrame = (AnimationFrame)this.MemberwiseClone();
            return animationFrame;
        }


#if MONOGAME || KNI || XNA4
        /// <summary>
        /// Returns a string representation of this.
        /// </summary>
        /// <returns>String representation of this.</returns>
        public override string ToString()
        {
            if (Texture != null)
                return Texture.Name.ToString();
            else
                return "<EMPTY>";
        }
#endif

        #endregion

        #endregion

        #region IEquatable<AnimationFrame> Members

        bool IEquatable<AnimationFrame>.Equals(AnimationFrame? other)
        {
            return this == other;
        }

        #endregion
    }

    public static class AnimationFrameExtensionMethods
    {

        public static AnimationFrame ToAnimationFrame(this AnimationFrameSave animationFrameSave)
        {
            return animationFrameSave.ToAnimationFrame(true);
        }

        public static AnimationFrame ToAnimationFrame(this AnimationFrameSave animationFrameSave, bool loadTexture)
        {

            return animationFrameSave.ToAnimationFrame(loadTexture, TextureCoordinateType.UV);
        }

        public static AnimationFrame ToAnimationFrame(this AnimationFrameSave animationFrameSave, bool loadTexture, TextureCoordinateType coordinateType)
        {
            return animationFrameSave.ToAnimationFrame(loadTexture, coordinateType, failedTextures: null);
        }

        // Windows, macOS and iOS volumes are case-insensitive by default; Linux and Android are not. A case-sensitive
        // macOS volume is the one place this folds two files into one error, which is the lesser mistake.
        // RuntimeInformation rather than OperatingSystem, which SkiaGum's netstandard2.1 target lacks.
        private static readonly bool _isFileSystemCaseInsensitive =
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)
            || System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)
#if NET5_0_OR_GREATER
            || System.OperatingSystem.IsIOS()
#endif
            ;

        /// <summary>
        /// The key that tells two spellings of one texture file apart from two files: separators, "." and ".." segments
        /// and doubled separators are normalized by <see cref="ToolsUtilities.FilePath"/>, and case is folded only where
        /// the file system ignores it (#6910). Not for opening the file, which uses the case-preserving path.
        /// </summary>
        private static string GetTextureIdentity(string fileName)
        {
            string identity = new ToolsUtilities.FilePath(fileName).StandardizedCaseSensitive;
            return _isFileSystemCaseInsensitive ? identity.ToLowerInvariant() : identity;
        }

        /// <param name="animationFrameSave">The frame to convert.</param>
        /// <param name="loadTexture">Whether to load the frame's texture.</param>
        /// <param name="coordinateType">Whether the saved coordinates are UV or pixels.</param>
        /// <param name="failedTextures">
        /// The files that already failed to load during the same load of an .achx, so that frames sharing a
        /// texture that fails raise one error and ask the loader once (#6899). A file is recorded by its identity,
        /// so every spelling of it counts as the same file (#6910). Null for a frame converted on its own.
        /// </param>
        internal static AnimationFrame ToAnimationFrame(this AnimationFrameSave animationFrameSave, bool loadTexture, TextureCoordinateType coordinateType, System.Collections.Generic.HashSet<string>? failedTextures)
        {
            AnimationFrame frame = new AnimationFrame();

            #region Set basic variables

            frame.TextureName = animationFrameSave.TextureName;
            frame.FrameLength = animationFrameSave.FrameLength;

            // Texture2D is a per-backend using alias (MG -> XNA Texture2D, Raylib ->
            // Raylib_cs.Texture2D, Skia -> SkiaSharp.SKBitmap, Sokol -> SokolGum.Texture2D),
            // declared at the top of this file. The load logic itself is identical across
            // backends, so one branch driven by the alias replaces the per-backend #if/#elif
            // ladder this used to be (which had no SKIA branch and silently dropped texture
            // loads on Skia). No #if guard needed here: see the comment on the Texture field
            // above for why this file always has one of the backend symbols defined.
            if (loadTexture && !string.IsNullOrEmpty(animationFrameSave.TextureName))
            {
                System.Exception? loadFailure = null;
                string failureKey = animationFrameSave.TextureName;
                bool alreadyFailed = false;
                try
                {
                    var fileName = ToolsUtilities.FileManager.RemoveDotDotSlash(ToolsUtilities.FileManager.RelativeDirectory + animationFrameSave.TextureName);
                    failureKey = GetTextureIdentity(fileName);
                    if (failedTextures != null && failedTextures.Contains(failureKey))
                    {
                        alreadyFailed = true;
                    }
                    else
                    {
                        frame.Texture = global::RenderingLibrary.Content.LoaderManager.Self.LoadContent<Texture2D>(fileName);
                    }
                }
#if RAYLIB
                // No OpenGL context on this thread is not a missing file.
                catch (global::RenderingLibrary.MissingGraphicsContextException)
                {
                    throw;
                }
#endif
                catch (System.Exception exception)
                {
                    // The loaders report a texture they cannot load with different exception types (a missing
                    // file is an IOException on raylib, an undecodable image an InvalidOperationException on
                    // MonoGame), so every failure is handled alike, as Sprite and NineSlice SourceFile do (#6890).
                    loadFailure = exception;
                }

                // Some loaders return null instead of throwing (MonoGame for a missing file, Skia for an
                // undecodable image), which is the same failure. A raylib texture is a struct that is never null.
                if (alreadyFailed)
                {
                    // Another frame of this load already raised the error for this file.
                    frame.Texture = null;
                }
                else if (loadFailure != null || frame.Texture == null)
                {
                    string message = $"Error loading texture in animation :\n{animationFrameSave.TextureName}";
                    if (Wireframe.GraphicalUiElement.MissingFileBehavior == Wireframe.MissingFileBehavior.ThrowException)
                    {
                        throw new System.IO.FileNotFoundException(message, loadFailure);
                    }
                    frame.Texture = null;
                    failedTextures?.Add(failureKey);
                    GumRuntime.ElementSaveExtensions.ReportDiagnostic(
                        loadFailure != null ? message + "\n" + loadFailure.ToString() : message);
                }
            }
            frame.FlipHorizontal = animationFrameSave.FlipHorizontal;
            frame.FlipVertical = animationFrameSave.FlipVertical;
            frame.FlipDiagonal = animationFrameSave.FlipDiagonal;
            frame.Alpha = animationFrameSave.Alpha;
            frame.Red = animationFrameSave.Red;
            frame.Green = animationFrameSave.Green;
            frame.Blue = animationFrameSave.Blue;
            frame.ColorOperation = animationFrameSave.ColorOperation;
            frame.RenderColorOperation = animationFrameSave.RenderColorOperation;
            frame.OriginalWidth = animationFrameSave.OriginalWidth;
            frame.OriginalHeight = animationFrameSave.OriginalHeight;
            frame.TrimX = animationFrameSave.TrimX;
            frame.TrimY = animationFrameSave.TrimY;

            if (coordinateType == TextureCoordinateType.UV)
            {
                frame.LeftCoordinate = animationFrameSave.LeftCoordinate;
                frame.RightCoordinate = animationFrameSave.RightCoordinate;
                frame.TopCoordinate = animationFrameSave.TopCoordinate;
                frame.BottomCoordinate = animationFrameSave.BottomCoordinate;
            }
            else if (coordinateType == TextureCoordinateType.Pixel)
            {
                // April 16, 2015
                // Victor Chelaru
                // We used to throw this exception, but I don't know why we should, because
                // the Sprite won't show up, and the problem should be discoverable in tools
                // without a crash
                //if (frame.Texture == null)
                //{
                //    throw new Exception("The frame must have its texture loaded to use the Pixel coordinate type");
                //}

                if (frame.Texture != null)
                {
                    // Raylib_cs.Texture2D is a struct, so the Texture2D? alias is a boxed
                    // Nullable<T> requiring .Value before member access. The other backends'
                    // Texture2D aliases are reference types, where the null check above is
                    // enough to access members directly. Same split as
                    // MonoGameGum/GueDeriving/SpriteRuntime.cs's Texture setter.
#if RAYLIB
                    int textureWidth = frame.Texture.Value.Width;
                    int textureHeight = frame.Texture.Value.Height;
#else
                    int textureWidth = frame.Texture.Width;
                    int textureHeight = frame.Texture.Height;
#endif
                    frame.LeftCoordinate = animationFrameSave.LeftCoordinate / textureWidth;
                    frame.RightCoordinate = animationFrameSave.RightCoordinate / textureWidth;

                    frame.TopCoordinate = animationFrameSave.TopCoordinate / textureHeight;
                    frame.BottomCoordinate = animationFrameSave.BottomCoordinate / textureHeight;
                }
            }


            frame.RelativeX = animationFrameSave.RelativeX;
            frame.RelativeY = animationFrameSave.RelativeY;

            frame.SkipOffsetKeyframe = animationFrameSave.SkipOffsetKeyframe;
            frame.SkipColorKeyframe = animationFrameSave.SkipColorKeyframe;
            frame.OffsetInterpolation = animationFrameSave.OffsetInterpolation;
            frame.OffsetEasing = animationFrameSave.OffsetEasing;
            frame.ColorInterpolation = animationFrameSave.ColorInterpolation;
            frame.ColorEasing = animationFrameSave.ColorEasing;

            #endregion

            return frame;
        }

    }

}
