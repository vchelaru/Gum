using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace Gum.ToolCommands;
public interface IElementCommands
{
    #region Instance
    InstanceSave? AddInstance(ElementSave elementToAddTo, string name, string? type = null, string? parentName = null, int? desiredIndex = null);

    InstanceSave? AddInstance(ElementSave elementToAddTo, InstanceSave instanceSave, string? parentName = null, int? desiredIndex = null);
    
    string GetUniqueNameForNewInstance(ElementSave elementSaveForNewInstance, ElementSave containerForNewInstance);

    string GetUniqueNameForNewInstance(ElementSave elementSaveForNewInstance, BehaviorSave containerForNewInstance);
    
    #endregion

    #region State

    StateSave AddState(IStateContainer stateContainer, StateSaveCategory category, string name);

    void AddState(IStateContainer stateContainer, StateSaveCategory? category, StateSave stateSave, int? desiredIndex = null);

    /// <summary>
    /// Adds a copy of <paramref name="source"/> to <paramref name="category"/> through <see cref="AddState(IStateContainer, StateSaveCategory?, StateSave, int?)"/>,
    /// the routine behind both pasting and duplicating a state. The copy's name is the source's with its
    /// trailing number raised until no state in <paramref name="stateContainer"/> has it, and the copy drops
    /// variables only the default state can set.
    /// </summary>
    /// <param name="desiredIndex">Where in the category the copy goes; the end when null.</param>
    StateSave AddCopyOfState(IStateContainer stateContainer, StateSaveCategory category, StateSave source, int? desiredIndex = null);

    #endregion

    #region Variables

    void SortVariables();

    void SortVariables(IStateContainer container);

    /// <summary>
    /// Moves the selected instances, each in its own element, or the selected element when no instance is
    /// selected. Returns whether anything moved.
    /// </summary>
    bool MoveSelectedObjectsBy(float xToMoveBy, float yToMoveBy);

    /// <summary><see cref="MoveSelectedObjectsBy"/> for what the canvas shows only, for every frame of a drag.</summary>
    bool MoveSelectedObjectsOnCanvasBy(float xToMoveBy, float yToMoveBy);

    /// <summary>
    /// <see cref="MoveSelectedObjectsBy"/> for the selected instances of other elements than the one on the
    /// canvas. It builds those elements to measure them, so a drag calls it once, when it ends.
    /// </summary>
    bool MoveSelectedInstancesOffCanvasBy(float xToMoveBy, float yToMoveBy);

    /// <summary>
    /// Whether a move leaves the instance's <paramref name="variableName"/> (X or Y) alone because a selected
    /// parent, at any depth, already carries it along that axis. A locked parent carries nothing.
    /// </summary>
    bool ShouldSkipDraggingMovementOn(InstanceSave instanceSave, string variableName);

    /// <summary>
    /// The change of the instance's X and Y, in canvas pixels along its parent's axes, that a movement on the canvas asks
    /// for. A selected parent's share of the movement is left out, and a locked variable does not change.
    /// </summary>
    Vector2 GetPositionChange(InstanceSave instance, float xToMoveBy, float yToMoveBy);

    /// <summary>
    /// With the project's Restrict to Unit Values on, rounds an X or Y that was a whole number before a nudge and is not
    /// now, which happens inside a rotated parent. Call it once, when the nudge ends.
    /// </summary>
    void RoundPositionMadeFractional(InstanceSave instance, float oldX, float oldY);

    float ModifyVariable(string baseVariableName, float modificationAmount, InstanceSave instanceSave);

    float ModifyVariable(string baseVariableName, float modificationAmount, ElementSave elementSave);

    /// <summary>
    /// Adds <paramref name="amount"/> to the stored value as it is. <see cref="ModifyVariable(string, float, InstanceSave)"/>
    /// takes a movement on the canvas instead, which it converts to the variable's units and direction.
    /// </summary>
    float AddToVariable(string baseVariableName, float amount, InstanceSave instanceSave);

    /// <inheritdoc cref="AddToVariable(string, float, InstanceSave)"/>
    float AddToVariable(string baseVariableName, float amount, ElementSave elementSave);

    /// <summary>
    /// Updates the values of the selected element that follow a variable through a reference, for a drag step that wrote
    /// the variable itself. <see cref="ModifyVariable(string, float, InstanceSave)"/> already does this. A null
    /// <paramref name="instanceSave"/> means the element's own variable.
    /// </summary>
    void ApplyReferencesAfterChange(string baseVariableName, InstanceSave? instanceSave);

    object? GetCurrentValueForVariable(string baseVariableName, InstanceSave? instanceSave);


    #endregion

    #region Category

    StateSaveCategory AddCategory(IStateContainer objectToAddTo, string name);

    /// <summary>
    /// Adds the "<paramref name="categoryName"/>State" variable to <paramref name="element"/>'s default
    /// state unless it has one. Instances use it to show the category's state; loading a project adds
    /// any that are missing.
    /// </summary>
    void AddCategoryStateVariable(ElementSave element, string categoryName);

    #endregion

    #region Behavior

    BehaviorInstanceSave AddInstance(BehaviorSave behaviorToAddTo, string name, string? type = null, string? parentName = null);

    void AddBehaviorTo(BehaviorSave behavior, ComponentSave componentSave, bool performSave = true);

    void AddBehaviorTo(string? behaviorName, ComponentSave componentSave, bool performSave = true);

    #endregion

}
