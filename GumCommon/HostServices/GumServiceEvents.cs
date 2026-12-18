using System;
using Gum.DataTypes;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Lifecycle events every GumService raises, so an optional package (Gum.DesignTokens, for example) can set itself up
/// without the game calling it. They are static so a package can subscribe before any service exists, and they fire on
/// every Initialize and Uninitialize, so a package that tears down on <see cref="Uninitializing"/> is set up again by the
/// next Initialize.
/// </summary>
public static class GumServiceEvents
{
    /// <summary>
    /// Raised during Initialize after the .gumx is loaded and assigned to ObjectFinder, before its elements are
    /// initialized and its variable references applied. The string is the folder of the .gumx.
    /// </summary>
    public static event Action<IGumService, GumProjectSave, string>? ProjectLoading;

    /// <summary>Raised at the start of Uninitialize, while the service and its project are still live.</summary>
    public static event Action<IGumService>? Uninitializing;

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseProjectLoading(IGumService service, GumProjectSave project, string projectDirectory) =>
        ProjectLoading?.Invoke(service, project, projectDirectory);

    /// <summary>Called by each service implementation. Not for game code.</summary>
    public static void RaiseUninitializing(IGumService service) => Uninitializing?.Invoke(service);
}
