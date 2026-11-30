//Code for StandardsContainerComponent (Container)
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_Maui_FullCodegen.Components;
partial class StandardsContainerComponentRuntime : global::Gum.GueDeriving.ContainerRuntime
{
    public ArcRuntime ArcInstance { get; protected set; }
    public CircleRuntime CircleInstance { get; protected set; }
    public ColoredCircleRuntime ColoredCircleInstance { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance { get; protected set; }
    public RoundedRectangleRuntime RoundedRectangleInstance { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }

    private static bool SuspendLayoutForBuild()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        return wasSuspended;
    }
    public StandardsContainerComponentRuntime(bool fullInstantiation = true) : this(fullInstantiation, SuspendLayoutForBuild())
    {
    }
    private StandardsContainerComponentRuntime(bool fullInstantiation, bool wasSuspended)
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
            this.Height = 274f;
            this.Width = 470f;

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
        ArcInstance = new global::Gum.GueDeriving.ArcRuntime();
        ArcInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Arc");
        if (ArcInstance.ElementSave != null) ArcInstance.AddStatesAndCategoriesRecursivelyToGue(ArcInstance.ElementSave);
        if (ArcInstance.ElementSave != null) ArcInstance.SetInitialState();
        ArcInstance.AfterFullCreation();
        ArcInstance.Tag = this.ElementSave?.GetInstance("ArcInstance");
        ArcInstance.ElementGueContainingThis = this;
        ArcInstance.Name = "ArcInstance";
        CircleInstance = new global::Gum.GueDeriving.CircleRuntime();
        CircleInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Circle");
        if (CircleInstance.ElementSave != null) CircleInstance.AddStatesAndCategoriesRecursivelyToGue(CircleInstance.ElementSave);
        if (CircleInstance.ElementSave != null) CircleInstance.SetInitialState();
        CircleInstance.AfterFullCreation();
        CircleInstance.Tag = this.ElementSave?.GetInstance("CircleInstance");
        CircleInstance.ElementGueContainingThis = this;
        CircleInstance.Name = "CircleInstance";
        ColoredCircleInstance = new global::Gum.GueDeriving.ColoredCircleRuntime();
        ColoredCircleInstance.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredCircle");
        if (ColoredCircleInstance.ElementSave != null) ColoredCircleInstance.AddStatesAndCategoriesRecursivelyToGue(ColoredCircleInstance.ElementSave);
        if (ColoredCircleInstance.ElementSave != null) ColoredCircleInstance.SetInitialState();
        ColoredCircleInstance.AfterFullCreation();
        ColoredCircleInstance.Tag = this.ElementSave?.GetInstance("ColoredCircleInstance");
        ColoredCircleInstance.ElementGueContainingThis = this;
        ColoredCircleInstance.Name = "ColoredCircleInstance";
        ColoredRectangleInstance = new global::Gum.GueDeriving.ColoredRectangleRuntime();
        ColoredRectangleInstance.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (ColoredRectangleInstance.ElementSave != null) ColoredRectangleInstance.AddStatesAndCategoriesRecursivelyToGue(ColoredRectangleInstance.ElementSave);
        if (ColoredRectangleInstance.ElementSave != null) ColoredRectangleInstance.SetInitialState();
        ColoredRectangleInstance.AfterFullCreation();
        ColoredRectangleInstance.Tag = this.ElementSave?.GetInstance("ColoredRectangleInstance");
        ColoredRectangleInstance.ElementGueContainingThis = this;
        ColoredRectangleInstance.Name = "ColoredRectangleInstance";
        RoundedRectangleInstance = new global::Gum.GueDeriving.RoundedRectangleRuntime();
        RoundedRectangleInstance.ElementSave = ObjectFinder.Self.GetStandardElement("RoundedRectangle");
        if (RoundedRectangleInstance.ElementSave != null) RoundedRectangleInstance.AddStatesAndCategoriesRecursivelyToGue(RoundedRectangleInstance.ElementSave);
        if (RoundedRectangleInstance.ElementSave != null) RoundedRectangleInstance.SetInitialState();
        RoundedRectangleInstance.AfterFullCreation();
        RoundedRectangleInstance.Tag = this.ElementSave?.GetInstance("RoundedRectangleInstance");
        RoundedRectangleInstance.ElementGueContainingThis = this;
        RoundedRectangleInstance.Name = "RoundedRectangleInstance";
        TextInstance = new global::Gum.GueDeriving.TextRuntime();
        TextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance.ElementSave != null) TextInstance.AddStatesAndCategoriesRecursivelyToGue(TextInstance.ElementSave);
        if (TextInstance.ElementSave != null)
        {
            this.TextInstance.ExposeChildrenEvents = false;
            this.TextInstance.CustomFontFile = @"";
            this.TextInstance.Font = @"Arial";
            this.TextInstance.FontScale = 1f;
            this.TextInstance.FontSize = 18;
            this.TextInstance.Height = 50f;
            this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance.IsBold = false;
            this.TextInstance.IsItalic = false;
            this.TextInstance.LineHeightMultiplier = 1f;
            this.TextInstance.OutlineThickness = 0;
            this.TextInstance.Text = @"Hello";
            this.TextInstance.UseCustomFont = false;
            this.TextInstance.UseFontSmoothing = true;
            this.TextInstance.Width = 100f;
            this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance.AfterFullCreation();
        TextInstance.Tag = this.ElementSave?.GetInstance("TextInstance");
        TextInstance.ElementGueContainingThis = this;
        TextInstance.Name = "TextInstance";
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("StandardsContainerComponent");
    protected virtual void AssignParents()
    {
        this.Children.Add(ArcInstance);
        this.Children.Add(CircleInstance);
        this.Children.Add(ColoredCircleInstance);
        this.Children.Add(ColoredRectangleInstance);
        this.Children.Add(RoundedRectangleInstance);
        this.Children.Add(TextInstance);
    }
    private void ApplyDefaultVariables()
    {

        this.CircleInstance.X = 123f;
        this.CircleInstance.Y = 5f;

        this.ColoredCircleInstance.X = 15f;
        this.ColoredCircleInstance.Y = 68f;

        this.ColoredRectangleInstance.X = 130f;
        this.ColoredRectangleInstance.Y = 84f;

        this.RoundedRectangleInstance.CornerRadius = 29f;
        this.RoundedRectangleInstance.Height = 135f;
        this.RoundedRectangleInstance.Width = 143f;
        this.RoundedRectangleInstance.X = 221f;
        this.RoundedRectangleInstance.Y = 44f;

        this.TextInstance.X = 25f;
        this.TextInstance.Y = 203f;

    }
    partial void CustomInitialize();
}
