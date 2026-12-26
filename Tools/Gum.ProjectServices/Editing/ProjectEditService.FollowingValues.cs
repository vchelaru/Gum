using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using ToolsUtilities;

namespace Gum.ProjectServices.Editing;

// What the tool also does when a file, a font or a texture address is set.
public partial class ProjectEditService
{
    // The file as the tool stores it, or a refusal when the tool does not take it.
    private static object? GetStoredFile(GumProjectSave project, VariableBehindName behind, object? value, string requestedName)
    {
        if (value is not string file || string.IsNullOrWhiteSpace(file))
        {
            return value;
        }
        if (behind.RootName == "SourceFile"
            && SourceFileRule.GetWhyInvalid(file, project.RestrictFileNamesForAndroid, SourceFileRule.SkiaExtensions.Contains) is { } whyInvalid)
        {
            throw new EditException(whyInvalid.EndsWith('.')
                ? $"\"{requestedName}\" cannot be \"{file}\". {whyInvalid}"
                : $"\"{requestedName}\" cannot be \"{file}\". {whyInvalid}. Use one of: {string.Join(", ", SourceFileRule.SupportedExtensions)}.");
        }
        return behind.RootName == "Font" ? ProjectRelativePaths.ToStoredFont(file, GetDirectory(project)) : file;
    }

    private void SetFollowingValues(GumProjectSave project, ElementSave element, StateSave state, StateSaveCategory? category,
        InstanceSave? instance, string variableName, VariableBehindName behind, object? value, object? oldValue)
    {
        List<FollowingValue> stored = GetFollowingValues(project, element, state, instance, variableName, behind, value, oldValue)
            .Where(item => item.Store(element, instance, state, name =>
            {
                if (category != null)
                {
                    _propagator.PropagateVariablesInCategory(name, element, category.States);
                }
            }))
            .ToList();
        if (stored.Count > 0)
        {
            _valueNotes.AddFollowing(element, state, instance, variableName, stored);
        }
    }

    private static IReadOnlyList<FollowingValue> GetFollowingValues(GumProjectSave project, ElementSave element, StateSave state,
        InstanceSave? instance, string variableName, VariableBehindName behind, object? value, object? oldValue)
    {
        if (behind.RootName == "SourceFile" && value is string sourceFile && TextureAreaLogic.GetAddressFor(sourceFile, behind) is { } address)
        {
            return new[] { address };
        }
        string? image = TextureAreaLogic.FindImage(state, instance, VariableSave.GetRootName(variableName), behind,
            file => FileManager.IsRelative(file) ? FileManager.RemoveDotDotSlash(GetDirectory(project) + file) : file, out _);
        // An image that cannot be read leaves the coordinates as they are, as in the tool.
        return image != null && TextureAreaLogic.ReadSize(image, out _) is Size size
            && TextureAreaLogic.GetArea(element, instance, state, behind, size, oldValue, getVisual: () => null)?.Values is { } coordinates
                ? coordinates
                : new List<FollowingValue>();
    }

    private static string? GetDirectory(GumProjectSave project) =>
        string.IsNullOrEmpty(project.FullFileName) ? null : FileManager.GetDirectory(project.FullFileName);

    // Setting a SourceFile can set the TextureAddress, which sets the coordinates.
    private int GetSetOrder(ElementSave element, string requestedName)
    {
        if (_values.FindColor(element, requestedName) != null)
        {
            return 2;
        }
        (string variableName, InstanceSave? instance) = NameInErrors(requestedName, () => _values.ResolveVariable(element, requestedName, "set"));
        return new VariableBehindName(VariableSave.GetRootName(variableName), instance).RootName switch
        {
            "SourceFile" => 0,
            "TextureAddress" => 1,
            _ => 2
        };
    }
}
