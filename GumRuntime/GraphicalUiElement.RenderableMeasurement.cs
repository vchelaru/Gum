using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.RenderingLibrary;
using GumDataTypes.Variables;

using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;


using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.ComponentModel;
using ToolsUtilitiesStandard.Helpers;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;
using GumRuntime;
using Gum.Collections;

#if FRB

using InteractiveGue = Gum.Wireframe.GraphicalUiElement;
#endif


#if !FRB
using Gum.StateAnimation.Runtime;
#endif

namespace Gum.Wireframe;

public partial class GraphicalUiElement
{

    #region Renderable Measurement

    // The values the layout engine reads from the contained renderable.
    struct RenderableMeasurement
    {
        public float TextWidth;
        public float TextHeight;
        public float Descender;
        public float? TextureWidth;
        public float? TextureHeight;
        public float AspectRatio;
    }

    /// <summary>
    /// The distance from the last line's baseline to the bottom of the text, at the scale
    /// <see cref="IText.WrappedTextHeight"/> is in. <see cref="IText.FontScale"/> also holds the display-only
    /// compensation of an oversampled font, which the measured height does not.
    /// </summary>
    static float GetScaledDescender(IText text) =>
        text.DescenderHeight * (text is IWrappedText wrappedText ? wrappedText.WordWrapFontScale : text.FontScale);

    RenderableMeasurement MeasureRenderable()
    {
        RenderableMeasurement measurement = default;
        if (mContainedObjectAsIpso is IText text)
        {
            measurement.TextWidth = text.WrappedTextWidth;
            measurement.TextHeight = text.WrappedTextHeight;
            measurement.Descender = text.DescenderHeight;
        }
        if (mContainedObjectAsIpso is ITextureCoordinate textureCoordinate)
        {
            measurement.TextureWidth = textureCoordinate.TextureWidth;
            measurement.TextureHeight = textureCoordinate.TextureHeight;
        }
        if (mContainedObjectAsIpso is IAspectRatio aspectRatio)
        {
            measurement.AspectRatio = aspectRatio.AspectRatio;
        }
        return measurement;
    }

    /// <summary>
    /// Runs <paramref name="change"/>, which changes what the contained renderable reports as its
    /// size (its texture, source file or font), then calls <see cref="UpdateLayout()"/> if this
    /// element's units read a value that changed. Runtimes call this from such setters; it respects
    /// layout suspension like any other layout call.
    /// </summary>
    /// <param name="state">Passed to <paramref name="change"/>, so a static lambda can be used.</param>
    /// <param name="change">Applies the change to the renderable.</param>
    protected internal void ChangeRenderableAndUpdateLayout<TState>(TState state, Action<TState> change)
    {
        RenderableMeasurement before = MeasureRenderable();
        change(state);
        UpdateLayoutIfRenderableMeasurementChanged(before);
    }

    /// <summary>
    /// Runs <paramref name="assign"/>, which changes this text's string, with the contained text measuring
    /// unwrapped (or at <see cref="EffectiveMaxWidth"/>) when this is RelativeToChildren wide. Calls
    /// <see cref="UpdateLayout()"/> only if the measured size changed, which also sets the renderable's
    /// width. When it did not change, the renderable's previous width is put back, so a same-size text
    /// keeps the width its last layout gave it.
    /// </summary>
    /// <param name="text">The contained text.</param>
    /// <param name="state">Passed to <paramref name="assign"/>, so a static method can be used.</param>
    /// <param name="assign">Assigns the string to the renderable.</param>
    protected internal void AssignTextAndUpdateLayout<TState>(IText text, TState state, Action<TState> assign)
    {
        float widthBefore = text.WrappedTextWidth;
        float heightBefore = text.WrappedTextHeight;
        float? renderableWidthBefore = text.Width;
        bool measuresUnwrapped = WidthUnits == DimensionUnitType.RelativeToChildren;

        if (measuresUnwrapped)
        {
            // A null width measures the text with no line wrap, which is what this element sizes to.
            text.Width = EffectiveMaxWidth;
        }

        try
        {
            assign(state);
        }
        finally
        {
            // Also when it throws: a tag whose font cannot be read leaves the new letters showing.
            UpdateLayoutIfTextSizeChanged(text, widthBefore, heightBefore, renderableWidthBefore, measuresUnwrapped);
        }
    }

