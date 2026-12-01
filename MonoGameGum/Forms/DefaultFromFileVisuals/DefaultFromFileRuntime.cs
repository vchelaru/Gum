using Gum.Forms.Controls;
using Gum.Wireframe;
using System.Diagnostics.CodeAnalysis;

namespace Gum.Forms.DefaultFromFileVisuals;

/// <summary>
/// The by-name visual for a Forms component whose root standard is neither Container nor Text (Sprite, NineSlice,
/// a shape) when the behavior's own runtime would force a container renderable. It keeps the standard's renderable
/// and creates the <typeparamref name="TControl"/> the behavior names.
/// </summary>
public class DefaultFromFileRuntime<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TControl>
    : InteractiveGue where TControl : FrameworkElement
{
    public DefaultFromFileRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true) :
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
