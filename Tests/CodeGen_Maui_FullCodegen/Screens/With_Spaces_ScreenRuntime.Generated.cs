//Code for With Spaces Screen
using CodeGen_Maui_FullCodegen.Components;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_Maui_FullCodegen.Screens;
partial class With_Spaces_ScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    public ContainerRuntime Container_With_Spaces { get; protected set; }
    public ContainerRuntime Parent_With_Spaces { get; protected set; }
    public ContainerRuntime Child_With_Spaces { get; protected set; }
    public Component_With_SpacesRuntime Component_With_SpacesInstance { get; protected set; }
    public Component_With_SpacesRuntime Component_With_SpacesInstance1 { get; protected set; }

    private static bool SuspendLayoutForBuild()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        return wasSuspended;
    }
    public With_Spaces_ScreenRuntime(bool fullInstantiation = true) : this(fullInstantiation, SuspendLayoutForBuild())
    {
    }
    private With_Spaces_ScreenRuntime(bool fullInstantiation, bool wasSuspended)
    {
        if(fullInstantiation)
        {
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
        Container_With_Spaces = new global::Gum.GueDeriving.ContainerRuntime();
        Container_With_Spaces.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (Container_With_Spaces.ElementSave != null) Container_With_Spaces.AddStatesAndCategoriesRecursivelyToGue(Container_With_Spaces.ElementSave);
        if (Container_With_Spaces.ElementSave != null)
        {
            this.Container_With_Spaces.IsRenderTarget = false;
        }
        Container_With_Spaces.AfterFullCreation();
        Container_With_Spaces.Tag = this.ElementSave?.GetInstance("Container With Spaces");
        Container_With_Spaces.ElementGueContainingThis = this;
        Container_With_Spaces.Name = "Container With Spaces";
        Parent_With_Spaces = new global::Gum.GueDeriving.ContainerRuntime();
        Parent_With_Spaces.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (Parent_With_Spaces.ElementSave != null) Parent_With_Spaces.AddStatesAndCategoriesRecursivelyToGue(Parent_With_Spaces.ElementSave);
        if (Parent_With_Spaces.ElementSave != null)
        {
            this.Parent_With_Spaces.IsRenderTarget = false;
        }
        Parent_With_Spaces.AfterFullCreation();
        Parent_With_Spaces.Tag = this.ElementSave?.GetInstance("Parent With Spaces");
        Parent_With_Spaces.ElementGueContainingThis = this;
        Parent_With_Spaces.Name = "Parent With Spaces";
        Child_With_Spaces = new global::Gum.GueDeriving.ContainerRuntime();
        Child_With_Spaces.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (Child_With_Spaces.ElementSave != null) Child_With_Spaces.AddStatesAndCategoriesRecursivelyToGue(Child_With_Spaces.ElementSave);
        if (Child_With_Spaces.ElementSave != null)
        {
            this.Child_With_Spaces.IsRenderTarget = false;
        }
        Child_With_Spaces.AfterFullCreation();
        Child_With_Spaces.Tag = this.ElementSave?.GetInstance("Child With Spaces");
        Child_With_Spaces.ElementGueContainingThis = this;
        Child_With_Spaces.Name = "Child With Spaces";
        Component_With_SpacesInstance = new CodeGen_Maui_FullCodegen.Components.Component_With_SpacesRuntime();
        Component_With_SpacesInstance.Tag = this.ElementSave?.GetInstance("Component With SpacesInstance");
        Component_With_SpacesInstance.ElementGueContainingThis = this;
        Component_With_SpacesInstance.Name = "Component With SpacesInstance";
        Component_With_SpacesInstance1 = new CodeGen_Maui_FullCodegen.Components.Component_With_SpacesRuntime();
        Component_With_SpacesInstance1.Tag = this.ElementSave?.GetInstance("Component With SpacesInstance1");
        Component_With_SpacesInstance1.ElementGueContainingThis = this;
        Component_With_SpacesInstance1.Name = "Component With SpacesInstance1";
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("With Spaces Screen");
    protected virtual void AssignParents()
    {
        this.WhatThisContains.Add(Container_With_Spaces);
        this.WhatThisContains.Add(Parent_With_Spaces);
        Parent_With_Spaces.Children.Add(Child_With_Spaces);
        this.WhatThisContains.Add(Component_With_SpacesInstance);
        this.WhatThisContains.Add(Component_With_SpacesInstance1);
    }
    private void ApplyDefaultVariables()
    {
        this.Width = 0f;
        this.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Height = 0f;
        this.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;





    }
    partial void CustomInitialize();
}
