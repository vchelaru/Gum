using System;
using Gum.Graphics.Animation;
using RenderingLibrary.Math;

#nullable enable

namespace RenderingLibrary.Graphics.Animation;

/// <summary>
/// Platform-agnostic AnimationChain playback state + tick logic. Renderables
/// (Sprite, NineSlice, ...) compose one of these and subscribe to
/// <see cref="ApplyFrame"/> to translate the current
/// <see cref="AnimationFrame"/> into platform-specific texture / source rect / flip state.
/// </summary>
public class AnimationChainLogic
{
    // Matches the original Sprite behavior: index 0 is active by default so a caller
    // can just assign AnimationChains + Animate and playback works without also
    // setting CurrentChainName. Guards in AnimateSelf / CurrentChain tolerate a
    // null or empty AnimationChains list with this default.
    int _currentChainIndex;
    int _currentFrameIndex;
    double _timeIntoAnimation;
    float _animationSpeed = 1;
    bool _isLooping = true;
    bool _animate;
    bool _justCycled;
    string? _desiredChainName;
    // The chain object last named, so a replaced list holding the same name counts as a new naming.
    AnimationChain? _namedChain;
    AnimationChainList? _chains;

    public AnimationChainList? AnimationChains
    {
        get => _chains;
        set => _chains = value;
    }

    public AnimationChain? CurrentChain =>
        (_currentChainIndex != -1 && _chains != null && _chains.Count > 0 && _currentChainIndex < _chains.Count)
            ? _chains[_currentChainIndex]
            : null;

    /// <summary>
    /// True when a chain name was set and the assigned list has no chain with that name, so nothing plays.
    /// </summary>
    public bool IsNamedChainMissing => !string.IsNullOrEmpty(_desiredChainName) && CurrentChain == null;

    public string? CurrentChainName
    {
        get => CurrentChain?.Name;
        set
        {
            // Matches FlatRedBall: the chain already playing keeps playing, and a different chain
            // restarts at time 0, showing the frame there (the last frame of a Reverse chain).
            if (CurrentChain != null && CurrentChain.Name == value)
            {
                // Naming the chain already playing (even the implicit first one) keeps its
                // playback (time is kept), but the first naming still seeds looping from the chain
                // and applies the frame shown at the current time, as naming a chain always has.
                // A different chain object with the same name (a replaced list) counts as a new naming.
                if (value != _desiredChainName || !ReferenceEquals(CurrentChain, _namedChain))
                {
                    _desiredChainName = value;
                    _namedChain = CurrentChain;
                    _isLooping = CurrentChain.Loop;
                    if (_timeIntoAnimation >= 0)
                    {
                        UpdateFrameBasedOffOfTimeIntoAnimation();
                    }
                    UpdateToCurrentAnimationFrame();
                }
                return;
            }
            _desiredChainName = value;
            _currentChainIndex = -1;
            if (_chains != null && _chains.Count > 0)
            {
                // Only a name that resolves restarts; a missing or empty name leaves time and frame as they were.
                if (ContainsChainNamed(value))
                {
                    _timeIntoAnimation = 0;
                    _currentFrameIndex = 0;
                }
                RefreshCurrentChainToDesiredName();
                if (CurrentChain != null)
                {
                    _namedChain = CurrentChain;
                    _isLooping = CurrentChain.Loop;
                    UpdateFrameBasedOffOfTimeIntoAnimation();
                }
                UpdateToCurrentAnimationFrame();
            }
        }
    }

    /// <summary>
    /// Index of the current frame in the current chain. Setting it moves
    /// <see cref="TimeIntoAnimation"/> to the start of that frame and applies the frame.
    /// When a chain is set, the index is clamped to the chain's frames, so a value past the end
    /// selects the last frame and a negative value selects the first. With no chain set, the
    /// value is stored as given and clamped once a chain is applied.
    /// </summary>
    public int CurrentFrameIndex
    {
        get => _currentFrameIndex;
        set
        {
            AnimationChain? chain = CurrentChain;
            if (chain != null && chain.Count > 0)
            {
                SeekToFrame(chain, value);
            }
            else
            {
                _currentFrameIndex = value;
            }
            UpdateToCurrentAnimationFrame();
        }
    }

