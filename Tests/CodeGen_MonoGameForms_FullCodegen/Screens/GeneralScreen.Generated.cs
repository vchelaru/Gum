//Code for GeneralScreen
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
namespace CodeGen_MonoGameForms_FullCodegen.Screens;
[global::Gum.DataTypes.GumElement("GeneralScreen")]
partial class GeneralScreen : global::Gum.Forms.Controls.FrameworkElement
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
            visual.HasEvents = false;
            var element = ObjectFinder.Self.GetRequiredElementSave("GeneralScreen");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new GeneralScreen(visual);
            visual.Width = 0;
            visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            visual.Height = 0;
            visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(GeneralScreen)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("GeneralScreen", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public CircleRuntime CircleInstance { get; protected set; }
    public Label LabelInstance { get; protected set; }

    public HorizontalAlignment LabelInstanceHorizontalAlignment
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).HorizontalAlignment;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).HorizontalAlignment = value;
    }

    public int? LabelInstanceMaxLettersToShow
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).MaxLettersToShow;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).MaxLettersToShow = value;
    }

    public int? LabelInstanceMaxNumberOfLines
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).MaxNumberOfLines;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).MaxNumberOfLines = value;
    }

    public TextOverflowHorizontalMode LabelInstanceTextOverflowHorizontalMode
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).TextOverflowHorizontalMode;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).TextOverflowHorizontalMode = value;
    }

    public TextOverflowVerticalMode LabelInstanceTextOverflowVerticalMode
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).TextOverflowVerticalMode;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).TextOverflowVerticalMode = value;
    }

    public VerticalAlignment LabelInstanceVerticalAlignment
    {
        get => ((global::Gum.GueDeriving.TextRuntime) LabelInstance.Visual).VerticalAlignment;
        set => ((global::Gum.GueDeriving.TextRuntime)LabelInstance.Visual).VerticalAlignment = value;
    }

    public GeneralScreen(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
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
    public GeneralScreen() : base(CreateRootVisual())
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
            this.Visual.HasEvents = false;

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this.Visual);
            }
            this.Visual.AfterFullCreation();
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
        CircleInstance = new global::Gum.GueDeriving.CircleRuntime();
        CircleInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Circle");
        if (CircleInstance.ElementSave != null) CircleInstance.AddStatesAndCategoriesRecursivelyToGue(CircleInstance.ElementSave);
        if (CircleInstance.ElementSave != null) CircleInstance.SetInitialState();
        CircleInstance.AfterFullCreation();
        CircleInstance.Tag = this.Visual.ElementSave?.GetInstance("CircleInstance");
        CircleInstance.ElementGueContainingThis = this.Visual;
        CircleInstance.Name = "CircleInstance";
        LabelInstance = new global::CodeGen_MonoGameForms_FullCodegen.Components.Controls.Label();
        LabelInstance.Visual.Tag = this.Visual.ElementSave?.GetInstance("LabelInstance");
        LabelInstance.Visual.ElementGueContainingThis = this.Visual;
        LabelInstance.Name = "LabelInstance";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        CircleInstance = this.Visual?.GetGraphicalUiElementByName("CircleInstance") as global::Gum.GueDeriving.CircleRuntime;
        LabelInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"LabelInstance");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("GeneralScreen");
    protected virtual void AssignParents()
    {
        LabelInstance.AddChild(CircleInstance);
        this.AddChild(LabelInstance);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Visual.Width = 0f;
        this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Visual.Height = 0f;
        this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.CircleInstance.X = 197f;
        this.CircleInstance.Y = 110f;

        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).MaxLettersToShow = 55;
        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).MaxNumberOfLines = 3;
        this.LabelInstance.Text = @"Hello1234";
        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).TextOverflowHorizontalMode = global::RenderingLibrary.Graphics.TextOverflowHorizontalMode.EllipsisLetter;
        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).TextOverflowVerticalMode = global::RenderingLibrary.Graphics.TextOverflowVerticalMode.TruncateLine;
        ((global::Gum.GueDeriving.TextRuntime)this.LabelInstance.Visual).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Center;

    }
    partial void CustomInitialize();
}
