//Code for Controls/Label (Text)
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
[global::Gum.DataTypes.GumElement("Controls/Label")]
partial class Label : global::Gum.Forms.Controls.Label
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
            var visual = new global::Gum.GueDeriving.TextRuntime();
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/Label");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Label(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Label)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/Label", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }

    public Label(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    private static global::Gum.GueDeriving.TextRuntime CreateRootVisual()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            return new global::Gum.GueDeriving.TextRuntime();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
    }
    public Label() : base(CreateRootVisual())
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
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).ExposeChildrenEvents = false;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).CustomFontFile = @"";
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).Font = @"Arial";
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).FontScale = 1f;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).FontSize = 14;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).Height = 0f;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).IsBold = false;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).IsItalic = false;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).LineHeightMultiplier = 1f;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).OutlineThickness = 0;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).SetProperty("State", "Default");
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).Text = @"Hello";
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).UseCustomFont = false;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).UseFontSmoothing = true;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).Width = 0f;
                ((global::Gum.GueDeriving.TextRuntime)this.Visual).WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            }
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).SetProperty("ColorCategoryState", "White");
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).Height = 0f;
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).SetProperty("StyleCategoryState", "Strong");
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).Width = 0f;
            ((global::Gum.GueDeriving.TextRuntime)this.Visual).WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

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
    }
    protected virtual void InitializeInstancesFromVisual()
    {
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/Label");
    protected virtual void AssignParents()
    {
    }
    protected virtual void ApplyDefaultVariables()
    {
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
