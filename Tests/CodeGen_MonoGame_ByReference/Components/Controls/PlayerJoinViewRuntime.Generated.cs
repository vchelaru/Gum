//Code for Controls/PlayerJoinView (Container)
using CodeGen_MonoGame_ByReference.Components.Controls;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGame_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/PlayerJoinView")]
partial class PlayerJoinViewRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/PlayerJoinView", typeof(PlayerJoinViewRuntime));
    }
    public ContainerRuntime InnerPanelInstance { get; protected set; }
    public PlayerJoinViewItemRuntime PlayerJoinViewItem1 { get; protected set; }
    public PlayerJoinViewItemRuntime PlayerJoinViewItem2 { get; protected set; }
    public PlayerJoinViewItemRuntime PlayerJoinViewItem3 { get; protected set; }
    public PlayerJoinViewItemRuntime PlayerJoinViewItem4 { get; protected set; }

    public PlayerJoinViewRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/PlayerJoinView");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        InnerPanelInstance = this.GetGraphicalUiElementByName("InnerPanelInstance") as global::Gum.GueDeriving.ContainerRuntime;
        PlayerJoinViewItem1 = this.GetGraphicalUiElementByName("PlayerJoinViewItem1") as global::CodeGen_MonoGame_ByReference.Components.Controls.PlayerJoinViewItemRuntime;
        PlayerJoinViewItem2 = this.GetGraphicalUiElementByName("PlayerJoinViewItem2") as global::CodeGen_MonoGame_ByReference.Components.Controls.PlayerJoinViewItemRuntime;
        PlayerJoinViewItem3 = this.GetGraphicalUiElementByName("PlayerJoinViewItem3") as global::CodeGen_MonoGame_ByReference.Components.Controls.PlayerJoinViewItemRuntime;
        PlayerJoinViewItem4 = this.GetGraphicalUiElementByName("PlayerJoinViewItem4") as global::CodeGen_MonoGame_ByReference.Components.Controls.PlayerJoinViewItemRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
