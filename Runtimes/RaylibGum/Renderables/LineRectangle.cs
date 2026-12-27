using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Gum.Renderables;


/// <summary>
/// Raylib rectangle renderable. Originally a 1 px stroke-only outline via four
/// <c>DrawLineEx</c> calls; extended in issue #2757 to also paint a filled rectangle, a
/// variable-width stroke (via <c>DrawRectangleLinesEx</c>), perimeter-walked dashed strokes,
/// linear + radial gradients (via an <c>rlgl</c> triangle mesh), and an approximated
/// dropshadow (concentric semi-transparent rectangles with raised-cosine alpha falloff). The
/// legacy <see cref="Color"/> / <see cref="Red"/> / <see cref="Green"/> / <see cref="Blue"/> /
/// <see cref="Alpha"/> surface is preserved so the shared <c>RectangleRuntime</c>'s raylib
/// branch keeps working unchanged — when <see cref="FillColor"/> and <see cref="StrokeColor"/>
/// are both <c>null</c> the render path collapses to the original behavior.
/// </summary>
public class LineRectangle : GradientShapeRenderable
{
    /// <summary>
    /// Legacy binary-dotted flag. When <c>true</c>, the stroke renders as <see cref="DashLength"/>-px
    /// dashes with equal-length gaps. Superseded by the <see cref="StrokeDashLength"/> /
    /// <see cref="StrokeGapLength"/> pair (#2757) which support independent dash/gap lengths;
    /// kept for back-compat with callers that only know about <c>IsDotted</c>.
    /// </summary>
    public bool IsDotted { get; set; }

    /// <summary>Length of each dash (and gap) in pixels when <see cref="IsDotted"/>.</summary>
    public float DashLength { get; set; } = 2f;

    /// <summary>
    /// Stroke width in world-space pixels. Drives <c>DrawRectangleLinesEx</c> when no fill is
    /// painted. Default 1.
    /// </summary>
    public float LinePixelWidth { get; set; } = 1f;

    /// <summary>
    /// Legacy single-color slot used as the stroke color when <see cref="StrokeColor"/> is
    /// <c>null</c>. Defaults to white so the pre-#2757 outline path renders the same as before.
    /// </summary>
    public Color Color { get; set; } = Color.White;

    /// <summary>
    /// When <c>true</c>, draws a filled rectangle using <see cref="Color"/> (or
    /// <see cref="FillColor"/> when set). Independent of the stroke pass — both fill and stroke
    /// may render in the same <see cref="Render"/> call.
    /// </summary>
    public bool IsFilled { get; set; }

    /// <summary>
    /// Uniform corner radius in world-space pixels — same unit as the rest of Gum (Skia's
    /// <c>RectangleRuntime.CornerRadius</c>, MG's Apos.Shapes <c>RoundedRectangle</c>). A
    /// value of 0 (the default) draws hard corners. The radius is the one of the rectangle's own
    /// edge, which is also the stroke's outer edge, and is limited to half the smaller side.
    /// </summary>
    public float CornerRadius { get; set; }

    /// <summary>
    /// Explicit fill-pass color. When set, the fill pass runs regardless of <see cref="IsFilled"/>
    /// — the raylib analog of Skia's two-slot composition (#2790). When <c>null</c> the fill
    /// pass only runs if <see cref="IsFilled"/> is <c>true</c>, in which case <see cref="Color"/>
    /// is used.
    /// </summary>
    public Color? FillColor { get; set; }

    /// <summary>
    /// Explicit stroke-pass color. When <c>null</c>, the stroke pass uses <see cref="Color"/>
    /// (legacy behavior) — but only if no fill is rendered. When non-<c>null</c>, the stroke
    /// always renders regardless of fill, enabling a filled rectangle with a contrasting outline.
    /// </summary>
    public Color? StrokeColor { get; set; }

    /// <summary>
    /// When <c>true</c>, the fill pass paints a gradient from <see cref="Color1"/> to
    /// <see cref="Color2"/> rather than a solid color. Both <see cref="GradientType.Linear"/>
    /// and <see cref="GradientType.Radial"/> are supported (#2757); rendering goes through
    /// <c>rlgl</c> immediate mode with per-vertex colors computed from
    /// <see cref="GradientX1"/>/<see cref="GradientY1"/>, <see cref="GradientX2"/>/<see cref="GradientY2"/>,
    /// and (for radial) <see cref="GradientInnerRadius"/>/<see cref="GradientOuterRadius"/>.
    /// </summary>
    public bool UseGradient { get; set; }

    /// <summary>
    /// Gradient mode. <see cref="GradientType.Linear"/> uses (X1,Y1)→(X2,Y2) as the gradient
    /// axis; <see cref="GradientType.Radial"/> uses (X1,Y1) as the center with InnerRadius/
    /// OuterRadius as the falloff band.
    /// </summary>
    public GradientType GradientType { get; set; }

    /// <summary>Start color (linear: at the axis start; radial: at the inner radius).</summary>
    public Color Color1 { get; set; } = Color.White;

    /// <summary>End color (linear: at the axis end; radial: at the outer radius).</summary>
    public Color Color2 { get; set; } = Color.White;

    /// <summary>
    /// Length in world-space pixels of each dash segment around the perimeter.
    /// A value of 0 (the default) draws a solid stroke. Both <see cref="StrokeDashLength"/>
    /// and <see cref="StrokeGapLength"/> must be &gt; 0 for dashed rendering to engage.
    /// Issue #2757 — implemented via a perimeter-walking loop that emits per-dash
    /// <c>DrawLineEx</c> calls.
    /// </summary>
    public float StrokeDashLength { get; set; }

