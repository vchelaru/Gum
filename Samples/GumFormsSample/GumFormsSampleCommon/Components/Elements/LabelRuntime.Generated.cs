//Code for Elements/Label (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace GumFormsSample.Components;
[global::Gum.DataTypes.GumElement("Elements/Label")]
partial class LabelRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Elements/Label", typeof(LabelRuntime));
    }
    public global::Gum.Forms.Controls.Label FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.Label;
    private bool _tryCreateFormsObject = true;
    public TextRuntime TextInstance { get; protected set; }

    public string LabelColor
    {
        set => TextInstance.SetProperty("ColorCategoryState", value?.ToString());
    }

    public HorizontalAlignment HorizontalAlignment
    {
        get => TextInstance.HorizontalAlignment;
        set => TextInstance.HorizontalAlignment = value;
    }

    public string Style
    {
        set => TextInstance.SetProperty("StyleCategoryState", value?.ToString());
    }

    public string LabelText
    {
        get => TextInstance.Text;
        set => TextInstance.Text = value;
    }

    public VerticalAlignment VerticalAlignment
    {
        get => TextInstance.VerticalAlignment;
        set => TextInstance.VerticalAlignment = value;
    }

    public LabelRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Elements/Label");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.Label(this);
        }
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
