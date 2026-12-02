using System;
using System.Collections.Generic;
using Gum.Wireframe;

namespace Gum;

/// <summary>
/// Forwards a service's single-root <c>Update</c> overload to its multi-root overload through a reused
/// list, so the per-frame call does not allocate. Shared by every host with an
/// <c>Update(time, GraphicalUiElement)</c> overload.
/// </summary>
internal static class SingleRootUpdate
{
    /// <summary>
    /// Puts <paramref name="root"/> in <paramref name="scratch"/>, calls <paramref name="update"/> with it,
    /// then empties the list even if the update throws, so the service does not keep the root alive (#8737).
    /// Pass a static lambda and the service plus time as <paramref name="state"/> so no delegate or closure
    /// is allocated per call.
    /// </summary>
    public static void Run<TState>(
        List<GraphicalUiElement> scratch,
        GraphicalUiElement root,
        TState state,
        Action<TState, IEnumerable<GraphicalUiElement>> update)
    {
        scratch.Add(root);
        try
        {
            update(state, scratch);
        }
        finally
        {
            scratch.Clear();
        }
    }
}
