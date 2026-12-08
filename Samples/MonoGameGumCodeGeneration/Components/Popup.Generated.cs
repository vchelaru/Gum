//Code for Popup (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGumCodeGeneration.Components;
using RenderingLibrary.Graphics;
using System.Linq;
namespace MonoGameGumCodeGeneration.Components;
[global::Gum.DataTypes.GumElement("Popup")]
partial class Popup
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Popup");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Popup(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Popup)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Popup", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public NineSliceRuntime NineSliceInstance { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }

    public Popup(InteractiveGue visual) : base(visual)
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
    public Popup() : base(CreateRootVisual())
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
            this.Visual.Height = 176f;
             
            this.Visual.Width = 272f;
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
        NineSliceInstance = new global::Gum.GueDeriving.NineSliceRuntime();
        NineSliceInstance.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (NineSliceInstance.ElementSave != null) NineSliceInstance.AddStatesAndCategoriesRecursivelyToGue(NineSliceInstance.ElementSave);
        if (NineSliceInstance.ElementSave != null)
        {
            this.NineSliceInstance.ExposeChildrenEvents = false;
            this.NineSliceInstance.Animate = false;
            this.NineSliceInstance.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.NineSliceInstance.Height = 64f;
            this.NineSliceInstance.SourceFileName = @"";
            this.NineSliceInstance.Width = 64f;
        }
        NineSliceInstance.AfterFullCreation();
        NineSliceInstance.Tag = this.Visual.ElementSave?.GetInstance("NineSliceInstance");
        NineSliceInstance.ElementGueContainingThis = this.Visual;
        NineSliceInstance.Name = "NineSliceInstance";
        TextInstance = new global::Gum.GueDeriving.TextRuntime();
        TextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance.ElementSave != null) TextInstance.AddStatesAndCategoriesRecursivelyToGue(TextInstance.ElementSave);
        if (TextInstance.ElementSave != null)
        {
            this.TextInstance.ExposeChildrenEvents = false;
            this.TextInstance.CustomFontFile = @"";
            this.TextInstance.Font = @"Arial";
            this.TextInstance.FontScale = 1f;
            this.TextInstance.FontSize = 18;
            this.TextInstance.Height = 50f;
            this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance.IsBold = false;
            this.TextInstance.IsItalic = false;
            this.TextInstance.LineHeightMultiplier = 1f;
            this.TextInstance.OutlineThickness = 0;
            this.TextInstance.Text = @"Hello";
            this.TextInstance.UseCustomFont = false;
            this.TextInstance.UseFontSmoothing = true;
            this.TextInstance.Width = 100f;
            this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance.AfterFullCreation();
        TextInstance.Tag = this.Visual.ElementSave?.GetInstance("TextInstance");
        TextInstance.ElementGueContainingThis = this.Visual;
        TextInstance.Name = "TextInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        NineSliceInstance = this.Visual?.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Popup");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.NineSliceInstance);
        NineSliceInstance.AddChild(TextInstance);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.NineSliceInstance.Blue = 137;
        this.NineSliceInstance.Green = 17;
        this.NineSliceInstance.Height = 0f;
        this.NineSliceInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.NineSliceInstance.Red = 0;
        this.NineSliceInstance.SourceFileName = @"ExampleSpriteFrame.png";
        this.NineSliceInstance.Width = 0f;
        this.NineSliceInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.NineSliceInstance.X = 0f;
        this.NineSliceInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.NineSliceInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.NineSliceInstance.Y = 0f;
        this.NineSliceInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.NineSliceInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

        this.TextInstance.Height = 0f;
        this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        ((TextRuntime)this.TextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Left;
        this.TextInstance.Text = @"This is text inside of a popup. This text wraps automatically.";
        ((TextRuntime)this.TextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.TextInstance.Width = -16f;
        this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.TextInstance.X = 0f;
        this.TextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.TextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.TextInstance.Y = 8f;
        this.TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.TextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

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
