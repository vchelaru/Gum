namespace InputLibrary
{
    /// <summary>
    /// The pointer as an <see cref="IInputHostControl"/> reports it for one sample: its position in
    /// the host's client space (the same units as the host's <see cref="IInputHostControl.Width"/>
    /// and <see cref="IInputHostControl.Height"/>), which buttons are held, and when that was.
    /// </summary>
    public readonly struct HostPointerState
    {
        /// <summary>Creates a sample.</summary>
        public HostPointerState(float x, float y, bool isLeftDown, bool isRightDown, bool isMiddleDown, double? time = null)
        {
            X = x;
            Y = y;
            IsLeftDown = isLeftDown;
            IsRightDown = isRightDown;
            IsMiddleDown = isMiddleDown;
            Time = time;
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

        /// <summary>
        /// When the input that made this state happened, in seconds on a clock of the host's own, or null from a
        /// host that does not know. It says how far apart two clicks were, however late a frame handles them.
        /// </summary>
        public double? Time { get; }
    }
}
