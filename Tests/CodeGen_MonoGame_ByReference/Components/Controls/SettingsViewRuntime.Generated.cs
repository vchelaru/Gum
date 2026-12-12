//Code for Controls/SettingsView (Container)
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
[global::Gum.DataTypes.GumElement("Controls/SettingsView")]
partial class SettingsViewRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/SettingsView", typeof(SettingsViewRuntime));
    }
    public CheckBoxRuntime FullscreenCheckboxInstance { get; protected set; }
    public LabelRuntime MusicVolumeLabel { get; protected set; }
    public SliderRuntime MusicSliderInstance { get; protected set; }
    public LabelRuntime SoundVolumeLabel { get; protected set; }
    public SliderRuntime SoundSliderInstance { get; protected set; }

    public SettingsViewRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/SettingsView");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        FullscreenCheckboxInstance = this.GetGraphicalUiElementByName("FullscreenCheckboxInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.CheckBoxRuntime;
        MusicVolumeLabel = this.GetGraphicalUiElementByName("MusicVolumeLabel") as global::CodeGen_MonoGame_ByReference.Components.Controls.LabelRuntime;
        MusicSliderInstance = this.GetGraphicalUiElementByName("MusicSliderInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.SliderRuntime;
        SoundVolumeLabel = this.GetGraphicalUiElementByName("SoundVolumeLabel") as global::CodeGen_MonoGame_ByReference.Components.Controls.LabelRuntime;
        SoundSliderInstance = this.GetGraphicalUiElementByName("SoundSliderInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.SliderRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
