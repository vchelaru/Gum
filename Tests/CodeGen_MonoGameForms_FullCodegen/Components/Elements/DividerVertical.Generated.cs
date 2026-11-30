//Code for Elements/DividerVertical (Container)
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
[global::Gum.DataTypes.GumElement("Elements/DividerVertical")]
partial class DividerVertical : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("Elements/DividerVertical");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new DividerVertical(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(DividerVertical)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Elements/DividerVertical", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public SpriteRuntime AccentTop { get; protected set; }
    public SpriteRuntime Line { get; protected set; }
    public SpriteRuntime AccentRight { get; protected set; }

    public DividerVertical(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public DividerVertical() : base(new ContainerRuntime())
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
            this.Visual.Height = 128f;
             
            this.Visual.Width = 0f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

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
        AccentTop = new global::Gum.GueDeriving.SpriteRuntime();
        AccentTop.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (AccentTop.ElementSave != null) AccentTop.AddStatesAndCategoriesRecursivelyToGue(AccentTop.ElementSave);
        if (AccentTop.ElementSave != null) AccentTop.SetInitialState();
        AccentTop.AfterFullCreation();
        AccentTop.Tag = this.Visual.ElementSave?.GetInstance("AccentTop");
        AccentTop.ElementGueContainingThis = this.Visual;
        AccentTop.Name = "AccentTop";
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
        AccentTop = this.Visual?.GetGraphicalUiElementByName("AccentTop") as global::Gum.GueDeriving.SpriteRuntime;
        Line = this.Visual?.GetGraphicalUiElementByName("Line") as global::Gum.GueDeriving.SpriteRuntime;
        AccentRight = this.Visual?.GetGraphicalUiElementByName("AccentRight") as global::Gum.GueDeriving.SpriteRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Elements/DividerVertical");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.AccentTop);
        this.Visual.AddChild(this.Line);
        this.Visual.AddChild(this.AccentRight);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.AccentTop.SetProperty("ColorCategoryState", "Gray");
        this.AccentTop.Height = 100f;
        this.AccentTop.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.AccentTop.SourceFileName = @"UISpriteSheet.png";
        this.AccentTop.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.AccentTop.TextureHeight = 3;
        this.AccentTop.TextureLeft = 281;
        this.AccentTop.TextureTop = 0;
        this.AccentTop.TextureWidth = 3;
        this.AccentTop.Width = 100f;
        this.AccentTop.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.AccentTop.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Line.SetProperty("ColorCategoryState", "Gray");
        this.Line.Height = -8f;
        this.Line.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Line.SourceFileName = @"UISpriteSheet.png";
        this.Line.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.Line.TextureHeight = 1;
        this.Line.TextureLeft = 281;
        this.Line.TextureTop = 1;
        this.Line.TextureWidth = 3;
        this.Line.Width = 1f;
        this.Line.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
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
        this.AccentRight.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.AccentRight.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.AccentRight.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        this.AccentRight.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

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
