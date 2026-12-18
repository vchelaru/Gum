//Code for StateScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("StateScreen")]
partial class StateScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("StateScreen", typeof(StateScreenRuntime));
    }
    public ComponentWithStateRuntime ComponentWithStateInstance { get; protected set; }
    public ComponentWithStateRuntime SetMeInCode { get; protected set; }
    public TextRuntime TextInstance1 { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }

    public StateScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("StateScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        ComponentWithStateInstance = this.GetGraphicalUiElementByName("ComponentWithStateInstance") as global::ComponentWithStateRuntime;
        SetMeInCode = this.GetGraphicalUiElementByName("SetMeInCode") as global::ComponentWithStateRuntime;
        TextInstance1 = this.GetGraphicalUiElementByName("TextInstance1") as global::Gum.GueDeriving.TextRuntime;
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
