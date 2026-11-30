//Code for Component With Spaces (Container)
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_Maui_FullCodegen.Components;
partial class Component_With_SpacesRuntime : global::Gum.GueDeriving.ContainerRuntime
{

    private static bool SuspendLayoutForBuild()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        return wasSuspended;
    }
    public Component_With_SpacesRuntime(bool fullInstantiation = true) : this(fullInstantiation, SuspendLayoutForBuild())
    {
    }
    private Component_With_SpacesRuntime(bool fullInstantiation, bool wasSuspended)
    {
        if(fullInstantiation)
        {
            this.SetContainedObject(new InvisibleRenderable());
        }

        try
        {
            var elementSave = GetGumElementSave();
            if (elementSave != null)
            {
                this.Tag = elementSave;
                this.ElementSave = elementSave;
                global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue(this, elementSave);
            }
            if (this.ElementSave != null)
            {
                this.IsRenderTarget = false;
            }

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this);
            }
            this.AfterFullCreation();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
        if (!wasSuspended)
        {
            this.UpdateFontRecursive();
            this.UpdateLayout();
            this.ReevaluateLiveLayoutReferences();
        }
        CustomInitialize();
    }
    protected virtual void InitializeInstances()
    {
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Component With Spaces");
    protected virtual void AssignParents()
    {
    }
    private void ApplyDefaultVariables()
    {
    }
    partial void CustomInitialize();
}