    private void UpdateLayoutIfTextSizeChanged(IText text, float widthBefore, float heightBefore,
        float? renderableWidthBefore, bool measuresUnwrapped)
    {
        // we want to update if the text's size actually changed (the letters it contains)
        if (widthBefore != text.WrappedTextWidth || heightBefore != text.WrappedTextHeight)
        {
            UpdateLayout(ParentUpdateType.IfParentWidthHeightDependOnChildren | ParentUpdateType.IfParentStacks,
                int.MaxValue / 2);
        }
        else if (measuresUnwrapped)
        {
            // No layout follows, and nothing else puts the renderable's laid-out width back.
            text.Width = renderableWidthBefore;
        }
        else
        {
            // The same wrapped size at this width can be another size at another one.
            NotifyContentWatches();
        }
    }

    void UpdateLayoutIfRenderableMeasurementChanged(in RenderableMeasurement before)
    {
        if (DoesLayoutReadChangedMeasurement(before))
        {
            UpdateLayout();
        }
        else
        {
            // Layout reads more of the renderable than its size, such as texture coordinates from the texture.
            MarkLayoutInputChanged();
        }
    }

    bool DoesLayoutReadChangedMeasurement(in RenderableMeasurement before)
    {
        if (mContainedObjectAsIpso is IText text)
        {
            bool isSizedFromText = mWidthUnit == DimensionUnitType.RelativeToChildren ||
                mHeightUnit == DimensionUnitType.RelativeToChildren;
            if (isSizedFromText &&
                (text.WrappedTextWidth != before.TextWidth || text.WrappedTextHeight != before.TextHeight))
            {
                return true;
            }
            if (text.DescenderHeight != before.Descender && IsPlacedFromTextBaseline())
            {
                return true;
            }
        }

        if (mContainedObjectAsIpso is ITextureCoordinate textureCoordinate &&
            (textureCoordinate.TextureWidth != before.TextureWidth ||
             textureCoordinate.TextureHeight != before.TextureHeight) &&
            IsSizedOrPlacedFromTexture())
        {
            return true;
        }

        if (mContainedObjectAsIpso is IAspectRatio aspectRatio &&
            !aspectRatio.AspectRatio.Equals(before.AspectRatio) &&
            (mWidthUnit == DimensionUnitType.MaintainFileAspectRatio || mHeightUnit == DimensionUnitType.MaintainFileAspectRatio))
        {
            return true;
        }

        return false;
    }

    // This element's own baseline origin, or a child placed on its baseline, reads the descender.
    bool IsPlacedFromTextBaseline()
    {
        if (mYOrigin == VerticalAlignment.TextBaseline)
        {
            return true;
        }
        IList<GraphicalUiElement> children = Children ?? (IList<GraphicalUiElement>)mWhatThisContains;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].YUnits == GeneralUnitType.PixelsFromBaseline)
            {
                return true;
            }
        }
        return false;
    }

    bool IsSizedOrPlacedFromTexture() =>
        IsSizedFromTexture(mWidthUnit) || IsSizedFromTexture(mHeightUnit) ||
        mXUnits == GeneralUnitType.PercentageOfFile || mYUnits == GeneralUnitType.PercentageOfFile;

    static bool IsSizedFromTexture(DimensionUnitType units) =>
        units == DimensionUnitType.PercentageOfSourceFile || units == DimensionUnitType.MaintainFileAspectRatio;

    #endregion

    #region Cursor/Position Hit Testing

    protected virtual bool IsOutsideOfBoundsHitTestingEnabled => this.Tag is ScreenSave;

    public virtual bool IsPointInside(float x, float y) => ((IRenderableIpso)this).HasCursorOver(x, y);

    #endregion
}