    /// <summary>
    /// Length in world-space pixels of each gap between dashes. Ignored when
    /// <see cref="StrokeDashLength"/> is 0.
    /// </summary>
    public float StrokeGapLength { get; set; }

    /// <summary>
    /// When <c>true</c>, a dropshadow pass renders behind the fill/stroke passes using
    /// <see cref="DropshadowColor"/>, offset by <see cref="DropshadowOffsetX"/>/<see cref="DropshadowOffsetY"/>
    /// with an isotropic blur radius of <c>max(DropshadowBlurX, DropshadowBlurY)</c>.
    /// Issue #2757 — raylib has no shader-free blur primitive, so the blur is approximated
    /// with concentric semi-transparent rectangles (raised-cosine falloff). Anisotropic blur
    /// (BlurX ≠ BlurY) collapses to the larger of the two on raylib.
    /// </summary>
    public bool HasDropshadow { get; set; }

    /// <summary>Color of the dropshadow rectangle (alpha channel scales the falloff).</summary>
    public Color DropshadowColor { get; set; } = new Color((byte)0, (byte)0, (byte)0, (byte)255);

    /// <summary>X offset of the dropshadow center in world-space pixels. The offset turns with the shape.</summary>
    public float DropshadowOffsetX { get; set; }

    /// <summary>Y offset of the dropshadow center in world-space pixels.</summary>
    public float DropshadowOffsetY { get; set; }

    /// <summary>Horizontal blur radius of the dropshadow, in pixels: how far the soft falloff visibly extends.</summary>
    /// <remarks>raylib note: treated as isotropic with <see cref="DropshadowBlurY"/> —
    /// rendering collapses anisotropic blur to <c>max(BlurX, BlurY)</c>.</remarks>
    public float DropshadowBlurX { get; set; }

    /// <summary>Vertical blur radius of the dropshadow, in pixels: how far the soft falloff visibly extends.</summary>
    /// <remarks>raylib note: treated as isotropic with <see cref="DropshadowBlurX"/> —
    /// rendering collapses anisotropic blur to <c>max(BlurX, BlurY)</c>.</remarks>
    public float DropshadowBlurY { get; set; }

    public override int Alpha
    {
        get => Color.A;
        set
        {
            if (value != Color.A)
            {
                Color = new Color(Color.R, Color.G, Color.B, (byte)value);
            }
        }
    }

    public int Red
    {
        get => Color.R;
        set
        {
            if (value != Color.R)
            {
                Color = new Color((byte)value, Color.G, Color.B, Color.A);
            }
        }
    }

    public int Green
    {
        get => Color.G;
        set
        {
            if (value != Color.G)
            {
                Color = new Color(Color.R, (byte)value, Color.B, Color.A);
            }
        }
    }

    public int Blue
    {
        get => Color.B;
        set
        {
            if (value != Color.B)
            {
                Color = new Color(Color.R, Color.G, (byte)value, Color.A);
            }
        }
    }

    /// <summary>
    /// Issue #2998 — see <see cref="LineCircle.ShouldPaintFillGradient"/> for the full
    /// contract. Same gate, same predicate, applied to <see cref="DrawGradientGrid"/>
    /// on the fill pass.
    /// </summary>
    public bool ShouldPaintFillGradient =>
        UseGradient && (FillColor.HasValue || IsFilled) && (Color1.A > 0 || Color2.A > 0);

    /// <summary>
    /// True when the stroke pass will actually render this frame. Mirrors the exact gating
    /// <see cref="Render"/> uses (stroke color set, or no fill so the legacy outline stays
    /// visible; positive <see cref="LinePixelWidth"/>). Exposed so this gating is testable
    /// without a GL context.
    /// </summary>
    /// <remarks>
    /// Does NOT get suppressed by an active fill gradient. The contract (clarified after #2956/
    /// #2757 got this backwards) is: gradient follows the ACTIVE body -- the fill when a fill is
    /// present, the stroke only when there is no fill. A gradient fill never hides an
    /// independently-colored stroke; the stroke keeps rendering as a plain solid outline on top
    /// of the gradient, exactly like it would on top of a solid fill. Mirrors
    /// <see cref="LineCircle.WillRenderStroke"/> and the corrected
    /// <c>SkiaShapeRuntime.RefreshSlotGradients</c> gate.
    /// </remarks>
    public bool WillRenderStroke
    {
        get
        {
            bool runFill = FillColor.HasValue || IsFilled;
            bool runStroke = (StrokeColor.HasValue || !runFill) && LinePixelWidth > 0f;
            return runStroke;
        }
    }

    public LineRectangle() : this(null) { }

    public LineRectangle(SystemManagers? _) { }