    // Clamps the index to the chain and moves the time to the start of that frame, so the
    // index, the time and the frame applied next all agree.
    void SeekToFrame(AnimationChain chain, int frameIndex)
    {
        _currentFrameIndex = System.Math.Clamp(frameIndex, 0, chain.Count - 1);
        double time = 0;
        for (int i = 0; i < _currentFrameIndex; i++)
        {
            time += chain[i].FrameLength;
        }
        if (chain.IsReversed)
        {
            // A mirrored timeline reaches the frame at its end first.
            time = PlaybackTimeline.ToCycleTime(time + chain[_currentFrameIndex].FrameLength, chain.TotalLength, true);
        }
        _timeIntoAnimation = time;
    }

    public float AnimationSpeed { get => _animationSpeed; set => _animationSpeed = value; }

    /// <summary>
    /// Seconds into the current chain. Setting it selects and applies the frame at that time,
    /// wrapping past the end when looping and holding the last frame when not. When a chain is
    /// set, a negative value is clamped to 0 and selects the first frame. With no chain set, the
    /// value is stored as given and clamped once a chain is applied.
    /// </summary>
    public double TimeIntoAnimation
    {
        get => _timeIntoAnimation;
        set
        {
            _timeIntoAnimation = value;
            AnimationChain? chain = CurrentChain;
            if (chain == null || chain.Count == 0)
            {
                return;
            }
            if (value < 0)
            {
                SeekToFrame(chain, 0);
            }
            else
            {
                UpdateFrameBasedOffOfTimeIntoAnimation();
            }
            UpdateToCurrentAnimationFrame();
        }
    }

    public bool Animate
    {
        get => _animate;
        set
        {
            bool didTurnOn = value && !_animate;
            _animate = value;
            if (didTurnOn)
            {
                AnimateEnabled?.Invoke();
            }
        }
    }

    // Raised when Animate turns on. The owning GraphicalUiElement uses it to stop skipping this renderable.
    internal Action? AnimateEnabled;
    public bool IsAnimationChainLooping { get => _isLooping; set => _isLooping = value; }

    /// <summary>
    /// Raised when a looping chain wraps around, from its end back to its start or, when
    /// <see cref="AnimationSpeed"/> is negative, from its start back to its end. A non-looping
    /// chain never raises this event; see <see cref="AnimationChainFinished"/>.
    /// </summary>
    public event Action? AnimationChainCycled;

    /// <summary>
    /// Raised once when a non-looping chain reaches its end and <see cref="Animate"/> becomes
    /// false. Playing forward, the chain stops on its last frame. Playing backward (negative
    /// <see cref="AnimationSpeed"/>), it stops on its first frame. A looping chain never raises
    /// this event; see <see cref="AnimationChainCycled"/>.
    /// </summary>
    public event Action? AnimationChainFinished;

    /// <summary>
    /// Invoked whenever the current frame changes. Subscribers should copy Texture,
    /// source rectangle, and flip flags out of the frame onto their renderable.
    /// </summary>
    public Action<AnimationFrame>? ApplyFrame;

    /// <summary>
    /// Invoked with the keyframe-evaluated color on every update while the current chain has color
    /// keyframes (<see cref="IsColorDrivenByKeyframes"/>), including right after
    /// <see cref="ApplyFrame"/> on a frame change, so a glide changes the color mid-frame. Never
    /// invoked for a chain without color keyframes, whose colors the <see cref="ApplyFrame"/>
    /// subscriber applies from the frame itself.
    /// </summary>
    public Action<KeyframeColor>? ApplyKeyframeColor;

    /// <summary>
    /// Whether the current chain has color keyframes (a color curve, or a skipped color frame), so
    /// its color comes from <see cref="ApplyKeyframeColor"/> instead of from each frame's own
    /// Red/Green/Blue/Alpha. <see cref="ApplyFrame"/> subscribers skip their color step when true.
    /// </summary>
    public bool IsColorDrivenByKeyframes
    {
        get
        {
            AnimationChain? chain = CurrentChain;
            return chain != null && KeyframeEvaluator.HasColorKeyframes(chain);
        }
    }

    /// <summary>
    /// The offset to draw the current frame at, with keyframe interpolation applied. Without offset
    /// keyframes this is exactly the current frame's own RelativeX/RelativeY, read live. (0, 0) with
    /// no chain.
    /// </summary>
    public (float X, float Y) CurrentOffset
    {
        get
        {
            AnimationChain? chain = CurrentChain;
            if (chain == null || _currentFrameIndex < 0 || _currentFrameIndex >= chain.Count)
            {
                return (0f, 0f);
            }
            if (KeyframeEvaluator.HasOffsetKeyframes(chain))
            {
                return KeyframeEvaluator.EvaluateOffset(chain, GlidesAcrossLoop(chain), _currentFrameIndex, ElapsedInCurrentFrame(chain));
            }
            AnimationFrame frame = chain[_currentFrameIndex];
            return (frame.RelativeX, frame.RelativeY);
        }
    }

