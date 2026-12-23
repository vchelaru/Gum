//Code for Controls/ListBox (Container)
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
[global::Gum.DataTypes.GumElement("Controls/ListBox", FormsType = typeof(global::Gum.Forms.Controls.ListBox))]
partial class ListBox : global::Gum.Forms.Controls.ListBox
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ListBox");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ListBox(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ListBox)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.ListBox)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/ListBox", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum ListBoxCategory
    {
        Enabled,
        Disabled,
        Focused,
        DisabledFocused,
    }

    public ListBoxCategory? ListBoxCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("ListBoxCategory"))
            {
                case @"Enabled": return ListBoxCategory.Enabled;
                case @"Disabled": return ListBoxCategory.Disabled;
                case @"Focused": return ListBoxCategory.Focused;
                case @"DisabledFocused": return ListBoxCategory.DisabledFocused;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case ListBoxCategory.Enabled:
                    this.Visual.RecordAppliedState("ListBoxCategory", @"Enabled");
                    this.FocusedIndicator.Visible = false;
                    break;
                case ListBoxCategory.Disabled:
                    this.Visual.RecordAppliedState("ListBoxCategory", @"Disabled");
                    this.FocusedIndicator.Visible = false;
                    break;
                case ListBoxCategory.Focused:
                    this.Visual.RecordAppliedState("ListBoxCategory", @"Focused");
                    this.FocusedIndicator.Visible = true;
                    break;
                case ListBoxCategory.DisabledFocused:
                    this.Visual.RecordAppliedState("ListBoxCategory", @"DisabledFocused");
                    this.FocusedIndicator.Visible = true;
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public ScrollBar VerticalScrollBarInstance { get; protected set; }
    public ContainerRuntime ClipContainerInstance { get; protected set; }
    public ContainerRuntime InnerPanelInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }
    public ContainerRuntime ClipAndScrollContainer { get; protected set; }
    public ContainerRuntime ClipContainerParent { get; protected set; }

    public ListBox(InteractiveGue visual) : base(visual)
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
    public ListBox() : base(CreateRootVisual())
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
            this.Visual.Height = 256f;
             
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
        VerticalScrollBarInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.ScrollBar();
        VerticalScrollBarInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("VerticalScrollBarInstance");
        VerticalScrollBarInstance.Visual.ElementGueContainingThis = this.Visual;
        VerticalScrollBarInstance.Name = "VerticalScrollBarInstance";
        ClipContainerInstance = new global::Gum.GueDeriving.ContainerRuntime();
        ClipContainerInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ClipContainerInstance.ElementSave != null) ClipContainerInstance.AddStatesAndCategoriesRecursivelyToGue(ClipContainerInstance.ElementSave);
        if (ClipContainerInstance.ElementSave != null)
        {
            this.ClipContainerInstance.IsRenderTarget = false;
        }
        ClipContainerInstance.AfterFullCreation();
        ClipContainerInstance.Tag = this.Visual.ElementSave?.GetInstance("ClipContainerInstance");
        ClipContainerInstance.ElementGueContainingThis = this.Visual;
        ClipContainerInstance.Name = "ClipContainerInstance";
        InnerPanelInstance = new global::Gum.GueDeriving.ContainerRuntime();
        InnerPanelInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (InnerPanelInstance.ElementSave != null) InnerPanelInstance.AddStatesAndCategoriesRecursivelyToGue(InnerPanelInstance.ElementSave);
        if (InnerPanelInstance.ElementSave != null)
        {
            this.InnerPanelInstance.IsRenderTarget = false;
        }
        InnerPanelInstance.AfterFullCreation();
        InnerPanelInstance.Tag = this.Visual.ElementSave?.GetInstance("InnerPanelInstance");
        InnerPanelInstance.ElementGueContainingThis = this.Visual;
        InnerPanelInstance.Name = "InnerPanelInstance";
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
        ClipAndScrollContainer = new global::Gum.GueDeriving.ContainerRuntime();
        ClipAndScrollContainer.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ClipAndScrollContainer.ElementSave != null) ClipAndScrollContainer.AddStatesAndCategoriesRecursivelyToGue(ClipAndScrollContainer.ElementSave);
        if (ClipAndScrollContainer.ElementSave != null)
        {
            this.ClipAndScrollContainer.IsRenderTarget = false;
        }
        ClipAndScrollContainer.AfterFullCreation();
        ClipAndScrollContainer.Tag = this.Visual.ElementSave?.GetInstance("ClipAndScrollContainer");
        ClipAndScrollContainer.ElementGueContainingThis = this.Visual;
        ClipAndScrollContainer.Name = "ClipAndScrollContainer";
        ClipContainerParent = new global::Gum.GueDeriving.ContainerRuntime();
        ClipContainerParent.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ClipContainerParent.ElementSave != null) ClipContainerParent.AddStatesAndCategoriesRecursivelyToGue(ClipContainerParent.ElementSave);
        if (ClipContainerParent.ElementSave != null)
        {
            this.ClipContainerParent.IsRenderTarget = false;
        }
        ClipContainerParent.AfterFullCreation();
        ClipContainerParent.Tag = this.Visual.ElementSave?.GetInstance("ClipContainerParent");
        ClipContainerParent.ElementGueContainingThis = this.Visual;
        ClipContainerParent.Name = "ClipContainerParent";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        VerticalScrollBarInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ScrollBar>(this.Visual,"VerticalScrollBarInstance");
        ClipContainerInstance = this.Visual?.GetGraphicalUiElementByName("ClipContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        InnerPanelInstance = this.Visual?.GetGraphicalUiElementByName("InnerPanelInstance") as global::Gum.GueDeriving.ContainerRuntime;
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        ClipAndScrollContainer = this.Visual?.GetGraphicalUiElementByName("ClipAndScrollContainer") as global::Gum.GueDeriving.ContainerRuntime;
        ClipContainerParent = this.Visual?.GetGraphicalUiElementByName("ClipContainerParent") as global::Gum.GueDeriving.ContainerRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/ListBox");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        ClipAndScrollContainer.AddChild(VerticalScrollBarInstance.Visual);
        ClipContainerParent.AddChild(ClipContainerInstance);
        ClipContainerInstance.AddChild(InnerPanelInstance);
        this.Visual.AddChild(this.FocusedIndicator);
        this.Visual.AddChild(this.ClipAndScrollContainer);
        ClipAndScrollContainer.AddChild(ClipContainerParent);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "DarkGray");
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

        this.VerticalScrollBarInstance.Visual.Visible = true;
        this.VerticalScrollBarInstance.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Right;
        this.VerticalScrollBarInstance.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;
        this.VerticalScrollBarInstance.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.VerticalScrollBarInstance.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.ClipContainerInstance.ClipsChildren = true;
        this.ClipContainerInstance.Height = -4f;
        this.ClipContainerInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipContainerInstance.Width = -4f;
        this.ClipContainerInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipContainerInstance.X = 2f;
        this.ClipContainerInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.ClipContainerInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.ClipContainerInstance.Y = 2f;
        this.ClipContainerInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.ClipContainerInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.InnerPanelInstance.ChildrenLayout = global::Gum.Managers.ChildrenLayout.TopToBottomStack;
        this.InnerPanelInstance.Height = 0f;
        this.InnerPanelInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.InnerPanelInstance.Width = 0f;
        this.InnerPanelInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.InnerPanelInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.InnerPanelInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.InnerPanelInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.InnerPanelInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.FocusedIndicator.SetProperty("ColorCategoryState", "Warning");
        this.FocusedIndicator.SetProperty("StyleCategoryState", "Solid");
        this.FocusedIndicator.Height = 2f;
        this.FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        this.FocusedIndicator.Visible = false;
        this.FocusedIndicator.Y = 2f;
        this.FocusedIndicator.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.FocusedIndicator.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.ClipAndScrollContainer.Height = -0f;
        this.ClipAndScrollContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipAndScrollContainer.Width = -0f;
        this.ClipAndScrollContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipAndScrollContainer.X = 0f;
        this.ClipAndScrollContainer.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ClipAndScrollContainer.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ClipAndScrollContainer.Y = 0f;
        this.ClipAndScrollContainer.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.ClipAndScrollContainer.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.ClipContainerParent.Height = -0f;
        this.ClipContainerParent.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ClipContainerParent.Width = 1f;
        this.ClipContainerParent.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Ratio;
        this.ClipContainerParent.X = 0f;
        this.ClipContainerParent.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.ClipContainerParent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.ClipContainerParent.Y = 0f;
        this.ClipContainerParent.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.ClipContainerParent.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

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
