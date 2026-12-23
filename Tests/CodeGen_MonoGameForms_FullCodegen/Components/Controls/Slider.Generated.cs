//Code for Controls/Slider (Container)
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
[global::Gum.DataTypes.GumElement("Controls/Slider", FormsType = typeof(global::Gum.Forms.Controls.Slider))]
partial class Slider : global::Gum.Forms.Controls.Slider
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/Slider");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Slider(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Slider)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.Slider)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/Slider", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum SliderCategory
    {
        Enabled,
        Disabled,
        DisabledFocused,
        Focused,
        Highlighted,
        HighlightedFocused,
        Pushed,
    }

    public SliderCategory? SliderCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("SliderCategory"))
            {
                case @"Enabled": return SliderCategory.Enabled;
                case @"Disabled": return SliderCategory.Disabled;
                case @"DisabledFocused": return SliderCategory.DisabledFocused;
                case @"Focused": return SliderCategory.Focused;
                case @"Highlighted": return SliderCategory.Highlighted;
                case @"HighlightedFocused": return SliderCategory.HighlightedFocused;
                case @"Pushed": return SliderCategory.Pushed;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case SliderCategory.Enabled:
                    this.Visual.RecordAppliedState("SliderCategory", @"Enabled");
                    this.FocusedIndicator.Visible = false;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Enabled;
                    break;
                case SliderCategory.Disabled:
                    this.Visual.RecordAppliedState("SliderCategory", @"Disabled");
                    this.FocusedIndicator.Visible = false;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Disabled;
                    break;
                case SliderCategory.DisabledFocused:
                    this.Visual.RecordAppliedState("SliderCategory", @"DisabledFocused");
                    this.FocusedIndicator.Visible = true;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Disabled;
                    break;
                case SliderCategory.Focused:
                    this.Visual.RecordAppliedState("SliderCategory", @"Focused");
                    this.FocusedIndicator.Visible = true;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Enabled;
                    break;
                case SliderCategory.Highlighted:
                    this.Visual.RecordAppliedState("SliderCategory", @"Highlighted");
                    this.FocusedIndicator.Visible = false;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Highlighted;
                    break;
                case SliderCategory.HighlightedFocused:
                    this.Visual.RecordAppliedState("SliderCategory", @"HighlightedFocused");
                    this.FocusedIndicator.Visible = true;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Highlighted;
                    break;
                case SliderCategory.Pushed:
                    this.Visual.RecordAppliedState("SliderCategory", @"Pushed");
                    this.FocusedIndicator.Visible = false;
                    this.ThumbInstance.ButtonCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard.ButtonCategory.Enabled;
                    break;
            }
        }
    }
    public ContainerRuntime TrackInstance { get; protected set; }
    public NineSliceRuntime TrackBackground { get; protected set; }
    public ButtonStandard ThumbInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public float SliderPercent
    {
        get => ThumbInstance.Visual.X;
        set => ThumbInstance.Visual.X = value;
    }

    public Slider(InteractiveGue visual) : base(visual)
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
    public Slider() : base(CreateRootVisual())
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
            this.Visual.Height = 24f;
             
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
        TrackInstance = new global::Gum.GueDeriving.ContainerRuntime();
        TrackInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (TrackInstance.ElementSave != null) TrackInstance.AddStatesAndCategoriesRecursivelyToGue(TrackInstance.ElementSave);
        if (TrackInstance.ElementSave != null)
        {
            this.TrackInstance.IsRenderTarget = false;
        }
        TrackInstance.AfterFullCreation();
        TrackInstance.Tag = this.Visual.ElementSave?.GetInstance("TrackInstance");
        TrackInstance.ElementGueContainingThis = this.Visual;
        TrackInstance.Name = "TrackInstance";
        TrackBackground = new global::Gum.GueDeriving.NineSliceRuntime();
        TrackBackground.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (TrackBackground.ElementSave != null) TrackBackground.AddStatesAndCategoriesRecursivelyToGue(TrackBackground.ElementSave);
        if (TrackBackground.ElementSave != null)
        {
            this.TrackBackground.ExposeChildrenEvents = false;
            this.TrackBackground.Animate = false;
            this.TrackBackground.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.TrackBackground.Height = 0f;
            this.TrackBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.TrackBackground.SourceFileName = @"UISpriteSheet.png";
            this.TrackBackground.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.TrackBackground.TextureHeight = 24;
            this.TrackBackground.TextureTop = 48;
            this.TrackBackground.TextureWidth = 24;
            this.TrackBackground.Width = 0f;
            this.TrackBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.TrackBackground.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.TrackBackground.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.TrackBackground.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.TrackBackground.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        TrackBackground.AfterFullCreation();
        TrackBackground.Tag = this.Visual.ElementSave?.GetInstance("TrackBackground");
        TrackBackground.ElementGueContainingThis = this.Visual;
        TrackBackground.Name = "TrackBackground";
        ThumbInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ButtonStandard();
        ThumbInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("ThumbInstance");
        ThumbInstance.Visual.ElementGueContainingThis = this.Visual;
        ThumbInstance.Name = "ThumbInstance";
        FocusedIndicator = new global::Gum.GueDeriving.NineSliceRuntime();
        FocusedIndicator.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (FocusedIndicator.ElementSave != null) FocusedIndicator.AddStatesAndCategoriesRecursivelyToGue(FocusedIndicator.ElementSave);
        if (FocusedIndicator.ElementSave != null)
        {
            this.FocusedIndicator.ExposeChildrenEvents = false;
            this.FocusedIndicator.Animate = false;
            this.FocusedIndicator.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.FocusedIndicator.Height = 0f;
            this.FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.FocusedIndicator.SourceFileName = @"UISpriteSheet.png";
            this.FocusedIndicator.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.FocusedIndicator.TextureHeight = 24;
            this.FocusedIndicator.TextureTop = 48;
            this.FocusedIndicator.TextureWidth = 24;
            this.FocusedIndicator.Width = 0f;
            this.FocusedIndicator.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.FocusedIndicator.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.FocusedIndicator.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.FocusedIndicator.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.FocusedIndicator.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        FocusedIndicator.AfterFullCreation();
        FocusedIndicator.Tag = this.Visual.ElementSave?.GetInstance("FocusedIndicator");
        FocusedIndicator.ElementGueContainingThis = this.Visual;
        FocusedIndicator.Name = "FocusedIndicator";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        TrackInstance = this.Visual?.GetGraphicalUiElementByName("TrackInstance") as global::Gum.GueDeriving.ContainerRuntime;
        TrackBackground = this.Visual?.GetGraphicalUiElementByName("TrackBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        ThumbInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandard>(this.Visual,"ThumbInstance");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/Slider");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.TrackInstance);
        TrackInstance.AddChild(TrackBackground);
        TrackInstance.AddChild(ThumbInstance.Visual);
        this.Visual.AddChild(this.FocusedIndicator);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.TrackInstance.Height = 0f;
        this.TrackInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TrackInstance.Width = -32f;
        this.TrackInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TrackInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.TrackInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.TrackInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TrackInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TrackBackground.SetProperty("ColorCategoryState", "DarkGray");
        this.TrackBackground.SetProperty("StyleCategoryState", "Bordered");
        this.TrackBackground.Height = 8f;
        this.TrackBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.TrackBackground.Width = 0f;

        this.ThumbInstance.ButtonDisplayText = @"";
        this.ThumbInstance.Visual.Height = 24f;
        this.ThumbInstance.Visual.Width = 32f;
        this.ThumbInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ThumbInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;
        this.ThumbInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.ThumbInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.FocusedIndicator.SetProperty("ColorCategoryState", "Warning");
        this.FocusedIndicator.SetProperty("StyleCategoryState", "Solid");
        this.FocusedIndicator.Height = 2f;
        this.FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.FocusedIndicator.Visible = false;
        this.FocusedIndicator.Y = 2f;
        this.FocusedIndicator.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.FocusedIndicator.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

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
