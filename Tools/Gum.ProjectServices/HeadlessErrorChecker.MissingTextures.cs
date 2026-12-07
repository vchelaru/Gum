using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Collections.Generic;

namespace Gum.ProjectServices;

// A visible Sprite or NineSlice with no texture draws nothing (#8957).
public partial class HeadlessErrorChecker
{
    #region GUM0050 — Visible Sprite or NineSlice with no texture

    /// <summary>
    /// Whether GUM0050 is reported. Off by default: assigning a texture in code is a normal pattern, so the tool's
    /// Errors tab and <c>gumcli edit</c> never report it. <c>gumcli check --warn-missing-textures</c> turns it on.
    /// </summary>
    public bool ReportsMissingTextures { get; init; }

    // Values resolve through the default state, base elements and the instance's type, so a texture set on a
    // component that derives from Sprite counts. Standards are skipped: every project's Sprite standard is empty.
    private List<ErrorResult> GetMissingTextureErrorsFor(ElementSave element)
    {
        List<ErrorResult> errors = new List<ErrorResult>();
        if (!ReportsMissingTextures || element is StandardElementSave || element.DefaultState == null)
        {
            return errors;
        }

        StateSave state = element.DefaultState;

        if (element is ComponentSave)
        {
            string? standardType = GetTexturedStandardType(ObjectFinder.Self.GetRootStandardElementSave(element));
            if (standardType != null && DrawsWithoutTexture(state, prefix: "", standardType))
            {
                errors.Add(Error(element, "GUM0050",
                    $"{element.Name} is a visible {standardType} with no Source File, so it draws nothing.",
                    new MissingTextureDetails { StandardType = standardType },
                    ErrorSeverity.Warning));
            }
        }

        foreach (InstanceSave instance in element.Instances)
        {
            // An instance a base element defines is reported on that base element.
            if (instance.DefinedByBase)
            {
                continue;
            }

            string? standardType = GetTexturedStandardType(ObjectFinder.Self.GetRootStandardElementSave(instance));
            if (standardType != null && DrawsWithoutTexture(state, instance.Name + ".", standardType))
            {
                errors.Add(Error(element, "GUM0050",
                    $"{element.Name}'s {instance.Name} is a visible {standardType} with no Source File, so it draws nothing.",
                    new MissingTextureDetails { InstanceName = instance.Name, StandardType = standardType },
                    ErrorSeverity.Warning));
            }
        }

        return errors;
    }

    private static string? GetTexturedStandardType(StandardElementSave? standard) =>
        standard?.Name is "Sprite" or "NineSlice" ? standard.Name : null;

    private static bool DrawsWithoutTexture(StateSave state, string prefix, string standardType)
    {
        if (state.GetValueRecursive(prefix + "Visible") is false)
        {
            return false;
        }
        if (!string.IsNullOrEmpty(state.GetValueRecursive(prefix + "SourceFile") as string))
        {
            return false;
        }
        // A Sprite showing another element's render target ignores Source File.
        return standardType != "Sprite"
            || string.IsNullOrEmpty(state.GetValueRecursive(prefix + "RenderTargetTextureSource") as string);
    }

    #endregion
}
