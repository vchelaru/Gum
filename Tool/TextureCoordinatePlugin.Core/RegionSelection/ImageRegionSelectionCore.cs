using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using XnaAndWinforms;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using FlatRedBall.SpecializedXnaControls;
using FlatRedBall.SpecializedXnaControls.Zooming;
using RenderingLibrary;
using RenderingLibrary.Content;
using ToolsUtilities;
using System.Reflection;
using RenderingLibrary.Math;
using InputLibrary;
using ToolsUtilitiesStandard.Helpers;
using Gum.Services;

namespace TextureCoordinateSelectionPlugin.RegionSelection;

public enum ZoomDirection
{
    // Zoom in, making everything bigger
    ZoomIn,
    // Zoom out, making everything smaller
    ZoomOut
}

/// <summary>
/// The texture-coordinate editing canvas without a UI framework: a texture with draggable
/// <see cref="RectangleSelector"/> regions over it and zoom levels. A head's control
/// (<c>ImageRegionSelectionControl</c> on WPF, the Avalonia canvas control) owns one of these,
/// forwards its frames, and implements <see cref="ICanvasHost"/>. Camera panning and wheel zoom
/// are not handled here: the display controller drives the shared <c>CameraController</c> from the
/// head's mouse and key events and sets <see cref="IsCameraPanning"/> while a drag is in progress.
/// </summary>
public class ImageRegionSelectionCore
{
    /// <summary>The tab's font, embedded in XnaAndWinforms. Rendered by Tools/regenerate-tool-fonts.ps1.</summary>
    public const string EmbeddedFontResourceName = "XnaAndWinforms.Content.Font18LiberationSans.fnt";

    /// <summary>The page texture of <see cref="EmbeddedFontResourceName"/>.</summary>
    public const string EmbeddedFontPageResourceName = "XnaAndWinforms.Content.Font18LiberationSans_0.png";

    #region Fields

    ImageData? maxAlphaImageData;

    IInputHostControl mInputHost;

    Texture2D? mCurrentTexture;
    Texture2D? maxAlphaTexture;

    bool mRoundRectangleSelectorToUnit = true;
    List<RectangleSelector> mRectangleSelectors = new List<RectangleSelector>();

    InputLibrary.Cursor mCursor;
    InputLibrary.Keyboard mKeyboard;
    SystemManagers mManagers;

    TimeManager mTimeManager;

    /// <summary>The clock this canvas's cursor reads; tests swap its provider.</summary>
    public TimeManager TimeManager => mTimeManager;

    Sprite? mCurrentTextureSprite;

    public ZoomNumbers ZoomNumbers
    {
        get;
        private set;
    }

    IList<int>? mAvailableZoomLevels;

    bool showFullAlpha;

    #endregion

    #region Properties

    public bool RoundRectangleSelectorToUnit
    {
        get { return mRoundRectangleSelectorToUnit; }
        set
        {
            mRoundRectangleSelectorToUnit = value;

            foreach (var item in mRectangleSelectors)
            {
                item.RoundToUnitCoordinates = mRoundRectangleSelectorToUnit;
            }
        }
    }

    int? snappingGridSize;
    public int? SnappingGridSize
    {
        get
        {
            return snappingGridSize;
        }
        set
        {
            snappingGridSize = value;
            foreach (var item in mRectangleSelectors)
            {
                item.SnappingGridSize = snappingGridSize;
            }
        }
    }

    Camera Camera
    {
        get
        {
            return mManagers.Renderer.Camera;
        }
    }

    public SystemManagers SystemManagers
    {
        get { return mManagers; }
    }

    public RectangleSelector? RectangleSelector
    {
        get 
        {
            if (mRectangleSelectors.Count != 0)
            {
                return mRectangleSelectors[0];
            }
            else
            {
                return null;
            }
        }
    }

    public List<RectangleSelector> RectangleSelectors
    {
        get
        {
            return mRectangleSelectors;
        }
    }

