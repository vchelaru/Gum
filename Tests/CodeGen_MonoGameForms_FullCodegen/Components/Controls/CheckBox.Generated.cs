//Code for Controls/CheckBox (Container)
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
[global::Gum.DataTypes.GumElement("Controls/CheckBox", FormsType = typeof(global::Gum.Forms.Controls.CheckBox))]
partial class CheckBox : global::Gum.Forms.Controls.CheckBox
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/CheckBox");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new CheckBox(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(CheckBox)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.CheckBox)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/CheckBox", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum CheckBoxCategory
    {
        EnabledOn,
        EnabledOff,
        EnabledIndeterminate,
        DisabledOn,
        DisabledOff,
        DisabledIndeterminate,
        HighlightedOn,
        HighlightedOff,
        HighlightedIndeterminate,
        PushedOn,
        PushedOff,
        PushedIndeterminate,
        FocusedOn,
        FocusedOff,
        FocusedIndeterminate,
        HighlightedFocusedOn,
        HighlightedFocusedOff,
        HighlightedFocusedIndeterminate,
        DisabledFocusedOn,
        DisabledFocusedOff,
        DisabledFocusedIndeterminate,
    }

    public CheckBoxCategory? CheckBoxCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("CheckBoxCategory"))
            {
                case @"EnabledOn": return CheckBoxCategory.EnabledOn;
                case @"EnabledOff": return CheckBoxCategory.EnabledOff;
                case @"EnabledIndeterminate": return CheckBoxCategory.EnabledIndeterminate;
                case @"DisabledOn": return CheckBoxCategory.DisabledOn;
                case @"DisabledOff": return CheckBoxCategory.DisabledOff;
                case @"DisabledIndeterminate": return CheckBoxCategory.DisabledIndeterminate;
                case @"HighlightedOn": return CheckBoxCategory.HighlightedOn;
                case @"HighlightedOff": return CheckBoxCategory.HighlightedOff;
                case @"HighlightedIndeterminate": return CheckBoxCategory.HighlightedIndeterminate;
                case @"PushedOn": return CheckBoxCategory.PushedOn;
                case @"PushedOff": return CheckBoxCategory.PushedOff;
                case @"PushedIndeterminate": return CheckBoxCategory.PushedIndeterminate;
                case @"FocusedOn": return CheckBoxCategory.FocusedOn;
                case @"FocusedOff": return CheckBoxCategory.FocusedOff;
                case @"FocusedIndeterminate": return CheckBoxCategory.FocusedIndeterminate;
                case @"HighlightedFocusedOn": return CheckBoxCategory.HighlightedFocusedOn;
                case @"HighlightedFocusedOff": return CheckBoxCategory.HighlightedFocusedOff;
                case @"HighlightedFocusedIndeterminate": return CheckBoxCategory.HighlightedFocusedIndeterminate;
                case @"DisabledFocusedOn": return CheckBoxCategory.DisabledFocusedOn;
                case @"DisabledFocusedOff": return CheckBoxCategory.DisabledFocusedOff;
                case @"DisabledFocusedIndeterminate": return CheckBoxCategory.DisabledFocusedIndeterminate;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case CheckBoxCategory.EnabledOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"EnabledOn");
                    break;
                case CheckBoxCategory.EnabledOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"EnabledOff");
                    break;
                case CheckBoxCategory.EnabledIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"EnabledIndeterminate");
                    break;
                case CheckBoxCategory.DisabledOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "Gray");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledOn");
                    break;
                case CheckBoxCategory.DisabledOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledOff");
                    break;
                case CheckBoxCategory.DisabledIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "Gray");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledIndeterminate");
                    break;
                case CheckBoxCategory.HighlightedOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedOn");
                    break;
                case CheckBoxCategory.HighlightedOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedOff");
                    break;
                case CheckBoxCategory.HighlightedIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedIndeterminate");
                    break;
                case CheckBoxCategory.PushedOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"PushedOn");
                    break;
                case CheckBoxCategory.PushedOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"PushedOff");
                    break;
                case CheckBoxCategory.PushedIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"PushedIndeterminate");
                    break;
                case CheckBoxCategory.FocusedOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"FocusedOn");
                    break;
                case CheckBoxCategory.FocusedOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"FocusedOff");
                    break;
                case CheckBoxCategory.FocusedIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"FocusedIndeterminate");
                    break;
                case CheckBoxCategory.HighlightedFocusedOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedFocusedOn");
                    break;
                case CheckBoxCategory.HighlightedFocusedOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedFocusedOff");
                    break;
                case CheckBoxCategory.HighlightedFocusedIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"HighlightedFocusedIndeterminate");
                    break;
                case CheckBoxCategory.DisabledFocusedOn:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "Gray");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledFocusedOn");
                    break;
                case CheckBoxCategory.DisabledFocusedOff:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
                    this.Check.Visual.SetProperty("IconColor", "White");
                    this.Check.Visual.Visible = false;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledFocusedOff");
                    break;
                case CheckBoxCategory.DisabledFocusedIndeterminate:
                    this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Dash;
                    this.Check.Visual.SetProperty("IconColor", "Gray");
                    this.Check.Visual.Visible = true;
                    this.CheckboxBackground.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("CheckBoxCategory", @"DisabledFocusedIndeterminate");
                    break;
            }
        }
    }
    public NineSliceRuntime CheckboxBackground { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public Icon Check { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }


    public CheckBox(InteractiveGue visual) : base(visual)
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
    public CheckBox() : base(CreateRootVisual())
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
        CheckboxBackground = new global::Gum.GueDeriving.NineSliceRuntime();
        CheckboxBackground.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (CheckboxBackground.ElementSave != null) CheckboxBackground.AddStatesAndCategoriesRecursivelyToGue(CheckboxBackground.ElementSave);
        if (CheckboxBackground.ElementSave != null)
        {
            this.CheckboxBackground.ExposeChildrenEvents = false;
            this.CheckboxBackground.Animate = false;
            this.CheckboxBackground.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.CheckboxBackground.Height = 0f;
            this.CheckboxBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.CheckboxBackground.SourceFileName = @"UISpriteSheet.png";
            this.CheckboxBackground.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.CheckboxBackground.TextureHeight = 24;
            this.CheckboxBackground.TextureTop = 48;
            this.CheckboxBackground.TextureWidth = 24;
            this.CheckboxBackground.Width = 0f;
            this.CheckboxBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.CheckboxBackground.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.CheckboxBackground.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.CheckboxBackground.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.CheckboxBackground.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        CheckboxBackground.AfterFullCreation();
        CheckboxBackground.Tag = this.Visual.ElementSave?.GetInstance("CheckboxBackground");
        CheckboxBackground.ElementGueContainingThis = this.Visual;
        CheckboxBackground.Name = "CheckboxBackground";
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
        Check = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        Check.Visual.Tag = this.Visual.ElementSave?.GetInstance("Check");
        Check.Visual.ElementGueContainingThis = this.Visual;
        Check.Name = "Check";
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
        CheckboxBackground = this.Visual?.GetGraphicalUiElementByName("CheckboxBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        Check = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"Check");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/CheckBox");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.CheckboxBackground);
        this.Visual.AddChild(this.TextInstance);
        CheckboxBackground.AddChild(Check.Visual);
        this.Visual.AddChild(this.FocusedIndicator);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.CheckboxBackground.SetProperty("ColorCategoryState", "Primary");
        this.CheckboxBackground.SetProperty("StyleCategoryState", "Bordered");
        this.CheckboxBackground.Height = 24f;
        this.CheckboxBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.CheckboxBackground.Width = 24f;
        this.CheckboxBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.CheckboxBackground.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.CheckboxBackground.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "Normal");
        this.TextInstance.Height = 32f;
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.Text = @"Checkbox Label";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.Width = -28f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.Check.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Check;
        this.Check.Visual.SetProperty("IconColor", "White");
        this.Check.Visual.ExposeChildrenEvents = false;
        this.Check.Visual.HasEvents = false;
        this.Check.Visual.Height = 0f;
        this.Check.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Check.Visual.Width = 0f;
        this.Check.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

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
