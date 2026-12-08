//Code for KeyboardScreenGum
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
namespace GumFormsSample.Screens;
[global::Gum.DataTypes.GumElement("KeyboardScreenGum")]
partial class KeyboardScreenGumRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("KeyboardScreenGum", typeof(KeyboardScreenGumRuntime));
    }
    public KeyboardRuntime KeyboardInstance { get; protected set; }
    public TextBoxRuntime TextBoxInstance { get; protected set; }

    public KeyboardScreenGumRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("KeyboardScreenGum");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        KeyboardInstance = this.GetGraphicalUiElementByName("KeyboardInstance") as GumFormsSample.Components.KeyboardRuntime;
        TextBoxInstance = this.GetGraphicalUiElementByName("TextBoxInstance") as GumFormsSample.Components.TextBoxRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
