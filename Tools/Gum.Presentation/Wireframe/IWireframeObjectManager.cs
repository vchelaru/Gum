using Gum.DataTypes;
using Gum.DataTypes.Variables;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gum.Wireframe;

public interface IWireframeObjectManager
{
    List<GraphicalUiElement> AllIpsos { get; }

    ElementSave? ElementShowing { get; }

    GraphicalUiElement? RootGue { get; }

    void RefreshAll(bool forceLayout, bool forceReloadTextures = false);

    /// <summary>
    /// Applies again what a rebuild layers on the default state (the selected state, the forced category
    /// states, the Forms-derived values), so a value pushed straight onto the canvas ends up as reselecting shows it.
    /// Returns true, applying nothing, when the edit changed something only a rebuild shows.
    /// </summary>
    bool ReapplySelectedStateLayers();

    /// <summary>
    /// Whether the canvas shows <paramref name="element"/> in <paramref name="state"/>, so that a layout result read from it is that state's.
    /// </summary>
    bool IsShowing(ElementSave element, StateSave state);

    /// <summary>
    /// Builds what the canvas would show for <paramref name="element"/> in its Default state, laid out without the project's
    /// whole-pixel rounding, and leaves the canvas as it is. Null when it can't be built. Get it through
    /// <see cref="OffCanvasElements"/>, which removes it again.
    /// </summary>
    GraphicalUiElement? BuildOffCanvas(ElementSave element);

    GraphicalUiElement? GetSelectedRepresentation();

    GraphicalUiElement?[]? GetSelectedRepresentations();

    GraphicalUiElement? GetRepresentation(ElementSave elementSave);

    GraphicalUiElement? GetRepresentation(InstanceSave instanceSave, List<ElementWithState>? elementStack = null);


    /// <summary>
    /// Lays the canvas out without the project's whole-pixel rounding until the result is disposed. Code that works
    /// out a value to save from the canvas objects reads them inside this, so the setting never changes what is
    /// saved. Calls can nest, and nothing is laid out again when the project does not snap.
    /// </summary>
    IDisposable LayoutWithoutSnapping();

    bool IsRepresentation(IPositionedSizedObject ipso);

    /// <summary>
    /// Gets all visible GraphicalUiElements in the current screen/component.
    /// This is used to find elements within a selection rectangle.
    /// </summary>
    IEnumerable<GraphicalUiElement> GetAllVisibleElements();

    void Activity();

    /// <summary>
    /// Puts the variables the project's rules hide back to their defaults on the canvas objects, after a
    /// push that may have written them (a state applied by the animation preview, evaluated references).
    /// </summary>
    void ResetRestrictedVariables();

    void ApplyLocalization(GraphicalUiElement gue, string? forcedId = null);
}
