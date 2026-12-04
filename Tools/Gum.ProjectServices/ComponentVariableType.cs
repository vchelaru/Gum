using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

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
}
