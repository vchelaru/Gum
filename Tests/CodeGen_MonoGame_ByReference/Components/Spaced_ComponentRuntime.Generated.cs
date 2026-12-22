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

    public Spaced_State_Category? Spaced_State_CategoryState
    {
        get
        {
            switch (this.GetAppliedState("Spaced State Category"))
            {
                case @"Spaced State": return Spaced_State_Category.Spaced_State;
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
                    case Spaced_State_Category.Spaced_State: stateName = @"Spaced State"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("Spaced State Category"))
                {
                    this.ApplyState("Spaced State Category", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"Spaced State Category");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("Spaced State Category", stateName);
                            break;
                        }
                    }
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
