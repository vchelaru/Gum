﻿using System;
using System.Drawing;

namespace Gum
{
    public enum BlendFunction
    {
        Add,
        Subtract,
        ReverseSubtract,
        Min,
        Max
    }

    public enum Blend
    {
        One,
        Zero,
        SourceColor,
        InverseSourceColor,
        SourceAlpha,
        InverseSourceAlpha,
        DestinationColor,
        InverseDestinationColor,
        DestinationAlpha,
        InverseDestinationAlpha,
        BlendFactor,
        InverseBlendFactor,
        SourceAlphaSaturation
    }

    [Flags]
    public enum ColorWriteChannels
    {
        None = 0,
        Red = 1,
        Green = 2,
        Blue = 4,
        Alpha = 8,
        All = 0xF
    }

    public class BlendState
    {
        string? Name;

        // these are not used. They originally existed
        // because MonoGame had them, so maybe we'll need
        // them later?
        //private Color _blendFactor;
        //private int _multiSampleMask;
        //private bool _independentBlendEnable;

        public BlendFunction AlphaBlendFunction { get; set; }

        public Blend AlphaDestinationBlend { get; set; }

        public Blend AlphaSourceBlend { get; set; }

        public BlendFunction ColorBlendFunction { get; set; }

        public Blend ColorDestinationBlend { get; set; }

        public Blend ColorSourceBlend { get; set; }

        public ColorWriteChannels ColorWriteChannels { get; set; }

        public ColorWriteChannels ColorWriteChannels1 { get; set; }

        public ColorWriteChannels ColorWriteChannels2 { get; set; }

        public ColorWriteChannels ColorWriteChannels3 { get; set; }

        public Color BlendFactor { get; set; }

        // All samples, XNA's default. FNA passes this to the graphics API, where 0 draws nothing on D3D11.
        public int MultiSampleMask { get; set; } = -1;

        public bool IndependentBlendEnable { get; set; }

        //
        // Summary:
        //     A built-in state object with settings for opaque blend that is overwriting the
        //     source with the destination data.
        public static readonly BlendState Opaque;
        //
        // Summary:
        //     A built-in state object with settings for alpha blend that is blending the source
        //     and destination data using alpha.
        public static readonly BlendState AlphaBlend;
        //
        // Summary:
        //     A built-in state object with settings for additive blend that is adding the destination
        //     data to the source data without using alpha.
        public static readonly BlendState Additive;
        //
        // Summary:
        //     A built-in state object with settings for blending with non-premultipled alpha
        //     that is blending source and destination data by using alpha while assuming the
        //     color data contains no alpha information.
        public static readonly BlendState NonPremultiplied;

        public static readonly BlendState NonPremultipliedAddAlpha;

        // Additive for a premultiplied pipeline (FRB). Additive above is SourceAlpha, One, which scales
        // the source by its alpha; a premultiplied source already has alpha folded into its color, so
        // that applies alpha twice and under-brightens translucent sources (a 50% source adds 25%).
        public static readonly BlendState AdditivePremultiplied;

        public static readonly BlendState SubtractAlpha;
        public static readonly BlendState SubtractAlphaPremultiplied;
        public static readonly BlendState ReplaceAlpha;
        public static readonly BlendState ReplaceAlphaPremultiplied;
        public static readonly BlendState MinAlpha;
        public static readonly BlendState MinAlphaPremultiplied;

        // #8263: rgb = dest - src * srcAlpha, clamped at 0 by the blend unit; alpha keeps dest. The
        // premultiplied variant subtracts the source color as-is, since it already carries its alpha.
        // Both leave a premultiplied destination premultiplied (color only shrinks), so a render-target
        // bake needs no swap.
        public static readonly BlendState Subtract;
        public static readonly BlendState SubtractPremultiplied;

