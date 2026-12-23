//Code for Elements/PercentBarIcon (Container)
using CodeGen_MonoGameForms_FullCodegen.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components.Elements;
[global::Gum.DataTypes.GumElement("Elements/PercentBarIcon")]
partial class PercentBarIcon : global::Gum.Forms.Controls.FrameworkElement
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
            var visual = new global::Gum.GueDeriving.ContainerRuntime();
            var element = ObjectFinder.Self.GetRequiredElementSave("Elements/PercentBarIcon");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new PercentBarIcon(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(PercentBarIcon)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Elements/PercentBarIcon", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum BarDecorCategory
    {
        None,
        CautionLines,
        VerticalLines,
    }

    public BarDecorCategory? BarDecorCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("BarDecorCategory"))
            {
                case @"None": return BarDecorCategory.None;
                case @"CautionLines": return BarDecorCategory.CautionLines;
                case @"VerticalLines": return BarDecorCategory.VerticalLines;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case BarDecorCategory.None:
                    this.CautionLinesInstance.Visual.Visible = false;
                    this.VerticalLinesInstance.Visual.Visible = false;
                    this.Visual.RecordAppliedState("BarDecorCategory", @"None");
                    break;
                case BarDecorCategory.CautionLines:
                    this.CautionLinesInstance.Visual.Visible = true;
                    this.VerticalLinesInstance.Visual.Visible = false;
                    this.Visual.RecordAppliedState("BarDecorCategory", @"CautionLines");
                    break;
                case BarDecorCategory.VerticalLines:
                    this.CautionLinesInstance.Visual.Visible = false;
                    this.VerticalLinesInstance.Visual.Visible = true;
                    this.Visual.RecordAppliedState("BarDecorCategory", @"VerticalLines");
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public Icon IconInstance { get; protected set; }
    public NineSliceRuntime BarContainer { get; protected set; }
    public NineSliceRuntime Bar { get; protected set; }
    public CautionLines CautionLinesInstance { get; protected set; }
    public VerticalLines VerticalLinesInstance { get; protected set; }


    public float BarPercent
    {
        get => Bar.Width;
        set => Bar.Width = value;
    }

    public Icon.IconCategory? BarIcon
    {
        get => IconInstance.IconCategoryState;
        set => IconInstance.IconCategoryState = value;
    }


    public PercentBarIcon(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    private static ContainerRuntime CreateRootVisual()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            return new ContainerRuntime();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
    }
    public PercentBarIcon() : base(CreateRootVisual())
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
            this.Visual.Height = 16f;
             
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
        Background = new global::Gum.GueDeriving.NineSliceRuntime();
        Background.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (Background.ElementSave != null) Background.AddStatesAndCategoriesRecursivelyToGue(Background.ElementSave);
        if (Background.ElementSave != null)
        {
            this.Background.ExposeChildrenEvents = false;
            this.Background.Animate = false;
            this.Background.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Background.Height = 0f;
            this.Background.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Background.SourceFileName = @"UISpriteSheet.png";
            this.Background.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.Background.TextureHeight = 24;
            this.Background.TextureTop = 48;
            this.Background.TextureWidth = 24;
            this.Background.Width = 0f;
            this.Background.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Background.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Background.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Background.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.Background.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        Background.AfterFullCreation();
        Background.Tag = this.Visual.ElementSave?.GetInstance("Background");
        Background.ElementGueContainingThis = this.Visual;
        Background.Name = "Background";
        IconInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        IconInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("IconInstance");
        IconInstance.Visual.ElementGueContainingThis = this.Visual;
        IconInstance.Name = "IconInstance";
        BarContainer = new global::Gum.GueDeriving.NineSliceRuntime();
        BarContainer.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (BarContainer.ElementSave != null) BarContainer.AddStatesAndCategoriesRecursivelyToGue(BarContainer.ElementSave);
        if (BarContainer.ElementSave != null)
        {
            this.BarContainer.ExposeChildrenEvents = false;
            this.BarContainer.Animate = false;
            this.BarContainer.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.BarContainer.Height = 0f;
            this.BarContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.BarContainer.SourceFileName = @"UISpriteSheet.png";
            this.BarContainer.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.BarContainer.TextureHeight = 24;
            this.BarContainer.TextureTop = 48;
            this.BarContainer.TextureWidth = 24;
            this.BarContainer.Width = 0f;
            this.BarContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.BarContainer.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.BarContainer.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.BarContainer.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.BarContainer.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        BarContainer.AfterFullCreation();
        BarContainer.Tag = this.Visual.ElementSave?.GetInstance("BarContainer");
        BarContainer.ElementGueContainingThis = this.Visual;
        BarContainer.Name = "BarContainer";
        Bar = new global::Gum.GueDeriving.NineSliceRuntime();
        Bar.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (Bar.ElementSave != null) Bar.AddStatesAndCategoriesRecursivelyToGue(Bar.ElementSave);
        if (Bar.ElementSave != null)
        {
            this.Bar.ExposeChildrenEvents = false;
            this.Bar.Animate = false;
            this.Bar.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Bar.Height = 0f;
            this.Bar.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Bar.SourceFileName = @"UISpriteSheet.png";
            this.Bar.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.Bar.TextureHeight = 24;
            this.Bar.TextureTop = 48;
            this.Bar.TextureWidth = 24;
            this.Bar.Width = 0f;
            this.Bar.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Bar.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Bar.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Bar.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.Bar.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        Bar.AfterFullCreation();
        Bar.Tag = this.Visual.ElementSave?.GetInstance("Bar");
        Bar.ElementGueContainingThis = this.Visual;
        Bar.Name = "Bar";
        CautionLinesInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.CautionLines();
        CautionLinesInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("CautionLinesInstance");
        CautionLinesInstance.Visual.ElementGueContainingThis = this.Visual;
        CautionLinesInstance.Name = "CautionLinesInstance";
        VerticalLinesInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.VerticalLines();
        VerticalLinesInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("VerticalLinesInstance");
        VerticalLinesInstance.Visual.ElementGueContainingThis = this.Visual;
        VerticalLinesInstance.Name = "VerticalLinesInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        IconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance");
        BarContainer = this.Visual?.GetGraphicalUiElementByName("BarContainer") as global::Gum.GueDeriving.NineSliceRuntime;
        Bar = this.Visual?.GetGraphicalUiElementByName("Bar") as global::Gum.GueDeriving.NineSliceRuntime;
        CautionLinesInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<CautionLines>(this.Visual,"CautionLinesInstance");
        VerticalLinesInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<VerticalLines>(this.Visual,"VerticalLinesInstance");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Elements/PercentBarIcon");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        this.Visual.AddChild(this.IconInstance.Visual);
        this.Visual.AddChild(this.BarContainer);
        BarContainer.AddChild(Bar);
        Bar.AddChild(CautionLinesInstance.Visual);
        Bar.AddChild(VerticalLinesInstance.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "DarkGray");
        this.Background.SetProperty("StyleCategoryState", "Bordered");

        this.IconInstance.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Heart;
        this.IconInstance.Visual.SetProperty("IconColor", "Danger");
        this.IconInstance.Visual.Height = -4f;
        this.IconInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.IconInstance.Visual.Width = 100f;
        this.IconInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfOtherDimension;
        this.IconInstance.Visual.X = 2f;
        this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.IconInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.BarContainer.SetProperty("ColorCategoryState", "Black");
        this.BarContainer.SetProperty("StyleCategoryState", "Solid");
        this.BarContainer.Height = -4f;
        this.BarContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BarContainer.Width = -18f;
        this.BarContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BarContainer.X = -2f;
        this.BarContainer.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.BarContainer.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.BarContainer.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.BarContainer.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Bar.SetProperty("ColorCategoryState", "Danger");
        this.Bar.SetProperty("StyleCategoryState", "Solid");
        this.Bar.Width = 25f;
        this.Bar.WidthUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;
        this.Bar.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.Bar.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.CautionLinesInstance.Visual.SetProperty("LineColor", "Black");
        this.CautionLinesInstance.Visual.Height = 0f;
        this.CautionLinesInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.CautionLinesInstance.LineAlpha = 50;
        this.CautionLinesInstance.Visual.Visible = false;
        this.CautionLinesInstance.Visual.Width = 0f;
        this.CautionLinesInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

        this.VerticalLinesInstance.Visual.SetProperty("LineColor", "Black");
        this.VerticalLinesInstance.Visual.Height = 0f;
        this.VerticalLinesInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.VerticalLinesInstance.LineAlpha = 50;
        this.VerticalLinesInstance.Visual.Visible = false;
        this.VerticalLinesInstance.Visual.Width = 0f;
        this.VerticalLinesInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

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
