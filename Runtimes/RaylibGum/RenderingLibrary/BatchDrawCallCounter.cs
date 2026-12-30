using Gum.Renderables;
using Raylib_cs;
using System;
using System.Runtime.InteropServices;

namespace RenderingLibrary.Graphics;

/// <summary>
/// Measures the authoritative number of GPU draw calls the raylib renderer issues for a Gum
/// render pass, by owning a private <see cref="RenderBatch"/> and reading raylib's own draw
/// bookkeeping instead of predicting it.
///
/// <para><b>Why own a batch:</b> raylib's default render batch is a file-scoped <c>static</c> in
/// rlgl with no public accessor, so its draw counter can't be read. <c>rlSetRenderBatchActive</c>
/// lets us substitute a batch we own; raylib then accumulates draws into it with all of its real
/// grouping rules (texture-change and draw-mode-change splits), and we read the result.</para>
///
/// <para><b>Why bank at each flush:</b> raylib resets the batch's <c>DrawCounter</c> to 1 on every
/// flush (<c>rlDrawRenderBatch</c>), and a flush is forced by every scissor/blend/render-target/
/// shader/mode change. So a single end-of-pass read would only see the last segment. Instead the
/// renderer calls <see cref="Bank"/> immediately before each such state change; <see cref="Bank"/>
/// counts the draw-call slots raylib actually filled this segment (slots with a non-zero vertex
/// count — exactly what <c>rlDrawRenderBatch</c> would draw) and adds them to the active
/// <see cref="RenderStateChangeStatistics"/>.</para>
///
/// <para><b>Lifecycle:</b> the owned batch is loaded lazily on first use (it needs a live GL
/// context) and pinned for the process lifetime. Mirroring <c>ShadowBlurRenderer</c>, there is no
/// explicit unload — raylib's <c>CloseWindow</c> reclaims the GL resources at shutdown.</para>
/// </summary>
public sealed unsafe class BatchDrawCallCounter
{
    // raylib desktop (GL 3.3) defaults for the internal batch — RL_DEFAULT_BATCH_BUFFERS and
    // RL_DEFAULT_BATCH_BUFFER_ELEMENTS. Matching them keeps our owned batch's auto-flush behavior
    // identical to the default batch raylib would otherwise use.
    private const int DefaultBatchBuffers = 1;
    private const int DefaultBatchBufferElements = 8192;

    // Single-element array pinned for the process so the RenderBatch lives at a stable address:
    // rlSetRenderBatchActive stores the pointer, so the struct must not move while it is active.
    private RenderBatch[]? _batchStorage;
    private GCHandle _pinHandle;
    private RenderBatch* _batch;
    private bool _initialized;

    private RenderStateChangeStatistics? _statistics;
    private bool _active;

    /// <summary>
    /// Whether the current pass is actively banking draw calls into a <see cref="RenderStateChangeStatistics"/>
    /// (i.e. <see cref="BeginPass"/> ran with the owned batch already initialized). False for the
    /// whole pass when <see cref="EnsureInitialized"/> couldn't load the batch yet (raylib window not
    /// ready) — in that case every <see cref="Bank"/> call for the pass is a no-op and
    /// <see cref="RenderStateChangeStatistics.BankSegments"/> stays empty. Diagnostic only, added for
    /// issue #4901 to distinguish "nothing was ready to count" from "counted and saw zero draws."
    /// </summary>
    public bool IsActive => _active;

    // GL blend factor / equation constants for the render-target premultiply pass. Kept here so
    // the raw-GL dependency stays contained to the one place that owns blend state.
    private const int GlZero = 0;
    private const int GlOne = 1;
    private const int GlSrcAlpha = 0x0302;
    private const int GlOneMinusSrcAlpha = 0x0303;
    private const int GlFuncAdd = 0x8006;
    private const int GlFuncReverseSubtract = 0x800B;

    // While true, the ambient blend mode is the render-target premultiply pass (not straight
    // BLEND_ALPHA). raylib's EndBlendMode always resets to BLEND_ALPHA and never restores the
    // previous mode, so any child that toggles blend mid-bake (a Sprite with an explicit Blend, or
    // a nested render-target composite) would otherwise leave every following sibling baking with
    // straight alpha — reintroducing the double-blend dark fringe. With this flag set, EndBlendMode
    // re-establishes the premultiply pass instead (issue #3434).
    private bool _renderTargetBlendActive;

