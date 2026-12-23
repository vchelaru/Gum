//Code for Controls/MenuItem (Container)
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
[global::Gum.DataTypes.GumElement("Controls/MenuItem", FormsType = typeof(global::Gum.Forms.Controls.MenuItem))]
partial class MenuItem : global::Gum.Forms.Controls.MenuItem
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/MenuItem");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new MenuItem(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(MenuItem)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.MenuItem)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/MenuItem", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum MenuItemCategory
    {
        Enabled,
        Highlighted,
        Selected,
        Focused,
        Disabled,
    }

    public new MenuItemCategory? MenuItemCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("MenuItemCategory"))
            {
                case @"Enabled": return MenuItemCategory.Enabled;
                case @"Highlighted": return MenuItemCategory.Highlighted;
                case @"Selected": return MenuItemCategory.Selected;
                case @"Focused": return MenuItemCategory.Focused;
                case @"Disabled": return MenuItemCategory.Disabled;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case MenuItemCategory.Enabled:
                    this.Visual.RecordAppliedState("MenuItemCategory", @"Enabled");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case MenuItemCategory.Highlighted:
                    this.Visual.RecordAppliedState("MenuItemCategory", @"Highlighted");
                    this.Background.SetProperty("ColorCategoryState", "LightGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case MenuItemCategory.Selected:
                    this.Visual.RecordAppliedState("MenuItemCategory", @"Selected");
                    this.Background.SetProperty("ColorCategoryState", "Primary");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case MenuItemCategory.Focused:
                    this.Visual.RecordAppliedState("MenuItemCategory", @"Focused");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "White");
                    break;
                case MenuItemCategory.Disabled:
                    this.Visual.RecordAppliedState("MenuItemCategory", @"Disabled");
                    this.Background.SetProperty("ColorCategoryState", "DarkGray");
                    this.TextInstance.SetProperty("ColorCategoryState", "Gray");
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime SubmenuIndicatorInstance { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }

    public MenuItem(InteractiveGue visual) : base(visual)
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
    public MenuItem() : base(CreateRootVisual())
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
             
            this.Visual.Width = -0f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Visual.X = 0f;
            this.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
            this.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            this.Visual.Y = 0f;
            this.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
            this.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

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
        SubmenuIndicatorInstance = new global::Gum.GueDeriving.TextRuntime();
        SubmenuIndicatorInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (SubmenuIndicatorInstance.ElementSave != null) SubmenuIndicatorInstance.AddStatesAndCategoriesRecursivelyToGue(SubmenuIndicatorInstance.ElementSave);
        if (SubmenuIndicatorInstance.ElementSave != null)
        {
            this.SubmenuIndicatorInstance.ExposeChildrenEvents = false;
            this.SubmenuIndicatorInstance.SetProperty("State", "Default");
            this.SubmenuIndicatorInstance.CustomFontFile = @"";
            this.SubmenuIndicatorInstance.Font = @"Arial";
            this.SubmenuIndicatorInstance.FontScale = 1f;
            this.SubmenuIndicatorInstance.FontSize = 14;
            this.SubmenuIndicatorInstance.Height = 0f;
            this.SubmenuIndicatorInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.SubmenuIndicatorInstance.IsBold = false;
            this.SubmenuIndicatorInstance.IsItalic = false;
            this.SubmenuIndicatorInstance.LineHeightMultiplier = 1f;
            this.SubmenuIndicatorInstance.OutlineThickness = 0;
            this.SubmenuIndicatorInstance.Text = @"Hello";
            this.SubmenuIndicatorInstance.UseCustomFont = false;
            this.SubmenuIndicatorInstance.UseFontSmoothing = true;
            this.SubmenuIndicatorInstance.Width = 0f;
            this.SubmenuIndicatorInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        SubmenuIndicatorInstance.AfterFullCreation();
        SubmenuIndicatorInstance.Tag = this.Visual.ElementSave?.GetInstance("SubmenuIndicatorInstance");
        SubmenuIndicatorInstance.ElementGueContainingThis = this.Visual;
        SubmenuIndicatorInstance.Name = "SubmenuIndicatorInstance";
        ContainerInstance = new global::Gum.GueDeriving.ContainerRuntime();
        ContainerInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ContainerInstance.ElementSave != null) ContainerInstance.AddStatesAndCategoriesRecursivelyToGue(ContainerInstance.ElementSave);
        if (ContainerInstance.ElementSave != null)
        {
            this.ContainerInstance.IsRenderTarget = false;
        }
        ContainerInstance.AfterFullCreation();
        ContainerInstance.Tag = this.Visual.ElementSave?.GetInstance("ContainerInstance");
        ContainerInstance.ElementGueContainingThis = this.Visual;
        ContainerInstance.Name = "ContainerInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        SubmenuIndicatorInstance = this.Visual?.GetGraphicalUiElementByName("SubmenuIndicatorInstance") as global::Gum.GueDeriving.TextRuntime;
        ContainerInstance = this.Visual?.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/MenuItem");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        ContainerInstance.AddChild(TextInstance);
        ContainerInstance.AddChild(SubmenuIndicatorInstance);
        this.Visual.AddChild(this.ContainerInstance);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "DarkGray");
        this.Background.Height = -0f;
        this.Background.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Background.Width = -0f;
        this.Background.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Background.X = 0f;
        this.Background.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Background.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Background.Y = 0f;
        this.Background.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.Background.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "Normal");
        this.TextInstance.Height = 0f;
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.Text = @"Menu Item";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.Width = 2f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.TextInstance.X = 0f;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.TextInstance.Y = 0f;
        this.TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.SubmenuIndicatorInstance.SetProperty("ColorCategoryState", "White");
        this.SubmenuIndicatorInstance.SetProperty("StyleCategoryState", "Normal");
        this.SubmenuIndicatorInstance.Height = 0f;
        this.SubmenuIndicatorInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        ((TextRuntime)this.SubmenuIndicatorInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.SubmenuIndicatorInstance.Text = @">";
        ((TextRuntime)this.SubmenuIndicatorInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.SubmenuIndicatorInstance.Width = 2f;
        this.SubmenuIndicatorInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.SubmenuIndicatorInstance.X = 8f;
        this.SubmenuIndicatorInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.SubmenuIndicatorInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.SubmenuIndicatorInstance.Y = 0f;
        this.SubmenuIndicatorInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.SubmenuIndicatorInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.ContainerInstance.ChildrenLayout = global::Gum.Managers.ChildrenLayout.LeftToRightStack;
        this.ContainerInstance.HasEvents = false;
        this.ContainerInstance.Height = 0f;
        this.ContainerInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.ContainerInstance.Width = 0f;
        this.ContainerInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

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
