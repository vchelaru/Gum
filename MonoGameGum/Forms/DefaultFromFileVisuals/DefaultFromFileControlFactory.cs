using Gum.Forms.Controls;
using Gum.Wireframe;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;

namespace Gum.Forms.DefaultFromFileVisuals;

// Creates the Forms control for the generic DefaultFromFile runtimes through its (visual, optional...) constructor,
// so a control whose visual constructor has optional parameters (RadioButton's groupName) is found too. An exception the
// constructor throws surfaces unwrapped.
internal static class DefaultFromFileControlFactory
{
    public static TControl Create<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TControl>(InteractiveGue visual)
        where TControl : FrameworkElement
    {
        foreach (ConstructorInfo constructor in typeof(TControl).GetConstructors())
        {
            ParameterInfo[] parameters = constructor.GetParameters();
            if (parameters.Length > 0
                && parameters[0].ParameterType.IsInstanceOfType(visual)
                && parameters.Skip(1).All(item => item.IsOptional))
            {
                object?[] arguments = parameters.Select(item => item.DefaultValue).ToArray();
                arguments[0] = visual;
                return (TControl)constructor.Invoke(BindingFlags.DoNotWrapExceptions, binder: null, arguments, culture: null);
            }
        }
        throw new InvalidOperationException($"{typeof(TControl).Name} has no public constructor taking its visual.");
    }
}
