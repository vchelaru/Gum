//Code for LabelContainer (Container)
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
namespace CodeGenProject.Components;
[global::Gum.DataTypes.GumElement("LabelContainer")]
partial class LabelContainer : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("LabelContainer");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new LabelContainer(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(LabelContainer)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("LabelContainer", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum Category1
    {
        SetState1,
    }

    Category1? _category1State;
    public Category1? Category1State
    {
        get => _category1State;
        set
        {
            _category1State = value;
            if(value != null)
            {
                if(Visual.Categories.ContainsKey("Category1"))
                {
                    var category = Visual.Categories["Category1"];
                    var state = category.States.Find(item => item.Name == value.ToString());
                    this.Visual.ApplyState(state);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "Category1");
                    var state = category.States.Find(item => item.Name == value.ToString());
                    this.Visual.ApplyState(state);
                }
            }
        }
    }
    public Label LabelInstance { get; protected set; }
    public ColoredRectangleRuntime NonLabelShouldAppearAfterLabel { get; protected set; }

    public string Text
    {
        get => LabelInstance.Text;
        set => LabelInstance.Text = value;
    }

    public LabelContainer(InteractiveGue visual) : base(visual)
    {
    }
    public LabelContainer()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        LabelInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"LabelInstance");
        NonLabelShouldAppearAfterLabel = this.Visual?.GetGraphicalUiElementByName("NonLabelShouldAppearAfterLabel") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
