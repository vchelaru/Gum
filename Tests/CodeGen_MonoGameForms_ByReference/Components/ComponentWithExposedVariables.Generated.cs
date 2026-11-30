//Code for ComponentWithExposedVariables (Container)
using CodeGenProject.Components;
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
[global::Gum.DataTypes.GumElement("ComponentWithExposedVariables")]
partial class ComponentWithExposedVariables : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("ComponentWithExposedVariables");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ComponentWithExposedVariables(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ComponentWithExposedVariables)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("ComponentWithExposedVariables", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public SpriteComponent SpriteComponentInstance { get; protected set; }

    public string SpriteComponentInstanceSpriteInstanceSourceFile
    {
        set => SpriteComponentInstance.SpriteInstanceSourceFile = value;
    }

    public TextureAddress SpriteComponentInstanceSpriteInstanceTextureAddress
    {
        get => SpriteComponentInstance.SpriteInstanceTextureAddress;
        set => SpriteComponentInstance.SpriteInstanceTextureAddress = value;
    }

    public float SpriteComponentInstanceSpriteInstanceX
    {
        get => SpriteComponentInstance.SpriteInstanceX;
        set => SpriteComponentInstance.SpriteInstanceX = value;
    }

    public ComponentWithExposedVariables(InteractiveGue visual) : base(visual)
    {
    }
    public ComponentWithExposedVariables()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        SpriteComponentInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<SpriteComponent>(this.Visual,"SpriteComponentInstance");
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