    public override void Render(ISystemManagers managers)
    {
        if (!Visible)
        {
            return;
        }

        float ox = this.GetAbsoluteLeft();
        float oy = this.GetAbsoluteTop();
        float w = this.Width;
        float h = this.Height;

        float rotDeg = this.GetAbsoluteRotation();

        // Raylib's DrawRectangleRounded takes "roundness" as a 0..1 fraction of min(w,h)/2;
        // Gum exposes CornerRadius in pixels. Convert here so callers stay in the same unit
        // system as Skia / Apos.Shapes. min(w,h)/2 is the largest corner radius that fits
        // without the four arcs overlapping — values past that clamp to 1.0 the same way
        // raylib's own renderer would.
        float roundness = 0f;
        bool useRounded = false;
        if (CornerRadius > 0f && w > 0f && h > 0f)
        {
            float halfMinDim = MathF.Min(w, h) * 0.5f;
            if (halfMinDim > 0f)
            {
                roundness = MathF.Min(1f, CornerRadius / halfMinDim);
                useRounded = true;
            }
        }
        // Segment count for the corner arcs — 8 per quarter is raylib's default and stays
        // smooth at the radii UI typically uses. Bumped proportionally with CornerRadius so
        // large radii don't show faceting.
        int roundedSegments = useRounded
            ? Math.Max(8, (int)(CornerRadius * 0.75f))
            : 0;
        if (UseGradient)
        {
            roundedSegments = Math.Min(roundedSegments, MaxGradientGridCount);
        }

        // Dropshadow pre-pass — runs first so the shape draws over it. raylib has no
        // SKImageFilter.CreateDropShadow equivalent and no shader-free blur primitive, so the
        // blurred edge is approximated by N concentric rectangles of decreasing alpha around a
        // solid core. Anisotropic blur collapses to max(BlurX, BlurY). The shadow and its
        // offset turn with the shape.
        if (HasDropshadow && w > 0f && h > 0f)
        {
            (float offsetX, float offsetY) = GetRotatedDropshadowOffset(DropshadowOffsetX, DropshadowOffsetY, rotDeg);
            float shadowX = ox + offsetX;
            float shadowY = oy + offsetY;
            float blur = MathF.Max(DropshadowBlurX, DropshadowBlurY);

            // Issue #2851: scale shadow alpha by the body's effective alpha so fading the
            // rectangle to transparent also fades the shadow. Matches SkiaGum (the Gum
            // tool/viewport) and Apos.Shapes (RenderableShapeBase.EffectiveDropshadowColor).
            // In the two-slot model the user picks the body alpha via FillColor / StrokeColor
            // / legacy Color; we read the same precedence the fill pass below uses
            // (FillColor ?? Color), falling back to StrokeColor when no fill is set so an
            // outline-only shape's shadow still fades with the outline.
            byte bodyAlpha = FillColor?.A ?? StrokeColor?.A ?? Color.A;
            Color effectiveDropshadowColor = new Color(
                DropshadowColor.R,
                DropshadowColor.G,
                DropshadowColor.B,
                (byte)global::RenderingLibrary.Graphics.ContainerAlpha.Apply(DropshadowColor.A * bodyAlpha / 255));

            // Issues #7297, #9959: a hollow shape's shadow is the shadow of its stroke only, dashes included,
            // as MonoGame and Skia draw it, not the whole silhouette.
            bool hollow = !(FillColor.HasValue || IsFilled);
            if (blur > 0f)
            {
                // Issue #2865: render-to-texture + separable Gaussian replaces the 32-concentric-
                // band approximation. The old approach inverted source-over compositing to derive
                // per-band alphas from a target profile, then scaled per-band by the user shadow
                // alpha — but source-over is non-linear under that scale, so shadows at
                // DropshadowAlpha < 255 came out ~2.5× too opaque. See ShadowBlurRenderer for
                // the full rationale; the helper paints the silhouette into an offscreen RT,
                // blurs it H+V with a Gaussian shader, and composites with the tint.
                Color silhouetteColor = new Color((byte)255, (byte)255, (byte)255, (byte)255);
                global::RenderingLibrary.Graphics.Renderer.Self.ShadowBlur.Draw(
                    this,
                    shadowX,
                    shadowY,
                    w,
                    h,
                    blur,
                    effectiveDropshadowColor,
                    global::RenderingLibrary.Graphics.Renderer.Self.ActiveCamera2D,
                    global::RenderingLibrary.Graphics.Renderer.Self.ActiveRenderTexture,
                    (px, py) =>
                    {
                        if (hollow)
                        {
                            DrawStroke(new Rectangle(px, py, w, h), useRounded, roundedSegments, silhouetteColor);
                        }
                        else if (useRounded)
                        {
                            DrawRectangleRounded(
                                new Rectangle(px, py, w, h),
                                roundness,
                                roundedSegments,
                                silhouetteColor);
                        }
                        else
                        {
                            DrawRectangleV(new Vector2(px, py), new Vector2(w, h), silhouetteColor);
                        }
                    },
                    new ShadowMaskKey(useRounded ? 2 : 1, hollow, roundness, roundedSegments, LinePixelWidth,
                        StrokeDashLength, StrokeGapLength, IsDotted ? DashLength : 0f),
                    rotDeg);
            }
            else
            {
                // blur = 0: hard offset silhouette, no fade.
                (float shadowDrawX, float shadowDrawY) = BeginTurn(shadowX, shadowY, rotDeg);
                Rectangle shadowRect = new Rectangle(shadowDrawX, shadowDrawY, w, h);
                if (hollow)
                {
                    DrawStroke(shadowRect, useRounded, roundedSegments, effectiveDropshadowColor);
                }
                else if (useRounded)
                {
                    DrawRectangleRounded(shadowRect, roundness, roundedSegments, effectiveDropshadowColor);
                }
                else
                {
                    DrawRectangleV(new Vector2(shadowDrawX, shadowDrawY), new Vector2(w, h), effectiveDropshadowColor);
                }
                EndTurn(rotDeg);
            }
        }

        // Issue #3458 — wrap ONLY the fill + stroke passes in the blend mode. The dropshadow
        // pre-pass above is deliberately left outside: on the blurred path it bakes into its own
        // RenderTexture2D via Renderer.Self.ShadowBlur.Draw (which manages its own blend state),
        // and the hard-offset path already composites the shadow with the correct alpha. Mirrors
        // the raylib Sprite / NineSlice Blend wrap, using the batch-counted BeginBlendMode /
        // EndBlendMode so the draw-call counter stays accurate.
        BeginBlend();
        (float x, float y) = BeginTurn(ox, oy, rotDeg);

        // Fill pass — runs when FillColor is set, or when IsFilled is true with no explicit
        // FillColor (legacy Color slot supplies the fill color). Mirrors Skia's two-slot
        // composition (#2790) where setting FillColor alone, StrokeColor alone, or both lights
        // up the appropriate layers.
        bool runFill = FillColor.HasValue || IsFilled;
        bool runStroke = WillRenderStroke;
        bool dashed = IsDashed;
        if (runFill)
        {
            Color fillColor = (FillColor ?? Color).WithContainerAlpha();
            if (UseGradient)
            {
                // #2757 follow-up — rectangle gradient via rlgl. Linear uses 2 triangles over
                // the four corners with per-vertex colors (exact for a planar gradient). Radial
                // uses a triangle fan from the centroid → many perimeter samples for smooth
                // falloff. Both paths read GradientX1/Y1/X2/Y2/InnerRadius/OuterRadius in
                // rectangle-local coords (origin = top-left, +X right, +Y down).
                //
                // Issue #2998 — gradient visibility comes from the gradient STOP alphas, not the
                // solid fill alpha; DrawGradientGrid
                // does not modulate by fillColor.A. Route through ShouldPaintFillGradient (the single source
                // of truth) so a transparent solid fill with visible stops still paints, and two
                // transparent stops paint nothing.
                if (!ShouldPaintFillGradient)
                {
                    // No visible gradient stop — skip both the gradient and the solid path.
                }
                else if (useRounded)
                {
                    float inset = runStroke && !dashed ? StrokeInset(new Rectangle(x, y, w, h)) : 0f;
                    DrawRoundedGradient(new Rectangle(x, y, w, h), roundedSegments, inset);
                }
                else if (GradientType == GradientType.Linear)
                {
                    DrawLinearGradient(new Vector2(x, y), w, h);
                }
                else
                {
                    // Per-vertex-colored grid clipped to the rectangle (a fan from the centroid gives
                    // "X"-shaped spokes; stacked translucent circles accumulate alpha and ignore the bounds).
                    DrawGradientGrid(new Vector2(x, y), w, h, RadialColorAt(w, h));
                }
            }
            else if (useRounded && runStroke && !dashed)
            {
                DrawFillInsideRoundedStroke(new Rectangle(x, y, w, h), roundedSegments, fillColor);
            }
            else if (useRounded)
            {
                DrawRectangleRounded(new Rectangle(x, y, w, h), roundness, roundedSegments,
                    fillColor);
            }
            else
            {
                DrawRectangleV(new Vector2(x, y), new Vector2(w, h), fillColor);
            }
        }

        // Stroke pass — runs when StrokeColor is explicitly set (paired with fill), or when
        // no fill ran (so the legacy outline path stays the default visible behavior). The solid
        // case uses DrawRectangleLinesEx which gives a proper inset thick outline. Dashes fall
        // back to per-edge DrawLineEx.
        //
        // Issue #3183 — gate the stroke pass on a positive LinePixelWidth. The default StrokeColor
        // is non-null (white), so a fill-only shape (IsFilled = true, StrokeWidth = 0) would
        // otherwise keep runStroke true and draw a white hairline at width 0 (visible on the Dark Pro
        // slider track / scrollbars). Mirrors
        // the Apos RenderableShapeBase.HasVisibleOutput contract (IsFilled || StrokeWidth > 0),
        // which Circle/RoundedRectangle/Arc early-return on so a zero-width stroke draws nothing.
        // A fresh shape (StrokeWidth defaults to 1) keeps its outline. See WillRenderStroke for
        // the full gating contract, including why an active fill gradient does NOT suppress this.
        //
        // Corner case not yet implemented: UseGradient = true with only StrokeColor (no fill).
        // Skia paints a gradient outline; raylib would currently fall through to solid stroke.
        // Not exercised by the sample; tracked as a #2757 follow-up.
        if (runStroke)
        {
            Color strokeColor = (StrokeColor ?? Color).WithContainerAlpha();
            DrawStroke(new Rectangle(x, y, w, h), useRounded, roundedSegments, strokeColor);
        }

        EndTurn(rotDeg);
        EndBlend();
    }

