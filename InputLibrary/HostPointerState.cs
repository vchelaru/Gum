namespace InputLibrary
{
    /// <summary>
    /// The pointer as an <see cref="IInputHostControl"/> reports it for one sample: its position in
    /// the host's client space (the same units as the host's <see cref="IInputHostControl.Width"/>
    /// and <see cref="IInputHostControl.Height"/>), which buttons are held, and how old the sample is.
    /// </summary>
    public readonly struct HostPointerState
    {
        /// <summary>Creates a sample.</summary>
        public HostPointerState(float x, float y, bool isLeftDown, bool isRightDown, bool isMiddleDown, double secondsAgo = 0)
        {
            X = x;
            Y = y;
            IsLeftDown = isLeftDown;
            IsRightDown = isRightDown;
            IsMiddleDown = isMiddleDown;
            SecondsAgo = secondsAgo;
        }

        /// <summary>Horizontal position in the host's client space. May be outside the host.</summary>
        public float X { get; }

        /// <summary>Vertical position in the host's client space. May be outside the host.</summary>
        public float Y { get; }

        /// <summary>Whether the primary button is held.</summary>
        public bool IsLeftDown { get; }

        /// <summary>Whether the secondary button is held.</summary>
        public bool IsRightDown { get; }

        /// <summary>Whether the middle button is held.</summary>
        public bool IsMiddleDown { get; }

        /// <summary>How long before the host's newest input this was the pointer's state. 0 for the current state.</summary>
        public double SecondsAgo { get; }
    }
}
