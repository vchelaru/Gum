using RenderingLibrary;
using RenderingLibrary.Graphics;
using Gum.GueDeriving;
using SkiaSharp;
using Svg.Skia;
using System;
using System.Collections.ObjectModel;
using BlendState = Gum.BlendState;
using Vector2 = System.Numerics.Vector2;
using Matrix = System.Numerics.Matrix4x4;
using System.Drawing;

namespace SkiaGum;

public class VectorSprite : IRenderableIpso, IVisible, IAspectRatio, ITextureCoordinate, ICloneable
{
    /// <summary>
    /// Creates a copy for <see cref="Gum.Wireframe.GraphicalUiElement.Clone"/> with its own
    /// children collection and no parent.
    /// </summary>
    public object Clone()
    {
        VectorSprite clone = (VectorSprite)MemberwiseClone();
        clone.mChildren = new();
        clone.mParent = null;
        // The clone builds its own, so a color change on one never disposes the other's paint.
        clone._tintPaint = null;
        return clone;
    }

    // The multiply paint for a non-white Color, rebuilt only when Color changes so an unchanged
    // tinted sprite draws without allocating.
    private SKPaint? _tintPaint;
    private SKColor _tintPaintColor;

    private SKPaint GetTintPaint()
    {
        if (_tintPaint == null || _tintPaintColor != Color)
        {
            _tintPaint?.ColorFilter?.Dispose();
            _tintPaint?.Dispose();

            float redRatio = Color.Red / 255.0f;
            float greenRatio = Color.Green / 255.0f;
            float blueRatio = Color.Blue / 255.0f;
            _tintPaint = new SKPaint
            {
                Color = Color,
                ColorFilter = SKColorFilter.CreateColorMatrix(new float[]
                {
                    redRatio, 0,          0,         0, 0,
                    0,        greenRatio, 0,         0, 0,
                    0,        0,          blueRatio, 0, 0,
                    0,        0,          0,         1, 0
                })
            };
            _tintPaintColor = Color;
        }

        return _tintPaint;
    }

    #region Fields/Properties

    public SKColor Color
    {
        get; set;
    } = SKColors.White;

    Vector2 Position;
    IRenderableIpso? mParent;

    public bool IsRenderTarget => false;

    public SKSvg? Texture
    {
        get; set;
    }

    public IRenderableIpso? Parent
    {
        get { return mParent; }
        set
        {
            if (mParent != value)
            {
                if (mParent != null)
                {
                    mParent.Children.Remove(this);
                }
                mParent = value;
                if (mParent != null)
                {
                    mParent.Children.Add(this);
                }
            }
        }
    }

    public object? Tag { get; set; }


    ObservableCollectionNoReset<IRenderableIpso> mChildren;
    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren; }
    }

    bool ITextureCoordinate.Wrap
    {
        get => false;
        set { } // not used currently
    }

    Rectangle? ITextureCoordinate.SourceRectangle
    {
        get => null;
        set { } // not used currently
    }

    public float? TextureWidth => Texture?.Picture?.CullRect.Width;
    public float? TextureHeight => Texture?.Picture?.CullRect.Height;

    public float X
    {
        get { return Position.X; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            Position.X = value;
        }
    }

    public float Y
    {
        get { return Position.Y; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            Position.Y = value;
        }
    }

    public float Z
    {
        get;
        set;
    }
    float _widthValue;
    public float Width
    {
        get { return _widthValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            _widthValue = value;
        }
    }

    float _heightValue;
    public float Height
    {
        get { return _heightValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            _heightValue = value;
        }
    }
    public string? Name
    {
        get;
        set;
    }
    float _rotationValue;
    public float Rotation
    {
        get { return _rotationValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Rotation");
            _rotationValue = value;
        }
    }

    public bool Wrap => false;

    public int Alpha
    {
        get => Color.Alpha;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, this.Color.Blue, (byte)value);
        }
    }

    public int Blue
    {
        get => Color.Blue;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, (byte)value, this.Color.Alpha);
        }
    }

    public int Green
    {
        get => Color.Green;
        set
        {
            this.Color = new SKColor(this.Color.Red, (byte)value, this.Color.Blue, this.Color.Alpha);
        }
    }

    public int Red
    {
        get => Color.Red;
        set
        {
            this.Color = new SKColor((byte)value, this.Color.Green, this.Color.Blue, this.Color.Alpha);
        }
    }

    public ColorOperation ColorOperation { get; set; } = ColorOperation.Modulate;

    public bool FlipHorizontal
    {
        get;
        set;
    }

    public bool FlipVertical
    {
        get;
        set;
    }

    public float AspectRatio
    {
        get
        {
            if (Texture?.Picture != null)
            {
                return Texture.Picture.CullRect.Width / (float)Texture.Picture.CullRect.Height;
            }
            else
            {
                return 1;
            }
        }
    }


    #endregion

    public VectorSprite()
    {
        Width = 32;
        Height = 32;
        this.Visible = true;
        mChildren = new ();

    }