    /// <summary>
    /// The current frame's trimmed-atlas data, read live like <see cref="CurrentOffset"/>. False with no
    /// chain or when the frame is not trimmed (or only partly).
    /// </summary>
    internal bool TryGetCurrentFrameTrim(out global::RenderingLibrary.Graphics.FrameTrim trim)
    {
        AnimationChain? chain = CurrentChain;
        if (chain != null && _currentFrameIndex >= 0 && _currentFrameIndex < chain.Count)
        {
            return chain[_currentFrameIndex].TryGetTrim(out trim);
        }
        trim = default;
        return false;
    }

    /// <summary>
    /// <see cref="CurrentOffset"/> as a Sprite draws it: rotated by <paramref name="absoluteRotationDegrees"/>
    /// so it follows the sprite's own axes, with Y negated because the animation file is Y-up and
    /// the screen is Y-down.
    /// </summary>
    /// <param name="absoluteRotationDegrees">The sprite's absolute rotation, counter-clockwise.</param>
    public (float X, float Y) GetRenderOffset(float absoluteRotationDegrees)
    {
        (float X, float Y) offset = CurrentOffset;

        if (absoluteRotationDegrees != 0 && (offset.X != 0 || offset.Y != 0))
        {
            double radians = absoluteRotationDegrees * System.Math.PI / 180.0;
            double cos = System.Math.Cos(radians);
            double sin = System.Math.Sin(radians);
            offset = ((float)(offset.X * cos - offset.Y * sin), (float)(offset.X * sin + offset.Y * cos));
        }

        return (offset.X, -offset.Y);
    }

    double ElapsedInCurrentFrame(AnimationChain chain)
    {
        double frameStart = 0;
        for (int i = 0; i < _currentFrameIndex && i < chain.Count; i++)
        {
            frameStart += chain[i].FrameLength;
        }
        double forwardTime = GetTimelinePoint(chain).ForwardTime;
        return System.Math.Clamp(forwardTime - frameStart, 0, chain[System.Math.Min(_currentFrameIndex, chain.Count - 1)].FrameLength);
    }

    // The position on the chain's forward timeline that the current cycle time shows. A looping chain
    // wraps a time past the end of the cycle; a non-looping one holds the end.
    TimelinePoint GetTimelinePoint(AnimationChain chain)
    {
        double cycleLength = PlaybackTimeline.CycleLength(chain.TotalLength, chain.PingPong);
        double cycleTime = _timeIntoAnimation;
        if (_isLooping && cycleLength > 0 && cycleTime >= cycleLength)
        {
            cycleTime %= cycleLength;
        }
        return PlaybackTimeline.Map(cycleTime, chain.TotalLength, chain.PingPong, chain.IsReversed);
    }

    bool GlidesAcrossLoop(AnimationChain chain) => PlaybackTimeline.GlidesAcrossLoop(_isLooping, chain.PingPong);

    void InvokeApplyKeyframeColor(AnimationChain chain)
    {
        if (ApplyKeyframeColor != null && KeyframeEvaluator.HasColorKeyframes(chain))
        {
            ApplyKeyframeColor(KeyframeEvaluator.EvaluateColor(chain, GlidesAcrossLoop(chain), _currentFrameIndex, ElapsedInCurrentFrame(chain)));
        }
    }

    /// <summary>
    /// Returns a copy for a cloned renderable. The copy starts at this playback position (chain,
    /// frame, time, speed, looping, animate) and shares the chain list, but advances on its own.
    /// Its frames go to <paramref name="applyFrame"/> and its keyframe colors to
    /// <paramref name="applyKeyframeColor"/>. <see cref="AnimationChainCycled"/> and
    /// <see cref="AnimationChainFinished"/> subscribers on this instance are not carried over,
    /// since they belong to the source.
    /// </summary>
    public AnimationChainLogic Clone(Action<AnimationFrame>? applyFrame, Action<KeyframeColor>? applyKeyframeColor = null)
    {
        AnimationChainLogic clone = (AnimationChainLogic)MemberwiseClone();
        clone.ApplyFrame = applyFrame;
        clone.ApplyKeyframeColor = applyKeyframeColor;
        clone.AnimationChainCycled = null;
        clone.AnimationChainFinished = null;
        clone.AnimateEnabled = null;
        return clone;
    }

