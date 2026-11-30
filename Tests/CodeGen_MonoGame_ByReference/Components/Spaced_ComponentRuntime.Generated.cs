//Code for Spaced Component (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGame_ByReference.Components;
[global::Gum.DataTypes.GumElement("Spaced Component")]
partial class Spaced_ComponentRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Spaced Component", typeof(Spaced_ComponentRuntime));
    }
    public enum Spaced_State_Category
    {
        Spaced_State,
    }

    Spaced_State_Category? _spaced_State_CategoryState;
    public Spaced_State_Category? Spaced_State_CategoryState
    {
        get => _spaced_State_CategoryState;
        set
        {
            _spaced_State_CategoryState = value;
            if(value != null)
            {
                if(Categories.ContainsKey("Spaced State Category"))
                {
                    var category = Categories["Spaced State Category"];
                    var state = category.States.Find(item => item.Name == value.ToString());
                    this.ApplyState(state);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "Spaced State Category");
                    var state = category.States.Find(item => item.Name == value.ToString());
                    this.ApplyState(state);
                }
            }
        }
    }

    private float _spaced_State_Variable;
    public float Spaced_State_Variable
    {
        get => _spaced_State_Variable;
        set
        {
            _spaced_State_Variable = value;
            NotifyPropertyChanged();
        }
    }
    private float _spaced_Variable;
    public float Spaced_Variable
    {
        get => _spaced_Variable;
        set
        {
            _spaced_Variable = value;
            NotifyPropertyChanged();
        }
    }
    public Spaced_ComponentRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Spaced Component");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