    private bool IsDashed => (StrokeDashLength > 0f && StrokeGapLength > 0f) || IsDotted;

    // Shared by the body and by the shadow of a shape without a fill.
    private void DrawStroke(Rectangle bounds, bool useRounded, int roundedSegments, Color color)
    {
        // The stroke is inset: its outer edge sits at the bounds rectangle, matching
        // Skia's RenderableShapeBase.IsOffsetAppliedForStroke (#2814).
        //
        //   - DrawRectangleLinesEx already insets internally, so it gets the full rect.
        //   - DrawLineEx (dashes) centers the line on its endpoints, so the corners are inset
        //     by half the stroke.
        //   - DrawRoundedStroke insets by itself. raylib's DrawRectangleRoundedLinesEx draws
        //     its stroke outside the rectangle it gets.

        if (!IsDashed && useRounded)
        {
            DrawRoundedStroke(bounds, roundedSegments, color);
        }
        else if (!IsDashed)
        {
            // Limited to half the smaller side, or a translucent color is drawn twice where opposite sides meet.
            DrawRectangleLinesEx(bounds, StrokeInset(bounds), color);
        }
        else
        {
            // Dashed perimeter — pixel dash/gap lengths translate into segment lengths along
            // each edge. The new StrokeDashLength + StrokeGapLength pair (#2757) takes
            // precedence over the legacy IsDotted flag, which collapses to a "DashLength /
            // DashLength" pattern. Inset corners again because DrawDashedSegment uses
            // DrawLineEx internally.
            float dashLen;
            float gapLen;
            if (StrokeDashLength > 0f && StrokeGapLength > 0f)
            {
                dashLen = StrokeDashLength;
                gapLen = StrokeGapLength;
            }
            else
            {
                dashLen = MathF.Max(DashLength, 1f);
                gapLen = dashLen;
            }
            if (useRounded)
            {
                DrawRoundedDashes(bounds, roundedSegments, dashLen, gapLen, color);
            }
            else
            {
                float halfStroke = LinePixelWidth * 0.5f;
                Vector2 stl = new Vector2(bounds.X + halfStroke, bounds.Y + halfStroke);
                Vector2 str = new Vector2(bounds.X + (bounds.Width - halfStroke), bounds.Y + halfStroke);
                Vector2 sbr = new Vector2(bounds.X + (bounds.Width - halfStroke), bounds.Y + (bounds.Height - halfStroke));
                Vector2 sbl = new Vector2(bounds.X + halfStroke, bounds.Y + (bounds.Height - halfStroke));
                DrawDashedSegment(stl, str, dashLen, gapLen, color);
                DrawDashedSegment(str, sbr, dashLen, gapLen, color);
                DrawDashedSegment(sbr, sbl, dashLen, gapLen, color);
                DrawDashedSegment(sbl, stl, dashLen, gapLen, color);
            }
        }
    }

