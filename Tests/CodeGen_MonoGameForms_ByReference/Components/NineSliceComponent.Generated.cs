//Code for NineSliceComponent (Container)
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
[global::Gum.DataTypes.GumElement("NineSliceComponent")]
partial class NineSliceComponent : global::Gum.Forms.Controls.FrameworkElement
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
                element = ObjectFinder.Self.GetRequiredElementSave("NineSliceComponent");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new NineSliceComponent(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(NineSliceComponent)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("NineSliceComponent", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public NineSliceRuntime NineSliceInstance { get; protected set; }

    public int NineSliceInstanceTextureHeight
    {
        get => NineSliceInstance.TextureHeight;
        set => NineSliceInstance.TextureHeight = value;
    }

    public int NineSliceInstanceTextureLeft
    {
        get => NineSliceInstance.TextureLeft;
        set => NineSliceInstance.TextureLeft = value;
    }

    public int NineSliceInstanceTextureTop
    {
        get => NineSliceInstance.TextureTop;
        set => NineSliceInstance.TextureTop = value;
    }

    public int NineSliceInstanceTextureWidth
    {
        get => NineSliceInstance.TextureWidth;
        set => NineSliceInstance.TextureWidth = value;
    }

    public NineSliceComponent(InteractiveGue visual) : base(visual)
    {
    }
    public NineSliceComponent()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        NineSliceInstance = this.Visual?.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
