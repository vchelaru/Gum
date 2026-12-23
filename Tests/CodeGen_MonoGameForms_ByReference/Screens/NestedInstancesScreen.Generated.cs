//Code for NestedInstancesScreen
using CodeGenProject.Components;
using CodeGenProject.Components.Controls;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGenProject.Screens;
[global::Gum.DataTypes.GumElement("NestedInstancesScreen")]
partial class NestedInstancesScreen : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("NestedInstancesScreen");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            visual.Width = 0;
            visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            visual.Height = 0;
            visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            if(createForms) visual.FormsControlAsObject = new NestedInstancesScreen(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(NestedInstancesScreen)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("NestedInstancesScreen", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public ContainerOfFormsObjects Section { get; protected set; }
    public ContainerRuntime Outer { get; protected set; }
    public ButtonStandardIcon ButtonStandardIconInstance { get; protected set; }

    public NestedInstancesScreen(InteractiveGue visual) : base(visual)
    {
    }
    public NestedInstancesScreen()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        Section = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ContainerOfFormsObjects>(this.Visual,"Section");
        Outer = this.Visual?.GetGraphicalUiElementByName("Outer") as global::Gum.GueDeriving.ContainerRuntime;
        ButtonStandardIconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandardIcon>(this.Visual,"ButtonStandardIconInstance");
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
