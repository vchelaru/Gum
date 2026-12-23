using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using BlendState = Gum.BlendState;
using Vector2 = System.Numerics.Vector2;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;

namespace RenderingLibrary.Graphics
{

    public struct StateChangeInfo
    {
        public Texture2D? Texture;
        public SpriteFont? SpriteFont;
        public object? ObjectRequestingChange;
    }

    public enum BeginType
    {
        Begin,
        Push
    }

    #region BeginParameters class

    public struct BeginParameters
    {
        public bool IsDefault
        {
            get;
            set;
        }

        public SpriteSortMode SortMode { get; set; }
        public BlendState? BlendState { get; set; }
        public SamplerState SamplerState { get; set; }
        public DepthStencilState DepthStencilState { get; set; }
        public RasterizerState RasterizerState { get; set; }
        public Effect? Effect { get; set; }
        public Microsoft.Xna.Framework.Matrix TransformMatrix { get; set; }
        public Rectangle ScissorRectangle { get; set; }

        public object? ObjectChangingState { get; set; }

        /// <summary>
        /// A list of changes that happened with these same parameters which required changing either the Texture or SpriteFont.
        /// If this list is empty, no items were drawn with a Texture/SpriteFont. If any items were drawn, at least one item is
        /// present in this list.
        /// </summary>
        public StateChangeInfoList ChangeRecord
        {
            get; set;
        }

        public SpriteFont SpriteFont { get; set; }

        public BeginParameters Clone()
        {
            return (BeginParameters)this.MemberwiseClone();
        }

        public override string ToString()
        {
            if(ObjectChangingState != null)
            {
                if(ChangeRecord.Count == 0)
                {
                    return $"By {ObjectChangingState}";
                }
                else
                {
                    return $"By {ObjectChangingState} w/ {ChangeRecord.Count} Textures set(s)";
                }
            }
            else
            {
                return $"Begin w/ {ChangeRecord.Count} Textures set(s)";
            }
        }
    }

    #endregion

    public class SpriteBatchStack
    {
        // Per-instance, and recycled only when the frame's draw-state records are discarded
        // (ClearPerformanceRecordingVariables). The records hold these lists by reference, so recycling
        // earlier (per layer or per Begin/End cycle) made later begins reuse and Clear() lists that
        // earlier records still pointed to, which broke DrawStateSummary.TextureSetCount (#6841).
        StateChangeInfoListPool StateChangeInfoListPool = new StateChangeInfoListPool();

        // A host that never reaches a frame boundary (Draw(Layer) or Begin/End without advancing
        // Activity) never discards the records, so the records and their pooled lists would grow for
        // the life of the process. Past this many, the oldest half is dropped: the frame summary then
        // describes only the most recent begins. Far above any real frame.
        const int MaxRecordedBeginsPerFrame = 65536;

        // True once currentParameters is in beginParametersUsedThisFrame, so End() followed by the next
        // Replace/Pop/LastFrameDrawStates does not record the same begin again.
        bool currentParametersRecorded;

        public enum SpriteBatchBeginEndState
        {
            Ended,
            Began
        }


        #region Fields

        SpriteBatchBeginEndState beginEndState;

        public SpriteBatchBeginEndState BeginEndState => beginEndState;

        List<BeginParameters> beginParametersUsedThisFrame = new List<BeginParameters>();

        List<BeginParameters?> mStateStack = new List<BeginParameters?>();
        BeginParameters? currentParameters;
        public BeginParameters? CurrentParameters => currentParameters;
        #endregion

        #region Properties

        public SpriteBatch SpriteBatch
        {
            get;
            private set;
        }

        public GraphicsDevice GraphicsDevice
        {
            get
            {
                return SpriteBatch.GraphicsDevice;
            }
        }

        public List<BeginParameters> LastFrameDrawStates
        {
            get
            {
                List<BeginParameters> toReturn = new List<BeginParameters>();

                toReturn.AddRange(beginParametersUsedThisFrame);

                // The last parameters used for draw will not be part of beginParametersUsedThisFrame, so add it here:
                if (currentParameters != null && !currentParametersRecorded)
                {
                    toReturn.Add(currentParameters.Value);
                }

                return toReturn;
            }
        }

        public int StackCount => mStateStack.Count;

        #endregion

        public SpriteBatchStack(GraphicsDevice graphicsDevice)
        {
            SpriteBatch = new SpriteBatch(graphicsDevice);
            lock (_stacks)
            {
                _stacks.RemoveAll(reference => !reference.TryGetTarget(out _));
                _stacks.Add(new WeakReference<SpriteBatchStack>(this));
            }
        }

