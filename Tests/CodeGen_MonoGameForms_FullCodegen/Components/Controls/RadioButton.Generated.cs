//Code for Controls/RadioButton (Container)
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
namespace CodeGen_MonoGameForms_FullCodegen.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/RadioButton", FormsType = typeof(global::Gum.Forms.Controls.RadioButton))]
partial class RadioButton : global::Gum.Forms.Controls.RadioButton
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/RadioButton");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new RadioButton(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(RadioButton)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.RadioButton)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/RadioButton", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum RadioButtonCategory
    {
        EnabledOn,
        EnabledOff,
        DisabledOn,
        DisabledOff,
        HighlightedOn,
        HighlightedOff,
        PushedOn,
        PushedOff,
        FocusedOn,
        FocusedOff,
        HighlightedFocusedOn,
        HighlightedFocusedOff,
        DisabledFocusedOn,
        DisabledFocusedOff,
    }

    public RadioButtonCategory? RadioButtonCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("RadioButtonCategory"))
            {
                case @"EnabledOn": return RadioButtonCategory.EnabledOn;
                case @"EnabledOff": return RadioButtonCategory.EnabledOff;
                case @"DisabledOn": return RadioButtonCategory.DisabledOn;
                case @"DisabledOff": return RadioButtonCategory.DisabledOff;
                case @"HighlightedOn": return RadioButtonCategory.HighlightedOn;
                case @"HighlightedOff": return RadioButtonCategory.HighlightedOff;
                case @"PushedOn": return RadioButtonCategory.PushedOn;
                case @"PushedOff": return RadioButtonCategory.PushedOff;
                case @"FocusedOn": return RadioButtonCategory.FocusedOn;
                case @"FocusedOff": return RadioButtonCategory.FocusedOff;
                case @"HighlightedFocusedOn": return RadioButtonCategory.HighlightedFocusedOn;
                case @"HighlightedFocusedOff": return RadioButtonCategory.HighlightedFocusedOff;
                case @"DisabledFocusedOn": return RadioButtonCategory.DisabledFocusedOn;
                case @"DisabledFocusedOff": return RadioButtonCategory.DisabledFocusedOff;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case RadioButtonCategory.EnabledOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"EnabledOn");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.EnabledOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"EnabledOff");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.DisabledOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"DisabledOn");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "Gray");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
                case RadioButtonCategory.DisabledOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"DisabledOff");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "Gray");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
                case RadioButtonCategory.HighlightedOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"HighlightedOn");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.HighlightedOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"HighlightedOff");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.PushedOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"PushedOn");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.PushedOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"PushedOff");
                    this.FocusedIndicator.Visible = false;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.FocusedOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"FocusedOn");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.FocusedOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"FocusedOff");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.HighlightedFocusedOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"HighlightedFocusedOn");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.HighlightedFocusedOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"HighlightedFocusedOff");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "White");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case RadioButtonCategory.DisabledFocusedOn:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"DisabledFocusedOn");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "Gray");
                    this.Radio.Visual.Visible = true;
                    this.RadioBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
                case RadioButtonCategory.DisabledFocusedOff:
                    this.Visual.RecordAppliedState("RadioButtonCategory", @"DisabledFocusedOff");
                    this.FocusedIndicator.Visible = true;
                    this.Radio.Visual.SetProperty("IconColor", "Gray");
                    this.Radio.Visual.Visible = false;
                    this.RadioBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
            }
        }
    }
    public NineSliceRuntime RadioBackground { get; protected set; }
    public Icon Radio { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }


    public RadioButton(InteractiveGue visual) : base(visual)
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
    public RadioButton() : base(CreateRootVisual())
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
        RadioBackground = new global::Gum.GueDeriving.NineSliceRuntime();
        RadioBackground.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (RadioBackground.ElementSave != null) RadioBackground.AddStatesAndCategoriesRecursivelyToGue(RadioBackground.ElementSave);
        if (RadioBackground.ElementSave != null)
        {
            this.RadioBackground.ExposeChildrenEvents = false;
            this.RadioBackground.Animate = false;
            this.RadioBackground.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.RadioBackground.Height = 0f;
            this.RadioBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.RadioBackground.SourceFileName = @"UISpriteSheet.png";
            this.RadioBackground.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.RadioBackground.TextureHeight = 24;
            this.RadioBackground.TextureTop = 48;
            this.RadioBackground.TextureWidth = 24;
            this.RadioBackground.Width = 0f;
            this.RadioBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.RadioBackground.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.RadioBackground.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.RadioBackground.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.RadioBackground.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        RadioBackground.AfterFullCreation();
        RadioBackground.Tag = this.Visual.ElementSave?.GetInstance("RadioBackground");
        RadioBackground.ElementGueContainingThis = this.Visual;
        RadioBackground.Name = "RadioBackground";
        Radio = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        Radio.Visual.Tag = this.Visual.ElementSave?.GetInstance("Radio");
        Radio.Visual.ElementGueContainingThis = this.Visual;
        Radio.Name = "Radio";
        TextInstance = new global::Gum.GueDeriving.TextRuntime();
        TextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance.ElementSave != null) TextInstance.AddStatesAndCategoriesRecursivelyToGue(TextInstance.ElementSave);
        if (TextInstance.ElementSave != null)
        {
            this.TextInstance.ExposeChildrenEvents = false;
            this.TextInstance.SetProperty("State", "Default");
            this.TextInstance.CustomFontFile = @"";
            this.TextInstance.Font = @"Arial";
            this.TextInstance.FontScale = 1f;
            this.TextInstance.FontSize = 14;
            this.TextInstance.Height = 0f;
            this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.TextInstance.IsBold = false;
            this.TextInstance.IsItalic = false;
            this.TextInstance.LineHeightMultiplier = 1f;
            this.TextInstance.OutlineThickness = 0;
            this.TextInstance.Text = @"Hello";
            this.TextInstance.UseCustomFont = false;
            this.TextInstance.UseFontSmoothing = true;
            this.TextInstance.Width = 0f;
            this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        TextInstance.AfterFullCreation();
        TextInstance.Tag = this.Visual.ElementSave?.GetInstance("TextInstance");
        TextInstance.ElementGueContainingThis = this.Visual;
        TextInstance.Name = "TextInstance";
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
        RadioBackground = this.Visual?.GetGraphicalUiElementByName("RadioBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        Radio = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"Radio");
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/RadioButton");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.RadioBackground);
        RadioBackground.AddChild(Radio.Visual);
        this.Visual.AddChild(this.TextInstance);
        this.Visual.AddChild(this.FocusedIndicator);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.RadioBackground.SetProperty("ColorCategoryState", "Primary");
        this.RadioBackground.SetProperty("StyleCategoryState", "CircleBordered");
        this.RadioBackground.Height = 24f;
        this.RadioBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.RadioBackground.Width = 24f;
        this.RadioBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.RadioBackground.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.RadioBackground.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.RadioBackground.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.RadioBackground.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Radio.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Circle2;
        this.Radio.Visual.SetProperty("IconColor", "White");
        this.Radio.Visual.ExposeChildrenEvents = false;
        this.Radio.Visual.HasEvents = false;
        this.Radio.Visual.Height = 0f;
        this.Radio.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Radio.Visual.Width = 0f;
        this.Radio.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "Normal");
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TextInstance.Text = @"Radio Label";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.Width = -28f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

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
