//Code for Controls/ScrollViewer (Container)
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
[global::Gum.DataTypes.GumElement("Controls/ScrollViewer")]
partial class ScrollViewerRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/ScrollViewer", typeof(ScrollViewerRuntime));
    }
    public global::Gum.Forms.Controls.ScrollViewer FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.ScrollViewer;
    private bool _tryCreateFormsObject = true;
    public enum ScrollBarVisibility
    {
        NoScrollBar,
        VerticalScrollVisible,
    }

    ScrollBarVisibility? _scrollBarVisibilityState;
    public ScrollBarVisibility? ScrollBarVisibilityState
    {
        get => _scrollBarVisibilityState;
        set
        {
            _scrollBarVisibilityState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case ScrollBarVisibility.NoScrollBar: stateName = @"NoScrollBar"; break;
                    case ScrollBarVisibility.VerticalScrollVisible: stateName = @"VerticalScrollVisible"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("ScrollBarVisibility"))
                {
                    this.ApplyState("ScrollBarVisibility", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "ScrollBarVisibility");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public ScrollBarRuntime VerticalScrollBarInstance { get; protected set; }
    public ContainerRuntime ClipContainerInstance { get; protected set; }
    public ContainerRuntime InnerPanelInstance { get; protected set; }
    public ListBoxItemRuntime ListBoxItemInstance { get; protected set; }

    public ScrollViewerRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ScrollViewer");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.ScrollViewer(this);
        }
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        VerticalScrollBarInstance = this.GetGraphicalUiElementByName("VerticalScrollBarInstance") as GumFormsSample.Components.ScrollBarRuntime;
        ClipContainerInstance = this.GetGraphicalUiElementByName("ClipContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        InnerPanelInstance = this.GetGraphicalUiElementByName("InnerPanelInstance") as global::Gum.GueDeriving.ContainerRuntime;
        ListBoxItemInstance = this.GetGraphicalUiElementByName("ListBoxItemInstance") as GumFormsSample.Components.ListBoxItemRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