    // raylib's rounded rectangle and rectangle outline take no rotation, so the unrotated shape is drawn in
    // a turned coordinate space. Returns where the shape's top-left is in that space.
    private static (float X, float Y) BeginTurn(float left, float top, float rotationDegrees)
    {
        if (!IsTurned(rotationDegrees))
        {
            return (left, top);
        }
        Rlgl.PushMatrix();
        Rlgl.Translatef(left, top, 0f);
        // Gum's rotation is counterclockwise on screen.
        Rlgl.Rotatef(-rotationDegrees, 0f, 0f, 1f);
        return (0f, 0f);
    }

    private static void EndTurn(float rotationDegrees)
    {
        if (IsTurned(rotationDegrees))
        {
            Rlgl.PopMatrix();
        }
    }

    private static bool IsTurned(float rotationDegrees) => MathF.Abs(rotationDegrees) > 0.0001f;

    /// <summary>
    /// Draws the band between the rounded rectangle's edge and the same edge moved in by
    /// <see cref="LinePixelWidth"/>. A stroke of half the smaller side or more covers the whole shape.
    /// </summary>
    private void DrawRoundedStroke(Rectangle bounds, int segments, Color color)
    {
        float inset = StrokeInset(bounds);
        int pointCount = 4 * (segments + 1);
        Rlgl.Begin((int)DrawMode.Triangles);
        Vector2 outer = RoundedEdgePoint(bounds, segments, 0, inset: 0f);
        Vector2 inner = RoundedEdgePoint(bounds, segments, 0, inset);
        for (int i = 1; i <= pointCount; i++)
        {
            Vector2 nextOuter = RoundedEdgePoint(bounds, segments, i % pointCount, inset: 0f);
            Vector2 nextInner = RoundedEdgePoint(bounds, segments, i % pointCount, inset);
            // CCW front-facing under default culling.
            EmitVertexColored(outer, color);
            EmitVertexColored(nextInner, color);
            EmitVertexColored(nextOuter, color);
            EmitVertexColored(outer, color);
            EmitVertexColored(inner, color);
            EmitVertexColored(nextInner, color);
            outer = nextOuter;
            inner = nextInner;
        }
        Rlgl.End();
    }

    /// <summary>
    /// Fills up to the inner edge of <see cref="DrawRoundedStroke"/>, with the same points, so there is no
    /// gap and a translucent stroke does not show the fill, as on MonoGame and Skia.
    /// </summary>
    private void DrawFillInsideRoundedStroke(Rectangle bounds, int segments, Color color)
    {
        float inset = StrokeInset(bounds);
        int pointCount = 4 * (segments + 1);
        Vector2 center = new Vector2(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f);
        Rlgl.Begin((int)DrawMode.Triangles);
        Vector2 point = RoundedEdgePoint(bounds, segments, 0, inset);
        for (int i = 1; i <= pointCount; i++)
        {
            Vector2 next = RoundedEdgePoint(bounds, segments, i % pointCount, inset);
            EmitVertexColored(center, color);
            EmitVertexColored(next, color);
            EmitVertexColored(point, color);
            point = next;
        }
        Rlgl.End();
    }

