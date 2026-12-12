//Code for Controls/TreeViewItem (Container)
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
[global::Gum.DataTypes.GumElement("Controls/TreeViewItem")]
partial class TreeViewItemRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/TreeViewItem", typeof(TreeViewItemRuntime));
    }
    public TreeViewToggleRuntime ToggleButtonInstance { get; protected set; }
    public ListBoxItemRuntime ListBoxItemInstance { get; protected set; }
    public ContainerRuntime InnerPanelInstance { get; protected set; }

    public TreeViewItemRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/TreeViewItem");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        ToggleButtonInstance = this.GetGraphicalUiElementByName("ToggleButtonInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.TreeViewToggleRuntime;
        ListBoxItemInstance = this.GetGraphicalUiElementByName("ListBoxItemInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.ListBoxItemRuntime;
        InnerPanelInstance = this.GetGraphicalUiElementByName("InnerPanelInstance") as global::Gum.GueDeriving.ContainerRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
