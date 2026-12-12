//Code for Controls/WindowStandard (Container)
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
[global::Gum.DataTypes.GumElement("Controls/WindowStandard", FormsType = typeof(global::Gum.Forms.Window))]
partial class WindowStandardRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/WindowStandard", typeof(WindowStandardRuntime));
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Window)] = new global::Gum.Forms.VisualTemplate((vm, createForms) => new WindowStandardRuntime(fullInstantiation: true, tryCreateFormsObject: createForms));
    }
    public global::Gum.Forms.Window FormsControl => FormsControlAsObject as global::Gum.Forms.Window;
    private bool _tryCreateFormsObject = true;
    public NineSliceRuntime Background { get; protected set; }
    public PanelRuntime InnerPanelInstance { get; protected set; }
    public PanelRuntime TitleBarInstance { get; protected set; }
    public PanelRuntime BorderTopLeftInstance { get; protected set; }
    public PanelRuntime BorderTopRightInstance { get; protected set; }
    public PanelRuntime BorderBottomLeftInstance { get; protected set; }
    public PanelRuntime BorderBottomRightInstance { get; protected set; }
    public PanelRuntime BorderTopInstance { get; protected set; }
    public PanelRuntime BorderBottomInstance { get; protected set; }
    public PanelRuntime BorderLeftInstance { get; protected set; }
    public PanelRuntime BorderRightInstance { get; protected set; }

    public WindowStandardRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/WindowStandard");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Window(this);
        }
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        InnerPanelInstance = this.GetGraphicalUiElementByName("InnerPanelInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        TitleBarInstance = this.GetGraphicalUiElementByName("TitleBarInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderTopLeftInstance = this.GetGraphicalUiElementByName("BorderTopLeftInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderTopRightInstance = this.GetGraphicalUiElementByName("BorderTopRightInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderBottomLeftInstance = this.GetGraphicalUiElementByName("BorderBottomLeftInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderBottomRightInstance = this.GetGraphicalUiElementByName("BorderBottomRightInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderTopInstance = this.GetGraphicalUiElementByName("BorderTopInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderBottomInstance = this.GetGraphicalUiElementByName("BorderBottomInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderLeftInstance = this.GetGraphicalUiElementByName("BorderLeftInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        BorderRightInstance = this.GetGraphicalUiElementByName("BorderRightInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.PanelRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