    public Texture2D? CurrentTexture
    {
        get { return mCurrentTexture; }
        set
        {
            bool didChange = mCurrentTexture != value;

            if (didChange)
            {
                mCurrentTexture = value;
                if (mManagers != null)
                {
                    if (mCurrentTextureSprite == null)
                    {
                        CreateVisuals();
                    }
                    if (mCurrentTexture == null)
                    {
                        mCurrentTextureSprite.Visible = false;
                    }
                    else
                    {
                        CreateMaxAlphaTexture(mCurrentTexture);
                        mCurrentTextureSprite.Visible = true;
                        if (showFullAlpha)
                        {
                            mCurrentTextureSprite.Texture = maxAlphaTexture;
                        }
                        else
                        {
                            mCurrentTextureSprite.Texture = mCurrentTexture;
                        }
                        mCurrentTextureSprite.Width = mCurrentTexture.Width;
                        mCurrentTextureSprite.Height = mCurrentTexture.Height;

                    }
                    // No explicit redraw request - the WPF host renders continuously off
                    // CompositionTarget.Rendering, so the new texture shows on the next frame.
                }
                CurrentTextureChanged?.Invoke();
            }
        }
    }

    [MemberNotNull(nameof(maxAlphaTexture))]
    private void CreateMaxAlphaTexture(Texture2D currentTexture)
    {
        // Both are created together, so either both exist or neither does.
        if (maxAlphaImageData == null || maxAlphaTexture == null)
        {
            maxAlphaImageData = new ImageData(currentTexture.Width, currentTexture.Height, mManagers);
            maxAlphaImageData.CopyFrom(currentTexture);

            MaximizeAlpha(maxAlphaImageData);

            maxAlphaTexture = maxAlphaImageData.ToTexture2D(generateMipmaps: false);
        }
        else
        {
            bool showingBiggerTexture = currentTexture.Width > maxAlphaImageData.Width || currentTexture.Height > maxAlphaImageData.Height;
            if (showingBiggerTexture)
            {
                maxAlphaImageData = new ImageData(currentTexture.Width, currentTexture.Height, mManagers);
            }

            maxAlphaImageData.CopyFrom(currentTexture);

            MaximizeAlpha(maxAlphaImageData);

            if (showingBiggerTexture)
            {
                if (maxAlphaTexture != null)
                {
                    maxAlphaTexture.Dispose();
                }
                maxAlphaTexture = maxAlphaImageData.ToTexture2D(generateMipmaps: false);
            }
            else
            {
                maxAlphaImageData.ToTexture2D(maxAlphaTexture);
            }

        }
    }

    private static void MaximizeAlpha(ImageData imageData)
    {
        // Always built from the width/height constructor, so it holds Color data.
        var data = imageData.Data;
        if (data == null)
        {
            return;
        }

        for (int i = 0; i < data.Length; i++)
        {
            if (data[i].A > 0)
            {
                data[i].A = 255;
            }
        }
    }

    [MemberNotNull(nameof(mCurrentTextureSprite))]
    private void CreateVisuals()
    {
        mCurrentTextureSprite = new Sprite(mCurrentTexture);
        mCurrentTextureSprite.Name = "Image Region Selection Main Sprite";
        mManagers.SpriteManager.Add(mCurrentTextureSprite);
    }

    public InputLibrary.Cursor XnaCursor
    {
        get { return mCursor; }
    }

    public bool SelectorVisible
    {
        get
        {
            return mRectangleSelectors.Count != 0 && mRectangleSelectors[0].Visible;
        }
        set
        {
            // This causes problems in VS designer mode.
            if (mRectangleSelectors != null)
            {
                foreach (var selector in mRectangleSelectors)
                {
                    selector.Visible = value;
                }
            }
        }
    }

    /// <summary>
    /// A zoom value in percent, where 100 means 100% zoom (native scale)
    /// </summary>
    public int ZoomValue
    {
        get
        {
            return MathFunctions.RoundToInt(mManagers.Renderer.Camera.Zoom * 100);
        }
        set
        {
            if (mManagers != null && mManagers.Renderer != null)
            {
                mManagers.Renderer.Camera.Zoom = value / 100.0f;
            }
        }
    }