        // Every live stack, so a texture can wait for all batches that may have queued it.
        static readonly List<WeakReference<SpriteBatchStack>> _stacks = new List<WeakReference<SpriteBatchStack>>();

        // Guarded by _stacks.
        static readonly List<PendingDispose> _pendingDisposes = new List<PendingDispose>();

        // How many times this stack's queued sprites were drawn.
        long _flushCount;

        sealed class PendingDispose
        {
            public PendingDispose(IDisposable resource)
            {
                Resource = resource;
                OpenBatches = new List<(WeakReference<SpriteBatchStack> Stack, long FlushCount)>();
            }

            public IDisposable Resource { get; }
            public List<(WeakReference<SpriteBatchStack> Stack, long FlushCount)> OpenBatches { get; }
        }

        /// <summary>
        /// Disposes a texture or font that nothing will draw with from now on. A batch that is open now may have
        /// queued sprites that use it, so then it is disposed once every such batch has been drawn.
        /// </summary>
        internal static void DisposeWhenFlushed(IDisposable resource)
        {
            lock (_stacks)
            {
                PendingDispose pending = new PendingDispose(resource);
                foreach (WeakReference<SpriteBatchStack> reference in _stacks)
                {
                    if (reference.TryGetTarget(out SpriteBatchStack? stack) && stack.beginEndState == SpriteBatchBeginEndState.Began)
                    {
                        pending.OpenBatches.Add((reference, stack._flushCount));
                    }
                }
                if (pending.OpenBatches.Count > 0)
                {
                    _pendingDisposes.Add(pending);
                    return;
                }
            }
            resource.Dispose();
        }

        // Draws the queued sprites. Every End goes through here, so waiting resources are freed after it.
        void EndSpriteBatch()
        {
            SpriteBatch.End();
            beginEndState = SpriteBatchBeginEndState.Ended;
            _flushCount++;

            lock (_stacks)
            {
                for (int i = _pendingDisposes.Count - 1; i >= 0; i--)
                {
                    PendingDispose pending = _pendingDisposes[i];
                    pending.OpenBatches.RemoveAll(batch =>
                        !batch.Stack.TryGetTarget(out SpriteBatchStack? stack) || stack._flushCount != batch.FlushCount);
                    if (pending.OpenBatches.Count == 0)
                    {
                        _pendingDisposes.RemoveAt(i);
                        pending.Resource.Dispose();
                    }
                }
            }
        }

        /// <summary>
        /// Flushes the currently-open SpriteBatch — drawing its queued sprites with the effect's
        /// <b>current</b> state — without touching the parameter stack or <see cref="currentParameters"/>.
        /// Call this before mutating a shared <see cref="Effect"/>'s state (e.g. BasicEffect fog for
        /// ColorTextureAlpha, or View/Projection) so a still-pending Deferred batch is drawn with the
        /// state it was queued under, not the incoming one. Without it, the subsequent
        /// <see cref="ReplaceRenderStates"/> flush would apply the just-mutated shared effect to the
        /// previous batch's sprites (the ColorTextureAlpha whole-frame fog leak, #3486). A no-op when
        /// no batch is open; the following <see cref="ReplaceRenderStates"/> then simply re-begins.
        /// </summary>
        public void FlushIfBegan()
        {
            if (beginEndState == SpriteBatchBeginEndState.Began)
            {
                EndSpriteBatch();
            }
        }

        public void Begin(bool createNewParameters = true)
        {
            if(createNewParameters)
            {
                RecordCurrentParameters();
                var beginParams = new BeginParameters();
                beginParams.ChangeRecord = StateChangeInfoListPool.GetNextAvailable();
                beginParams.ChangeRecord.Clear();

                beginParams.IsDefault = true;
                currentParameters = beginParams;
                currentParametersRecorded = false;
            }

            if (beginEndState == SpriteBatchBeginEndState.Began)
            {
                EndSpriteBatch();
            }

            beginEndState = SpriteBatchBeginEndState.Began;

            // When re-beginning in place (createNewParameters=false), restore the active
            // BeginParameters - scissor rect, rasterizer, blend, sampler, transform.
            // SpriteBatch.Begin() with no args uses MonoGame defaults (notably
            // RasterizerState.CullCounterClockwise which disables scissor), which silently
            // drops clip state set by the most recent ReplaceRenderStates / PushRenderStates.
            // This is the path SpriteBatchRenderableBase.StartBatch hits whenever the
            // BatchOrchestrator transitions back to SpriteBatch after a custom batch -
            // e.g. text after Apos.Shapes children inside a ClipsChildren container.
            if (!createNewParameters && currentParameters.HasValue)
            {
                var p = currentParameters.Value;
                SpriteBatch.GraphicsDevice.ScissorRectangle = p.ScissorRectangle.ToXNA();
                SpriteBatch.GraphicsDevice.RasterizerState =
                    p.RasterizerState ?? RasterizerState.CullCounterClockwise;
                SpriteBatch.Begin(p.SortMode,
                    p.BlendState.ToXNA(),
                    p.SamplerState, p.DepthStencilState, p.RasterizerState, p.Effect, p.TransformMatrix);
            }
            else
            {
                SpriteBatch.Begin();
            }
        }

