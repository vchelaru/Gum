//Code for LegacyShapes (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components;
[global::Gum.DataTypes.GumElement("LegacyShapes")]
partial class LegacyShapes : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("LegacyShapes");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new LegacyShapes(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(LegacyShapes)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("LegacyShapes", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public CircleRuntime FilledCircle { get; protected set; }
    public CircleRuntime OutlineCircle { get; protected set; }
    public RectangleRuntime RoundedCustom { get; protected set; }
    public RectangleRuntime RoundedDefault { get; protected set; }

    public LegacyShapes(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public LegacyShapes() : base(new ContainerRuntime())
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
        FilledCircle = new global::Gum.GueDeriving.CircleRuntime();
        FilledCircle.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredCircle");
        if (FilledCircle.ElementSave != null) FilledCircle.AddStatesAndCategoriesRecursivelyToGue(FilledCircle.ElementSave);
        if (FilledCircle.ElementSave != null) FilledCircle.SetInitialState();
        FilledCircle.IsFilled = true;
        FilledCircle.StrokeWidth = 0f;
        FilledCircle.AfterFullCreation();
        FilledCircle.Tag = this.Visual.ElementSave?.GetInstance("FilledCircle");
        FilledCircle.ElementGueContainingThis = this.Visual;
        FilledCircle.Name = "FilledCircle";
        OutlineCircle = new global::Gum.GueDeriving.CircleRuntime();
        OutlineCircle.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredCircle");
        if (OutlineCircle.ElementSave != null) OutlineCircle.AddStatesAndCategoriesRecursivelyToGue(OutlineCircle.ElementSave);
        if (OutlineCircle.ElementSave != null) OutlineCircle.SetInitialState();
        OutlineCircle.IsFilled = false;
        OutlineCircle.StrokeWidth = 2f;
        OutlineCircle.AfterFullCreation();
        OutlineCircle.Tag = this.Visual.ElementSave?.GetInstance("OutlineCircle");
        OutlineCircle.ElementGueContainingThis = this.Visual;
        OutlineCircle.Name = "OutlineCircle";
        RoundedCustom = new global::Gum.GueDeriving.RectangleRuntime();
        RoundedCustom.ElementSave = ObjectFinder.Self.GetStandardElement("RoundedRectangle");
        if (RoundedCustom.ElementSave != null) RoundedCustom.AddStatesAndCategoriesRecursivelyToGue(RoundedCustom.ElementSave);
        if (RoundedCustom.ElementSave != null) RoundedCustom.SetInitialState();
        RoundedCustom.IsFilled = true;
        RoundedCustom.StrokeWidth = 0f;
        RoundedCustom.CornerRadius = 5f;
        RoundedCustom.AfterFullCreation();
        RoundedCustom.Tag = this.Visual.ElementSave?.GetInstance("RoundedCustom");
        RoundedCustom.ElementGueContainingThis = this.Visual;
        RoundedCustom.Name = "RoundedCustom";
        RoundedDefault = new global::Gum.GueDeriving.RectangleRuntime();
        RoundedDefault.ElementSave = ObjectFinder.Self.GetStandardElement("RoundedRectangle");
        if (RoundedDefault.ElementSave != null) RoundedDefault.AddStatesAndCategoriesRecursivelyToGue(RoundedDefault.ElementSave);
        if (RoundedDefault.ElementSave != null) RoundedDefault.SetInitialState();
        RoundedDefault.IsFilled = true;
        RoundedDefault.StrokeWidth = 0f;
        RoundedDefault.CornerRadius = 5f;
        RoundedDefault.AfterFullCreation();
        RoundedDefault.Tag = this.Visual.ElementSave?.GetInstance("RoundedDefault");
        RoundedDefault.ElementGueContainingThis = this.Visual;
        RoundedDefault.Name = "RoundedDefault";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        FilledCircle = this.Visual?.GetGraphicalUiElementByName("FilledCircle") as global::Gum.GueDeriving.CircleRuntime;
        OutlineCircle = this.Visual?.GetGraphicalUiElementByName("OutlineCircle") as global::Gum.GueDeriving.CircleRuntime;
        RoundedCustom = this.Visual?.GetGraphicalUiElementByName("RoundedCustom") as global::Gum.GueDeriving.RectangleRuntime;
        RoundedDefault = this.Visual?.GetGraphicalUiElementByName("RoundedDefault") as global::Gum.GueDeriving.RectangleRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("LegacyShapes");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.FilledCircle);
        this.Visual.AddChild(this.OutlineCircle);
        this.Visual.AddChild(this.RoundedCustom);
        this.Visual.AddChild(this.RoundedDefault);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.FilledCircle.FillBlue = 30;
        this.FilledCircle.FillGreen = 20;
        this.FilledCircle.FillRed = 10;

        this.OutlineCircle.IsFilled = false;
        this.OutlineCircle.StrokeRed = 200;
        this.OutlineCircle.StrokeWidth = 4f;

        this.RoundedCustom.CornerRadius = 8f;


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