    // Whether this counter last left raylib in straight-alpha blending. A Normal blend then changes
    // nothing, so it needs no native call and Bank must not count the pending slots a second time.
    // Only trusted while a pass is active: BeginPass resets raylib to straight alpha, and every change
    // Gum makes goes through this class. Anything else (a mode the game sets between passes, a pass that
    // threw before restoring) is cleared by the next BeginPass.
    private bool _straightAlphaBlendActive = true;

    /// <summary>
    /// How many times this counter has called raylib's <c>BeginBlendMode</c>/<c>EndBlendMode</c>.
    /// Diagnostic for tests: equal blends in a row should not each pay for a native call.
    /// </summary>
    internal int NativeBlendModeCallCount { get; private set; }

    private void NativeBeginBlendMode(BlendMode mode)
    {
        NativeBlendModeCallCount++;
        Raylib.BeginBlendMode(mode);
    }

    private void NativeEndBlendMode()
    {
        NativeBlendModeCallCount++;
        Raylib.EndBlendMode();
    }

    /// <summary>
    /// Activates the owned batch for a render pass and routes subsequent <see cref="Bank"/> calls
    /// into <paramref name="statistics"/>. If the GL context isn't ready (so the batch can't be
    /// loaded), counting is silently disabled for the pass and rendering proceeds normally.
    /// The caller is responsible for resetting <paramref name="statistics"/> before the pass.
    /// </summary>
    public void BeginPass(RenderStateChangeStatistics statistics)
    {
        EnsureInitialized();
        if (!_initialized)
        {
            _active = false;
            return;
        }

        _statistics = statistics;
        _active = true;
        // Reset the game's own blend mode once per pass, and forget anything a pass that was cut short
        // left behind, so the per-item Normal blends below can skip their native calls.
        _renderTargetBlendActive = false;
        _straightAlphaBlendActive = true;
        _premultipliedBlendActive = false;
        // Switching to our batch flushes whatever was queued in the previous (default) batch, so
        // any draws issued before the Gum pass are accounted to the default batch, not ours.
        Rlgl.SetRenderBatchActive(_batch);
        NativeBeginBlendMode(BlendMode.Alpha);
    }

    /// <summary>
    /// Counted wrapper for <see cref="Raylib.BeginMode2D"/>: banks the pending segment, then
    /// performs the state change (which flushes the batch).
    /// </summary>
    public void BeginMode2D(Camera2D camera)
    {
        Bank();
        Raylib.BeginMode2D(camera);
    }

    /// <summary>Counted wrapper for <see cref="Raylib.EndMode2D"/>.</summary>
    public void EndMode2D()
    {
        Bank();
        Raylib.EndMode2D();
    }

    /// <summary>Counted wrapper for <see cref="Raylib.BeginScissorMode"/>.</summary>
    public void BeginScissorMode(int x, int y, int width, int height)
    {
        Bank();
        Raylib.BeginScissorMode(x, y, width, height);
    }

    /// <summary>Counted wrapper for <see cref="Raylib.EndScissorMode"/>.</summary>
    public void EndScissorMode()
    {
        Bank();
        Raylib.EndScissorMode();
    }

    /// <summary>Counted wrapper for <see cref="Raylib.BeginBlendMode"/>.</summary>
    public void BeginBlendMode(BlendMode mode)
    {
        Bank();
        NativeBeginBlendMode(mode);
        _straightAlphaBlendActive = mode == BlendMode.Alpha;
    }

