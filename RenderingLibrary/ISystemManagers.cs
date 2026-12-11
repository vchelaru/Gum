using Gum;
using RenderingLibrary.Graphics;

namespace RenderingLibrary
{
    public interface ISurfaceInvalidatable
    {
        void InvalidateSurface();
    }

    public interface ISystemManagers : ISurfaceInvalidatable
    {
        bool EnableTouchEvents { get; set; }
        IRenderer Renderer { get; }

        // The per-service state of the service these managers belong to, or null when they do not belong to a
        // service. Internal: the runtimes reach it through InternalsVisibleTo; it is not part of the public API.
        internal GumContext? Context => null;

        // Draw on demand (IGumService.IsRedrawNeeded, #9119): an element these managers draw ran a layout or had a
        // state applied. Managers that track it keep the flag until their next full Draw; others ignore it.
        internal void NotifyRedrawNeeded() { }

        // Set by Gum initialization (e.g. GumService.Initialize); not usable before that. With several services,
        // assigning IGumService.Default moves this to the new default's managers, so it is a plain static.
        public static ISystemManagers Default { get; set; } = null!;
    }
}
