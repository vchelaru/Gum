using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using RenderingLibrary;
using Gum.Wireframe;
using Gum.DataTypes.Behaviors;
using Gum.Managers;

namespace Gum.ToolStates;

public interface ISelectedState
{
    ScreenSave? SelectedScreen { get; set; }
    ElementSave? SelectedElement { get; set; }
    IEnumerable<ElementSave> SelectedElements { get; set; }
    IStateContainer? SelectedStateContainer { get; }
    public IInstanceContainer? SelectedInstanceContainer =>
        (IInstanceContainer?)SelectedComponent ??
        SelectedScreen ??
        // December 3, 2025:
        // Technically this cannot contain instances, but based on its type
        // it is an InstanceContainer so, let's return it unless it causes problems?
        (IInstanceContainer?)SelectedStandardElement ??
        SelectedBehavior;

    BehaviorSave? SelectedBehavior { get; set; }
    IEnumerable<BehaviorSave> SelectedBehaviors { get; set; }
    ElementBehaviorReference? SelectedBehaviorReference { get; set; }
    /// <summary>
    /// A state shown in place of a real one, such as the Animations tab's combined state at the previewed time.
    /// </summary>
    StateSave? CustomCurrentStateSave{ get; set; }

    /// <summary>
    /// The state being edited, which edits write to. Null while <see cref="CustomCurrentStateSave"/> shows, so
    /// an edit never lands in a preview that is thrown away.
    /// </summary>
    StateSave? SelectedStateSave { get; set; }

    /// <summary>The state the canvas shows: <see cref="CustomCurrentStateSave"/> when set, else the selected state.</summary>
    StateSave? ShownStateSave { get; }
    StateSave? SelectedStateSaveOrDefault { get;}

    StateSaveCategory? SelectedStateCategorySave { get; set; }
    ComponentSave? SelectedComponent { get; set; }
    InstanceSave? SelectedInstance { get; set; }

    // January 22, 2026
    // This should be converted
    // to a GraphicalUiElement at
    // some point in the future.
    IPositionedSizedObject? SelectedIpso { get; }

    IEnumerable<InstanceSave> SelectedInstances { get; set;  }
    string? SelectedVariableName { get; }
    StandardElementSave? SelectedStandardElement { get; set; }
    VariableSave? SelectedVariableSave { get; set;  }
    VariableSave? SelectedBehaviorVariable { get; set; }
    ITreeNode? SelectedTreeNode { get; }
    IEnumerable<ITreeNode> SelectedTreeNodes { get; }
    public List<ElementWithState> GetTopLevelElementStack()
    {
        List<ElementWithState> toReturn = new List<ElementWithState>();

        if (SelectedElement != null)
        {
            ElementWithState item = new ElementWithState(SelectedElement);
            if (this.SelectedStateSave != null)
            {
                item.StateName = this.SelectedStateSave.Name;
            }
            toReturn.Add(item);


        }

        return toReturn;
    }

    //void UpdateToSelectedStateSave();
    //void UpdateToSelectedElement();
    //void UpdateToSelectedInstanceSave();
    //void UpdateToSelectedBehavior();
    //void UpdateToSelectedBehaviorVariable();

}
