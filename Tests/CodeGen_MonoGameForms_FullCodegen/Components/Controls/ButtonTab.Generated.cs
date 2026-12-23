//Code for Controls/ButtonTab (Container)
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
[global::Gum.DataTypes.GumElement("Controls/ButtonTab")]
partial class ButtonTab : global::Gum.Forms.Controls.Button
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ButtonTab");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ButtonTab(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ButtonTab)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/ButtonTab", () => 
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
                    this.TabText.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Disabled:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Disabled");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.TabText.SetProperty("ColorCategoryState", "Gray");
                    break;
                case ButtonCategory.Highlighted:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Highlighted");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = false;
                    this.TabText.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Pushed:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Pushed");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.FocusedIndicator.Visible = false;
                    this.TabText.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.HighlightedFocused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"HighlightedFocused");
                    this.Background.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.FocusedIndicator.Visible = true;
                    this.TabText.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.Focused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"Focused");
                    this.Background.SetProperty("ColorCategoryState", "Primary");
                    this.FocusedIndicator.Visible = true;
                    this.TabText.SetProperty("ColorCategoryState", "White");
                    break;
                case ButtonCategory.DisabledFocused:
                    this.Visual.RecordAppliedState("ButtonCategory", @"DisabledFocused");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.TabText.SetProperty("ColorCategoryState", "Gray");
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TabText { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public string TabDisplayText
    {
        get => TabText.Text;
        set => TabText.Text = value;
    }

    public ButtonTab(InteractiveGue visual) : base(visual)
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
    public ButtonTab() : base(CreateRootVisual())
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
            this.Visual.Height = 32f;
             
            this.Visual.Width = 0f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;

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
        TabText = new global::Gum.GueDeriving.TextRuntime();
        TabText.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TabText.ElementSave != null) TabText.AddStatesAndCategoriesRecursivelyToGue(TabText.ElementSave);
        if (TabText.ElementSave != null)
        {
            this.TabText.ExposeChildrenEvents = false;
            this.TabText.SetProperty("State", "Default");
            this.TabText.CustomFontFile = @"";
            this.TabText.Font = @"Arial";
            this.TabText.FontScale = 1f;
            this.TabText.FontSize = 14;
            this.TabText.Height = 0f;
            this.TabText.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.TabText.IsBold = false;
            this.TabText.IsItalic = false;
            this.TabText.LineHeightMultiplier = 1f;
            this.TabText.OutlineThickness = 0;
            this.TabText.Text = @"Hello";
            this.TabText.UseCustomFont = false;
            this.TabText.UseFontSmoothing = true;
            this.TabText.Width = 0f;
            this.TabText.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        TabText.AfterFullCreation();
        TabText.Tag = this.Visual.ElementSave?.GetInstance("TabText");
        TabText.ElementGueContainingThis = this.Visual;
        TabText.Name = "TabText";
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
        TabText = this.Visual?.GetGraphicalUiElementByName("TabText") as global::Gum.GueDeriving.TextRuntime;
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/ButtonTab");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        Background.AddChild(TabText);
        Background.AddChild(FocusedIndicator);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "Primary");
        this.Background.SetProperty("StyleCategoryState", "TabBordered");
        this.Background.Width = 32f;
        this.Background.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

        this.TabText.SetProperty("ColorCategoryState", "White");
        this.TabText.SetProperty("StyleCategoryState", "Strong");
        this.TabText.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        ((TextRuntime)this.TabText).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.TabText.Text = @"Tab 1";
        ((TextRuntime)this.TabText).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TabText.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.TabText.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.TabText.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TabText.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.FocusedIndicator.SetProperty("ColorCategoryState", "Warning");
        this.FocusedIndicator.SetProperty("StyleCategoryState", "Solid");
        this.FocusedIndicator.Height = 2f;
        this.FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.FocusedIndicator.Visible = false;
        this.FocusedIndicator.Width = -8f;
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
