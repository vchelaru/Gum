using Gum.Forms.Controls;
using Gum.GueDeriving;
using System.Diagnostics.CodeAnalysis;

namespace Gum.Forms.DefaultFromFileVisuals;

/// <summary>
/// The by-name visual for a component whose root standard is Text and which has a Forms behavior.
/// It is a <see cref="TextRuntime"/>, so the Text values set on the component (font, alignment, ...)
/// have a place to live, and it creates the <typeparamref name="TControl"/> the behavior names.
/// </summary>
public class DefaultFromFileTextRuntime<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TControl>
    : TextRuntime where TControl : FrameworkElement
{
    public DefaultFromFileTextRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true) :
        base()
    { }

    public override void AfterFullCreation()
    {
        base.AfterFullCreation();
        if (FormsControl == null)
        {
            FormsControlAsObject = DefaultFromFileControlFactory.Create<TControl>(this);
            BehaviorFormsPropertyApplier.ApplyToCreatedControl(this);
        }
    }

    public TControl? FormsControl => FormsControlAsObject as TControl;
}
