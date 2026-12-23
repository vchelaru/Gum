//Code for Controls/ButtonStandardIcon (Container)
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
[global::Gum.DataTypes.GumElement("Controls/ButtonStandardIcon")]
partial class ButtonStandardIcon : global::Gum.Forms.Controls.Button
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ButtonStandardIcon");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ButtonStandardIcon(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ButtonStandardIcon)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/ButtonStandardIcon", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum ButtonCategory
    {
        Enabled,
        Disabled,
        Highlighted,
        Pushed,
        HighlightedFocused,
        Focused,
        DisabledFocused,
    }

    public ButtonCategory? ButtonCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("ButtonCategory"))
            {
                case @"Enabled": return ButtonCategory.Enabled;
                case @"Disabled": return ButtonCategory.Disabled;
                case @"Highlighted": return ButtonCategory.Highlighted;
                case @"Pushed": return ButtonCategory.Pushed;
                case @"HighlightedFocused": return ButtonCategory.HighlightedFocused;
                case @"Focused": return ButtonCategory.Focused;
                case @"DisabledFocused": return ButtonCategory.DisabledFocused;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case ButtonCategory.Enabled:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Enabled");
                    this.Background.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = false;
                    this.Icon.Visual.SetProperty("IconColor", "PrimaryDark");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Disabled:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Disabled");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.Icon.Visual.SetProperty("IconColor", "Gray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
                case ButtonCategory.Highlighted:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Highlighted");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.Icon.Visual.SetProperty("IconColor", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Pushed:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Pushed");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.FocusedIndicator.Visible = false;
                    this.Icon.Visual.SetProperty("IconColor", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.HighlightedFocused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"HighlightedFocused");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = true;
                    this.Icon.Visual.SetProperty("IconColor", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Focused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Focused");
                    this.Background.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = true;
                    this.Icon.Visual.SetProperty("IconColor", "PrimaryDark");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.DisabledFocused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"DisabledFocused");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.Icon.Visual.SetProperty("IconColor", "Gray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public Icon Icon { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public Icon.IconCategory? ButtonIcon
    {
        get => Icon.IconCategoryState;
        set => Icon.IconCategoryState = value;
    }

    public string ButtonDisplayText
    {
        get => TextInstance.Text;
        set => TextInstance.Text = value;
    }

    public ButtonStandardIcon(InteractiveGue visual) : base(visual)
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
    public ButtonStandardIcon() : base(CreateRootVisual())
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
            this.Visual.ExposeChildrenEvents = false;
            this.Visual.Height = 32f;
             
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
        Icon = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        Icon.Visual.Tag = this.Visual.ElementSave?.GetInstance("Icon");
        Icon.Visual.ElementGueContainingThis = this.Visual;
        Icon.Name = "Icon";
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
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        Icon = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"Icon");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/ButtonStandardIcon");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        this.Visual.AddChild(this.TextInstance);
        this.Visual.AddChild(this.Icon.Visual);
        this.Visual.AddChild(this.FocusedIndicator);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "Primary");
        this.Background.SetProperty("StyleCategoryState", "Bordered");
        this.Background.Height = 0f;
        this.Background.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Background.Width = 0f;
        this.Background.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Background.X = 0f;
        this.Background.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Background.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Background.Y = 0f;
        this.Background.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Background.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "Strong");
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.Width = -32f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TextInstance.X = 32f;

        this.Icon.Visual.SetProperty("IconColor", "PrimaryDark");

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
