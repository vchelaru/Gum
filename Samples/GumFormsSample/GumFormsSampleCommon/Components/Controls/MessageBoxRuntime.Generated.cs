//Code for Controls/MessageBox (Controls/UserControl)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumFormsSample.Components;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace GumFormsSample.Components;
[global::Gum.DataTypes.GumElement("Controls/MessageBox")]
partial class MessageBoxRuntime : UserControlRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static new void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/MessageBox", typeof(MessageBoxRuntime));
    }
    public LabelRuntime LabelInstance { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }
    public ButtonConfirmRuntime OkButton { get; protected set; }
    public ButtonDenyRuntime CancelButton { get; protected set; }

    public MessageBoxRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true) : base(fullInstantiation: false, tryCreateFormsObject: tryCreateFormsObject)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/MessageBox");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        base.AfterFullCreation();
        LabelInstance = this.GetGraphicalUiElementByName("LabelInstance") as GumFormsSample.Components.LabelRuntime;
        ContainerInstance = this.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        OkButton = this.GetGraphicalUiElementByName("OkButton") as GumFormsSample.Components.ButtonConfirmRuntime;
        CancelButton = this.GetGraphicalUiElementByName("CancelButton") as GumFormsSample.Components.ButtonDenyRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
