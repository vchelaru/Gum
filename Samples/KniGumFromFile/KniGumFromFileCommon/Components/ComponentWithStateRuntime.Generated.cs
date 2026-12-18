//Code for ComponentWithState (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("ComponentWithState")]
partial class ComponentWithStateRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("ComponentWithState", typeof(ComponentWithStateRuntime));
    }
    public enum LeftSideCategory
    {
        Red,
        Green,
    }
    public enum RightSideCategory
    {
        Yellow,
        Blue,
    }

    public LeftSideCategory? LeftSideCategoryState
    {
        get
        {
            switch (this.GetAppliedState("LeftSideCategory"))
            {
                case @"Red": return LeftSideCategory.Red;
                case @"Green": return LeftSideCategory.Green;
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
                    case LeftSideCategory.Red: stateName = @"Red"; break;
                    case LeftSideCategory.Green: stateName = @"Green"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("LeftSideCategory"))
                {
                    this.ApplyState("LeftSideCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "LeftSideCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("LeftSideCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }

    public RightSideCategory? RightSideCategoryState
    {
        get
        {
            switch (this.GetAppliedState("RightSideCategory"))
            {
                case @"Yellow": return RightSideCategory.Yellow;
                case @"Blue": return RightSideCategory.Blue;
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
                    case RightSideCategory.Yellow: stateName = @"Yellow"; break;
                    case RightSideCategory.Blue: stateName = @"Blue"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("RightSideCategory"))
                {
                    this.ApplyState("RightSideCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "RightSideCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("RightSideCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public ColoredRectangleRuntime LeftSideRectangle { get; protected set; }
    public ColoredRectangleRuntime RightSideRectangle { get; protected set; }

    public ComponentWithStateRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("ComponentWithState");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        LeftSideRectangle = this.GetGraphicalUiElementByName("LeftSideRectangle") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        RightSideRectangle = this.GetGraphicalUiElementByName("RightSideRectangle") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
