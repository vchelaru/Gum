using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using RenderingLibrary.Graphics;

namespace Gum.ProjectServices;

// A VariableReferences line that sets a variable its object does not have (#9715).
public partial class HeadlessErrorChecker
{
    #region GUM0055 — Variable reference that sets a missing variable

    private static readonly IVariableDefinedByTypeLogic _variableDefinedByType = new VariableDefinedByTypeLogic();

    private static readonly Lazy<HashSet<string>> _extendedStandardVariables = new Lazy<HashSet<string>>(() =>
        ExtendedStandardElements.All.SelectMany(type => type.GetState().Variables).Select(variable => variable.Name).ToHashSet());

    // The variable a line sets when nothing could apply it to the object it is on (typeElement, the element or its
    // instance's type), or null. A game applies many names the type does not list, so only a name no object could have,
    // or the state of a category the type does not have, is missing.
    private static string? FindMissingTarget(ElementSave element, string? instanceName, ElementSave? typeElement,
        List<string> expandedLines, string line)
    {
        // A missing type anywhere in the chain is reported on its own, and says nothing about what the object has.
        if (typeElement == null || SelfAndBaseElements(typeElement).Any(inChain => inChain.IsSourceFileMissing || inChain.DefaultState == null)
            || SelfAndBaseElements(typeElement).Last() is not StandardElementSave and { BaseType.Length: > 0 })
        {
            return null;
        }
        return expandedLines.Any(expanded => IsMissingTarget(element, instanceName, typeElement, GetLeftSide(expanded)))
            ? GetLeftSide(line)
            : null;
    }

    private static bool IsMissingTarget(ElementSave element, string? instanceName, ElementSave typeElement, string left)
    {
        // A dotted left side (Box.X) is stored data no new row can hold, which VariableReferenceValidator tolerates too.
        if (left.Length == 0 || left.Contains('.') || BaseTypeVariableRemover.ObjectVariableNames.Contains(left)
            || _variableDefinedByType.GetIfVariableIsDefinedByType(left, typeElement)
            || IsAnyStandardVariable(left) || IsShaderParameter(element, instanceName, typeElement, left))
        {
            return false;
        }
        List<VariableSave> stored = SelfAndBaseElements(typeElement).SelectMany(inChain => inChain.AllStates)
            .SelectMany(state => state.Variables).Where(variable => variable.Name == left).ToList();
        if (left.EndsWith("State", StringComparison.Ordinal))
        {
            // The line itself stores the selector of a deleted category on its own element, as a string when the
            // category is already gone, so that value proves nothing.
            return stored.All(variable => variable.Type == "string" || variable.Type == left || variable.Type + "State" == left);
        }
        // A game sets any property of the Forms control behind the object, and only the declared ones are known here.
        return stored.Count == 0 && !SelfAndBaseElements(typeElement).Any(inChain => inChain.Behaviors.Count > 0);
    }

    // Whether any standard type has the variable, under its current name or one an upgrade renamed.
    private static bool IsAnyStandardVariable(string name)
    {
        // Names had spaces once (Width Units), and Color stands for Red, Green and Blue.
        string current = name.Replace(" ", "");
        string channel = current.Replace("Color", "Red");
        return IsListed(current) || (channel != current && IsListed(channel))
            || typeof(InteractiveGue).GetProperty(current)?.CanWrite == true
            || IsRenamedByUpgrade(name);

        static bool IsListed(string variableName) =>
            _extendedStandardVariables.Value.Contains(variableName)
            || StandardElementsManager.Self.DefaultStates.Values
                .Concat(ObjectFinder.Self.GumProjectSave?.StandardElements.Select(standard => standard.DefaultState) ?? Enumerable.Empty<StateSave?>())
                .Any(state => state?.Variables.Any(variable => variable.Name == variableName) == true);
    }

    // Runs the load's own rename (a circle's Radius) on a project that holds only this variable.
    private static bool IsRenamedByUpgrade(string name)
    {
        StateSave state = new StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = name, Type = "float", Value = 1f, SetsValue = true });
        ComponentSave component = new ComponentSave { Name = "Probe", BaseType = "Circle" };
        component.States.Add(state);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        return project.MigrateCircleRadiusToWidthHeight();
    }

    // A parameter some state has a saved value for, or a name that belongs to a shader file the project uses. The file can
    // be set in another state or in a derived element, so any of the project's counts.
    private static bool IsShaderParameter(ElementSave element, string? instanceName, ElementSave typeElement, string name)
    {
        if (!ShaderVariableNaming.IsPossibleVariableName(name))
        {
            return false;
        }
        string qualifiedName = instanceName == null ? name : instanceName + "." + name;
        if (HasSavedParameter(element, qualifiedName) || HasSavedParameter(typeElement, name))
        {
            return true;
        }
        return ObjectFinder.Self.GumProjectSave?.AllElements.Any(owner => owner.AllStates.SelectMany(state => state.Variables).Any(variable =>
            variable.Value is string { Length: > 0 } file
            && ShaderVariableNaming.TryParseVariableName(file, name, out _, out _)
            && (variable.GetRootName() == "SourceShaderFile"
                || ObjectFinder.Self.GetRootVariable(variable.Name, owner)?.GetRootName() == "SourceShaderFile"))) == true;

        static bool HasSavedParameter(ElementSave owner, string variableName) =>
            SelfAndBaseElements(owner).SelectMany(inChain => inChain.AllStates).SelectMany(state => state.Variables)
                .Any(variable => variable.Name == variableName && variable.ShaderParameter != null);
    }

    #endregion
}
