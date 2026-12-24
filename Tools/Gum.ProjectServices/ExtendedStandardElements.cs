using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices;

/// <summary>
/// The standard element types a project gets only when they are added to it (Arc, Svg, ...), which
/// <see cref="StandardElementsManager.DefaultTypes"/> does not list.
/// </summary>
public static class ExtendedStandardElements
{
    /// <summary>
    /// Every type in the order the tool adds them. <c>IsLegacyShape</c> marks the two shapes (ColoredCircle,
    /// RoundedRectangle) that were superseded by the v3
    /// (<see cref="GumProjectSave.GumxVersions.ShapeVariableExpansion"/>) Circle / Rectangle
    /// variable surface and so are no longer added on V3+ projects.
    /// </summary>
    public static IReadOnlyList<(string Name, Func<StateSave> GetState, bool IsLegacyShape)> All { get; } =
        new (string, Func<StateSave>, bool)[]
        {
            ("Arc", StandardElementsManager.GetArcState, false),
            ("Canvas", StandardElementsManager.GetCanvasState, false),
            ("ColoredCircle", StandardElementsManager.GetColoredCircleState, true),
            ("Line", StandardElementsManager.GetLineState, false),
            ("LottieAnimation", StandardElementsManager.GetLottieAnimationState, false),
            ("RoundedRectangle", StandardElementsManager.GetRoundedRectangleState, true),
            ("Svg", StandardElementsManager.GetSvgState, false),
        };
}
