//Code for Elements/DividerHorizontal (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components.Elements;
[global::Gum.DataTypes.GumElement("Elements/DividerHorizontal")]
partial class DividerHorizontal : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("Elements/DividerHorizontal");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new DividerHorizontal(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(DividerHorizontal)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Elements/DividerHorizontal", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public SpriteRuntime AccentLeft { get; protected set; }
    public SpriteRuntime Line { get; protected set; }
    public SpriteRuntime AccentRight { get; protected set; }

    public DividerHorizontal(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public DividerHorizontal() : base(new ContainerRuntime())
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
            this.Visual.Height = 0f;
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
             
            this.Visual.Width = 128f;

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
        AccentLeft = new global::Gum.GueDeriving.SpriteRuntime();
        AccentLeft.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (AccentLeft.ElementSave != null) AccentLeft.AddStatesAndCategoriesRecursivelyToGue(AccentLeft.ElementSave);
        if (AccentLeft.ElementSave != null) AccentLeft.SetInitialState();
        AccentLeft.AfterFullCreation();
        AccentLeft.Tag = this.Visual.ElementSave?.GetInstance("AccentLeft");
        AccentLeft.ElementGueContainingThis = this.Visual;
        AccentLeft.Name = "AccentLeft";
        Line = new global::Gum.GueDeriving.SpriteRuntime();
        Line.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (Line.ElementSave != null) Line.AddStatesAndCategoriesRecursivelyToGue(Line.ElementSave);
        if (Line.ElementSave != null) Line.SetInitialState();
        Line.AfterFullCreation();
        Line.Tag = this.Visual.ElementSave?.GetInstance("Line");
        Line.ElementGueContainingThis = this.Visual;
        Line.Name = "Line";
        AccentRight = new global::Gum.GueDeriving.SpriteRuntime();
        AccentRight.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (AccentRight.ElementSave != null) AccentRight.AddStatesAndCategoriesRecursivelyToGue(AccentRight.ElementSave);
        if (AccentRight.ElementSave != null) AccentRight.SetInitialState();
        AccentRight.AfterFullCreation();
        AccentRight.Tag = this.Visual.ElementSave?.GetInstance("AccentRight");
        AccentRight.ElementGueContainingThis = this.Visual;
        AccentRight.Name = "AccentRight";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        AccentLeft = this.Visual?.GetGraphicalUiElementByName("AccentLeft") as global::Gum.GueDeriving.SpriteRuntime;
        Line = this.Visual?.GetGraphicalUiElementByName("Line") as global::Gum.GueDeriving.SpriteRuntime;
        AccentRight = this.Visual?.GetGraphicalUiElementByName("AccentRight") as global::Gum.GueDeriving.SpriteRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Elements/DividerHorizontal");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.AccentLeft);
        this.Visual.AddChild(this.Line);
        this.Visual.AddChild(this.AccentRight);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.AccentLeft.SetProperty("ColorCategoryState", "Gray");
        this.AccentLeft.Height = 100f;
        this.AccentLeft.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.AccentLeft.SourceFileName = @"UISpriteSheet.png";
        this.AccentLeft.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.AccentLeft.TextureHeight = 3;
        this.AccentLeft.TextureLeft = 281;
        this.AccentLeft.TextureTop = 0;
        this.AccentLeft.TextureWidth = 3;
        this.AccentLeft.Width = 100f;

        this.Line.SetProperty("ColorCategoryState", "Gray");
        this.Line.Height = 100f;
        this.Line.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.Line.SourceFileName = @"UISpriteSheet.png";
        this.Line.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.Line.TextureHeight = 1;
        this.Line.TextureLeft = 281;
        this.Line.TextureTop = 1;
        this.Line.TextureWidth = 3;
        this.Line.Width = -8f;
        this.Line.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Line.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Line.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Line.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Line.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.AccentRight.SetProperty("ColorCategoryState", "Gray");
        this.AccentRight.Height = 100f;
        this.AccentRight.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.AccentRight.SourceFileName = @"UISpriteSheet.png";
        this.AccentRight.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.AccentRight.TextureHeight = 3;
        this.AccentRight.TextureLeft = 281;
        this.AccentRight.TextureTop = 0;
        this.AccentRight.TextureWidth = 3;
        this.AccentRight.Width = 100f;
        this.AccentRight.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.AccentRight.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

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
