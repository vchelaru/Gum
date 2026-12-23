//Code for Controls/TreeViewToggle (Container)
using CodeGen_MonoGameForms_FullCodegen.Components.Elements;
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
[global::Gum.DataTypes.GumElement("Controls/TreeViewToggle", FormsType = typeof(global::Gum.Forms.Controls.ToggleButton))]
partial class TreeViewToggle : global::Gum.Forms.Controls.ToggleButton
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/TreeViewToggle");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new TreeViewToggle(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(TreeViewToggle)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.ToggleButton)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/TreeViewToggle", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum ToggleCategory
    {
        EnabledOn,
        EnabledOff,
        DisabledOn,
        DisabledOff,
        HighlightedOn,
        HighlightedOff,
        PushedOn,
        PushedOff,
    }

    public ToggleCategory? ToggleCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("ToggleCategory"))
            {
                case @"EnabledOn": return ToggleCategory.EnabledOn;
                case @"EnabledOff": return ToggleCategory.EnabledOff;
                case @"DisabledOn": return ToggleCategory.DisabledOn;
                case @"DisabledOff": return ToggleCategory.DisabledOff;
                case @"HighlightedOn": return ToggleCategory.HighlightedOn;
                case @"HighlightedOff": return ToggleCategory.HighlightedOff;
                case @"PushedOn": return ToggleCategory.PushedOn;
                case @"PushedOff": return ToggleCategory.PushedOff;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case ToggleCategory.EnabledOn:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = -90f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "Primary");
                    this.Visual.RecordAppliedState("ToggleCategory", @"EnabledOn");
                    break;
                case ToggleCategory.EnabledOff:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = 0f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "Primary");
                    this.Visual.RecordAppliedState("ToggleCategory", @"EnabledOff");
                    break;
                case ToggleCategory.DisabledOn:
                    this.IconInstance.Visual.SetProperty("IconColor", "Gray");
                    this.IconInstance.Visual.Rotation = -90f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "DarkGray");
                    this.Visual.RecordAppliedState("ToggleCategory", @"DisabledOn");
                    break;
                case ToggleCategory.DisabledOff:
                    this.IconInstance.Visual.SetProperty("IconColor", "Gray");
                    this.IconInstance.Visual.Rotation = 0f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "DarkGray");
                    this.Visual.RecordAppliedState("ToggleCategory", @"DisabledOff");
                    break;
                case ToggleCategory.HighlightedOn:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = -90f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.Visual.RecordAppliedState("ToggleCategory", @"HighlightedOn");
                    break;
                case ToggleCategory.HighlightedOff:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = 0f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "PrimaryLight");
                    this.Visual.RecordAppliedState("ToggleCategory", @"HighlightedOff");
                    break;
                case ToggleCategory.PushedOn:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = -90f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.Visual.RecordAppliedState("ToggleCategory", @"PushedOn");
                    break;
                case ToggleCategory.PushedOff:
                    this.IconInstance.Visual.SetProperty("IconColor", "White");
                    this.IconInstance.Visual.Rotation = 0f;
                    this.IconInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
                    this.IconInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
                    this.NineSliceInstance.SetProperty("ColorCategoryState", "PrimaryDark");
                    this.Visual.RecordAppliedState("ToggleCategory", @"PushedOff");
                    break;
            }
        }
    }
    public NineSliceRuntime NineSliceInstance { get; protected set; }
    public Icon IconInstance { get; protected set; }

    public TreeViewToggle(InteractiveGue visual) : base(visual)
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
    public TreeViewToggle() : base(CreateRootVisual())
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
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
             
            this.Visual.Width = 24f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;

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
        NineSliceInstance = new global::Gum.GueDeriving.NineSliceRuntime();
        NineSliceInstance.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (NineSliceInstance.ElementSave != null) NineSliceInstance.AddStatesAndCategoriesRecursivelyToGue(NineSliceInstance.ElementSave);
        if (NineSliceInstance.ElementSave != null)
        {
            this.NineSliceInstance.ExposeChildrenEvents = false;
            this.NineSliceInstance.Animate = false;
            this.NineSliceInstance.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.NineSliceInstance.Height = 0f;
            this.NineSliceInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.NineSliceInstance.SourceFileName = @"UISpriteSheet.png";
            this.NineSliceInstance.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.NineSliceInstance.TextureHeight = 24;
            this.NineSliceInstance.TextureTop = 48;
            this.NineSliceInstance.TextureWidth = 24;
            this.NineSliceInstance.Width = 0f;
            this.NineSliceInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.NineSliceInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.NineSliceInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.NineSliceInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.NineSliceInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        NineSliceInstance.AfterFullCreation();
        NineSliceInstance.Tag = this.Visual.ElementSave?.GetInstance("NineSliceInstance");
        NineSliceInstance.ElementGueContainingThis = this.Visual;
        NineSliceInstance.Name = "NineSliceInstance";
        IconInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        IconInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("IconInstance");
        IconInstance.Visual.ElementGueContainingThis = this.Visual;
        IconInstance.Name = "IconInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        NineSliceInstance = this.Visual?.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        IconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/TreeViewToggle");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.NineSliceInstance);
        NineSliceInstance.AddChild(IconInstance.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.NineSliceInstance.SetProperty("ColorCategoryState", "Primary");
        this.NineSliceInstance.SetProperty("StyleCategoryState", "Bordered");

        this.IconInstance.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Arrow2;
        this.IconInstance.Visual.Height = 0f;
        this.IconInstance.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.IconInstance.Visual.Width = 0f;
        this.IconInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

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