        public void PushRenderStates(SpriteSortMode sortMode,
            BlendState? blendState, SamplerState samplerState,
            DepthStencilState depthStencilState, RasterizerState rasterizerState, Effect? effect,
            Microsoft.Xna.Framework.Matrix transformMatrix, Rectangle scissorRectangle,
            object? objectChangingState)
        {

            mStateStack.Add(currentParameters);

            // begin will end 
            ReplaceRenderStates(
                sortMode, blendState, samplerState, depthStencilState, rasterizerState, effect, transformMatrix, scissorRectangle, objectChangingState);
        }

        public void ForceSetRenderStatesToCurrent()
        {
            if (currentParameters != null)
            {
                ReplaceRenderStates(currentParameters.Value.SortMode,
                    currentParameters.Value.BlendState,
                    currentParameters.Value.SamplerState,
                    currentParameters.Value.DepthStencilState,
                    currentParameters.Value.RasterizerState,
                    currentParameters.Value.Effect,
                    currentParameters.Value.TransformMatrix,
                    currentParameters.Value.ScissorRectangle,
                    currentParameters.Value.ObjectChangingState);
            }
        }

        /// <summary>
        /// Ends the batch and begins it again with the current parameters, except for the blend and
        /// depth/stencil state. Does nothing when no parameters are active.
        /// </summary>
        public void ReplaceBlendAndDepthStencilState(BlendState? blendState, DepthStencilState depthStencilState)
        {
            if (currentParameters != null)
            {
                BeginParameters p = currentParameters.Value;
                ReplaceRenderStates(p.SortMode, blendState, p.SamplerState, depthStencilState, p.RasterizerState,
                    p.Effect, p.TransformMatrix, p.ScissorRectangle, p.ObjectChangingState);
            }
        }

        public void ReplaceRenderStates(SpriteSortMode sortMode,
            BlendState? blendState,
            SamplerState samplerState,
            DepthStencilState depthStencilState, RasterizerState rasterizerState,
            Effect? effect, Microsoft.Xna.Framework.Matrix transformMatrix,
            Rectangle scissorRectangle,
            object? objectChangingState)
        {
            bool isNewRender = currentParameters.HasValue == false;

            var newParameters = new BeginParameters();
            newParameters.ChangeRecord = StateChangeInfoListPool.GetNextAvailable();
            newParameters.ChangeRecord.Clear();

            newParameters.SortMode = sortMode;
            newParameters.BlendState = blendState;
            newParameters.SamplerState = samplerState;
            newParameters.DepthStencilState = depthStencilState;
            newParameters.RasterizerState = rasterizerState;
            newParameters.Effect = effect;
            newParameters.TransformMatrix = transformMatrix;
            newParameters.ObjectChangingState = objectChangingState;

            try
            {
                newParameters.ScissorRectangle = scissorRectangle;
            }
            catch (Exception e)
            {
                throw new Exception("Could not set scissor rectangle to:" + scissorRectangle.ToString(), e);
            }
            RecordCurrentParameters();

            currentParameters = newParameters;
            currentParametersRecorded = false;

            if (beginEndState == SpriteBatchBeginEndState.Began)
            {
                EndSpriteBatch();
            }

            try
            {
                SpriteBatch.GraphicsDevice.ScissorRectangle = scissorRectangle.ToXNA();
            }
            catch (Exception e)
            {
                throw new Exception("Error trying to set scissor rectangle:" + scissorRectangle.ToString(), e);
            }
            beginEndState = SpriteBatchBeginEndState.Began;
            // assign here so that any other renderables that rely on scissor rects can use it
            SpriteBatch.GraphicsDevice.RasterizerState = 
                rasterizerState ?? RasterizerState.CullCounterClockwise;
            SpriteBatch.Begin(sortMode,
                blendState.ToXNA(),
                samplerState, depthStencilState, rasterizerState, effect, transformMatrix);

        }