        // #4792 Gap 2: the second pass of the Add color-operation blend trick (see
        // RenderingLibrary.Graphics.Renderer.DrawAdditiveColorOverlay). Color adds onto the
        // destination (ColorSourceBlend=One, ColorDestinationBlend=One) so the pass brightens
        // rather than replaces; alpha is left as whatever the first (normal) pass already wrote
        // (AlphaSourceBlend=Zero, AlphaDestinationBlend=One) so the sprite's silhouette shape isn't
        // widened or punched by the overlay's own alpha.
        public static readonly BlendState AddColorPreserveDestinationAlpha;

        // #5671: SubtractAlpha as applied while baking a render target. SubtractAlpha lowers only
        // the destination alpha and leaves its color, which violates the premultiplied invariant
        // of the baked texture (the composite-back blit then adds the leftover color back as a
        // brightening instead of a hole). This is a destination-out: both color and alpha become
        // dest * (1 - srcAlpha), so a premultiplied destination stays premultiplied. The source's
        // own color never contributes.
        public static readonly BlendState SubtractAlphaFromPremultipliedTarget;

        // #5673 / #5682: ReplaceAlpha and MinAlpha as applied while baking a render target. Both keep
        // the destination color and rewrite only alpha, which leaves the baked texture's
        // premultiplied color inconsistent with its new alpha (same fault as #5671). These scale the
        // destination color by the source alpha, so color shrinks in lockstep with the alpha that
        // is written (ReplaceAlpha: alpha = srcAlpha; MinAlpha: alpha = min(srcAlpha, dstAlpha)).
        // Exact over an opaque destination, which is the documented masking use; fixed-function
        // blending cannot divide by a translucent destination's own alpha. Same factors RaylibGum uses.
        public static readonly BlendState ReplaceAlphaOnPremultipliedTarget;
        public static readonly BlendState MinAlphaOnPremultipliedTarget;