    /// <summary>
    /// Sets the available zoom levels, where 100 is 100. These values must be set for zooming to be enabled.
    /// </summary>
    public IList<int>? AvailableZoomLevels
    {
        get => mAvailableZoomLevels;
        set => mAvailableZoomLevels = value;
    }

    public int ZoomIndex
    {
        get
        {
            if (mAvailableZoomLevels != null)
            {
                return mAvailableZoomLevels.IndexOf(ZoomValue);
            }
            return -1;
        }
    }

    /// <summary>
    /// Creates and destroys the internal rectangle selectors to match the desired count.
    /// </summary>
    public int DesiredSelectorCount
    {
        set
        {
            while (value > this.mRectangleSelectors.Count)
            {
                CreateNewSelector();
            }

            while (value < this.mRectangleSelectors.Count)
            {
                var selector = mRectangleSelectors.Last();

                selector.RemoveFromManagers();
                mRectangleSelectors.RemoveAt(mRectangleSelectors.Count - 1);
            }
        }
    }

    bool canChangeX = true;
    public bool CanChangeX
    {
        get => canChangeX;
        set
        {
            canChangeX = value;
            foreach (var item in mRectangleSelectors)
            {
                item.CanChangeX = canChangeX;
            }
        }
    }

    bool canChangeY = true;
    public bool CanChangeY
    {
        get => canChangeY;
        set
        {
            canChangeY = value;
            foreach (var item in mRectangleSelectors)
            {
                item.CanChangeY = canChangeY;
            }
        }
    }

    bool canChangeWidth = true;
    public bool CanChangeWidth
    {
        get => canChangeWidth;
        set
        {
            canChangeWidth = value;
            foreach (var item in mRectangleSelectors)
            {
                item.CanChangeWidth = canChangeWidth;
            }
        }
    }

    bool canChangeHeight = true;
    public bool CanChangeHeight
    {
        get => canChangeHeight;
        set
        {
            canChangeHeight = value;
            foreach (var item in mRectangleSelectors)
            {
                item.CanChangeHeight = canChangeHeight;
            }
        }
    }

    /// <summary>
    /// Whether the camera is being dragged. While true the rectangle selectors skip their input,
    /// so a Space+left-drag pans without also dragging a region's handle.
    /// </summary>
    public bool IsCameraPanning
    {
        get;
        set;
    }

    public bool ShowFullAlpha
    {
        get
        {
            return showFullAlpha;
        }
        set
        {
            showFullAlpha = value;

            if(mCurrentTextureSprite != null)
            {
                if (showFullAlpha)
                {
                    mCurrentTextureSprite.Texture = maxAlphaTexture;
                }
                else
                {
                    mCurrentTextureSprite.Texture = mCurrentTexture;
                }
            }
        }
    }

    #endregion

    #region Events

    public event EventHandler? StartRegionChanged;
    public event EventHandler? RegionChanged;
    public event EventHandler? EndRegionChanged;

    /// <summary>
    /// Raised on a double click over the canvas, as the canvas cursor reads it each frame
    /// (<see cref="InputLibrary.Cursor.PrimaryDoubleClick"/>).
    /// </summary>
    public event EventHandler? DoubleClick;

    /// <summary>
    /// Raised when the canvas cursor completes a primary click (a release that did not end a drag).
    /// </summary>
    public event EventHandler? Click;

    /// <summary>
    /// Raised when <see cref="DisplayScale"/> changes, such as when the window moves to a monitor
    /// with a different scale.
    /// </summary>
    public event Action? DisplayScaleChanged;

    /// <summary>
    /// Raised after a frame is drawn at a different size than the last one. The camera takes the
    /// canvas's size only when a frame draws, so anything derived from its visible area (the scroll
    /// bars, the camera clamp) is recomputed here rather than when the control resizes.
    /// </summary>
    public event Action? ViewSizeChanged;

