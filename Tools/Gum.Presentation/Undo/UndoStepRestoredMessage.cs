using System.Collections.Generic;
using Gum.DataTypes;

namespace Gum.Undo;

/// <summary>
/// Sent once an undo or redo is over, after plugins have reacted to the instances it added and removed.
/// <see cref="AfterUndoMessage"/> comes before those reactions, when inheriting elements can still be out of date.
/// </summary>
/// <param name="Elements">The elements the step changed. One may no longer be in the project.</param>
public record UndoStepRestoredMessage(IReadOnlyCollection<ElementSave> Elements);