        internal void Draw(Texture2D texture2D, Rectangle destinationRectangle, Rectangle sourceRectangle, Color color, object objectRequestingChange)
        {
            AdjustCurrentParametersDrawCall(texture2D, null, objectRequestingChange);

            var xnaColor = color.ToXNA();

            SpriteBatch.Draw(texture2D, destinationRectangle.ToXNA(), sourceRectangle.ToXNA(), xnaColor);
        }

        internal void Draw(Texture2D texture2D, Rectangle destinationRectangle, Rectangle? sourceRectangle, Color color, float rotationInRadians, Vector2 origin, SpriteEffects effects, int layerDepth, object objectRequestingChange)
        {
            AdjustCurrentParametersDrawCall(texture2D, null, objectRequestingChange);


            SpriteBatch.Draw(texture2D, destinationRectangle.ToXNA(), sourceRectangle?.ToXNA(), color.ToXNA(), rotationInRadians, origin.ToXNA(), effects, layerDepth);
        }

        internal void Draw(Texture2D texture2D, Vector2 position, Rectangle? sourceRectangle, Color color, float rotationInRadians, Vector2 origin, Vector2 scale, SpriteEffects effects, float depth, object objectRequestingChange)
        {
            AdjustCurrentParametersDrawCall(texture2D, null, objectRequestingChange);

            SpriteBatch.Draw(texture2D, position.ToXNA(), sourceRectangle?.ToXNA(), color.ToXNA(), rotationInRadians, origin.ToXNA(), scale.ToXNA(), effects, depth);
        }

        internal void DrawString(SpriteFont font, string line, Vector2 offset, Color color, object objectRequestingChange)
        {
            AdjustCurrentParametersDrawCall(null, font, objectRequestingChange);

            SpriteBatch.DrawString(font, line, offset.ToXNA(), color.ToXNA());
        }

        private void AdjustCurrentParametersDrawCall(Texture2D? texture, SpriteFont? spriteFont, object? objectRequestingChange)
        {
            // Draw calls only happen between Begin and End, which set currentParameters.
            var paramsValue = currentParameters!.Value;

            bool shouldRecordChange = paramsValue.ChangeRecord.Count == 0;

            if (!shouldRecordChange)
            {
                var last = paramsValue.ChangeRecord.Last();

                shouldRecordChange = last.Texture != texture || last.SpriteFont != spriteFont;
            }

            if (shouldRecordChange)
            {
                var newChange = new StateChangeInfo();
                newChange.Texture = texture;
                newChange.SpriteFont = spriteFont;
                newChange.ObjectRequestingChange = objectRequestingChange;

                paramsValue.ChangeRecord.Add(newChange);
                currentParameters = paramsValue;
            }
        }

        //void TryEnd()
        //{
        //    if (currentParameters != null)
        //    {
        //        End();
        //    }
        //}

        internal void End()
        {

            if (currentParameters != null)
            {
                RecordCurrentParameters();

                if (beginEndState == SpriteBatchBeginEndState.Began)
                {
                    EndSpriteBatch();
                }
            }
            else
            {

                if (beginEndState == SpriteBatchBeginEndState.Began)
                {
                    EndSpriteBatch();

                }
            }
        }

        internal const string EndWithoutBeginMessage =
            "End was called without a matching Begin. You must call Begin before calling End.";

        public void PopRenderStates()
        {
            if (mStateStack.Count == 0)
            {
                throw new InvalidOperationException(EndWithoutBeginMessage);
            }

            var parameters = mStateStack.Last();
            mStateStack.RemoveAt(mStateStack.Count - 1);


            if (parameters.HasValue)
            {
                ReplaceRenderStates(parameters.Value.SortMode, parameters.Value.BlendState,
                    parameters.Value.SamplerState, parameters.Value.DepthStencilState,
                    parameters.Value.RasterizerState, parameters.Value.Effect,
                    parameters.Value.TransformMatrix, parameters.Value.ScissorRectangle, null);
            }
            else
            {
                RecordCurrentParameters();
                // this is the end
                currentParameters = null;
                currentParametersRecorded = false;
                End();
            }
        }

