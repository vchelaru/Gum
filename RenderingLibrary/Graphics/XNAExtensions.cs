namespace RenderingLibrary.Graphics
{
    public static class XNAExtensions
    {
        public static Microsoft.Xna.Framework.Color ToXNA(this System.Drawing.Color value)
        {
            return new Microsoft.Xna.Framework.Color(value.R, value.G, value.B, value.A);
        }

        public static System.Drawing.Color ToSystemDrawing(this Microsoft.Xna.Framework.Color value)
        {
            return System.Drawing.Color.FromArgb(value.A, value.R, value.G, value.B);
        }

        // Container/user color round-trip helpers (#2757). Same semantic pair as Raylib's
        // identity overloads in RaylibGum.Helpers.ColorExtensions, so cross-backend runtime
        // files (e.g. PolygonRuntime) can convert between the contained renderable's color
        // type and the user-facing Color without #if-gating the conversion call.
        public static Microsoft.Xna.Framework.Color ToUserColor(this System.Drawing.Color value) =>
            value.ToXNA();

        public static System.Drawing.Color ToContainerColor(this Microsoft.Xna.Framework.Color value) =>
            value.ToSystemDrawing();

        public static Microsoft.Xna.Framework.Point ToXNA(this System.Drawing.Point value)
        {
            return new Microsoft.Xna.Framework.Point(value.X, value.Y);
        }

        public static Microsoft.Xna.Framework.Rectangle ToXNA(this System.Drawing.Rectangle value)
        {
            return new Microsoft.Xna.Framework.Rectangle(value.X, value.Y, value.Width, value.Height);
        }

        public static System.Drawing.Rectangle ToSystemDrawing(this Microsoft.Xna.Framework.Rectangle value)
        {
            return new System.Drawing.Rectangle(value.X, value.Y, value.Width, value.Height);
        }

        public static Microsoft.Xna.Framework.Vector2 ToXNA(this System.Numerics.Vector2 value)
        {
            return new Microsoft.Xna.Framework.Vector2(value.X, value.Y);
        }

        public static System.Numerics.Vector2 ToSystemNumerics(this Microsoft.Xna.Framework.Vector2 value)
        {
            return new System.Numerics.Vector2(value.X, value.Y);
        }

        public static Microsoft.Xna.Framework.Vector3 ToXNA(this System.Numerics.Vector3 value)
        {
            return new Microsoft.Xna.Framework.Vector3(value.X, value.Y, value.Z);
        }

        public static Microsoft.Xna.Framework.Matrix ToXNA(this System.Numerics.Matrix4x4 value)
        {
            return new Microsoft.Xna.Framework.Matrix(
                value.M11, value.M12, value.M13, value.M14,
                value.M21, value.M22, value.M23, value.M24,
                value.M31, value.M32, value.M33, value.M34,
                value.M41, value.M42, value.M43, value.M44
            );
        }

        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull("value")]
        public static Microsoft.Xna.Framework.Graphics.BlendState? ToXNA(this Gum.BlendState? value)
        {
            if (value == null) return null;
            else if (value == Gum.BlendState.Opaque) return Microsoft.Xna.Framework.Graphics.BlendState.Opaque;
            else if (value == Gum.BlendState.AlphaBlend) return Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend;
            else if (value == Gum.BlendState.Additive) return Microsoft.Xna.Framework.Graphics.BlendState.Additive;
            else if (value == Gum.BlendState.NonPremultiplied) return Microsoft.Xna.Framework.Graphics.BlendState.NonPremultiplied;
            else return GetOrCreateXnaBlendState(value);
        }

        // SpriteBatchStack converts the active Gum BlendState on every SpriteBatch.Begin, and the
        // state a render-target bake uses is not one of the four presets above, so converting by
        // construction allocated a BlendState (with its four TargetBlendStates, their array and a
        // WeakReference registered on the device) for every Begin (#7619). The conversion is
        // cached per source instance and rebuilt when the source was edited or the device the
        // cached state was bound to has been disposed.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Gum.BlendState, Microsoft.Xna.Framework.Graphics.BlendState> _xnaBlendStates =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Gum.BlendState, Microsoft.Xna.Framework.Graphics.BlendState>();

        // The reverse of _xnaBlendStates, so ToGum hands back the Gum state an XNA state was made
        // from. The runtimes' Blend setters round-trip Gum -> XNA -> Gum, and the renderer compares
        // blend states by reference, so a fresh copy per element restarts the SpriteBatch at every
        // element whose blend is a custom state such as a custom Renderer.NormalBlendState (#8253).
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Microsoft.Xna.Framework.Graphics.BlendState, Gum.BlendState> _gumSourceBlendStates =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Microsoft.Xna.Framework.Graphics.BlendState, Gum.BlendState>();

        private static Microsoft.Xna.Framework.Graphics.BlendState GetOrCreateXnaBlendState(Gum.BlendState value)
        {
            if (_xnaBlendStates.TryGetValue(value, out var cached) && !cached.IsDisposed && IsSameBlend(value, cached))
            {
                return cached;
            }

            // Remove then Add is not atomic and Add throws on a duplicate key, so a stale entry that
            // several threads convert at once is replaced under a lock.
            lock (_xnaBlendStates)
            {
                if (_xnaBlendStates.TryGetValue(value, out cached) && !cached.IsDisposed && IsSameBlend(value, cached))
                {
                    return cached;
                }

                var created = CreateXnaBlendState(value);
                _xnaBlendStates.Remove(value);
                _xnaBlendStates.Add(value, created);
                _gumSourceBlendStates.Add(created, value);
                return created;
            }
        }

        private static bool IsSameBlend(Gum.BlendState value, Microsoft.Xna.Framework.Graphics.BlendState xna) =>
            xna.AlphaBlendFunction == value.AlphaBlendFunction.ToXna()
            && xna.AlphaDestinationBlend == value.AlphaDestinationBlend.ToXna()
            && xna.AlphaSourceBlend == value.AlphaSourceBlend.ToXna()
            && xna.ColorBlendFunction == value.ColorBlendFunction.ToXna()
            && xna.ColorDestinationBlend == value.ColorDestinationBlend.ToXna()
            && xna.ColorSourceBlend == value.ColorSourceBlend.ToXna()
            && xna.ColorWriteChannels == value.ColorWriteChannels.ToXna()
            && xna.ColorWriteChannels1 == value.ColorWriteChannels1.ToXna()
            && xna.ColorWriteChannels2 == value.ColorWriteChannels2.ToXna()
            && xna.ColorWriteChannels3 == value.ColorWriteChannels3.ToXna()
            && xna.BlendFactor == value.BlendFactor.ToXNA()
            && xna.MultiSampleMask == value.MultiSampleMask;

        private static Microsoft.Xna.Framework.Graphics.BlendState CreateXnaBlendState(Gum.BlendState value)
        {
            var toReturn = new Microsoft.Xna.Framework.Graphics.BlendState();

            toReturn.AlphaBlendFunction = value.AlphaBlendFunction.ToXna();
            toReturn.AlphaDestinationBlend = value.AlphaDestinationBlend.ToXna();
            toReturn.AlphaSourceBlend = value.AlphaSourceBlend.ToXna();
            toReturn.ColorBlendFunction = value.ColorBlendFunction.ToXna();
            toReturn.ColorDestinationBlend = value.ColorDestinationBlend.ToXna();
            toReturn.ColorSourceBlend = value.ColorSourceBlend.ToXna();
            toReturn.ColorWriteChannels = value.ColorWriteChannels.ToXna();
            toReturn.ColorWriteChannels1 = value.ColorWriteChannels1.ToXna();
            toReturn.ColorWriteChannels2 = value.ColorWriteChannels2.ToXna();
            toReturn.ColorWriteChannels3 = value.ColorWriteChannels3.ToXna();
            toReturn.BlendFactor = value.BlendFactor.ToXNA();
            toReturn.MultiSampleMask = value.MultiSampleMask;
            // not supported in XNA, only MonoGame. Do we care?
            //toReturn.IndependentBlendEnable = value.IndependentBlendEnable;

            return toReturn;
        }

        // By name: FNA numbers Min and Max the other way around from MonoGame and Gum.
        public static Microsoft.Xna.Framework.Graphics.BlendFunction ToXna(this Gum.BlendFunction value) => value switch
        {
            Gum.BlendFunction.Min => Microsoft.Xna.Framework.Graphics.BlendFunction.Min,
            Gum.BlendFunction.Max => Microsoft.Xna.Framework.Graphics.BlendFunction.Max,
            _ => (Microsoft.Xna.Framework.Graphics.BlendFunction)value,
        };
        public static Microsoft.Xna.Framework.Graphics.Blend ToXna(this Gum.Blend value) =>
            (Microsoft.Xna.Framework.Graphics.Blend)value;
        public static Microsoft.Xna.Framework.Graphics.ColorWriteChannels ToXna(this Gum.ColorWriteChannels value) =>
            (Microsoft.Xna.Framework.Graphics.ColorWriteChannels)value;

        public static Gum.BlendFunction ToGum(this Microsoft.Xna.Framework.Graphics.BlendFunction value) => value switch
        {
            Microsoft.Xna.Framework.Graphics.BlendFunction.Min => Gum.BlendFunction.Min,
            Microsoft.Xna.Framework.Graphics.BlendFunction.Max => Gum.BlendFunction.Max,
            _ => (Gum.BlendFunction)value,
        };
        public static Gum.Blend ToGum(this Microsoft.Xna.Framework.Graphics.Blend value) =>
            (Gum.Blend)value;
        public static Gum.ColorWriteChannels ToGum(this Microsoft.Xna.Framework.Graphics.ColorWriteChannels value) =>
            (Gum.ColorWriteChannels)value;



        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull("value")]
        public static Gum.BlendState? ToGum(this Microsoft.Xna.Framework.Graphics.BlendState? value)
        {
            if (value == null) return null;
            else if(value == Microsoft.Xna.Framework.Graphics.BlendState.Opaque) return Gum.BlendState.Opaque;
            else if (value == Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend) return Gum.BlendState.AlphaBlend;
            else if (value == Microsoft.Xna.Framework.Graphics.BlendState.Additive) return Gum.BlendState.Additive;
            else if (value == Microsoft.Xna.Framework.Graphics.BlendState.NonPremultiplied) return Gum.BlendState.NonPremultiplied;
            // An edited source no longer matches what this XNA state was built from, so it gets a copy.
            else if (_gumSourceBlendStates.TryGetValue(value, out var source) && IsSameBlend(source, value)) return source;
            else
            {
                var toReturn = new Gum.BlendState();

                toReturn.AlphaBlendFunction = value.AlphaBlendFunction.ToGum();
                toReturn.AlphaDestinationBlend = value.AlphaDestinationBlend.ToGum();
                toReturn.AlphaSourceBlend = value.AlphaSourceBlend.ToGum();
                toReturn.ColorBlendFunction = value.ColorBlendFunction.ToGum();
                toReturn.ColorDestinationBlend = value.ColorDestinationBlend.ToGum();
                toReturn.ColorSourceBlend = value.ColorSourceBlend.ToGum();
                toReturn.ColorWriteChannels = value.ColorWriteChannels.ToGum();
                toReturn.ColorWriteChannels1 = value.ColorWriteChannels1.ToGum();
                toReturn.ColorWriteChannels2 = value.ColorWriteChannels2.ToGum();
                toReturn.ColorWriteChannels3 = value.ColorWriteChannels3.ToGum();
                toReturn.BlendFactor = value.BlendFactor.ToSystemDrawing();
                toReturn.MultiSampleMask = value.MultiSampleMask;

                // Not supported in XNA, only MonoGame. Do we care?
                //toReturn.IndependentBlendEnable = value.IndependentBlendEnable;

                return toReturn;
            }
        }

    }
}