    /// <summary>
    /// Draws the dashes of <see cref="DrawRoundedStroke"/>'s band. The pattern runs clockwise around the whole
    /// edge, measured along the middle of the band, as on MonoGame and Skia.
    /// </summary>
    private void DrawRoundedDashes(Rectangle bounds, int segments, float dashLength, float gapLength, Color color)
    {
        float inset = StrokeInset(bounds);
        int pointCount = 4 * (segments + 3);
        float pattern = dashLength + gapLength;
        // Where the current piece of the edge starts inside the pattern.
        float phase = 0f;
        Rlgl.Begin((int)DrawMode.Triangles);
        (Vector2 outer, Vector2 inner) = DashEdgePoints(bounds, segments, 0, inset);
        for (int i = 1; i <= pointCount; i++)
        {
            (Vector2 nextOuter, Vector2 nextInner) = DashEdgePoints(bounds, segments, i % pointCount, inset);
            float length = Vector2.Distance((outer + inner) / 2f, (nextOuter + nextInner) / 2f);
            for (float dashStart = -phase; dashStart < length; dashStart += pattern)
            {
                float from = MathF.Max(dashStart, 0f) / length;
                float to = MathF.Min(dashStart + dashLength, length) / length;
                if (to > from)
                {
                    Vector2 fromOuter = Vector2.Lerp(outer, nextOuter, from);
                    Vector2 toOuter = Vector2.Lerp(outer, nextOuter, to);
                    Vector2 fromInner = Vector2.Lerp(inner, nextInner, from);
                    Vector2 toInner = Vector2.Lerp(inner, nextInner, to);
                    // CCW front-facing under default culling.
                    EmitVertexColored(fromOuter, color);
                    EmitVertexColored(toInner, color);
                    EmitVertexColored(toOuter, color);
                    EmitVertexColored(fromOuter, color);
                    EmitVertexColored(fromInner, color);
                    EmitVertexColored(toInner, color);
                }
            }
            phase = (phase + length) % pattern;
            outer = nextOuter;
            inner = nextInner;
        }
        Rlgl.End();
    }

    // The outer and inner edge points of the dashed band. Each corner has one more point at both ends, straight
    // out from the inner edge, so that dashes on the sides have square ends when the stroke is wider than the radius.
    private (Vector2 Outer, Vector2 Inner) DashEdgePoints(Rectangle bounds, int segments, int index, float inset)
    {
        int corner = index / (segments + 3);
        int step = index % (segments + 3);
        int edgeIndex = (corner * (segments + 1)) + Math.Clamp(step - 1, 0, segments);
        Vector2 inner = RoundedEdgePoint(bounds, segments, edgeIndex, inset);
        bool isStart = step == 0;
        if (!isStart && step != segments + 2)
        {
            return (RoundedEdgePoint(bounds, segments, edgeIndex, inset: 0f), inner);
        }
        bool isOnLeftOrRightSide = isStart == (corner is 0 or 2);
        Vector2 outer = isOnLeftOrRightSide
            ? new Vector2(corner is 1 or 2 ? bounds.X + bounds.Width : bounds.X, inner.Y)
            : new Vector2(inner.X, corner is 2 or 3 ? bounds.Y + bounds.Height : bounds.Y);
        return (outer, inner);
    }

    private float StrokeInset(Rectangle bounds) =>
        MathF.Min(LinePixelWidth, MathF.Min(bounds.Width, bounds.Height) / 2f);

    // A point on the rounded rectangle's edge after moving the edge in by inset, clockwise on screen from the
    // left end of the top-left corner. The corner radius shrinks with the inset, and is 0 past CornerRadius.
    private Vector2 RoundedEdgePoint(Rectangle bounds, int segments, int index, float inset)
    {
        int corner = index / (segments + 1);
        int step = index % (segments + 1);
        float edgeRadius = MathF.Min(CornerRadius, MathF.Min(bounds.Width, bounds.Height) / 2f);
        float radius = MathF.Max(0f, edgeRadius - inset);
        float fromEdge = inset + radius;
        bool isRight = corner is 1 or 2;
        bool isBottom = corner is 2 or 3;
        float centerX = isRight ? bounds.X + bounds.Width - fromEdge : bounds.X + fromEdge;
        float centerY = isBottom ? bounds.Y + bounds.Height - fromEdge : bounds.Y + fromEdge;
        float angle = (corner + 2 + (step / (float)segments)) * MathF.PI / 2f;
        return new Vector2(centerX + (radius * MathF.Cos(angle)), centerY + (radius * MathF.Sin(angle)));
    }