    /// <summary>Raised when <see cref="CurrentTexture"/> is set to a different texture, or to or from null.</summary>
    public event Action? CurrentTextureChanged;
    #endregion

    #region Methods

    private readonly ICanvasHost _host;

    private int _drawnClientWidth;
    private int _drawnClientHeight;

    /// <summary>
    /// The host's OS display scale (1 at 100%), read every frame. The selectors size their strokes
    /// and handles by it.
    /// </summary>
    public float DisplayScale => _displayScale.DisplayScale;

    private readonly CanvasDisplayScale _displayScale = new CanvasDisplayScale();

    /// <summary>Creates the canvas over its host control and initializes rendering.</summary>
    public ImageRegionSelectionCore(ICanvasHost host)
    {
        _host = host;
        CustomInitialize();
    }

    public void CreateDefaultZoomLevels()
    {

    }

    [MemberNotNull(nameof(mTimeManager), nameof(mManagers), nameof(mInputHost), nameof(mCursor),
        nameof(mKeyboard), nameof(ZoomNumbers))]
    public void CustomInitialize()
    {
        {
            mTimeManager = new TimeManager();


            // Route the GPU device/content-service lookup through IRenderDeviceHost rather than
            // reading GraphicsDevice/Services directly off this control, so the initialization
            // sequence below only depends on the render-host contract, not on a concrete control type.
            IRenderDeviceHost renderHost = _host.RenderDeviceHost;

            mManagers = new SystemManagers();
            mManagers.Initialize(renderHost.GraphicsDevice);
            mManagers.Name = "Image Region Selection";
            // The default font is an embedded resource of XnaAndWinforms, so resolve that assembly
            // through one of its types.
            Assembly assembly = typeof(RenderTargetFrameLoop).Assembly;

            FilePath targetFntFileName = FileManager.UserApplicationDataForThisApplication + "Font18LiberationSans.fnt";
            FilePath targetPngFileName = FileManager.UserApplicationDataForThisApplication + "Font18LiberationSans_0.png";

            if(!targetFntFileName.Exists())
            {
                try
                {
                    FileManager.SaveEmbeddedResource(
                        assembly,
                        EmbeddedFontResourceName,
                        targetFntFileName.FullPath);
                }
                catch(System.IO.IOException)
                {
                    // could be busy with another instance of Gum writing to this
                }
            }

            if(!targetPngFileName.Exists())
            {
                try
                {
                    FileManager.SaveEmbeddedResource(
                        assembly,
                        EmbeddedFontPageResourceName,
                        targetPngFileName.FullPath);
                }
                catch (System.IO.IOException)
                {
                    // could be busy with another instance of Gum writing to this
                }
            }



            var contentLoader = new ContentLoader();
            contentLoader.SystemManagers = mManagers;

            LoaderManager.Self.ContentLoader = contentLoader;
            // Next to the executable: relative paths resolve against the loaded project's folder,
            // and the project loads before the canvases do.
            string invalidTextureFile = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Content", "InvalidTexture.png");
            LoaderManager.Self.Initialize(invalidTextureFile, targetFntFileName.FullPath, renderHost.Services, mManagers);

            CreateNewSelector();

            mInputHost = _host.InputHost;

            mCursor = new InputLibrary.Cursor();
            mCursor.Initialize(mInputHost, _displayScale);

            mKeyboard = new InputLibrary.Keyboard();
            mKeyboard.Initialize(mInputHost);

            var camera = mManagers.Renderer.Camera;
            camera.CameraCenterOnScreen = CameraCenterOnScreen.TopLeft;
            ZoomNumbers = new ZoomNumbers();
        }
    }

