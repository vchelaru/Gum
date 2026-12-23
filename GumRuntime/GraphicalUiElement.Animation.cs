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
using System.Threading;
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

    #region AnimationChain 

#if !FRB
    /// <summary>
    /// Updates the current animation state based on the elapsed time.
    /// </summary>
    /// <param name="secondDifference">The time elapsed since the last update, in seconds.</param>
    private void RunAnimation(double secondDifference)
    {
        // Not created here: an element nobody has played an animation on has nothing to run.
        _animationController?.Update(secondDifference, this);
    }
#endif

    /// <summary>
    /// Advances state animations, AnimationChain (.achx) animation and per-frame Forms activity on this and all
    /// children recursively. This is typically called on the top-level object (usually Screen) when Gum is running
    /// in a game. A hidden element (or one under a hidden ancestor) still runs its state animations, so an
    /// animation can show it again, but skips AnimationChain frames and Forms activity.
    /// </summary>
    public void AnimateSelf(double secondDifference) => AnimateSelf(secondDifference, isAncestorHidden: false);

    void AnimateSelf(double secondDifference, bool isAncestorHidden)
    {
        var asSprite = mContainedObjectAsIpso as ITextureCoordinate;
        var asAnimatable = mContainedObjectAsIpso as IAnimatable;
        //////////////////Early Out/////////////////////
        // A Screen has no contained IVisible, so IsHiddenForCaches is false for it and it is always walked.
        bool isHidden = isAncestorHidden || IsHiddenForCaches;
#if FRB
        // FRB has no state animations, so a hidden subtree has nothing to do.
        if (isHidden)
        {
            _isIdleWhileHidden = true;
            return;
        }
#endif
        if (IsIdleUnder(isAncestorHidden))
        {
            return;
        }
        ////////////////End Early Out///////////////////

        int invalidationCountAtStart = Volatile.Read(ref s_invalidationCount);
        bool isSelfIdle = true;
#if !FRB
        RunAnimation(secondDifference);
        isSelfIdle = _animationController?.IsPlaying != true;
        // The animation may have shown or hidden this element.
        isHidden = isAncestorHidden || IsHiddenForCaches;
#endif

        if (!isHidden)
        {
            isSelfIdle &= AnimateChainAndActivity(secondDifference, asSprite, asAnimatable);
        }

        bool areChildrenIdle;
        if (mContainedObjectAsIpso != null)
        {
            areChildrenIdle = AnimateEach(Children, secondDifference, parentlessOnly: false, isHidden);
        }
        else
        {
            // With no renderable (a code-only element built without one), Children is the empty fallback, so the
            // held instances are reached through mWhatThisContains. Only the parentless ones: the rest
            // are reached through their parent's Children.
            AnimateEach(mWhatThisContains, secondDifference, parentlessOnly: true, isHidden);
            // That list can be changed directly (generated code adds to it) with nothing to invalidate,
            // so this element is always walked. The elements it holds still skip themselves.
            areChildrenIdle = false;
        }

        // An invalidation during the walk (an event handler playing an animation or adding a child)
        // can make the result above stale, so the element is only marked when none happened.
        if (isSelfIdle && areChildrenIdle && Volatile.Read(ref s_invalidationCount) == invalidationCountAtStart)
        {
            if (isHidden)
            {
                _isIdleWhileHidden = true;
            }
            else
            {
                _isIdle = true;
            }
        }
    }

    // Advances this element's AnimationChain and Forms activity. Returns whether neither has work left.
    bool AnimateChainAndActivity(double secondDifference, ITextureCoordinate? asSprite, IAnimatable? asAnimatable)
    {
        bool isSelfIdle = true;

        var trimmedSource = asSprite as ITrimmedFrameSource;
        bool wasTrimmed = false;
        FrameTrim trimBefore = default;
        if (trimmedSource != null)
        {
            wasTrimmed = trimmedSource.TryGetFrameTrim(out trimBefore);
        }

        var didSpriteUpdate = asAnimatable?.AnimateSelf(secondDifference) ?? false;

        if (didSpriteUpdate)
        {
            // update this texture coordinates:

            UpdateTextureValuesFrom(asSprite!);

            // Layout reads a trimmed frame's original size, which no texture setter reports when two frames share
            // a packed region, so the next layout above must not place this subtree as clean.
            if (trimmedSource != null && HasFrameTrimChanged(trimmedSource, wasTrimmed, trimBefore))
            {
                MarkLayoutInputChanged();
            }
        }

        // Only a renderable that reports its AnimationChain playback flag can be skipped. Any other
        // IAnimatable might have work at any time without telling Gum.
        if (asAnimatable != null && !(asAnimatable is IAnimationChainRenderable { IsChainAnimationEnabled: false }))
        {
            isSelfIdle = false;
        }

#if !FRB
        if (this is InteractiveGue interactive
            && interactive.FormsControlAsObject is IUpdateEveryFrame updatable)
        {
            updatable.Activity(secondDifference);
            if (updatable.IsActivityNeeded)
            {
                isSelfIdle = false;
            }
        }
#endif
        return isSelfIdle;
    }

    /// <summary>
    /// Calls <see cref="AnimateSelf(double)"/> on each element in <paramref name="elements"/>, in order.
    /// Animation event handlers (such as AnimationChainFinished) may add or remove elements in the
    /// list while it runs: every element still in the list that was not yet animated advances exactly
    /// once, and no element advances twice. This is the loop Gum uses for an element's children and
    /// for the roots passed to GumService.Update.
    /// </summary>
    /// <param name="elements">The elements to animate.</param>
    /// <param name="secondDifference">The number of seconds to advance animations.</param>
    public static void AnimateEach(IList<GraphicalUiElement> elements, double secondDifference) =>
        AnimateEach(elements, secondDifference, parentlessOnly: false, isAncestorHidden: false);

    // Returns whether every element it walked ended up with nothing left to animate.
    static bool AnimateEach(IList<GraphicalUiElement> elements, double secondDifference, bool parentlessOnly, bool isAncestorHidden)
    {
        bool areAllIdle = true;
        for (int i = 0; i < elements.Count; i++)
        {
            GraphicalUiElement element = elements[i];
            if (parentlessOnly && element.Parent != null)
            {
                continue;
            }
            GraphicalUiElement? next = i + 1 < elements.Count ? elements[i + 1] : null;
            element.AnimateSelf(secondDifference, isAncestorHidden);
            if (!element.IsIdleUnder(isAncestorHidden))
            {
                areAllIdle = false;
            }
            i = GetIndexToResumeAfter(elements, element, next, i);
        }
        return areAllIdle;
    }

    // Returns where element now sits in elements after it was processed at index, so a loop
    // continuing from there visits each remaining element once even if the list changed meanwhile.
    // If element was removed, returns the index just before next (the element that followed it).
    static int GetIndexToResumeAfter(IList<GraphicalUiElement> elements, GraphicalUiElement element, GraphicalUiElement? next, int index)
    {
        if (index < elements.Count && ReferenceEquals(elements[index], element))
        {
            return index;
        }
        int found = IndexOfReference(elements, element);
        if (found >= 0)
        {
            return found;
        }
        if (next == null)
        {
            // The removed element was last when it was processed.
            return elements.Count - 1;
        }
        found = IndexOfReference(elements, next);
        if (found >= 0)
        {
            return found - 1;
        }
        return System.Math.Min(index, elements.Count) - 1;
    }

    static int IndexOfReference(IList<GraphicalUiElement> elements, GraphicalUiElement element)
    {
        for (int i = 0; i < elements.Count; i++)
        {
            if (ReferenceEquals(elements[i], element))
            {
                return i;
            }
        }
        return -1;
    }

    static bool HasFrameTrimChanged(ITrimmedFrameSource source, bool wasTrimmed, FrameTrim before)
    {
        bool isTrimmed = source.TryGetFrameTrim(out FrameTrim after);
        if (isTrimmed != wasTrimmed)
        {
            return true;
        }
        return isTrimmed &&
            (after.OriginalWidth != before.OriginalWidth || after.OriginalHeight != before.OriginalHeight);
    }

    /// <summary>
    /// Runs <paramref name="change"/>, which may show another animation frame on the contained renderable, copies
    /// that frame's source rectangle to the texture values layout reads, and lays this out once if a size its units
    /// read changed. Two frames can have the same source rectangle and still differ in texture or untrimmed size,
    /// which no texture value reports.
    /// </summary>
    /// <param name="state">Passed to <paramref name="change"/>, so a static lambda can be used.</param>
    /// <param name="change">Applies the change, and returns whether a frame was applied.</param>
    protected internal void ChangeAnimationFrame<TState>(TState state, Func<TState, bool> change)
    {
        ITrimmedFrameSource? trimmedSource = mContainedObjectAsIpso as ITrimmedFrameSource;
        FrameTrim trimBefore = default;
        bool wasTrimmed = trimmedSource != null && trimmedSource.TryGetFrameTrim(out trimBefore);
        RenderableMeasurement before = MeasureRenderable();

        // Suspended so the texture values and the size share one layout.
        bool wasSuspended = mIsLayoutSuspended;
        mIsLayoutSuspended = true;
        try
        {
            if (change(state) && mContainedObjectAsIpso is ITextureCoordinate textureCoordinate)
            {
                UpdateTextureValuesFrom(textureCoordinate);
            }

            bool didTrimChange = trimmedSource != null && HasFrameTrimChanged(trimmedSource, wasTrimmed, trimBefore);
            if (DoesLayoutReadChangedMeasurement(before) || (didTrimChange && IsSizedOrPlacedFromTexture()))
            {
                UpdateLayout();
            }
        }
        finally
        {
            mIsLayoutSuspended = wasSuspended;
        }

        if (!wasSuspended)
        {
            ResumeLayout();
        }
    }

    public void UpdateTextureValuesFrom(ITextureCoordinate asSprite)
    {
        // suspend layouts while we do this so that previou values don't apply:
        var isSuspended = this.IsLayoutSuspended;
        this.SuspendLayout();

        try
        {
            // The AnimationChain (source file) could get set before the name desired name is set, so tolerate 
            // if there's a missing source rectangle:
            if (asSprite.SourceRectangle != null)
            {
                this.TextureLeft = asSprite.SourceRectangle.Value.Left;
                this.TextureWidth = asSprite.SourceRectangle.Value.Width;

                this.TextureTop = asSprite.SourceRectangle.Value.Top;
                this.TextureHeight = asSprite.SourceRectangle.Value.Height;
            }

            this.FlipHorizontal = asSprite.FlipHorizontal;

            if (this.TextureAddress == TextureAddress.EntireTexture)
            {
                this.TextureAddress = TextureAddress.Custom; // If it's not custom, then the animation chain won't apply. I think we should force this.
            }
        }
        catch
        {
            // Lift the suspension without flushing: the element must not stay suspended, and a flush
            // would run layout while the exception unwinds.
            if (isSuspended == false)
            {
                mIsLayoutSuspended = false;
            }
            throw;
        }

        if (isSuspended == false)
        {
            this.ResumeLayout();
        }
    }

#endregion
}
