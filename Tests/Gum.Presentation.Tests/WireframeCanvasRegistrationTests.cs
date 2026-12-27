using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Plugins.InternalPlugins.EditorTab.Views;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The tool's canvas has its own list of runtimes, apart from the one in SystemManagers. A standard missing
/// from it becomes a plain GraphicalUiElement, which shows its values in the Variables tab but never draws them.
/// </summary>
public class WireframeCanvasRegistrationTests : IDisposable
{
    private readonly ElementTypeRegistry _original = ElementTypeRegistry.Base.Snapshot();

    public void Dispose() => ElementTypeRegistry.Base.Restore(_original);

    [Fact]
    public void Arc_IsCreatedAsItsRuntime()
    {
        WireframeCanvasCore.InitializeDefaultTypeInstantiation();

        GraphicalUiElement arc = ElementSaveExtensions.CreateGueForElement(new StandardElementSave { Name = "Arc" });

        arc.ShouldBeOfType<ArcRuntime>();
    }
}