    private RectangleSelector CreateNewSelector()
    {
        var newSelector = new RectangleSelector(mManagers, _displayScale);
        newSelector.AddToManagers(mManagers);
        newSelector.Visible = false;
        newSelector.StartRegionChanged += HandleStartRegionChanged;
        newSelector.RegionChanged += new EventHandler(RegionChangedInternal);
        newSelector.EndRegionChanged += EndRegionChangedInternal;
        newSelector.SnappingGridSize = snappingGridSize;
        newSelector.RoundToUnitCoordinates = mRoundRectangleSelectorToUnit;
        newSelector.CanChangeX = canChangeX;
        newSelector.CanChangeY = canChangeY;
        newSelector.CanChangeWidth = canChangeWidth;
        newSelector.CanChangeHeight = canChangeHeight;

        mRectangleSelectors.Add(newSelector);

        return newSelector;
    }

    /// <summary>
    /// Keeps the camera within half a screen of the texture's edges. The display controller calls
    /// this after every camera move so a pan can't scroll the texture out of view.
    /// </summary>
    public void ClampCameraToTexture()
    {
        var cameraWidth = this.Camera.ClientWidth / this.Camera.Zoom;
        var cameraHeight = this.Camera.ClientHeight / this.Camera.Zoom;

        this.Camera.X = Math.Max(Camera.X, -cameraWidth / 2.0f);
        this.Camera.Y = Math.Max(Camera.Y, -cameraHeight / 2.0f);

        if(CurrentTexture != null)
        {
            this.Camera.X = Math.Min(Camera.X, CurrentTexture.Width + -cameraWidth / 2f);
            this.Camera.Y = Math.Min(Camera.Y, CurrentTexture.Height + -cameraHeight / 2f);
        }
    }

    private void HandleStartRegionChanged(object? sender, EventArgs e)
    {
        StartRegionChanged?.Invoke(this, EventArgs.Empty);
    }

    void RegionChangedInternal(object? sender, EventArgs e)
    {
        RegionChanged?.Invoke(this, EventArgs.Empty);
    }

    void EndRegionChangedInternal(object? sender, EventArgs e)
    {
        EndRegionChanged?.Invoke(this, EventArgs.Empty);
    }

    void PerformActivity()
    {
        UpdateDisplayScale();

        mTimeManager.Activity();

        mInputHost.HandlePointerSamples(HandlePointerSample);
    }

    /// <summary>
    /// Handles the presses and releases that wait for the next frame now. Called before the camera
    /// moves or zooms, and before <see cref="IsCameraPanning"/> changes.
    /// </summary>
    public void HandleWaitingPointerSamples() => mInputHost.HandleWaitingPointerSamples();

