//Code for Controls/WindowStandard (Container)
using CodeGen_MonoGameForms_FullCodegen.Components.Controls;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/WindowStandard", FormsType = typeof(global::Gum.Forms.Window))]
partial class WindowStandard : global::Gum.Forms.Window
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/WindowStandard");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new WindowStandard(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(WindowStandard)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Window)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/WindowStandard", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public NineSliceRuntime Background { get; protected set; }
    public Panel InnerPanelInstance { get; protected set; }
    public Panel TitleBarInstance { get; protected set; }
    public Panel BorderTopLeftInstance { get; protected set; }
    public Panel BorderTopRightInstance { get; protected set; }
    public Panel BorderBottomLeftInstance { get; protected set; }
    public Panel BorderBottomRightInstance { get; protected set; }
    public Panel BorderTopInstance { get; protected set; }
    public Panel BorderBottomInstance { get; protected set; }
    public Panel BorderLeftInstance { get; protected set; }
    public Panel BorderRightInstance { get; protected set; }

    public WindowStandard(InteractiveGue visual) : base(visual)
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
    public WindowStandard() : base(CreateRootVisual())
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
            this.Visual.MinHeight = 10f;
            this.Visual.MinWidth = 10f;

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
        InnerPanelInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        InnerPanelInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("InnerPanelInstance");
        InnerPanelInstance.Visual.ElementGueContainingThis = this.Visual;
        InnerPanelInstance.Name = "InnerPanelInstance";
        TitleBarInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        TitleBarInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("TitleBarInstance");
        TitleBarInstance.Visual.ElementGueContainingThis = this.Visual;
        TitleBarInstance.Name = "TitleBarInstance";
        BorderTopLeftInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderTopLeftInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderTopLeftInstance");
        BorderTopLeftInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderTopLeftInstance.Name = "BorderTopLeftInstance";
        BorderTopRightInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderTopRightInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderTopRightInstance");
        BorderTopRightInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderTopRightInstance.Name = "BorderTopRightInstance";
        BorderBottomLeftInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderBottomLeftInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderBottomLeftInstance");
        BorderBottomLeftInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderBottomLeftInstance.Name = "BorderBottomLeftInstance";
        BorderBottomRightInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderBottomRightInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderBottomRightInstance");
        BorderBottomRightInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderBottomRightInstance.Name = "BorderBottomRightInstance";
        BorderTopInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderTopInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderTopInstance");
        BorderTopInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderTopInstance.Name = "BorderTopInstance";
        BorderBottomInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderBottomInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderBottomInstance");
        BorderBottomInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderBottomInstance.Name = "BorderBottomInstance";
        BorderLeftInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderLeftInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderLeftInstance");
        BorderLeftInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderLeftInstance.Name = "BorderLeftInstance";
        BorderRightInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Panel();
        BorderRightInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("BorderRightInstance");
        BorderRightInstance.Visual.ElementGueContainingThis = this.Visual;
        BorderRightInstance.Name = "BorderRightInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        InnerPanelInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"InnerPanelInstance");
        TitleBarInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"TitleBarInstance");
        BorderTopLeftInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderTopLeftInstance");
        BorderTopRightInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderTopRightInstance");
        BorderBottomLeftInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderBottomLeftInstance");
        BorderBottomRightInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderBottomRightInstance");
        BorderTopInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderTopInstance");
        BorderBottomInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderBottomInstance");
        BorderLeftInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderLeftInstance");
        BorderRightInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Panel>(this.Visual,"BorderRightInstance");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/WindowStandard");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        this.Visual.AddChild(this.InnerPanelInstance.Visual);
        this.Visual.AddChild(this.TitleBarInstance.Visual);
        this.Visual.AddChild(this.BorderTopLeftInstance.Visual);
        this.Visual.AddChild(this.BorderTopRightInstance.Visual);
        this.Visual.AddChild(this.BorderBottomLeftInstance.Visual);
        this.Visual.AddChild(this.BorderBottomRightInstance.Visual);
        this.Visual.AddChild(this.BorderTopInstance.Visual);
        this.Visual.AddChild(this.BorderBottomInstance.Visual);
        this.Visual.AddChild(this.BorderLeftInstance.Visual);
        this.Visual.AddChild(this.BorderRightInstance.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "Primary");
        this.Background.SetProperty("StyleCategoryState", "Panel");

        this.InnerPanelInstance.Visual.Height = -0f;
        this.InnerPanelInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.InnerPanelInstance.Visual.Width = -0f;
        this.InnerPanelInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.InnerPanelInstance.Visual.X = 0f;
        this.InnerPanelInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.InnerPanelInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.InnerPanelInstance.Visual.Y = 0f;
        this.InnerPanelInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.InnerPanelInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TitleBarInstance.Visual.Height = 24f;
        this.TitleBarInstance.Visual.Width = -0f;
        this.TitleBarInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TitleBarInstance.Visual.X = 0f;
        this.TitleBarInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.TitleBarInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.TitleBarInstance.Visual.Y = 0f;
        this.TitleBarInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.TitleBarInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.BorderTopLeftInstance.Visual.Height = 10f;
        this.BorderTopLeftInstance.Visual.Width = 10f;
        this.BorderTopLeftInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderTopLeftInstance.Visual.X = 0f;
        this.BorderTopLeftInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.BorderTopLeftInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.BorderTopLeftInstance.Visual.Y = 0f;
        this.BorderTopLeftInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.BorderTopLeftInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.BorderTopRightInstance.Visual.Height = 10f;
        this.BorderTopRightInstance.Visual.Width = 10f;
        this.BorderTopRightInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderTopRightInstance.Visual.X = -0f;
        this.BorderTopRightInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.BorderTopRightInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.BorderTopRightInstance.Visual.Y = 0f;
        this.BorderTopRightInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.BorderTopRightInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.BorderBottomLeftInstance.Visual.Height = 10f;
        this.BorderBottomLeftInstance.Visual.Width = 10f;
        this.BorderBottomLeftInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderBottomLeftInstance.Visual.X = 0f;
        this.BorderBottomLeftInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.BorderBottomLeftInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.BorderBottomLeftInstance.Visual.Y = -0f;
        this.BorderBottomLeftInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        this.BorderBottomLeftInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.BorderBottomRightInstance.Visual.Height = 10f;
        this.BorderBottomRightInstance.Visual.Width = 10f;
        this.BorderBottomRightInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderBottomRightInstance.Visual.X = -0f;
        this.BorderBottomRightInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.BorderBottomRightInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.BorderBottomRightInstance.Visual.Y = -0f;
        this.BorderBottomRightInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        this.BorderBottomRightInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.BorderTopInstance.Visual.Height = 10f;
        this.BorderTopInstance.Visual.Width = -20f;
        this.BorderTopInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BorderTopInstance.Visual.X = 0f;
        this.BorderTopInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.BorderTopInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.BorderTopInstance.Visual.Y = 0f;
        this.BorderTopInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.BorderTopInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.BorderBottomInstance.Visual.Height = 10f;
        this.BorderBottomInstance.Visual.Width = -20f;
        this.BorderBottomInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BorderBottomInstance.Visual.X = 0f;
        this.BorderBottomInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.BorderBottomInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.BorderBottomInstance.Visual.Y = -0f;
        this.BorderBottomInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        this.BorderBottomInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.BorderLeftInstance.Visual.Height = -20f;
        this.BorderLeftInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BorderLeftInstance.Visual.Width = 10f;
        this.BorderLeftInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderLeftInstance.Visual.X = 0f;
        this.BorderLeftInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.BorderLeftInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.BorderLeftInstance.Visual.Y = 0f;
        this.BorderLeftInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.BorderLeftInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.BorderRightInstance.Visual.Height = -20f;
        this.BorderRightInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.BorderRightInstance.Visual.Width = 10f;
        this.BorderRightInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.BorderRightInstance.Visual.X = -0f;
        this.BorderRightInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.BorderRightInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.BorderRightInstance.Visual.Y = 0f;
        this.BorderRightInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.BorderRightInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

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
