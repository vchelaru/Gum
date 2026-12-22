//Code for Elements/Icon (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_Localization_ByReference.Components.Elements;
[global::Gum.DataTypes.GumElement("Elements/Icon")]
partial class Icon : global::Gum.Forms.Controls.FrameworkElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        var template = new global::Gum.Forms.VisualTemplate((vm, createForms) =>
        {
            var visual = new global::Gum.GueDeriving.ContainerRuntime();
            var element = ObjectFinder.Self.GetRequiredElementSave("Elements/Icon");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Icon(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Icon)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Elements/Icon", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum IconCategory
    {
        None,
        ArrowUpDown,
        Arrow1,
        Arrow2,
        Arrow3,
        Basket,
        Battery,
        Check,
        CheckeredFlag,
        Circle1,
        Circle2,
        Close,
        Crosshairs,
        Currency,
        Cursor,
        CursorText,
        Dash,
        Delete,
        Enter,
        Expand,
        Gamepad,
        GamepadNES,
        GamepadSNES,
        GamepadNintendo64,
        GamepadGamecube,
        GamepadSwitchPro,
        GamepadXbox,
        GamepadPlaystationDualShock,
        GamepadSegaGenesis,
        Gear,
        FastForward,
        FastForwardBar,
        FitToScreen,
        Flame1,
        Flame2,
        Heart,
        Info,
        Keyboard,
        Leaf,
        Lightning,
        Minimize,
        Monitor,
        Mouse,
        Music,
        Pause,
        Pencil,
        Play,
        PlayBar,
        Power,
        Radiation,
        Reduce,
        Shield,
        Shot,
        Skull,
        Sliders,
        SoundMaximum,
        SoundMinimum,
        Speech,
        Star,
        Stop,
        Temperature,
        Touch,
        Trash,
        Trophy,
        User,
        UserAdd,
        UserDelete,
        UserGear,
        UserMulti,
        UserRemove,
        Warning,
        Wrench,
    }

    public IconCategory? IconCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("IconCategory"))
            {
                case @"None": return IconCategory.None;
                case @"ArrowUpDown": return IconCategory.ArrowUpDown;
                case @"Arrow1": return IconCategory.Arrow1;
                case @"Arrow2": return IconCategory.Arrow2;
                case @"Arrow3": return IconCategory.Arrow3;
                case @"Basket": return IconCategory.Basket;
                case @"Battery": return IconCategory.Battery;
                case @"Check": return IconCategory.Check;
                case @"CheckeredFlag": return IconCategory.CheckeredFlag;
                case @"Circle1": return IconCategory.Circle1;
                case @"Circle2": return IconCategory.Circle2;
                case @"Close": return IconCategory.Close;
                case @"Crosshairs": return IconCategory.Crosshairs;
                case @"Currency": return IconCategory.Currency;
                case @"Cursor": return IconCategory.Cursor;
                case @"CursorText": return IconCategory.CursorText;
                case @"Dash": return IconCategory.Dash;
                case @"Delete": return IconCategory.Delete;
                case @"Enter": return IconCategory.Enter;
                case @"Expand": return IconCategory.Expand;
                case @"Gamepad": return IconCategory.Gamepad;
                case @"GamepadNES": return IconCategory.GamepadNES;
                case @"GamepadSNES": return IconCategory.GamepadSNES;
                case @"GamepadNintendo64": return IconCategory.GamepadNintendo64;
                case @"GamepadGamecube": return IconCategory.GamepadGamecube;
                case @"GamepadSwitchPro": return IconCategory.GamepadSwitchPro;
                case @"GamepadXbox": return IconCategory.GamepadXbox;
                case @"GamepadPlaystationDualShock": return IconCategory.GamepadPlaystationDualShock;
                case @"GamepadSegaGenesis": return IconCategory.GamepadSegaGenesis;
                case @"Gear": return IconCategory.Gear;
                case @"FastForward": return IconCategory.FastForward;
                case @"FastForwardBar": return IconCategory.FastForwardBar;
                case @"FitToScreen": return IconCategory.FitToScreen;
                case @"Flame1": return IconCategory.Flame1;
                case @"Flame2": return IconCategory.Flame2;
                case @"Heart": return IconCategory.Heart;
                case @"Info": return IconCategory.Info;
                case @"Keyboard": return IconCategory.Keyboard;
                case @"Leaf": return IconCategory.Leaf;
                case @"Lightning": return IconCategory.Lightning;
                case @"Minimize": return IconCategory.Minimize;
                case @"Monitor": return IconCategory.Monitor;
                case @"Mouse": return IconCategory.Mouse;
                case @"Music": return IconCategory.Music;
                case @"Pause": return IconCategory.Pause;
                case @"Pencil": return IconCategory.Pencil;
                case @"Play": return IconCategory.Play;
                case @"PlayBar": return IconCategory.PlayBar;
                case @"Power": return IconCategory.Power;
                case @"Radiation": return IconCategory.Radiation;
                case @"Reduce": return IconCategory.Reduce;
                case @"Shield": return IconCategory.Shield;
                case @"Shot": return IconCategory.Shot;
                case @"Skull": return IconCategory.Skull;
                case @"Sliders": return IconCategory.Sliders;
                case @"SoundMaximum": return IconCategory.SoundMaximum;
                case @"SoundMinimum": return IconCategory.SoundMinimum;
                case @"Speech": return IconCategory.Speech;
                case @"Star": return IconCategory.Star;
                case @"Stop": return IconCategory.Stop;
                case @"Temperature": return IconCategory.Temperature;
                case @"Touch": return IconCategory.Touch;
                case @"Trash": return IconCategory.Trash;
                case @"Trophy": return IconCategory.Trophy;
                case @"User": return IconCategory.User;
                case @"UserAdd": return IconCategory.UserAdd;
                case @"UserDelete": return IconCategory.UserDelete;
                case @"UserGear": return IconCategory.UserGear;
                case @"UserMulti": return IconCategory.UserMulti;
                case @"UserRemove": return IconCategory.UserRemove;
                case @"Warning": return IconCategory.Warning;
                case @"Wrench": return IconCategory.Wrench;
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
                    case IconCategory.None: stateName = @"None"; break;
                    case IconCategory.ArrowUpDown: stateName = @"ArrowUpDown"; break;
                    case IconCategory.Arrow1: stateName = @"Arrow1"; break;
                    case IconCategory.Arrow2: stateName = @"Arrow2"; break;
                    case IconCategory.Arrow3: stateName = @"Arrow3"; break;
                    case IconCategory.Basket: stateName = @"Basket"; break;
                    case IconCategory.Battery: stateName = @"Battery"; break;
                    case IconCategory.Check: stateName = @"Check"; break;
                    case IconCategory.CheckeredFlag: stateName = @"CheckeredFlag"; break;
                    case IconCategory.Circle1: stateName = @"Circle1"; break;
                    case IconCategory.Circle2: stateName = @"Circle2"; break;
                    case IconCategory.Close: stateName = @"Close"; break;
                    case IconCategory.Crosshairs: stateName = @"Crosshairs"; break;
                    case IconCategory.Currency: stateName = @"Currency"; break;
                    case IconCategory.Cursor: stateName = @"Cursor"; break;
                    case IconCategory.CursorText: stateName = @"CursorText"; break;
                    case IconCategory.Dash: stateName = @"Dash"; break;
                    case IconCategory.Delete: stateName = @"Delete"; break;
                    case IconCategory.Enter: stateName = @"Enter"; break;
                    case IconCategory.Expand: stateName = @"Expand"; break;
                    case IconCategory.Gamepad: stateName = @"Gamepad"; break;
                    case IconCategory.GamepadNES: stateName = @"GamepadNES"; break;
                    case IconCategory.GamepadSNES: stateName = @"GamepadSNES"; break;
                    case IconCategory.GamepadNintendo64: stateName = @"GamepadNintendo64"; break;
                    case IconCategory.GamepadGamecube: stateName = @"GamepadGamecube"; break;
                    case IconCategory.GamepadSwitchPro: stateName = @"GamepadSwitchPro"; break;
                    case IconCategory.GamepadXbox: stateName = @"GamepadXbox"; break;
                    case IconCategory.GamepadPlaystationDualShock: stateName = @"GamepadPlaystationDualShock"; break;
                    case IconCategory.GamepadSegaGenesis: stateName = @"GamepadSegaGenesis"; break;
                    case IconCategory.Gear: stateName = @"Gear"; break;
                    case IconCategory.FastForward: stateName = @"FastForward"; break;
                    case IconCategory.FastForwardBar: stateName = @"FastForwardBar"; break;
                    case IconCategory.FitToScreen: stateName = @"FitToScreen"; break;
                    case IconCategory.Flame1: stateName = @"Flame1"; break;
                    case IconCategory.Flame2: stateName = @"Flame2"; break;
                    case IconCategory.Heart: stateName = @"Heart"; break;
                    case IconCategory.Info: stateName = @"Info"; break;
                    case IconCategory.Keyboard: stateName = @"Keyboard"; break;
                    case IconCategory.Leaf: stateName = @"Leaf"; break;
                    case IconCategory.Lightning: stateName = @"Lightning"; break;
                    case IconCategory.Minimize: stateName = @"Minimize"; break;
                    case IconCategory.Monitor: stateName = @"Monitor"; break;
                    case IconCategory.Mouse: stateName = @"Mouse"; break;
                    case IconCategory.Music: stateName = @"Music"; break;
                    case IconCategory.Pause: stateName = @"Pause"; break;
                    case IconCategory.Pencil: stateName = @"Pencil"; break;
                    case IconCategory.Play: stateName = @"Play"; break;
                    case IconCategory.PlayBar: stateName = @"PlayBar"; break;
                    case IconCategory.Power: stateName = @"Power"; break;
                    case IconCategory.Radiation: stateName = @"Radiation"; break;
                    case IconCategory.Reduce: stateName = @"Reduce"; break;
                    case IconCategory.Shield: stateName = @"Shield"; break;
                    case IconCategory.Shot: stateName = @"Shot"; break;
                    case IconCategory.Skull: stateName = @"Skull"; break;
                    case IconCategory.Sliders: stateName = @"Sliders"; break;
                    case IconCategory.SoundMaximum: stateName = @"SoundMaximum"; break;
                    case IconCategory.SoundMinimum: stateName = @"SoundMinimum"; break;
                    case IconCategory.Speech: stateName = @"Speech"; break;
                    case IconCategory.Star: stateName = @"Star"; break;
                    case IconCategory.Stop: stateName = @"Stop"; break;
                    case IconCategory.Temperature: stateName = @"Temperature"; break;
                    case IconCategory.Touch: stateName = @"Touch"; break;
                    case IconCategory.Trash: stateName = @"Trash"; break;
                    case IconCategory.Trophy: stateName = @"Trophy"; break;
                    case IconCategory.User: stateName = @"User"; break;
                    case IconCategory.UserAdd: stateName = @"UserAdd"; break;
                    case IconCategory.UserDelete: stateName = @"UserDelete"; break;
                    case IconCategory.UserGear: stateName = @"UserGear"; break;
                    case IconCategory.UserMulti: stateName = @"UserMulti"; break;
                    case IconCategory.UserRemove: stateName = @"UserRemove"; break;
                    case IconCategory.Warning: stateName = @"Warning"; break;
                    case IconCategory.Wrench: stateName = @"Wrench"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("IconCategory"))
                {
                    this.Visual.ApplyState("IconCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"IconCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("IconCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public SpriteRuntime IconSprite { get; protected set; }


    public Icon(InteractiveGue visual) : base(visual)
    {
    }
    public Icon()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        IconSprite = this.Visual?.GetGraphicalUiElementByName("IconSprite") as global::Gum.GueDeriving.SpriteRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    public void ApplyLocalization()
    {
    }
    partial void CustomInitialize();
}
