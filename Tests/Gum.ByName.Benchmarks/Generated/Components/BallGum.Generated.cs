//Code for BallGum (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace BenchGenerated.Components;
[global::Gum.DataTypes.GumElement("BallGum")]
partial class BallGum : global::Gum.Forms.Controls.FrameworkElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        var template = new global::Gum.Forms.VisualTemplate((vm, createForms) =>
        {
            global::Gum.GueDeriving.ContainerRuntime visual;
            global::Gum.DataTypes.ElementSave element;
            var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
            try
            {
                visual = new global::Gum.GueDeriving.ContainerRuntime();
                element = ObjectFinder.Self.GetRequiredElementSave("BallGum");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new BallGum(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(BallGum)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("BallGum", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum BallColorCategory
    {
        Pink,
        Cranberry,
        SkyBlue,
        Orange,
        Butter,
    }

    private BallColorCategory? _ballColorCategoryState;
    public BallColorCategory? BallColorCategoryState
    {
        get => _ballColorCategoryState;
        set
        {
            _ballColorCategoryState = value;
            var appliedDynamically = false;
            if(!appliedDynamically)
            {
                switch (value)
                {
                    case BallColorCategory.Pink:
                        this.Circle.FillBlue = 200;
                        this.Circle.FillGreen = 182;
                        this.Circle.FillRed = 247;
                        break;
                    case BallColorCategory.Cranberry:
                        this.Circle.FillBlue = 74;
                        this.Circle.FillGreen = 38;
                        this.Circle.FillRed = 184;
                        break;
                    case BallColorCategory.SkyBlue:
                        this.Circle.FillBlue = 248;
                        this.Circle.FillGreen = 192;
                        this.Circle.FillRed = 91;
                        break;
                    case BallColorCategory.Orange:
                        this.Circle.FillBlue = 61;
                        this.Circle.FillGreen = 154;
                        this.Circle.FillRed = 255;
                        break;
                    case BallColorCategory.Butter:
                        this.Circle.FillBlue = 122;
                        this.Circle.FillGreen = 226;
                        this.Circle.FillRed = 255;
                        break;
                }
            }
        }
    }
    public CircleRuntime Circle { get; protected set; }
    public CircleRuntime Outline { get; protected set; }
    public RectangleRuntime Highlight { get; protected set; }
    public CircleRuntime Sparkle { get; protected set; }

    public BallGum(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public BallGum() : base(new ContainerRuntime())
    {

        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            var elementSave = GetGumElementSave();
            if (elementSave != null)
            {
                this.Visual.Tag = elementSave;
                this.Visual.ElementSave = elementSave;
                global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue(this.Visual, elementSave);
            }
            if (this.Visual.ElementSave != null)
            {
                ((global::Gum.GueDeriving.ContainerRuntime)this.Visual).IsRenderTarget = false;
                 
            }
            this.Visual.Height = 40f;
            this.Visual.Width = 40f;
            this.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this.Visual);
            }
            this.Visual.AfterFullCreation();
            ReactToGeneratedVisual();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
        if (!wasSuspended)
        {
            this.Visual.UpdateFontRecursive();
            this.Visual.UpdateLayout();
            this.Visual.ReevaluateLiveLayoutReferences();
        }
        CustomInitialize();
    }
    protected virtual void InitializeInstances()
    {
        Circle = new global::Gum.GueDeriving.CircleRuntime();
        Circle.ElementSave = ObjectFinder.Self.GetStandardElement("Circle");
        if (Circle.ElementSave != null) Circle.AddStatesAndCategoriesRecursivelyToGue(Circle.ElementSave);
        if (Circle.ElementSave != null)
        {
            if ((object)this.Circle is global::Gum.Wireframe.InteractiveGue CircleInteractive) CircleInteractive.ExposeChildrenEvents = false;
            this.Circle.Alpha2 = 255;
            this.Circle.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Circle.Blue2 = 0;
            this.Circle.DropshadowOffsetY = 3f;
            this.Circle.GradientInnerRadius = 50f;
            this.Circle.GradientOuterRadius = 100f;
            this.Circle.GradientX2 = 100f;
            this.Circle.GradientY1Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Circle.GradientY2 = 100f;
            this.Circle.GradientY2Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Circle.Green2 = 255;
            this.Circle.Red2 = 255;
            this.Circle.StrokeWidth = 2f;
        }
        Circle.AfterFullCreation();
        Circle.Tag = this.Visual.ElementSave?.GetInstance("Circle");
        Circle.ElementGueContainingThis = this.Visual;
        Circle.Name = "Circle";
        Outline = new global::Gum.GueDeriving.CircleRuntime();
        Outline.ElementSave = ObjectFinder.Self.GetStandardElement("Circle");
        if (Outline.ElementSave != null) Outline.AddStatesAndCategoriesRecursivelyToGue(Outline.ElementSave);
        if (Outline.ElementSave != null)
        {
            if ((object)this.Outline is global::Gum.Wireframe.InteractiveGue OutlineInteractive) OutlineInteractive.ExposeChildrenEvents = false;
            this.Outline.Alpha2 = 255;
            this.Outline.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Outline.Blue2 = 0;
            this.Outline.DropshadowOffsetY = 3f;
            this.Outline.GradientInnerRadius = 50f;
            this.Outline.GradientOuterRadius = 100f;
            this.Outline.GradientX2 = 100f;
            this.Outline.GradientY1Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Outline.GradientY2 = 100f;
            this.Outline.GradientY2Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Outline.Green2 = 255;
            this.Outline.Red2 = 255;
            this.Outline.StrokeWidth = 2f;
        }
        Outline.AfterFullCreation();
        Outline.Tag = this.Visual.ElementSave?.GetInstance("Outline");
        Outline.ElementGueContainingThis = this.Visual;
        Outline.Name = "Outline";
        Highlight = new global::Gum.GueDeriving.RectangleRuntime();
        Highlight.ElementSave = ObjectFinder.Self.GetStandardElement("Rectangle");
        if (Highlight.ElementSave != null) Highlight.AddStatesAndCategoriesRecursivelyToGue(Highlight.ElementSave);
        if (Highlight.ElementSave != null)
        {
            if ((object)this.Highlight is global::Gum.Wireframe.InteractiveGue HighlightInteractive) HighlightInteractive.ExposeChildrenEvents = false;
            this.Highlight.Alpha2 = 255;
            this.Highlight.Blue2 = 0;
            this.Highlight.DropshadowOffsetY = 3f;
            this.Highlight.GradientInnerRadius = 50f;
            this.Highlight.GradientOuterRadius = 100f;
            this.Highlight.GradientX2 = 100f;
            this.Highlight.GradientY1Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Highlight.GradientY2 = 100f;
            this.Highlight.GradientY2Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Highlight.Green2 = 255;
            this.Highlight.Red2 = 255;
            this.Highlight.StrokeWidth = 2f;
        }
        Highlight.AfterFullCreation();
        Highlight.Tag = this.Visual.ElementSave?.GetInstance("Highlight");
        Highlight.ElementGueContainingThis = this.Visual;
        Highlight.Name = "Highlight";
        Sparkle = new global::Gum.GueDeriving.CircleRuntime();
        Sparkle.ElementSave = ObjectFinder.Self.GetStandardElement("Circle");
        if (Sparkle.ElementSave != null) Sparkle.AddStatesAndCategoriesRecursivelyToGue(Sparkle.ElementSave);
        if (Sparkle.ElementSave != null)
        {
            if ((object)this.Sparkle is global::Gum.Wireframe.InteractiveGue SparkleInteractive) SparkleInteractive.ExposeChildrenEvents = false;
            this.Sparkle.Alpha2 = 255;
            this.Sparkle.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Sparkle.Blue2 = 0;
            this.Sparkle.DropshadowOffsetY = 3f;
            this.Sparkle.GradientInnerRadius = 50f;
            this.Sparkle.GradientOuterRadius = 100f;
            this.Sparkle.GradientX2 = 100f;
            this.Sparkle.GradientY1Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Sparkle.GradientY2 = 100f;
            this.Sparkle.GradientY2Units = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Sparkle.Green2 = 255;
            this.Sparkle.Red2 = 255;
            this.Sparkle.StrokeWidth = 2f;
        }
        Sparkle.AfterFullCreation();
        Sparkle.Tag = this.Visual.ElementSave?.GetInstance("Sparkle");
        Sparkle.ElementGueContainingThis = this.Visual;
        Sparkle.Name = "Sparkle";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Circle = this.Visual?.GetGraphicalUiElementByName("Circle") as global::Gum.GueDeriving.CircleRuntime;
        Outline = this.Visual?.GetGraphicalUiElementByName("Outline") as global::Gum.GueDeriving.CircleRuntime;
        Highlight = this.Visual?.GetGraphicalUiElementByName("Highlight") as global::Gum.GueDeriving.RectangleRuntime;
        Sparkle = this.Visual?.GetGraphicalUiElementByName("Sparkle") as global::Gum.GueDeriving.CircleRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("BallGum");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Circle);
        this.Visual.AddChild(this.Outline);
        this.Visual.AddChild(this.Highlight);
        this.Visual.AddChild(this.Sparkle);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Circle.Height = 0f;
        this.Circle.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Circle.IsFilled = true;
        this.Circle.StrokeWidth = 0f;
        this.Circle.Width = 0f;
        this.Circle.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Circle.X = 0f;
        this.Circle.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Circle.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Circle.Y = 0f;
        this.Circle.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Circle.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Outline.Height = 0f;
        this.Outline.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Outline.IsFilled = false;
        this.Outline.StrokeAlpha = 110;
        this.Outline.StrokeBlue = 40;
        this.Outline.StrokeGreen = 16;
        this.Outline.StrokeRed = 20;
        this.Outline.StrokeWidth = 2f;
        this.Outline.Width = 0f;
        this.Outline.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Outline.X = 0f;
        this.Outline.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Outline.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Outline.Y = 0f;
        this.Outline.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Outline.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Highlight.CornerRadius = 5f;
        this.Highlight.FillAlpha = 170;
        this.Highlight.FillBlue = 255;
        this.Highlight.FillGreen = 255;
        this.Highlight.FillRed = 255;
        this.Highlight.Height = 20f;
        this.Highlight.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;
        this.Highlight.IsFilled = true;
        this.Highlight.Rotation = 35f;
        this.Highlight.StrokeWidth = 0f;
        this.Highlight.Width = 38f;
        this.Highlight.WidthUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;
        this.Highlight.X = 36f;
        this.Highlight.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Highlight.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;
        this.Highlight.Y = 30f;
        this.Highlight.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Highlight.YUnits = global::Gum.Converters.GeneralUnitType.Percentage;

        this.Sparkle.FillBlue = 255;
        this.Sparkle.FillGreen = 255;
        this.Sparkle.FillRed = 255;
        this.Sparkle.Height = 22f;
        this.Sparkle.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;
        this.Sparkle.IsFilled = true;
        this.Sparkle.StrokeWidth = 0f;
        this.Sparkle.Visible = false;
        this.Sparkle.Width = 22f;
        this.Sparkle.WidthUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;
        this.Sparkle.X = 30f;
        this.Sparkle.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Sparkle.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;
        this.Sparkle.Y = 26f;
        this.Sparkle.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Sparkle.YUnits = global::Gum.Converters.GeneralUnitType.Percentage;

    }
    private bool _isGeneratedVisualBuilt;
    protected override void ReactToVisualChanged()
    {
        if (_isGeneratedVisualBuilt) base.ReactToVisualChanged();
    }
    private void ReactToGeneratedVisual()
    {
        _isGeneratedVisualBuilt = true;
        ReactToVisualChanged();
    }
    partial void CustomInitialize();
}