#if SKIA
    public void Render(ISystemManagers managers)
    {
        var canvas = ((SystemManagers)managers).Canvas;
        SKPicture? picture = Texture?.Picture;
        if (Visible && picture != null)
        {
            var textureBox = picture.CullRect;
            var textureWidth = textureBox.Width;
            var textureHeight = textureBox.Height;

            var scaleX = this.Width / textureWidth;
            var scaleY = this.Height / textureHeight;

            SKMatrix scaleMatrix = SKMatrix.CreateScale(scaleX, scaleY);
            // Gum uses counter clockwise rotation, Skia uses clockwise, so invert:
            SKMatrix rotationMatrix = SKMatrix.CreateRotationDegrees(-Rotation);
            SKMatrix translateMatrix = SKMatrix.CreateTranslation(this.GetAbsoluteX(), this.GetAbsoluteY());
            SKMatrix result = SKMatrix.CreateIdentity();

            SKMatrix.Concat(
                ref result, rotationMatrix, scaleMatrix);
            SKMatrix.Concat(
                ref result, translateMatrix, result);


            // This code can be used to draw an orange border around a SVG, for debugging purposes
            //var placeholder = new SKRect(this.GetAbsoluteX(), this.GetAbsoluteY(), 
            //    this.GetAbsoluteX() + textureBox.Width * scaleX,
            //    this.GetAbsoluteY() + textureBox.Height * scaleY);

            //canvas.DrawRect(placeholder, new SKPaint() { Color = SKColors.Orange });

            // April 21, 2023
            // SVGs like the google fit SVG do not render correctly. Not sure why...
            // going to put a clip:
            // July 7, 2023
            // If we clip, then rotation won't work. We'd have to do a rotated rectangle
            // I think the SVG rendering in April 21 was using the old SVG rendering (maybe?)
            // so going to check if rotation is not 0
            var shouldClip = Rotation == 0;
            if (shouldClip)
            {
                canvas.Save();
                var clipRect = new SKRect(this.GetAbsoluteX(), this.GetAbsoluteY(),
                    this.GetAbsoluteX() + textureBox.Width * scaleX,
                    this.GetAbsoluteY() + textureBox.Height * scaleY);
                canvas.ClipRect(clipRect);

            }
            SvgRecorder? svg = ((SystemManagers)managers).SvgRecorderFor(canvas);
            if (svg != null)
            {
                // The SVG canvas drops a picture drawn with a paint, which needs a layer.
                svg.BeginGroup(new SvgTint(ColorOperation.Modulate, Color), Color.Alpha, isAdditive: false);
                canvas.DrawPicture(picture, in result);
                svg.EndGroup();
            }
            else
            {
                // Currently this supports "multiply". Other color operations could be supported...
                if (Color.Red != 255 || Color.Green != 255 || Color.Blue != 255 || Color.Alpha != 255)
                {
                    canvas.DrawPicture(picture, in result, GetTintPaint());
                }
                else
                {
                    canvas.DrawPicture(picture, in result);
                }
            }
            ((SystemManagers)managers).RenderStatisticsIfInitialized?.RecordDrawCall();
            if (shouldClip)
            {
                canvas.Restore();
            }
        }
    }
#else
    public void Render(SpriteRenderer spriteRenderer, SystemManagers managers)
    {

    }
#endif
    public BlendState BlendState => BlendState.AlphaBlend; 

    public bool ClipsChildren { get; set; }

    public void PreRender() { }

    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent) => mParent = parent;

    public void StartBatch(ISystemManagers systemManagers)
    {
    }

    public void EndBatch(ISystemManagers systemManagers)
    {
    }

    #region IVisible Implementation

    /// <inheritdoc/>
    public bool Visible
    {
        get;
        set;
    }

    /// <inheritdoc/>
    public bool AbsoluteVisible => ((IVisible)this).GetAbsoluteVisible();
    /// <inheritdoc/>
    IVisible? IVisible.Parent => ((IRenderableIpso)this).Parent as IVisible;

    public string BatchKey => string.Empty;
    public object? BatchSortKey => null;


    #endregion
}