        /// <summary>
        /// Removes the entry added by the most recent <see cref="PushRenderStates"/> without applying
        /// it — no <see cref="ReplaceRenderStates"/> / <see cref="End"/> side-effects. On NET8+ the
        /// outer per-layer push in <c>Renderer.RenderLayer</c> is not balanced by the full
        /// <see cref="PopRenderStates"/> (that pop's <see cref="End"/> is handled by the frame-level
        /// ForceEnd instead), so this keeps <see cref="StackCount"/> from growing one entry per layer
        /// per frame — the leak on the per-layer Draw paths that never run the per-frame reset (#3515).
        /// A no-op when the stack is empty.
        /// </summary>
        public void RemoveLastStateStackEntry()
        {
            if (mStateStack.Count > 0)
            {
                mStateStack.RemoveAt(mStateStack.Count - 1);
            }
        }

        private void RecordCurrentParameters()
        {
            if (currentParameters != null && !currentParametersRecorded)
            {
                if (beginParametersUsedThisFrame.Count >= MaxRecordedBeginsPerFrame)
                {
                    beginParametersUsedThisFrame.RemoveRange(0, beginParametersUsedThisFrame.Count / 2);
                    // The kept records still hold lists from the old pool; a fresh pool hands out new
                    // lists, so nothing is reused while a record points at it.
                    StateChangeInfoListPool = new StateChangeInfoListPool();
                }
                beginParametersUsedThisFrame.Add(currentParameters.Value);
                currentParametersRecorded = true;
            }
        }

        internal void ClearPerformanceRecordingVariables()
        {
            currentParameters = null;
            currentParametersRecorded = false;
            beginParametersUsedThisFrame.Clear();
            // The records are gone, so their change lists can be reused.
            StateChangeInfoListPool.MakeAllUnused();
            // The state stack is per-frame scratch: a balanced frame pushes in RenderLayer's outer
            // BeginSpriteBatch(Push) and pops in the matching EndSpriteBatch. On NET8+ that end-of-layer
            // pop is skipped (RenderLayer relies on the frame-level ForceEnd instead), so without this
            // reset the pushed states accumulate every frame — an unbounded List<BeginParameters?> growth
            // whose amortized backing-array reallocation was the dominant idle Draw allocation (#1934).
            // Clearing here (the per-frame reset, alongside the two lines above) keeps within-frame
            // push/pop behavior intact while discarding the never-popped residue. On NET6 the stack is
            // already empty at frame start, so this is a no-op there.
            mStateStack.Clear();
        }
    }



    public class StateChangeInfoList : List<StateChangeInfo>
    {
        public int Index { get; set; }
        public bool Used { get; set; }
    }

    public class StateChangeInfoListPool : IEnumerable<StateChangeInfoList>
    {
        #region Fields
        List<StateChangeInfoList> mPoolables = new List<StateChangeInfoList>();
        int mNextAvailable = -1;
        #endregion

        public bool HasAnyUnusedItems
        {
            get { return mNextAvailable != -1; }
        }

        #region Methods

        public void AddToPool(StateChangeInfoList poolableToAdd)
        {

            int index = mPoolables.Count;

            if (mNextAvailable == -1)
            {
                mNextAvailable = index;
            }

            mPoolables.Add(poolableToAdd);
            poolableToAdd.Index = index;
            poolableToAdd.Used = false;
        }
        
        public StateChangeInfoList GetNextAvailable()
        {
            StateChangeInfoList returnReference;

            bool createdNewInstance = false;
            if (mNextAvailable == -1)
            {
                returnReference = new StateChangeInfoList();
                mPoolables.Add(returnReference);
                returnReference.Index = mPoolables.Count - 1;

                createdNewInstance = true;
            }
            else
            {
                returnReference = mPoolables[mNextAvailable];

            }
            returnReference.Used = true;

            // find next available
            int count = mPoolables.Count;

            if(!createdNewInstance)
            {
                mNextAvailable = -1;

                for (int i = returnReference.Index + 1; i < count; i++)
                {
                    var poolable = mPoolables[i];

                    if (poolable.Used == false)
                    {
                        mNextAvailable = i;
                        break;
                    }
                }
            }

            return returnReference;
        }

        public void MakeAllUnused()
        {
            int count = mPoolables.Count;

            for (int i = 0; i < count; i++)
            {
                MakeUnused(mPoolables[i]);
            }
        }

        public void MakeUnused(StateChangeInfoList poolableToMakeUnused)
        {
            if (mNextAvailable == -1 || poolableToMakeUnused.Index < mNextAvailable)
            {
                mNextAvailable = poolableToMakeUnused.Index;
            }

            poolableToMakeUnused.Used = false;
        }

        #endregion


        public IEnumerator<StateChangeInfoList> GetEnumerator()
        {
            return mPoolables.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return mPoolables.GetEnumerator();
        }
    }


}
