//Code for MainScreen
using FnaSample.Components;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace FnaSample.Screens;
[global::Gum.DataTypes.GumElement("MainScreen")]
partial class MainScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("MainScreen", typeof(MainScreenRuntime));
    }
    public ButtonStandardRuntime ButtonStandardInstance { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }
    public TextBoxRuntime TextBoxInstance { get; protected set; }

    public MainScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("MainScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        ButtonStandardInstance = this.GetGraphicalUiElementByName("ButtonStandardInstance") as FnaSample.Components.ButtonStandardRuntime;
        ContainerInstance = this.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        TextBoxInstance = this.GetGraphicalUiElementByName("TextBoxInstance") as FnaSample.Components.TextBoxRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
