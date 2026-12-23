//Code for Controls/TextBox (Container)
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
namespace CodeGen_MonoGameForms_FullCodegen.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/TextBox", FormsType = typeof(global::Gum.Forms.Controls.TextBox))]
partial class TextBox : global::Gum.Forms.Controls.TextBox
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/TextBox");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new TextBox(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(TextBox)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.TextBox)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/TextBox", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum TextBoxCategory
    {
        Enabled,
        Disabled,
        Highlighted,
        Focused,
    }
    public enum LineModeCategory
    {
        Single,
        Multi,
    }

    public TextBoxCategory? TextBoxCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("TextBoxCategory"))
            {
                case @"Enabled": return TextBoxCategory.Enabled;
                case @"Disabled": return TextBoxCategory.Disabled;
                case @"Highlighted": return TextBoxCategory.Highlighted;
                case @"Focused": return TextBoxCategory.Focused;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case TextBoxCategory.Enabled:
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.PlaceholderTextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("TextBoxCategory", @"Enabled");
                    break;
                case TextBoxCategory.Disabled:
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = false;
                    this.PlaceholderTextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.Visual.RecordAppliedState("TextBoxCategory", @"Disabled");
                    break;
                case TextBoxCategory.Highlighted:
                    this.Background.SetProperty("ColorCategoryState", "Gray");
                    this.FocusedIndicator.Visible = false;
                    this.PlaceholderTextInstance.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("TextBoxCategory", @"Highlighted");
                    break;
                case TextBoxCategory.Focused:
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.FocusedIndicator.Visible = true;
                    this.PlaceholderTextInstance.SetProperty("ColorCategoryState", "Gray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    this.Visual.RecordAppliedState("TextBoxCategory", @"Focused");
                    break;
            }
        }
    }

    public LineModeCategory? LineModeCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("LineModeCategory"))
            {
                case @"Single": return LineModeCategory.Single;
                case @"Multi": return LineModeCategory.Multi;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case LineModeCategory.Single:
                    ((TextRuntime)this.PlaceholderTextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
                    this.SelectionInstance.Height = -4f;
                    this.SelectionInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
                    ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
                    this.TextInstance.Width = 0f;
                    this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
                    this.Visual.RecordAppliedState("LineModeCategory", @"Single");
                    break;
                case LineModeCategory.Multi:
                    ((TextRuntime)this.PlaceholderTextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.SelectionInstance.Height = 20f;
                    this.SelectionInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
                    ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.TextInstance.Width = -8f;
                    this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
                    this.Visual.RecordAppliedState("LineModeCategory", @"Multi");
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public ContainerRuntime ClipContainer { get; protected set; }
    public NineSliceRuntime SelectionInstance { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime PlaceholderTextInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }
    public SpriteRuntime CaretInstance { get; protected set; }

    public string PlaceholderText
    {
        get => PlaceholderTextInstance.Text;
        set => PlaceholderTextInstance.Text = value;
    }




    public TextBox(InteractiveGue visual) : base(visual)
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
    public TextBox() : base(CreateRootVisual())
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
            this.Visual.ClipsChildren = false;
            this.Visual.Height = 24f;
             
            this.Visual.Width = 256f;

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
        ClipContainer = new global::Gum.GueDeriving.ContainerRuntime();
        ClipContainer.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ClipContainer.ElementSave != null) ClipContainer.AddStatesAndCategoriesRecursivelyToGue(ClipContainer.ElementSave);
        if (ClipContainer.ElementSave != null)
        {
            this.ClipContainer.IsRenderTarget = false;
        }
        ClipContainer.AfterFullCreation();
        ClipContainer.Tag = this.Visual.ElementSave?.GetInstance("ClipContainer");
        ClipContainer.ElementGueContainingThis = this.Visual;
        ClipContainer.Name = "ClipContainer";
        SelectionInstance = new global::Gum.GueDeriving.NineSliceRuntime();
        SelectionInstance.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (SelectionInstance.ElementSave != null) SelectionInstance.AddStatesAndCategoriesRecursivelyToGue(SelectionInstance.ElementSave);
        if (SelectionInstance.ElementSave != null)
        {
            this.SelectionInstance.ExposeChildrenEvents = false;
            this.SelectionInstance.Animate = false;
            this.SelectionInstance.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.SelectionInstance.Height = 0f;
            this.SelectionInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.SelectionInstance.SourceFileName = @"UISpriteSheet.png";
            this.SelectionInstance.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.SelectionInstance.TextureHeight = 24;
            this.SelectionInstance.TextureTop = 48;
            this.SelectionInstance.TextureWidth = 24;
            this.SelectionInstance.Width = 0f;
            this.SelectionInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.SelectionInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.SelectionInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.SelectionInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.SelectionInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        SelectionInstance.AfterFullCreation();
        SelectionInstance.Tag = this.Visual.ElementSave?.GetInstance("SelectionInstance");
        SelectionInstance.ElementGueContainingThis = this.Visual;
        SelectionInstance.Name = "SelectionInstance";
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
        PlaceholderTextInstance = new global::Gum.GueDeriving.TextRuntime();
        PlaceholderTextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (PlaceholderTextInstance.ElementSave != null) PlaceholderTextInstance.AddStatesAndCategoriesRecursivelyToGue(PlaceholderTextInstance.ElementSave);
        if (PlaceholderTextInstance.ElementSave != null)
        {
            this.PlaceholderTextInstance.ExposeChildrenEvents = false;
            this.PlaceholderTextInstance.SetProperty("State", "Default");
            this.PlaceholderTextInstance.CustomFontFile = @"";
            this.PlaceholderTextInstance.Font = @"Arial";
            this.PlaceholderTextInstance.FontScale = 1f;
            this.PlaceholderTextInstance.FontSize = 14;
            this.PlaceholderTextInstance.Height = 0f;
            this.PlaceholderTextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.PlaceholderTextInstance.IsBold = false;
            this.PlaceholderTextInstance.IsItalic = false;
            this.PlaceholderTextInstance.LineHeightMultiplier = 1f;
            this.PlaceholderTextInstance.OutlineThickness = 0;
            this.PlaceholderTextInstance.Text = @"Hello";
            this.PlaceholderTextInstance.UseCustomFont = false;
            this.PlaceholderTextInstance.UseFontSmoothing = true;
            this.PlaceholderTextInstance.Width = 0f;
            this.PlaceholderTextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        PlaceholderTextInstance.AfterFullCreation();
        PlaceholderTextInstance.Tag = this.Visual.ElementSave?.GetInstance("PlaceholderTextInstance");
        PlaceholderTextInstance.ElementGueContainingThis = this.Visual;
        PlaceholderTextInstance.Name = "PlaceholderTextInstance";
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
        CaretInstance = new global::Gum.GueDeriving.SpriteRuntime();
        CaretInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (CaretInstance.ElementSave != null) CaretInstance.AddStatesAndCategoriesRecursivelyToGue(CaretInstance.ElementSave);
        if (CaretInstance.ElementSave != null) CaretInstance.SetInitialState();
        CaretInstance.AfterFullCreation();
        CaretInstance.Tag = this.Visual.ElementSave?.GetInstance("CaretInstance");
        CaretInstance.ElementGueContainingThis = this.Visual;
        CaretInstance.Name = "CaretInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        ClipContainer = this.Visual?.GetGraphicalUiElementByName("ClipContainer") as global::Gum.GueDeriving.ContainerRuntime;
        SelectionInstance = this.Visual?.GetGraphicalUiElementByName("SelectionInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        PlaceholderTextInstance = this.Visual?.GetGraphicalUiElementByName("PlaceholderTextInstance") as global::Gum.GueDeriving.TextRuntime;
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CaretInstance = this.Visual?.GetGraphicalUiElementByName("CaretInstance") as global::Gum.GueDeriving.SpriteRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/TextBox");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        this.Visual.AddChild(this.ClipContainer);
        ClipContainer.AddChild(SelectionInstance);
        ClipContainer.AddChild(TextInstance);
        ClipContainer.AddChild(PlaceholderTextInstance);
        this.Visual.AddChild(this.FocusedIndicator);
        ClipContainer.AddChild(CaretInstance);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "DarkGray");
        this.Background.SetProperty("StyleCategoryState", "Bordered");

        this.ClipContainer.ClipsChildren = true;
        this.ClipContainer.Height = -0f;
        this.ClipContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipContainer.Width = -0f;
        this.ClipContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipContainer.X = 0f;
        this.ClipContainer.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ClipContainer.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ClipContainer.Y = 0f;
        this.ClipContainer.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.ClipContainer.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.SelectionInstance.SetProperty("ColorCategoryState", "Accent");
        this.SelectionInstance.Height = -4f;
        this.SelectionInstance.Width = 7f;
        this.SelectionInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.SelectionInstance.X = 15f;
        this.SelectionInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.SelectionInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.SelectionInstance.Y = 0f;

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "Normal");
        this.TextInstance.Height = -4f;
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        ((TextRuntime)this.TextInstance).MaxLettersToShow = null;
        ((TextRuntime)this.TextInstance).MaxNumberOfLines = null;
        this.TextInstance.Text = @"";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.Width = 0f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.TextInstance.X = 4f;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.TextInstance.Y = 0f;
        this.TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.PlaceholderTextInstance.SetProperty("ColorCategoryState", "Gray");
        this.PlaceholderTextInstance.SetProperty("StyleCategoryState", "Normal");
        this.PlaceholderTextInstance.Height = -4f;
        this.PlaceholderTextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.PlaceholderTextInstance.Text = @"Text Placeholder";
        ((TextRuntime)this.PlaceholderTextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.PlaceholderTextInstance.Width = -8f;
        this.PlaceholderTextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.PlaceholderTextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.PlaceholderTextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.PlaceholderTextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.PlaceholderTextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.FocusedIndicator.SetProperty("ColorCategoryState", "Warning");
        this.FocusedIndicator.SetProperty("StyleCategoryState", "Solid");
        this.FocusedIndicator.Height = 2f;
        this.FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.FocusedIndicator.Visible = false;
        this.FocusedIndicator.Y = 2f;
        this.FocusedIndicator.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.FocusedIndicator.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.CaretInstance.SetProperty("ColorCategoryState", "Primary");
        this.CaretInstance.Height = 14f;
        this.CaretInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.CaretInstance.SourceFileName = @"UISpriteSheet.png";
        this.CaretInstance.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.CaretInstance.TextureHeight = 24;
        this.CaretInstance.TextureLeft = 0;
        this.CaretInstance.TextureTop = 48;
        this.CaretInstance.TextureWidth = 24;
        this.CaretInstance.Width = 1f;
        this.CaretInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.CaretInstance.X = 4f;
        this.CaretInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.CaretInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.CaretInstance.Y = 0f;
        this.CaretInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.CaretInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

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