        static BlendState()
        {
            Additive = new BlendState("BlendState.Additive", Blend.SourceAlpha, Blend.One);
            AdditivePremultiplied = new BlendState("BlendState.AdditivePremultiplied", Blend.One, Blend.One);
            AlphaBlend = new BlendState("BlendState.AlphaBlend", Blend.One, Blend.InverseSourceAlpha);
            NonPremultiplied = new BlendState("BlendState.NonPremultiplied", Blend.SourceAlpha, Blend.InverseSourceAlpha);
            Opaque = new BlendState("BlendState.Opaque", Blend.One, Blend.Zero);

            {

                // Vic 2/6/2025, pulled from 12/19/2020
                // This took me a while to figure out, so I'll document what I learned.
                // For alpha, the operation is:
                // ResultAlpha = (SourceAlpha * Blend.AlphaSourceBlend) {BlendFunc} (DestinationAlpha * Blend.AlphaDestblend)
                // where:
                // ResultAlpha is the resulting pixel alpha after the operation occurs
                // SourceAlpha is the alpha of the pixel on the sprite (or current item) that is being drawn
                // DestinationAlpha is the alpha of the pixel on the surface before the pixel is drawn, which is the result alpha from a previous operation
                // In this case we want to subtract the sprite being drawn.
                // To subtract the sprite that is being drawn, which is the SourceSprite, we need to do a ReverseSubtract
                // so that the Source is being subtracted.
                // We want to use Blend.One on both so that the values being used are the pixel values on source and dest.
                // Keep in mind that since we're making a texture, we need this texture to be premultiplied, so we
                // need to multiply the destination color by the inverse source alpha, so that if alpha is 0, we preserve the color, otherwise we
                // darken it to premult
                SubtractAlpha = new BlendState();
                // ResultColor = (SourceColor * Blend.ColorSourceBlend) {ColorBlendFunction} (DestinationColor * Blend.ColorDestBlend)
                // which is...
                // ResultColor = (SourceColor * 0) + (DestinationColor * 1)
                SubtractAlpha.ColorSourceBlend = Blend.Zero;
                SubtractAlpha.ColorBlendFunction = BlendFunction.Add;
                SubtractAlpha.ColorDestinationBlend = Blend.One;



                SubtractAlpha.AlphaSourceBlend = Blend.One;
                SubtractAlpha.AlphaBlendFunction = BlendFunction.ReverseSubtract;
                SubtractAlpha.AlphaDestinationBlend = Blend.One;

                // 2/6/2025
                // I don't yet
                // understand why
                // these properties
                // are needed, but if
                // I don't assign them,
                // the blend doesn't work
                // correctly.
                SubtractAlpha.BlendFactor = Color.White;
                SubtractAlpha.ColorWriteChannels = ColorWriteChannels.All;
                SubtractAlpha.ColorWriteChannels1 = ColorWriteChannels.All;
                SubtractAlpha.ColorWriteChannels2 = ColorWriteChannels.All;
                SubtractAlpha.ColorWriteChannels3 = ColorWriteChannels.All;
            }
            {
                // #5678: destination-out. Both color and alpha become dest * (1 - srcAlpha), keeping a
                // premultiplied destination premultiplied. The mask's own color never contributes. The
                // old One + ReverseSubtract subtracted the mask color from the destination color, which
                // only matched the lowered alpha when the mask color happened to equal the destination.
                SubtractAlphaPremultiplied = new BlendState();
                SubtractAlphaPremultiplied.ColorSourceBlend = Blend.Zero;
                SubtractAlphaPremultiplied.ColorBlendFunction = BlendFunction.Add;
                SubtractAlphaPremultiplied.ColorDestinationBlend = Blend.InverseSourceAlpha;

                SubtractAlphaPremultiplied.AlphaSourceBlend = Blend.Zero;
                SubtractAlphaPremultiplied.AlphaBlendFunction = BlendFunction.Add;
                SubtractAlphaPremultiplied.AlphaDestinationBlend = Blend.InverseSourceAlpha;

                SubtractAlphaPremultiplied.BlendFactor = Color.White;
                SubtractAlphaPremultiplied.ColorWriteChannels = ColorWriteChannels.All;
                SubtractAlphaPremultiplied.ColorWriteChannels1 = ColorWriteChannels.All;
                SubtractAlphaPremultiplied.ColorWriteChannels2 = ColorWriteChannels.All;
                SubtractAlphaPremultiplied.ColorWriteChannels3 = ColorWriteChannels.All;

            }

            ReplaceAlpha = new BlendState();
            ReplaceAlpha.ColorSourceBlend = Blend.Zero;
            ReplaceAlpha.ColorBlendFunction = BlendFunction.Add;
            ReplaceAlpha.ColorDestinationBlend = Blend.One;

            ReplaceAlpha.AlphaSourceBlend = Blend.One;
            ReplaceAlpha.AlphaBlendFunction = BlendFunction.Add;
            ReplaceAlpha.AlphaDestinationBlend = Blend.Zero;

            ReplaceAlpha.BlendFactor = Color.White;
            ReplaceAlpha.ColorWriteChannels = ColorWriteChannels.All;
            ReplaceAlpha.ColorWriteChannels1 = ColorWriteChannels.All;
            ReplaceAlpha.ColorWriteChannels2 = ColorWriteChannels.All;
            ReplaceAlpha.ColorWriteChannels3 = ColorWriteChannels.All;

            ReplaceAlphaPremultiplied = new BlendState();
            ReplaceAlphaPremultiplied.ColorSourceBlend = Blend.One;
            ReplaceAlphaPremultiplied.ColorBlendFunction = BlendFunction.Add;
            ReplaceAlphaPremultiplied.ColorDestinationBlend = Blend.Zero;

            ReplaceAlphaPremultiplied.AlphaSourceBlend = Blend.One;
            ReplaceAlphaPremultiplied.AlphaBlendFunction = BlendFunction.Add;
            ReplaceAlphaPremultiplied.AlphaDestinationBlend = Blend.Zero;

            ReplaceAlphaPremultiplied.BlendFactor = Color.White;
            ReplaceAlphaPremultiplied.ColorWriteChannels = ColorWriteChannels.All;
            ReplaceAlphaPremultiplied.ColorWriteChannels1 = ColorWriteChannels.All;
            ReplaceAlphaPremultiplied.ColorWriteChannels2 = ColorWriteChannels.All;
            ReplaceAlphaPremultiplied.ColorWriteChannels3 = ColorWriteChannels.All;

            MinAlpha = new BlendState();
            MinAlpha.ColorSourceBlend = Blend.Zero;
            MinAlpha.ColorBlendFunction = BlendFunction.Add;
            MinAlpha.ColorDestinationBlend = Blend.One;

            MinAlpha.AlphaSourceBlend = Blend.One;
            MinAlpha.AlphaBlendFunction = BlendFunction.Min;
            MinAlpha.AlphaDestinationBlend = Blend.One;

            MinAlpha.BlendFactor = Color.White;
            MinAlpha.ColorWriteChannels = ColorWriteChannels.All;
            MinAlpha.ColorWriteChannels1 = ColorWriteChannels.All;
            MinAlpha.ColorWriteChannels2 = ColorWriteChannels.All;
            MinAlpha.ColorWriteChannels3 = ColorWriteChannels.All;


            MinAlphaPremultiplied = new BlendState();
            // For premultiplied alpha, use Min function for both color and alpha
            MinAlphaPremultiplied.ColorSourceBlend = Blend.One;
            MinAlphaPremultiplied.ColorBlendFunction = BlendFunction.Min;
            MinAlphaPremultiplied.ColorDestinationBlend = Blend.One;

            // Use Min function for alpha as well
            MinAlphaPremultiplied.AlphaSourceBlend = Blend.One;
            MinAlphaPremultiplied.AlphaBlendFunction = BlendFunction.Min;
            MinAlphaPremultiplied.AlphaDestinationBlend = Blend.One;

            MinAlphaPremultiplied.BlendFactor = Color.White;
            MinAlphaPremultiplied.ColorWriteChannels = ColorWriteChannels.All;
            MinAlphaPremultiplied.ColorWriteChannels1 = ColorWriteChannels.All;
            MinAlphaPremultiplied.ColorWriteChannels2 = ColorWriteChannels.All;
            MinAlphaPremultiplied.ColorWriteChannels3 = ColorWriteChannels.All;




            NonPremultipliedAddAlpha = new BlendState();

            NonPremultipliedAddAlpha.ColorSourceBlend = BlendState.NonPremultiplied.ColorSourceBlend;
            NonPremultipliedAddAlpha.ColorDestinationBlend = BlendState.NonPremultiplied.ColorDestinationBlend;
            NonPremultipliedAddAlpha.ColorBlendFunction = BlendState.NonPremultiplied.ColorBlendFunction;

            NonPremultipliedAddAlpha.AlphaSourceBlend = Blend.SourceAlpha;
            NonPremultipliedAddAlpha.AlphaDestinationBlend = Blend.DestinationAlpha;
            NonPremultipliedAddAlpha.AlphaBlendFunction = BlendFunction.Add;

            SubtractAlphaFromPremultipliedTarget = new BlendState();
            SubtractAlphaFromPremultipliedTarget.ColorSourceBlend = Blend.Zero;
            SubtractAlphaFromPremultipliedTarget.ColorBlendFunction = BlendFunction.Add;
            SubtractAlphaFromPremultipliedTarget.ColorDestinationBlend = Blend.InverseSourceAlpha;

            SubtractAlphaFromPremultipliedTarget.AlphaSourceBlend = Blend.Zero;
            SubtractAlphaFromPremultipliedTarget.AlphaBlendFunction = BlendFunction.Add;
            SubtractAlphaFromPremultipliedTarget.AlphaDestinationBlend = Blend.InverseSourceAlpha;

            SubtractAlphaFromPremultipliedTarget.BlendFactor = Color.White;
            SubtractAlphaFromPremultipliedTarget.ColorWriteChannels = ColorWriteChannels.All;
            SubtractAlphaFromPremultipliedTarget.ColorWriteChannels1 = ColorWriteChannels.All;
            SubtractAlphaFromPremultipliedTarget.ColorWriteChannels2 = ColorWriteChannels.All;
            SubtractAlphaFromPremultipliedTarget.ColorWriteChannels3 = ColorWriteChannels.All;

            Subtract = CreateSubtract(colorSource: Blend.SourceAlpha);
            SubtractPremultiplied = CreateSubtract(colorSource: Blend.One);

            ReplaceAlphaOnPremultipliedTarget = CreateScaleDestinationColorBySourceAlpha(
                alphaSource: Blend.One, alphaFunction: BlendFunction.Add, alphaDestination: Blend.Zero);
            MinAlphaOnPremultipliedTarget = CreateScaleDestinationColorBySourceAlpha(
                alphaSource: Blend.One, alphaFunction: BlendFunction.Min, alphaDestination: Blend.One);

            AddColorPreserveDestinationAlpha = new BlendState();
            AddColorPreserveDestinationAlpha.ColorSourceBlend = Blend.One;
            AddColorPreserveDestinationAlpha.ColorBlendFunction = BlendFunction.Add;
            AddColorPreserveDestinationAlpha.ColorDestinationBlend = Blend.One;

            AddColorPreserveDestinationAlpha.AlphaSourceBlend = Blend.Zero;
            AddColorPreserveDestinationAlpha.AlphaBlendFunction = BlendFunction.Add;
            AddColorPreserveDestinationAlpha.AlphaDestinationBlend = Blend.One;

            AddColorPreserveDestinationAlpha.BlendFactor = Color.White;
            AddColorPreserveDestinationAlpha.ColorWriteChannels = ColorWriteChannels.All;
            AddColorPreserveDestinationAlpha.ColorWriteChannels1 = ColorWriteChannels.All;
            AddColorPreserveDestinationAlpha.ColorWriteChannels2 = ColorWriteChannels.All;
            AddColorPreserveDestinationAlpha.ColorWriteChannels3 = ColorWriteChannels.All;
        }

