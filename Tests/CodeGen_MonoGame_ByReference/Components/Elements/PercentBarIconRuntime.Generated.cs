//Code for Elements/PercentBarIcon (Container)
using CodeGen_MonoGame_ByReference.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGame_ByReference.Components.Elements;
[global::Gum.DataTypes.GumElement("Elements/PercentBarIcon")]
partial class PercentBarIconRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Elements/PercentBarIcon", typeof(PercentBarIconRuntime));
    }
    public enum BarDecorCategory
    {
        None,
        CautionLines,
        VerticalLines,
    }

    public BarDecorCategory? BarDecorCategoryState
    {
        get
        {
            switch (this.GetAppliedState("BarDecorCategory"))
            {
                case @"None": return BarDecorCategory.None;
                case @"CautionLines": return BarDecorCategory.CautionLines;
                case @"VerticalLines": return BarDecorCategory.VerticalLines;
                default: return null;
            }
        }
        set
        {
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case BarDecorCategory.None: stateName = @"None"; break;
                    case BarDecorCategory.CautionLines: stateName = @"CautionLines"; break;
                    case BarDecorCategory.VerticalLines: stateName = @"VerticalLines"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("BarDecorCategory"))
                {
                    this.ApplyState("BarDecorCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"BarDecorCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("BarDecorCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public IconRuntime IconInstance { get; protected set; }
    public NineSliceRuntime BarContainer { get; protected set; }
    public NineSliceRuntime Bar { get; protected set; }
    public CautionLinesRuntime CautionLinesInstance { get; protected set; }
    public VerticalLinesRuntime VerticalLinesInstance { get; protected set; }

    public string BarColor
    {
        set => Bar.SetProperty("ColorCategoryState", value?.ToString());
    }

    public float BarPercent
    {
        get => Bar.Width;
        set => Bar.Width = value;
    }

    public IconRuntime.IconCategory? BarIcon
    {
        set => IconInstance.IconCategoryState = value;
    }

    public string BarIconColor
    {
        set => IconInstance.SetProperty("IconColor", value?.ToString());
    }

    public PercentBarIconRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Elements/PercentBarIcon");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        IconInstance = this.GetGraphicalUiElementByName("IconInstance") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        BarContainer = this.GetGraphicalUiElementByName("BarContainer") as global::Gum.GueDeriving.NineSliceRuntime;
        Bar = this.GetGraphicalUiElementByName("Bar") as global::Gum.GueDeriving.NineSliceRuntime;
        CautionLinesInstance = this.GetGraphicalUiElementByName("CautionLinesInstance") as global::CodeGen_MonoGame_ByReference.Components.Elements.CautionLinesRuntime;
        VerticalLinesInstance = this.GetGraphicalUiElementByName("VerticalLinesInstance") as global::CodeGen_MonoGame_ByReference.Components.Elements.VerticalLinesRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
