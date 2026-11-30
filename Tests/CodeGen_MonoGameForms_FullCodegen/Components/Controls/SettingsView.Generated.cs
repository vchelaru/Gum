//Code for Controls/SettingsView (Container)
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
[global::Gum.DataTypes.GumElement("Controls/SettingsView")]
partial class SettingsView : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("Controls/SettingsView");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new SettingsView(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(SettingsView)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/SettingsView", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public CheckBox FullscreenCheckboxInstance { get; protected set; }
    public Label MusicVolumeLabel { get; protected set; }
    public Slider MusicSliderInstance { get; protected set; }
    public Label SoundVolumeLabel { get; protected set; }
    public Slider SoundSliderInstance { get; protected set; }

    public SettingsView(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public SettingsView() : base(new ContainerRuntime())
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
            this.Visual.ChildrenLayout = global::Gum.Managers.ChildrenLayout.TopToBottomStack;
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
             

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
        FullscreenCheckboxInstance = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.CheckBox();
        FullscreenCheckboxInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("FullscreenCheckboxInstance");
        FullscreenCheckboxInstance.Visual.ElementGueContainingThis = this.Visual;
        FullscreenCheckboxInstance.Name = "FullscreenCheckboxInstance";
        MusicVolumeLabel = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.Label();
        MusicVolumeLabel.Visual.Tag = this.Visual.ElementSave?.GetInstance("MusicVolumeLabel");
        MusicVolumeLabel.Visual.ElementGueContainingThis = this.Visual;
        MusicVolumeLabel.Name = "MusicVolumeLabel";
        MusicSliderInstance = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.Slider();
        MusicSliderInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("MusicSliderInstance");
        MusicSliderInstance.Visual.ElementGueContainingThis = this.Visual;
        MusicSliderInstance.Name = "MusicSliderInstance";
        SoundVolumeLabel = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.Label();
        SoundVolumeLabel.Visual.Tag = this.Visual.ElementSave?.GetInstance("SoundVolumeLabel");
        SoundVolumeLabel.Visual.ElementGueContainingThis = this.Visual;
        SoundVolumeLabel.Name = "SoundVolumeLabel";
        SoundSliderInstance = new CodeGen_MonoGameForms_FullCodegen.Components.Controls.Slider();
        SoundSliderInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("SoundSliderInstance");
        SoundSliderInstance.Visual.ElementGueContainingThis = this.Visual;
        SoundSliderInstance.Name = "SoundSliderInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        FullscreenCheckboxInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<CheckBox>(this.Visual,"FullscreenCheckboxInstance");
        MusicVolumeLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"MusicVolumeLabel");
        MusicSliderInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Slider>(this.Visual,"MusicSliderInstance");
        SoundVolumeLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"SoundVolumeLabel");
        SoundSliderInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Slider>(this.Visual,"SoundSliderInstance");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/SettingsView");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.FullscreenCheckboxInstance.Visual);
        this.Visual.AddChild(((global::Gum.GueDeriving.TextRuntime)this.MusicVolumeLabel.Visual));
        this.Visual.AddChild(this.MusicSliderInstance.Visual);
        this.Visual.AddChild(((global::Gum.GueDeriving.TextRuntime)this.SoundVolumeLabel.Visual));
        this.Visual.AddChild(this.SoundSliderInstance.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.FullscreenCheckboxInstance.Text = @"Fullscreen";
        this.FullscreenCheckboxInstance.Visual.Width = 0f;
        this.FullscreenCheckboxInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.FullscreenCheckboxInstance.Visual.Y = 0f;

        this.MusicVolumeLabel.Text = @"Music Volume";
        ((global::Gum.GueDeriving.TextRuntime)this.MusicVolumeLabel.Visual).Width = 0f;
        ((global::Gum.GueDeriving.TextRuntime)this.MusicVolumeLabel.Visual).WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        ((global::Gum.GueDeriving.TextRuntime)this.MusicVolumeLabel.Visual).Y = 12f;

        this.MusicSliderInstance.Visual.Width = 0f;
        this.MusicSliderInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

        this.SoundVolumeLabel.Text = @"Sound Effect Volume";
        ((global::Gum.GueDeriving.TextRuntime)this.SoundVolumeLabel.Visual).Width = 0f;
        ((global::Gum.GueDeriving.TextRuntime)this.SoundVolumeLabel.Visual).WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        ((global::Gum.GueDeriving.TextRuntime)this.SoundVolumeLabel.Visual).Y = 12f;

        this.SoundSliderInstance.Visual.Width = 0f;
        this.SoundSliderInstance.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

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