    // Runs once per frame, and once more for each press and release made since the last one.
    private void HandlePointerSample()
    {
        mCursor.Activity(mTimeManager.CurrentTime);
        mKeyboard.Activity();

        if (!IsCameraPanning)
        {
            // A selector's region events reach the display controller, which can add or remove
            // selectors (a refresh after the edit), so this walks a copy.
            foreach (var item in mRectangleSelectors.ToArray())
            {
                item.Activity(mCursor, mKeyboard, mInputHost);
            }

            // The canvas cursor's double click, like the editor canvas's: a release that ended a
            // drag is not a click (#5286).
            if (mCursor.PrimaryClick && !mCursor.HasDraggedSincePrimaryPush)
            {
                Click?.Invoke(this, EventArgs.Empty);
            }

            if (mCursor.PrimaryDoubleClick)
            {
                DoubleClick?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // Read every frame so the overlay follows the window to a monitor with a different scale.
    private void UpdateDisplayScale()
    {
        float hostScale = (float)_host.DisplayScale;
        if (hostScale == DisplayScale)
        {
            return;
        }

        _displayScale.DisplayScale = hostScale;
        foreach (var selector in mRectangleSelectors)
        {
            selector.RefreshDisplayScale();
        }
        DisplayScaleChanged?.Invoke();
    }

    /// <summary>
    /// True while <see cref="Draw"/> paints the texture, which the texture-coordinate plugin draws
    /// over an opaque background; otherwise the frame is left transparent.
    /// </summary>
    // Plugins should be removing textures if they are null, but a texture may become null and a plugin
    // may not react in time. Therefore we draw only if the texture is not disposed.
    public bool DrawsOpaqueFrames => CurrentTexture is { IsDisposed: false };

    /// <summary>The host calls this with the render target bound and cleared.</summary>
    public void Draw()
    {
        this.PerformActivity();

        if (DrawsOpaqueFrames)
        {
            mManagers.Renderer.Draw(mManagers);

            if (Camera.ClientWidth != _drawnClientWidth || Camera.ClientHeight != _drawnClientHeight)
            {
                _drawnClientWidth = Camera.ClientWidth;
                _drawnClientHeight = Camera.ClientHeight;
                ViewSizeChanged?.Invoke();
            }
        }
    }

    /// <summary>
    /// Steps to the next zoom level in <paramref name="zoomDirection"/>, keeping the world point at
    /// the center of the view fixed. Does nothing at the end of the level list.
    /// </summary>
    public void HandleZoom(ZoomDirection zoomDirection)
    {
        var availableZoomLevels = mAvailableZoomLevels;
        if (availableZoomLevels == null)
        {
            return;
        }

        float oldZoom = ZoomValue / 100.0f;
        int index = ZoomIndex;

        float centerWorldX = Camera.X + Camera.ClientWidth / (2 * Camera.Zoom);
        float centerWorldY = Camera.Y + Camera.ClientHeight / (2 * Camera.Zoom);

        bool didZoom = false;
        if (zoomDirection == ZoomDirection.ZoomIn && index > 0)
        {
            ZoomValue = availableZoomLevels[index - 1];
            didZoom = true;
        }
        else if (zoomDirection == ZoomDirection.ZoomOut && index != -1 && index < availableZoomLevels.Count - 1)
        {
            ZoomValue = availableZoomLevels[index + 1];
            didZoom = true;
        }

        if (didZoom)
        {
            float differenceX = Camera.X - centerWorldX;
            float differenceY = Camera.Y - centerWorldY;

            Camera.X = centerWorldX + differenceX * oldZoom / Camera.Zoom;
            Camera.Y = centerWorldY + differenceY * oldZoom / Camera.Zoom;
        }
    }

    public void BringSpriteInView()
    {
        if (mCurrentTexture != null && mCurrentTextureSprite != null)
        {

            bool isAbove = mCurrentTextureSprite.Y + mCurrentTexture.Height < Camera.AbsoluteTop;
            bool isBelow = mCurrentTextureSprite.Y > Camera.AbsoluteBottom;

            bool isLeft = mCurrentTextureSprite.X + mCurrentTexture.Width < Camera.AbsoluteLeft;
            bool isRight = mCurrentTextureSprite.X> Camera.AbsoluteRight;

            // If it's both above and below, that means the user has zoomed in a lot so that the Sprite is bigger than
            // the camera view.  
            // If it's neither, then the entire Sprite is in view.
            // If it's only one or the other, that means that part of the Sprite is hanging off the edge, and we can adjust.
            bool adjustY = (isAbove || isBelow) && !(isAbove && isBelow);
            bool adjustX = (isLeft || isRight) && !(isLeft && isRight);

            if (adjustY)
            {
                bool isTallerThanCamera = mCurrentTexture.Height * Camera.Zoom > Camera.ClientHeight;

                if ((isTallerThanCamera && isAbove) || (!isTallerThanCamera && isBelow))
                {
                    // Move Camera so Sprite is on bottom
                    Camera.Y = mCurrentTextureSprite.Y + mCurrentTexture.Height / Camera.Zoom;
                }
                else
                {
                    // Move Camera so Sprite is on top
                    Camera.Y = mCurrentTextureSprite.Y / Camera.Zoom;
                }
            }

            if (adjustX)
            {
                bool isWiderThanCamera = mCurrentTexture.Width * Camera.Zoom > Camera.ClientWidth;

                if ((isWiderThanCamera && isLeft) || (!isWiderThanCamera && isRight))
                {
                    Camera.X = mCurrentTextureSprite.X + mCurrentTexture.Width / Camera.Zoom;
                }
                else
                {
                    Camera.X = mCurrentTextureSprite.X / Camera.Zoom;
                }
            }
        }
    }

    #endregion

}