    private void DrawDashedSegment(Vector2 a, Vector2 b, float dashLen, float gapLen, Color color)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 0.5f) return;

        float nx = dx / len;
        float ny = dy / len;
        float pattern = dashLen + gapLen;

        for (float t = 0; t < len; t += pattern)
        {
            float t2 = MathF.Min(t + dashLen, len);
            DrawLineEx(
                new Vector2(a.X + nx * t, a.Y + ny * t),
                new Vector2(a.X + nx * t2, a.Y + ny * t2),
                LinePixelWidth,
                color);
        }
    }

    /// <summary>
    /// Renders a gradient as a grid of triangles whose per-vertex color is <paramref name="colorAt"/>
    /// sampled at that vertex (used by the radial gradient; the linear one is <see cref="DrawLinearGradient"/>).
    /// The mesh covers exactly the
    /// rectangle (so it never bleeds outside it) and each pixel is painted once, so translucent
    /// stops do not accumulate alpha the way stacked concentric circles did. Colors interpolate
    /// straight (unpremultiplied) like Skia's default gradient shader.
    /// </summary>
    private void DrawGradientGrid(Vector2 topLeft, float w, float h,
        Func<float, float, Color> colorAt)
    {
        int columns = GradientGridCount(w);
        int rows = GradientGridCount(h);

        Rlgl.Begin((int)DrawMode.Triangles);
        for (int row = 0; row < rows; row++)
        {
            float y0 = h * row / rows;
            float y1 = h * (row + 1) / rows;
            for (int column = 0; column < columns; column++)
            {
                float x0 = w * column / columns;
                float x1 = w * (column + 1) / columns;
                Color c00 = colorAt(x0, y0);
                Color c10 = colorAt(x1, y0);
                Color c11 = colorAt(x1, y1);
                Color c01 = colorAt(x0, y1);
                Vector2 p00 = topLeft + new Vector2(x0, y0);
                Vector2 p10 = topLeft + new Vector2(x1, y0);
                Vector2 p11 = topLeft + new Vector2(x1, y1);
                Vector2 p01 = topLeft + new Vector2(x0, y1);
                // CCW front-facing under default culling.
                EmitVertexColored(p00, c00);
                EmitVertexColored(p11, c11);
                EmitVertexColored(p10, c10);
                EmitVertexColored(p00, c00);
                EmitVertexColored(p01, c01);
                EmitVertexColored(p11, c11);
            }
        }
        Rlgl.End();
    }

    // The most columns, rows or corner arc pieces of a gradient, so its cost stays bounded at any size.
    private const int MaxGradientGridCount = 96;

    private static int GradientGridCount(float length) =>
        Math.Clamp((int)MathF.Ceiling(length / 4f), 1, MaxGradientGridCount);

    private Func<float, float, Color> RadialColorAt(float w, float h)
    {
        float cx = EffectiveGradientX1;
        float cy = EffectiveGradientY1;
        float effectiveOuter = EffectiveGradientOuterRadius;
        float outer = effectiveOuter;
        float inner = EffectiveGradientInnerRadius;
        float span = outer - inner;

        // Degenerate band (inner >= outer): whole shape reads as Color2.
        if (span <= 0f)
        {
            return (x, y) => Color2.WithContainerAlpha();
        }

        return (x, y) =>
        {
            float dx = x - cx;
            float dy = y - cy;
            return LerpClamped((MathF.Sqrt(dx * dx + dy * dy) - inner) / span);
        };
    }

    /// <summary>Vertices emitted by the last <see cref="DrawLinearGradient"/>; a test seam for the bound.</summary>
    internal int LastLinearGradientVertexCount { get; private set; }

    /// <summary>
    /// Draws the linear gradient as at most three convex pieces, split where the gradient reaches
    /// its start and end (t = 0 and t = 1). The blend is planar inside each piece, so per-vertex colors
    /// are exact and the clamp lands on the endpoints (#7307). The vertex count is at most
    /// 3 pieces x 4 triangles x 3 = 36 whatever the rectangle size, and nothing is allocated.
    /// </summary>
    private void DrawLinearGradient(Vector2 topLeft, float w, float h)
    {
        Span<Vector2> corners = stackalloc Vector2[4];
        corners[0] = new Vector2(0f, 0f);
        corners[1] = new Vector2(w, 0f);
        corners[2] = new Vector2(w, h);
        corners[3] = new Vector2(0f, h);
        (float a, float b, float c) = LinearGradientPlane();

        Rlgl.Begin((int)DrawMode.Triangles);
        LastLinearGradientVertexCount = EmitLinearGradientPieces(corners, topLeft, a, b, c);
        Rlgl.End();
    }

    /// <summary>
    /// Draws the gradient inside the rounded rectangle's edge moved in by <paramref name="inset"/>, as
    /// horizontal bands between the edge points <see cref="DrawRoundedStroke"/> and
    /// <see cref="DrawFillInsideRoundedStroke"/> use, so it meets the stroke exactly.
    /// </summary>
    private void DrawRoundedGradient(Rectangle bounds, int segments, float inset)
    {
        int pointCount = 4 * (segments + 1);
        Vector2 topLeft = new Vector2(bounds.X, bounds.Y);
        bool isLinear = GradientType == GradientType.Linear;
        (float a, float b, float c) = LinearGradientPlane();
        Func<float, float, Color>? colorAt = isLinear ? null : RadialColorAt(bounds.Width, bounds.Height);
        int columns = GradientGridCount(bounds.Width);
        float rowHeight = bounds.Height / GradientGridCount(bounds.Height);
        Span<Vector2> band = stackalloc Vector2[4];

        Rlgl.Begin((int)DrawMode.Triangles);
        // Left points run up the left side from the top, right points down the right side.
        Vector2 left = RoundedEdgePoint(bounds, segments, segments, inset);
        Vector2 right = RoundedEdgePoint(bounds, segments, segments + 1, inset);
        for (int i = 1; i < pointCount / 2; i++)
        {
            Vector2 nextLeft = RoundedEdgePoint(bounds, segments, (pointCount + segments - i) % pointCount, inset);
            Vector2 nextRight = RoundedEdgePoint(bounds, segments, segments + 1 + i, inset);
            if (isLinear)
            {
                band[0] = left;
                band[1] = right;
                band[2] = nextRight;
                band[3] = nextLeft;
                EmitLinearGradientPieces(band, Vector2.Zero, a, b, c - (a * topLeft.X) - (b * topLeft.Y));
            }
            else
            {
                int rows = Math.Max(1, (int)MathF.Ceiling((nextLeft.Y - left.Y) / rowHeight));
                for (int row = 0; row < rows; row++)
                {
                    float from = row / (float)rows;
                    float to = (row + 1) / (float)rows;
                    EmitGradientRow(Vector2.Lerp(left, nextLeft, from), Vector2.Lerp(right, nextRight, from),
                        Vector2.Lerp(left, nextLeft, to), Vector2.Lerp(right, nextRight, to), columns, topLeft, colorAt!);
                }
            }
            left = nextLeft;
            right = nextRight;
        }
        Rlgl.End();
    }

    private static void EmitGradientRow(Vector2 topLeft, Vector2 topRight, Vector2 bottomLeft, Vector2 bottomRight,
        int columns, Vector2 gradientOrigin, Func<float, float, Color> colorAt)
    {
        Vector2 top = topLeft;
        Vector2 bottom = bottomLeft;
        Color topColor = colorAt(top.X - gradientOrigin.X, top.Y - gradientOrigin.Y);
        Color bottomColor = colorAt(bottom.X - gradientOrigin.X, bottom.Y - gradientOrigin.Y);
        for (int column = 1; column <= columns; column++)
        {
            Vector2 nextTop = Vector2.Lerp(topLeft, topRight, column / (float)columns);
            Vector2 nextBottom = Vector2.Lerp(bottomLeft, bottomRight, column / (float)columns);
            Color nextTopColor = colorAt(nextTop.X - gradientOrigin.X, nextTop.Y - gradientOrigin.Y);
            Color nextBottomColor = colorAt(nextBottom.X - gradientOrigin.X, nextBottom.Y - gradientOrigin.Y);
            // CCW front-facing under default culling.
            EmitVertexColored(top, topColor);
            EmitVertexColored(nextBottom, nextBottomColor);
            EmitVertexColored(nextTop, nextTopColor);
            EmitVertexColored(top, topColor);
            EmitVertexColored(bottom, bottomColor);
            EmitVertexColored(nextBottom, nextBottomColor);
            top = nextTop;
            bottom = nextBottom;
            topColor = nextTopColor;
            bottomColor = nextBottomColor;
        }
    }

    // The gradient's fraction is t = A x + B y + C in rectangle-local coordinates.
    private (float A, float B, float C) LinearGradientPlane()
    {
        float x1 = EffectiveGradientX1;
        float y1 = EffectiveGradientY1;
        float dx = EffectiveGradientX2 - x1;
        float dy = EffectiveGradientY2 - y1;
        float lenSq = dx * dx + dy * dy;
        // A zero length gradient is all Color2, like Skia's clamp.
        return lenSq > 0f ? (dx / lenSq, dy / lenSq, -(x1 * dx + y1 * dy) / lenSq) : (0f, 0f, 1f);
    }

    // Emits a convex shape of four points, split at t = 0 and t = 1. Returns the vertex count.
    private int EmitLinearGradientPieces(ReadOnlySpan<Vector2> source, Vector2 topLeft, float a, float b, float c)
    {
        if (a == 0f && b == 0f)
        {
            return EmitGradientFan(source, 4, topLeft, a, b, c);
        }
        Span<Vector2> first = stackalloc Vector2[8];
        Span<Vector2> second = stackalloc Vector2[8];
        // t <= 0
        int count = ClipHalfPlane(source, 4, first, -a, -b, -c);
        int vertices = EmitGradientFan(first, count, topLeft, a, b, c);
        // 0 <= t <= 1
        count = ClipHalfPlane(source, 4, first, a, b, c);
        count = ClipHalfPlane(first, count, second, -a, -b, 1f - c);
        vertices += EmitGradientFan(second, count, topLeft, a, b, c);
        // t >= 1
        count = ClipHalfPlane(source, 4, first, a, b, c - 1f);
        vertices += EmitGradientFan(first, count, topLeft, a, b, c);
        return vertices;
    }

    // Sutherland-Hodgman against the half plane p.x * px + p.y * py + pc >= 0. Keeps the winding.
    private static int ClipHalfPlane(ReadOnlySpan<Vector2> input, int count, Span<Vector2> output,
        float px, float py, float pc)
    {
        int written = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 current = input[i];
            Vector2 next = input[(i + 1) % count];
            float dCurrent = (current.X * px) + (current.Y * py) + pc;
            float dNext = (next.X * px) + (next.Y * py) + pc;
            if (dCurrent >= 0f)
            {
                output[written++] = current;
            }
            if ((dCurrent >= 0f) != (dNext >= 0f))
            {
                float f = dCurrent / (dCurrent - dNext);
                output[written++] = current + ((next - current) * f);
            }
        }
        return written;
    }

    private int EmitGradientFan(ReadOnlySpan<Vector2> polygon, int count, Vector2 topLeft,
        float a, float b, float c)
    {
        if (count < 3)
        {
            return 0;
        }
        int emitted = 0;
        for (int i = 1; i < count - 1; i++)
        {
            // Local order (0, i + 1, i) is front-facing under default culling.
            EmitGradientVertex(polygon[0], topLeft, a, b, c);
            EmitGradientVertex(polygon[i + 1], topLeft, a, b, c);
            EmitGradientVertex(polygon[i], topLeft, a, b, c);
            emitted += 3;
        }
        return emitted;
    }

    private void EmitGradientVertex(Vector2 local, Vector2 topLeft,
        float a, float b, float c)
    {
        Color color = LerpClamped((a * local.X) + (b * local.Y) + c);
        EmitVertexColored(topLeft + local, color);
    }

    private Color LerpClamped(float t)
    {
        if (t < 0f) t = 0f;
        else if (t > 1f) t = 1f;
        byte r = (byte)(Color1.R + (Color2.R - Color1.R) * t);
        byte g = (byte)(Color1.G + (Color2.G - Color1.G) * t);
        byte b = (byte)(Color1.B + (Color2.B - Color1.B) * t);
        byte a = (byte)global::RenderingLibrary.Graphics.ContainerAlpha.Apply((int)(Color1.A + (Color2.A - Color1.A) * t));
        return new Color(r, g, b, a);
    }

    private static void EmitVertexColored(Vector2 p, Color c)
    {
        Rlgl.Color4ub(c.R, c.G, c.B, c.A);
        Rlgl.Vertex2f(p.X, p.Y);
    }
}
