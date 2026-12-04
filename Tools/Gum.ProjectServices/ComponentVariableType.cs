using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using System.Collections.Generic;

namespace Gum.ProjectServices;

/// <summary>
/// The <see cref="VariableSave.Type"/> of a variable whose value is the name of a component in the project, such as
/// ListBox's FrameworkElementTemplate (#8477).
/// </summary>
public static class ComponentVariableType
{
    public const string Name = "Component";

    /// <summary>
    /// Whether <paramref name="variable"/>, stored in <paramref name="container"/>, holds a component name: its own
    /// type says so, or it sets a FormsProperty declared with that type on the element it belongs to (the container
    /// itself, or the type of the instance it names).
    /// </summary>
    public static bool IsComponentVariable(ElementSave container, VariableSave variable)
    {
        if (variable.Type == Name)
        {
            return true;
        }

        ElementSave? declaringElement = container;
        if (!string.IsNullOrEmpty(variable.SourceObject))
        {
            InstanceSave? instance = FormsBehaviorChain.FindInstanceInElementOrBase(container, variable.SourceObject);
            declaringElement = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
        }

        return declaringElement != null
            && FormsBehaviorChain.FindFormsPropertyDeclaration(declaringElement, variable.GetRootName())?.Type == Name;
    }

    /// <summary>
    /// The component variables in every state of every element in <paramref name="project"/> whose value names
    /// <paramref name="element"/>, for the tool's references list. ObjectFinder.GetElementReferencesToThis does not
    /// report them because the type is often known only from a behavior's FormsProperty declaration.
    /// </summary>
    public static List<TypedElementReference> GetReferencesTo(GumProjectSave project, ElementSave element)
    {
        List<TypedElementReference> references = new List<TypedElementReference>();
        foreach (ElementSave owner in project.AllElements)
        {
            foreach (StateSave state in owner.AllStates)
            {
                foreach (VariableSave variable in state.Variables)
                {
                    if (variable.Value as string == element.Name && IsComponentVariable(owner, variable))
                    {
                        references.Add(new TypedElementReference(variable, ReferenceType.ComponentVariable)
                        {
                            OwnerOfReferencingObject = owner,
                            StateSave = state
                        });
                    }
                }
            }
        }
        return references;
    }
}