    /// <summary>
    /// Counted wrapper that reproduces a Gum <see cref="global::Gum.RenderingLibrary.Blend"/> value
    /// on raylib. <c>Normal</c>/<c>Additive</c> use a canned raylib <see cref="BlendMode"/>; every
    /// other value (<c>Replace</c>, <c>ReplaceAlpha</c>, <c>SubtractAlpha</c>, <c>MinAlpha</c> —
    /// issue #3470) sets explicit per-channel GL blend factors/equations via
    /// <c>Rlgl.SetBlendFactorsSeparate</c> and <see cref="BlendMode.CustomSeparate"/>, since raylib
    /// has no canned mode for them.
    ///
    /// <para>Whether this is called while <see cref="_renderTargetBlendActive"/> determines which
    /// color-factor derivation those four values use — see
    /// <see cref="Gum.Renderables.BlendModeExtensions"/>'s remarks for why: outside a bake there is
    /// no further compositing to keep premultiplied-consistent, so <c>Replace</c> etc. use the
    /// straightforward "ignore alpha" factors matching MonoGame; inside a bake they must leave a
    /// validly premultiplied pixel or leftover color bleeds through <c>CompositeRenderTarget</c>'s
    /// <c>AlphaPremultiply</c> composite (issue #3470 follow-up).</para>
    ///
    /// Pair with <see cref="EndBlendMode"/>.
    /// </summary>
    public void BeginBlendMode(global::Gum.RenderingLibrary.Blend blend)
    {
        if (_active
            && !_renderTargetBlendActive
            && _straightAlphaBlendActive
            && blend == global::Gum.RenderingLibrary.Blend.Normal)
        {
            // Already straight alpha since BeginPass reset it: nothing to change, so no native call.
            return;
        }

        Bank();

        // raylib's canned Normal/Additive modes square the source alpha when written into
        // premultiplied render-target storage (issue #4204), so skip them while a bake is active and
        // fall through to the premultiply-consistent custom-separate factors below instead.
        if (!_renderTargetBlendActive && blend.TryGetSimpleRaylibBlendMode(out BlendMode mode))
        {
            NativeBeginBlendMode(mode);
            _straightAlphaBlendActive = mode == BlendMode.Alpha;
            return;
        }

        (int srcRgb, int dstRgb, int srcAlpha, int dstAlpha, int eqRgb, int eqAlpha) =
            blend.ToGlBlendFactorsSeparate(isPremultiplyingContext: _renderTargetBlendActive);
        Rlgl.SetBlendFactorsSeparate(srcRgb, dstRgb, srcAlpha, dstAlpha, eqRgb, eqAlpha);
        NativeBeginBlendMode(BlendMode.CustomSeparate);
        _straightAlphaBlendActive = false;
    }

    private bool _premultipliedBlendActive;

    /// <summary>
    /// Enters the blend outlined text draws with (#10040): premultiplied over. Does nothing while it is already active,
    /// so outlined texts in a row share a draw call. Pair with <see cref="EndPremultipliedBlend"/>.
    /// </summary>
    public void BeginPremultipliedBlend()
    {
        if (!_premultipliedBlendActive)
        {
            BeginBlendMode(BlendMode.AlphaPremultiply);
            _premultipliedBlendActive = true;
        }
    }

    /// <summary>Restores the ambient blend after <see cref="BeginPremultipliedBlend"/>. Does nothing when it is not active.</summary>
    public void EndPremultipliedBlend()
    {
        if (_premultipliedBlendActive)
        {
            _premultipliedBlendActive = false;
            EndBlendMode();
        }
    }

    /// <summary>
    /// Enters the render-target premultiply blend pass and marks it as the ambient blend for the
    /// duration of a bake: straight-alpha children accumulate premultiplied color (color blends
    /// standard-over, alpha accumulates as coverage), so the baked texture composites back without
    /// the double-blend dark fringe (issue #3434). Pair with <see cref="EndRenderTargetBlend"/>.
    /// While active, <see cref="EndBlendMode"/> re-establishes this pass instead of resetting to
    /// straight alpha, so a child toggling blend mid-bake cannot clobber it for later siblings.
    /// </summary>
    public void BeginRenderTargetBlend()
    {
        Bank();
        _renderTargetBlendActive = true;
        _straightAlphaBlendActive = false;
        ApplyRenderTargetBlend();
    }

    /// <summary>
    /// Exits the render-target premultiply blend pass and restores straight alpha as the ambient
    /// blend. Pair with <see cref="BeginRenderTargetBlend"/>.
    /// </summary>
    public void EndRenderTargetBlend()
    {
        Bank();
        _renderTargetBlendActive = false;
        _straightAlphaBlendActive = true;
        NativeEndBlendMode();
    }

    /// <summary>
    /// Enters an additive blend that is correct for an already-premultiplied source: it adds the
    /// premultiplied color directly (factors ONE/ONE) rather than multiplying by source alpha a
    /// second time the way <see cref="BlendMode.Additive"/> would. Used when compositing an
    /// additive-blend render-target container back to its destination (issue #3434). Pair with
    /// <see cref="EndBlendMode"/>.
    /// </summary>
    public void BeginBlendModeAdditivePremultiplied()
    {
        Bank();
        Rlgl.SetBlendFactorsSeparate(GlOne, GlOne, GlOne, GlOne, GlFuncAdd, GlFuncAdd);
        NativeBeginBlendMode(BlendMode.CustomSeparate);
        _straightAlphaBlendActive = false;
    }

