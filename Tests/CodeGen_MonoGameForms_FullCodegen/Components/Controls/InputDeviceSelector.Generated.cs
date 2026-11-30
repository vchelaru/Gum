//Code for Controls/InputDeviceSelector (Container)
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
[global::Gum.DataTypes.GumElement("Controls/InputDeviceSelector")]
partial class InputDeviceSelector : global::Gum.Forms.Controls.FrameworkElement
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
            global::Gum.GueDeriving.ContainerRuntime visual;
            global::Gum.DataTypes.ElementSave element;
            var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
            try
            {
                visual = new global::Gum.GueDeriving.ContainerRuntime();
                element = ObjectFinder.Self.GetRequiredElementSave("Controls/InputDeviceSelector");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new InputDeviceSelector(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(InputDeviceSelector)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/InputDeviceSelector", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime TextInstance1 { get; protected set; }
    public ContainerRuntime ContainerInstance1 { get; protected set; }
    public ContainerRuntime InputDeviceContainerInstance { get; protected set; }
    public ContainerRuntime ContainerInstance2 { get; protected set; }
    public InputDeviceSelectionItem InputDeviceSelectionItemInstance { get; protected set; }
    public InputDeviceSelectionItem InputDeviceSelectionItemInstance1 { get; protected set; }
    public InputDeviceSelectionItem InputDeviceSelectionItemInstance2 { get; protected set; }
    public InputDeviceSelectionItem InputDeviceSelectionItemInstance3 { get; protected set; }

    public InputDeviceSelector(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public InputDeviceSelector() : base(new ContainerRuntime())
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
            this.Visual.Height = 6f;
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
             
            this.Visual.Width = 60f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Visual.X = 0f;
            this.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Visual.Y = 0f;
            this.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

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
        TextInstance1 = new global::Gum.GueDeriving.TextRuntime();
        TextInstance1.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance1.ElementSave != null) TextInstance1.AddStatesAndCategoriesRecursivelyToGue(TextInstance1.ElementSave);
        if (TextInstance1.ElementSave != null)
        {
            this.TextInstance1.ExposeChildrenEvents = false;
            this.TextInstance1.SetProperty("State", "Default");
            this.TextInstance1.CustomFontFile = @"";
            this.TextInstance1.Font = @"Arial";
            this.TextInstance1.FontScale = 1f;
            this.TextInstance1.FontSize = 14;
            this.TextInstance1.Height = 0f;
            this.TextInstance1.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.TextInstance1.IsBold = false;
            this.TextInstance1.IsItalic = false;
            this.TextInstance1.LineHeightMultiplier = 1f;
            this.TextInstance1.OutlineThickness = 0;
            this.TextInstance1.Text = @"Hello";
            this.TextInstance1.UseCustomFont = false;
            this.TextInstance1.UseFontSmoothing = true;
            this.TextInstance1.Width = 0f;
            this.TextInstance1.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        TextInstance1.AfterFullCreation();
        TextInstance1.Tag = this.Visual.ElementSave?.GetInstance("TextInstance1");
        TextInstance1.ElementGueContainingThis = this.Visual;
        TextInstance1.Name = "TextInstance1";
        ContainerInstance1 = new global::Gum.GueDeriving.ContainerRuntime();
        ContainerInstance1.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ContainerInstance1.ElementSave != null) ContainerInstance1.AddStatesAndCategoriesRecursivelyToGue(ContainerInstance1.ElementSave);
        if (ContainerInstance1.ElementSave != null)
        {
            this.ContainerInstance1.IsRenderTarget = false;
        }
        ContainerInstance1.AfterFullCreation();
        ContainerInstance1.Tag = this.Visual.ElementSave?.GetInstance("ContainerInstance1");
        ContainerInstance1.ElementGueContainingThis = this.Visual;
        ContainerInstance1.Name = "ContainerInstance1";
        InputDeviceContainerInstance = new global::Gum.GueDeriving.ContainerRuntime();
        InputDeviceContainerInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (InputDeviceContainerInstance.ElementSave != null) InputDeviceContainerInstance.AddStatesAndCategoriesRecursivelyToGue(InputDeviceContainerInstance.ElementSave);
        if (InputDeviceContainerInstance.ElementSave != null)
        {
            this.InputDeviceContainerInstance.IsRenderTarget = false;
        }
        InputDeviceContainerInstance.AfterFullCreation();
        InputDeviceContainerInstance.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceContainerInstance");
        InputDeviceContainerInstance.ElementGueContainingThis = this.Visual;
        InputDeviceContainerInstance.Name = "InputDeviceContainerInstance";
        ContainerInstance2 = new global::Gum.GueDeriving.ContainerRuntime();
        ContainerInstance2.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ContainerInstance2.ElementSave != null) ContainerInstance2.AddStatesAndCategoriesRecursivelyToGue(ContainerInstance2.ElementSave);
        if (ContainerInstance2.ElementSave != null)
        {
            this.ContainerInstance2.IsRenderTarget = false;
        }
        ContainerInstance2.AfterFullCreation();
        ContainerInstance2.Tag = this.Visual.ElementSave?.GetInstance("ContainerInstance2");
        ContainerInstance2.ElementGueContainingThis = this.Visual;
        ContainerInstance2.Name = "ContainerInstance2";
        InputDeviceSelectionItemInstance = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.InputDeviceSelectionItem();
        InputDeviceSelectionItemInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceSelectionItemInstance");
        InputDeviceSelectionItemInstance.Visual.ElementGueContainingThis = this.Visual;
        InputDeviceSelectionItemInstance.Name = "InputDeviceSelectionItemInstance";
        InputDeviceSelectionItemInstance1 = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.InputDeviceSelectionItem();
        InputDeviceSelectionItemInstance1.Visual.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceSelectionItemInstance1");
        InputDeviceSelectionItemInstance1.Visual.ElementGueContainingThis = this.Visual;
        InputDeviceSelectionItemInstance1.Name = "InputDeviceSelectionItemInstance1";
        InputDeviceSelectionItemInstance2 = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.InputDeviceSelectionItem();
        InputDeviceSelectionItemInstance2.Visual.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceSelectionItemInstance2");
        InputDeviceSelectionItemInstance2.Visual.ElementGueContainingThis = this.Visual;
        InputDeviceSelectionItemInstance2.Name = "InputDeviceSelectionItemInstance2";
        InputDeviceSelectionItemInstance3 = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.InputDeviceSelectionItem();
        InputDeviceSelectionItemInstance3.Visual.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceSelectionItemInstance3");
        InputDeviceSelectionItemInstance3.Visual.ElementGueContainingThis = this.Visual;
        InputDeviceSelectionItemInstance3.Name = "InputDeviceSelectionItemInstance3";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        TextInstance1 = this.Visual?.GetGraphicalUiElementByName("TextInstance1") as global::Gum.GueDeriving.TextRuntime;
        ContainerInstance1 = this.Visual?.GetGraphicalUiElementByName("ContainerInstance1") as global::Gum.GueDeriving.ContainerRuntime;
        InputDeviceContainerInstance = this.Visual?.GetGraphicalUiElementByName("InputDeviceContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        ContainerInstance2 = this.Visual?.GetGraphicalUiElementByName("ContainerInstance2") as global::Gum.GueDeriving.ContainerRuntime;
        InputDeviceSelectionItemInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<InputDeviceSelectionItem>(this.Visual,"InputDeviceSelectionItemInstance");
        InputDeviceSelectionItemInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<InputDeviceSelectionItem>(this.Visual,"InputDeviceSelectionItemInstance1");
        InputDeviceSelectionItemInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<InputDeviceSelectionItem>(this.Visual,"InputDeviceSelectionItemInstance2");
        InputDeviceSelectionItemInstance3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<InputDeviceSelectionItem>(this.Visual,"InputDeviceSelectionItemInstance3");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/InputDeviceSelector");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        ContainerInstance1.AddChild(TextInstance);
        ContainerInstance2.AddChild(TextInstance1);
        this.Visual.AddChild(this.ContainerInstance1);
        this.Visual.AddChild(this.InputDeviceContainerInstance);
        this.Visual.AddChild(this.ContainerInstance2);
        InputDeviceContainerInstance.AddChild(InputDeviceSelectionItemInstance.Visual);
        InputDeviceContainerInstance.AddChild(InputDeviceSelectionItemInstance1.Visual);
        InputDeviceContainerInstance.AddChild(InputDeviceSelectionItemInstance2.Visual);
        InputDeviceContainerInstance.AddChild(InputDeviceSelectionItemInstance3.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "Primary");
        this.Background.SetProperty("StyleCategoryState", "Panel");

        this.TextInstance.SetProperty("ColorCategoryState", "White");
        this.TextInstance.SetProperty("StyleCategoryState", "H1");
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.Text = @"Press A / Space to Join";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.X = 0f;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.TextInstance.Y = 0f;
        this.TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TextInstance1.SetProperty("ColorCategoryState", "White");
        this.TextInstance1.SetProperty("StyleCategoryState", "H1");
        ((TextRuntime)this.TextInstance1).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance1.Text = @"Press Start / Enter to Continue";
        ((TextRuntime)this.TextInstance1).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance1.X = 0f;
        this.TextInstance1.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance1.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        this.TextInstance1.Y = 0f;
        this.TextInstance1.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.TextInstance1.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.ContainerInstance1.ChildrenLayout = global::Gum.Managers.ChildrenLayout.LeftToRightStack;
        this.ContainerInstance1.Height = 31f;
        this.ContainerInstance1.Width = 0f;
        this.ContainerInstance1.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.ContainerInstance1.X = 0f;
        this.ContainerInstance1.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ContainerInstance1.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ContainerInstance1.Y = 27f;
        this.ContainerInstance1.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.ContainerInstance1.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.InputDeviceContainerInstance.ChildrenLayout = global::Gum.Managers.ChildrenLayout.LeftToRightStack;
        this.InputDeviceContainerInstance.Height = 20f;
        this.InputDeviceContainerInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.InputDeviceContainerInstance.StackSpacing = 4f;
        this.InputDeviceContainerInstance.Width = 0f;
        this.InputDeviceContainerInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.InputDeviceContainerInstance.X = 0f;
        this.InputDeviceContainerInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.InputDeviceContainerInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.InputDeviceContainerInstance.Y = 89f;
        this.InputDeviceContainerInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.InputDeviceContainerInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.ContainerInstance2.ChildrenLayout = global::Gum.Managers.ChildrenLayout.LeftToRightStack;
        this.ContainerInstance2.Height = 31f;
        this.ContainerInstance2.Width = 0f;
        this.ContainerInstance2.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.ContainerInstance2.X = 0f;
        this.ContainerInstance2.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ContainerInstance2.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ContainerInstance2.Y = 228f;
        this.ContainerInstance2.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.ContainerInstance2.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;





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