        private static BlendState CreateSubtract(Blend colorSource)
        {
            BlendState blendState = new BlendState();
            blendState.ColorSourceBlend = colorSource;
            blendState.ColorBlendFunction = BlendFunction.ReverseSubtract;
            blendState.ColorDestinationBlend = Blend.One;

            blendState.AlphaSourceBlend = Blend.Zero;
            blendState.AlphaBlendFunction = BlendFunction.Add;
            blendState.AlphaDestinationBlend = Blend.One;
            return blendState;
        }

        private static BlendState CreateScaleDestinationColorBySourceAlpha(Blend alphaSource, BlendFunction alphaFunction, Blend alphaDestination)
        {
            BlendState blendState = new BlendState();
            blendState.ColorSourceBlend = Blend.Zero;
            blendState.ColorBlendFunction = BlendFunction.Add;
            blendState.ColorDestinationBlend = Blend.SourceAlpha;

            blendState.AlphaSourceBlend = alphaSource;
            blendState.AlphaBlendFunction = alphaFunction;
            blendState.AlphaDestinationBlend = alphaDestination;
            return blendState;
        }

        public BlendState()
        {
            // not sure what to do here...
            BlendFactor = Color.White;
            ColorWriteChannels = ColorWriteChannels.All;
            ColorWriteChannels1 = ColorWriteChannels.All;
            ColorWriteChannels2 = ColorWriteChannels.All;
            ColorWriteChannels3 = ColorWriteChannels.All;

        }



        public BlendState(string name, Blend sourceBlend, Blend destinationBlend)
        {
            BlendFactor = Color.White;
            ColorWriteChannels = ColorWriteChannels.All;
            ColorWriteChannels1 = ColorWriteChannels.All;
            ColorWriteChannels2 = ColorWriteChannels.All;
            ColorWriteChannels3 = ColorWriteChannels.All;

            Name = name;
            ColorSourceBlend = sourceBlend;
            AlphaSourceBlend = sourceBlend;
            ColorDestinationBlend = destinationBlend;
            AlphaDestinationBlend = destinationBlend;
            //_defaultStateObject = true;
        }
        public void SomeFunction() { }

        public BlendState Clone() =>
            (BlendState)this.MemberwiseClone();

        public override string? ToString() => Name;
    }
}