    /// <summary>
    /// Subtracts an already-premultiplied source color from the destination and keeps the destination
    /// alpha: the composite of a baked render target whose container uses Subtract (#8263).
    /// </summary>
    public void BeginBlendModeSubtractPremultiplied()
    {
        Bank();
        Rlgl.SetBlendFactorsSeparate(GlOne, GlOne, GlZero, GlOne, GlFuncReverseSubtract, GlFuncAdd);
        NativeBeginBlendMode(BlendMode.CustomSeparate);
        _straightAlphaBlendActive = false;
    }

    /// <summary>
    /// Counted wrapper for <see cref="Raylib.EndBlendMode"/>. While a render-target bake is active
    /// (see <see cref="BeginRenderTargetBlend"/>) this re-establishes the premultiply pass rather
    /// than resetting to straight alpha, so mid-bake blend toggles don't leak into later siblings.
    /// </summary>
    public void EndBlendMode()
    {
        if (_active && !_renderTargetBlendActive && _straightAlphaBlendActive)
        {
            // Nothing to restore, so no native call and nothing to bank.
            return;
        }

        Bank();
        if (_renderTargetBlendActive)
        {
            ApplyRenderTargetBlend();
        }
        else
        {
            NativeEndBlendMode();
            _straightAlphaBlendActive = true;
        }
    }

    private void ApplyRenderTargetBlend()
    {
        Rlgl.SetBlendFactorsSeparate(
            GlSrcAlpha, GlOneMinusSrcAlpha, GlOne, GlOneMinusSrcAlpha, GlFuncAdd, GlFuncAdd);
        NativeBeginBlendMode(BlendMode.CustomSeparate);
    }

    /// <summary>Counted wrapper for <see cref="Raylib.BeginTextureMode"/>.</summary>
    public void BeginTextureMode(RenderTexture2D target)
    {
        Bank();
        Raylib.BeginTextureMode(target);
    }

    /// <summary>Counted wrapper for <see cref="Raylib.EndTextureMode"/>.</summary>
    public void EndTextureMode()
    {
        Bank();
        Raylib.EndTextureMode();
    }

    /// <summary>Counted wrapper for <see cref="Raylib.BeginShaderMode"/>.</summary>
    public void BeginShaderMode(Shader shader)
    {
        Bank();
        Raylib.BeginShaderMode(shader);
    }

    /// <summary>Counted wrapper for <see cref="Raylib.EndShaderMode"/>.</summary>
    public void EndShaderMode()
    {
        Bank();
        Raylib.EndShaderMode();
    }

    /// <summary>
    /// Banks the draw calls accumulated since the last flush, then ends the pass and restores
    /// raylib's default batch. Call after the last draw of the pass.
    /// </summary>
    public void EndPass()
    {
        if (!_active)
        {
            return;
        }

        Bank();
        Rlgl.SetRenderBatchActive(null);
        _active = false;
        _statistics = null;
    }

    /// <summary>
    /// Counts the draw-call slots raylib filled since the previous flush and adds them to the
    /// active statistics. Must be called immediately before any raylib state change that flushes
    /// the batch (scissor/blend/render-target/shader/mode). No-op when counting is inactive.
    /// </summary>
    public void Bank()
    {
        if (!_active)
        {
            return;
        }

        int drawCounter = _batch->DrawCounter;
        int realDrawCalls = 0;
        for (int i = 0; i < drawCounter; i++)
        {
            // rlDrawRenderBatch only emits slots with vertices, and zeroes every slot's vertex
            // count on flush — so non-empty slots in [0, DrawCounter) are exactly the GPU draws
            // for this segment, with no stale or empty-segment overcount.
            if (_batch->Draws[i].VertexCount > 0)
            {
                realDrawCalls++;
            }
        }

        _statistics?.AddDrawCalls(realDrawCalls);
    }

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        // LoadRenderBatch allocates GL vertex buffers, so it requires an initialized window. If the
        // window isn't ready yet, leave counting disabled for this pass and retry next frame.
        if (!Raylib.IsWindowReady())
        {
            return;
        }

        _batchStorage = new RenderBatch[1];
        _pinHandle = GCHandle.Alloc(_batchStorage, GCHandleType.Pinned);
        _batch = (RenderBatch*)_pinHandle.AddrOfPinnedObject();
        *_batch = Rlgl.LoadRenderBatch(DefaultBatchBuffers, DefaultBatchBufferElements);
        _initialized = true;
    }
}
