using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.PropertyGridHelpers;
using Gum.ToolStates;
using RenderingLibrary.Graphics;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Decision logic for hiding variables in the variable grid for common (non-plugin) standard
/// element types, including gradient / dropshadow / stroke channel hiding for shape elements
/// (Circle / Rectangle / ColoredCircle / RoundedRectangle / Arc / Line). Extracted from
/// <c>ExclusionsPlugin</c> (which stays a thin MEF wrapper subscribing to the
/// VariableExcluded/VariableSet plugin events) so this logic can be constructed and tested
/// without plugin composition.
/// </summary>
public class ExclusionsLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IGuiCommands _guiCommands;
    private readonly ObjectFinder _objectFinder;
    private readonly ShapeVariableExclusionLogic _shapeVariableExclusionLogic = new();

    public ExclusionsLogic(ISelectedState selectedState, IGuiCommands guiCommands)
    {
        _selectedState = selectedState;
        _guiCommands = guiCommands;
        _objectFinder = ObjectFinder.Self;
    }

    /// <summary>
    /// Responds to a variable being set. Currently only reacts to ChildrenLayout changes, which
    /// can change which other variables are shown, so it forces the grid to refresh.
    /// </summary>
    public void HandleVariableSet(ElementSave? save1, InstanceSave? save2, string variableName, object? oldValue)
    {
        if (new VariableBehindName(variableName, save2).RootName == "ChildrenLayout")
        {
            // Changing these can result in different values being shown in the property grid
            _guiCommands.RefreshVariables(force: true);
        }
    }

    /// <summary>
    /// Returns whether <paramref name="variable"/> should be hidden from the variable grid given
    /// the current values reachable through <paramref name="finder"/>.
    /// </summary>
    public bool GetIfVariableIsExcluded(VariableSave variable, RecursiveVariableFinder finder)
    {
        VariableBehindName behind = GetVariableBehindRow(variable, finder);
        string rootName = behind.RootName;

        // Reads another variable of the object that has the row's variable, under the name the shown object knows it by.
        object? GetValue(string name)
        {
            string readableName = behind.GetReadableName(name);
            if (finder.InstanceSave == null)
            {
                return finder.GetValue(GetPrefix(variable) + readableName);
            }
            return behind.IsExposed
                ? finder.ElementStack.Last().StateSave.GetValueRecursive(finder.InstanceSave.Name + "." + readableName)
                : finder.GetValue(readableName);
        }

        switch (rootName)
        {
            case "Alpha":
            case "Blend":
            case "SourceShaderFile":
            case "ShaderParameters":
                // These only have an effect on a render-target Container, so hide them on any other Container
                // (mirroring how the runtime ignores them there).
                return GetRootStandardTypeName(behind) == "Container" && GetValue("IsRenderTarget") is false;
            case "AutoGridHorizontalCells":
            case "AutoGridVerticalCells":
                return GetValue("ChildrenLayout") is not (ChildrenLayout.AutoGridHorizontal or ChildrenLayout.AutoGridVertical);
            case "ClipMode":
                // ClipMode only picks how children are clipped, so it does nothing without clipping.
                return GetValue("ClipsChildren") is false;
            case "BaseType":
                return GetIfBaseTypeIsExcluded();
            case "StackSpacing":
                return GetValue("ChildrenLayout") is not (ChildrenLayout.LeftToRightStack or ChildrenLayout.TopToBottomStack or
                    ChildrenLayout.AutoGridHorizontal or ChildrenLayout.AutoGridVertical);
            case "WrapsChildren":
                return GetValue("ChildrenLayout") is not (ChildrenLayout.LeftToRightStack or ChildrenLayout.TopToBottomStack);
            case "ReversesChildren":
                return GetValue("ChildrenLayout") is not ChildrenLayout or ChildrenLayout.Regular;
            case "TextOverflowHorizontalMode":
                return GetValue("TextOverflowVerticalMode") is TextOverflowVerticalMode.SpillOver;
            case "Wrap":
                return GetValue("TextureAddress") is TextureAddress.EntireTexture;
            // An address that is not set reads as EntireTexture.
            case "TextureTop":
            case "TextureLeft":
                return GetValue("TextureAddress") is not (TextureAddress.Custom or TextureAddress.DimensionsBased);
            case "TextureWidth":
            case "TextureHeight":
                return GetValue("TextureAddress") is not TextureAddress.Custom;
            case "TextureWidthScale":
            case "TextureHeightScale":
                return GetValue("TextureAddress") is not TextureAddress.DimensionsBased;
            case "Font":
            case "FontSize":
            case "OutlineThickness":
            case "UseFontSmoothing":
            case "IsItalic":
            case "IsBold":
                return GetValue("UseCustomFont") is true;
            case "CustomFontFile":
                return GetValue("UseCustomFont") is not true;
        }

        _shapeVariableExclusionLogic.GetIfShapeVariableIsExcluded(rootName, GetValue, GetRootStandardTypeName(behind), out bool shapeExcluded);
        return shapeExcluded;
    }

    private static string GetPrefix(VariableSave variable) =>
        string.IsNullOrEmpty(variable.SourceObject) ? "" : variable.SourceObject + '.';

    // An instance's row for an exposed variable is given the variable in its component, "Content.TextureWidth", which
    // the instance only knows by its exposed name.
    private static VariableBehindName GetVariableBehindRow(VariableSave variable, RecursiveVariableFinder finder)
    {
        if (finder.InstanceSave != null)
        {
            return new VariableBehindName(string.IsNullOrEmpty(variable.ExposedAsName) ? variable.Name : variable.ExposedAsName, finder.InstanceSave);
        }
        InstanceSave? instance = string.IsNullOrEmpty(variable.SourceObject)
            ? null
            : VariableBehindName.FindInstance(finder.ElementStack.Last().Element, variable.SourceObject);
        return new VariableBehindName(variable.GetRootName(), instance);
    }

    // The type of the object that has the row's variable, which is not always the selected one: every instance of a
    // multi-selection gets its own rows, and those can belong to different elements.
    private string? GetRootStandardTypeName(VariableBehindName behind)
    {
        ElementSave? element = _selectedState.SelectedElement;
        InstanceSave? instance = behind.Instance ?? (element != null ? _selectedState.SelectedInstance : null);
        if (instance != null)
        {
            element = _objectFinder.GetElementSave(instance);
        }

        return element == null ? null : _objectFinder.GetRootStandardElementSave(element)?.Name;
    }

    private bool GetIfBaseTypeIsExcluded()
    {
        // only if we are dealing with a screen:
        var currentElement = _selectedState.SelectedScreen;

        if (currentElement is ScreenSave currentScreen && _selectedState.SelectedInstance == null)
        {
            // exclude it if the value is null and there is only one screen:
            var isOnlyScreen = _objectFinder.GumProjectSave?.Screens.Count == 1;
            var isEmpty = string.IsNullOrEmpty(currentScreen.BaseType);

            return isOnlyScreen && isEmpty;
        }

        return false;
    }
}
