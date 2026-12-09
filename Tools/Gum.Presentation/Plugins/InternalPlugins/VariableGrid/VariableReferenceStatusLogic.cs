using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using GumRuntime;
using System.Collections;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Tells whether a variable that a reference drives is following it right now (#7512). A right side such as
/// <c>5 / Y</c> is valid, but while <c>Y</c> is 0 it has no value, the variable keeps its last value, and the
/// Variables tab says why on that row. Computed from current values, so it is right for any element on open.
/// </summary>
public interface IVariableReferenceStatusLogic
{
    /// <summary>
    /// Returns the note for the row <paramref name="variableName"/> (such as <c>Not updating: Y is 0, so the reference can't divide by it.</c>), or null when its reference evaluates or it has none.
    /// </summary>
    /// <param name="variableName">The unqualified variable the row shows.</param>
    /// <param name="instance">The instance the row belongs to; null on an element-level row.</param>
    /// <param name="owner">The element that contains the reference list.</param>
    /// <param name="state">The state whose reference list is shown.</param>
    string? GetNote(string variableName, InstanceSave? instance, ElementSave owner, StateSave state);
}

/// <inheritdoc/>
public class VariableReferenceStatusLogic : IVariableReferenceStatusLogic
{
    private const string Prefix = "Not updating: ";

    /// <inheritdoc/>
    public string? GetNote(string variableName, InstanceSave? instance, ElementSave owner, StateSave state)
    {
        // A list the instance's type declares is evaluated where it is written, in that type's scope (#9073).
        if (instance != null)
        {
            VariableListSave? list = state.GetVariableListRecursive(instance.Name + ".VariableReferences");
            ReferenceListDeclaration? declaration = ReferenceListDeclaration.Find(list, instance, owner, ObjectFinder.Self);
            if (declaration?.IsInstanceType == true)
            {
                instance = null;
                owner = declaration.Element;
                state = declaration.State;
            }
        }

        string listName = instance == null ? "VariableReferences" : instance.Name + ".VariableReferences";
        if (state.GetValueRecursive(listName) is not IList lines)
        {
            return null;
        }

        ElementSave? lineOwner = instance == null ? owner : ObjectFinder.Self.GetElementSave(instance);
        foreach (string? line in lines.OfType<string>())
        {
            if (line.TrimStart().StartsWith("//"))
            {
                continue;
            }

            foreach (string expanded in ElementSaveExtensions.ExpandCompositeReferenceLine(line, lineOwner, lines))
            {
                int equalsIndex = expanded.IndexOf('=');
                if (equalsIndex <= 0 || expanded.Substring(0, equalsIndex).Trim() != variableName)
                {
                    continue;
                }

                // Tokens resolve to literals first, as the apply does; a token with no value is GUM0051, not a note.
                string tokenResolved = expanded.Substring(equalsIndex + 1);
                if (!ElementSaveExtensions.TryResolveDesignTokens(ref tokenResolved))
                {
                    continue;
                }
                string resolved = ElementSaveExtensions.ResolveOwnerPrefix(expanded.Substring(0, equalsIndex + 1) + tokenResolved, instance?.Name,
                    ElementSaveExtensions.GetReferencableInstanceNames(owner));
                var assignment = VariableReferenceValidator.ParseAssignment(resolved);
                if (assignment == null || EvaluatedSyntax.GetFunctionCallProblem(assignment.Right) != null)
                {
                    continue;
                }

                // A value computed from the live layout (Index, Absolute*) cannot be known without the canvas.
                if (assignment.Right.DescendantNodesAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax>()
                    .Any(identifier => EvaluatedSyntax.IsLiveLayoutName(identifier.Identifier.Text)))
                {
                    continue;
                }

                EvaluatedSyntax? evaluated = EvaluatedSyntax.FromSyntaxNode(assignment.Right, ElementSaveExtensions.WithFormsPropertyInputs(state, assignment.Right.ToString(), null));
                if (evaluated != null && evaluated.EvaluatedType == null)
                {
                    return Prefix + VariableReferenceValidator.DescribeRightSideFailure(assignment.Right, state, null, owner, instance?.Name, expanded).NoteReason + ".";
                }
            }
        }

        return null;
    }
}