    public bool AnimateSelf(double secondDifference)
    {
        AnimationChain? animationChain = CurrentChain;
        if (!_animate || animationChain == null || animationChain.Count == 0)
        {
            return false;
        }

        int frameBefore = _currentFrameIndex;
        double cycleLength = PlaybackTimeline.CycleLength(animationChain.TotalLength, animationChain.PingPong);
        double advance = secondDifference * _animationSpeed;
        _timeIntoAnimation += advance;
        bool justFinished = false;

        if (_isLooping)
        {
            _timeIntoAnimation = MathFunctions.Loop(_timeIntoAnimation, cycleLength, out _justCycled);
        }
        else
        {
            _justCycled = false;
            if (_timeIntoAnimation < 0)
            {
                // Clamped to the first frame. A negative time stored before a chain was set is
                // also clamped here, but only playing backward finishes the chain.
                _timeIntoAnimation = 0;
                justFinished = advance < 0;
            }
            else if (_timeIntoAnimation >= cycleLength)
            {
                _timeIntoAnimation = cycleLength;
                justFinished = true;
            }
        }

        if (_justCycled)
        {
            AnimationChainCycled?.Invoke();
        }

        if (justFinished)
        {
            _animate = false;
        }

        UpdateFrameBasedOffOfTimeIntoAnimation();

        bool didApplyFrame = _currentFrameIndex != frameBefore && UpdateToCurrentAnimationFrame();
        if (!didApplyFrame)
        {
            // A glide changes the color between frame changes; a frame change already applied it.
            InvokeApplyKeyframeColor(animationChain);
        }

        if (justFinished)
        {
            AnimationChainFinished?.Invoke();
        }

        return didApplyFrame;
    }

    /// <summary>
    /// Applies the current frame. If the index or time is outside the current chain (the chain
    /// changed to a shorter one, or they were set before a chain was), they are first clamped to
    /// it as <see cref="CurrentFrameIndex"/> does.
    /// </summary>
    public bool UpdateToCurrentAnimationFrame()
    {
        AnimationChain? chain = CurrentChain;
        if (chain == null || chain.Count == 0)
        {
            return false;
        }

        if (_currentFrameIndex < 0 || _currentFrameIndex >= chain.Count || _timeIntoAnimation < 0)
        {
            SeekToFrame(chain, _currentFrameIndex);
        }
        ApplyFrame?.Invoke(chain[_currentFrameIndex]);
        InvokeApplyKeyframeColor(chain);
        return true;
    }

    void UpdateFrameBasedOffOfTimeIntoAnimation()
    {
        if (_timeIntoAnimation < 0)
        {
            throw new ArgumentException("The timeIntoAnimation argument must be 0 or positive");
        }
        AnimationChain? chain = CurrentChain;
        if (chain == null || chain.Count == 0 || chain.TotalLength == 0)
        {
            return;
        }

        TimelinePoint point = GetTimelinePoint(chain);
        // On a frame boundary the frame being entered shows: the later one going forward, the
        // earlier one going backward. The end of the timeline is the last frame going forward and
        // the first going backward.
        double frameEnd = 0;
        int frameIndex = chain.Count - 1;
        for (int i = 0; i < chain.Count; i++)
        {
            frameEnd += chain[i].FrameLength;
            if (point.IsBackward ? point.ForwardTime <= frameEnd : point.ForwardTime < frameEnd)
            {
                frameIndex = i;
                break;
            }
        }
        _currentFrameIndex = frameIndex;
    }

    bool ContainsChainNamed(string? name)
    {
        if (_chains == null)
        {
            return false;
        }
        for (int i = 0; i < _chains.Count; i++)
        {
            if (_chains[i].Name == name)
            {
                return true;
            }
        }
        return false;
    }

    public void RefreshCurrentChainToDesiredName()
    {
        if (_chains == null)
        {
            _currentChainIndex = -1;
            return;
        }
        for (int i = 0; i < _chains.Count; i++)
        {
            if (_chains[i].Name == _desiredChainName)
            {
                bool isNewlyResolved = _currentChainIndex != i;
                _currentChainIndex = i;
                if (isNewlyResolved)
                {
                    // A chain resolved after its name was set shows the frame at the current time,
                    // as a restart does (the last frame of a Reverse chain at time 0).
                    UpdateFrameBasedOffOfTimeIntoAnimation();
                }
                return;
            }
        }

        // A named chain the list no longer holds (renamed or deleted in a replaced list) plays nothing,
        // as naming a missing chain does. An unnamed list keeps the first chain as its default.
        if (!string.IsNullOrEmpty(_desiredChainName))
        {
            _currentChainIndex = -1;
        }
    }
}
