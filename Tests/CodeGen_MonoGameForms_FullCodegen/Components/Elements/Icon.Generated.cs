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
namespace CodeGen_MonoGameForms_FullCodegen.Components.Elements;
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
            switch (value)
            {
                case IconCategory.None:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = false;
                    this.Visual.RecordAppliedState("IconCategory", @"None");
                    break;
                case IconCategory.ArrowUpDown:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"ArrowUpDown");
                    break;
                case IconCategory.Arrow1:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Arrow1");
                    break;
                case IconCategory.Arrow2:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Arrow2");
                    break;
                case IconCategory.Arrow3:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Arrow3");
                    break;
                case IconCategory.Basket:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Basket");
                    break;
                case IconCategory.Battery:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Battery");
                    break;
                case IconCategory.Check:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Check");
                    break;
                case IconCategory.CheckeredFlag:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"CheckeredFlag");
                    break;
                case IconCategory.Circle1:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Circle1");
                    break;
                case IconCategory.Circle2:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Circle2");
                    break;
                case IconCategory.Close:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Close");
                    break;
                case IconCategory.Crosshairs:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Crosshairs");
                    break;
                case IconCategory.Currency:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Currency");
                    break;
                case IconCategory.Cursor:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 32;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Cursor");
                    break;
                case IconCategory.CursorText:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 32;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"CursorText");
                    break;
                case IconCategory.Dash:
                    this.IconSprite.TextureHeight = 20;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 204;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Dash");
                    break;
                case IconCategory.Delete:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Delete");
                    break;
                case IconCategory.Enter:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Enter");
                    break;
                case IconCategory.Expand:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Expand");
                    break;
                case IconCategory.Gamepad:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Gamepad");
                    break;
                case IconCategory.GamepadNES:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadNES");
                    break;
                case IconCategory.GamepadSNES:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadSNES");
                    break;
                case IconCategory.GamepadNintendo64:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 352;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadNintendo64");
                    break;
                case IconCategory.GamepadGamecube:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 352;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadGamecube");
                    break;
                case IconCategory.GamepadSwitchPro:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadSwitchPro");
                    break;
                case IconCategory.GamepadXbox:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 320;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadXbox");
                    break;
                case IconCategory.GamepadPlaystationDualShock:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 352;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadPlaystationDualShock");
                    break;
                case IconCategory.GamepadSegaGenesis:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 352;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"GamepadSegaGenesis");
                    break;
                case IconCategory.Gear:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Gear");
                    break;
                case IconCategory.FastForward:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"FastForward");
                    break;
                case IconCategory.FastForwardBar:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"FastForwardBar");
                    break;
                case IconCategory.FitToScreen:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"FitToScreen");
                    break;
                case IconCategory.Flame1:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Flame1");
                    break;
                case IconCategory.Flame2:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Flame2");
                    break;
                case IconCategory.Heart:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Heart");
                    break;
                case IconCategory.Info:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Info");
                    break;
                case IconCategory.Keyboard:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 32;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Keyboard");
                    break;
                case IconCategory.Leaf:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Leaf");
                    break;
                case IconCategory.Lightning:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Lightning");
                    break;
                case IconCategory.Minimize:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Minimize");
                    break;
                case IconCategory.Monitor:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Monitor");
                    break;
                case IconCategory.Mouse:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 32;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Mouse");
                    break;
                case IconCategory.Music:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Music");
                    break;
                case IconCategory.Pause:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Pause");
                    break;
                case IconCategory.Pencil:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Pencil");
                    break;
                case IconCategory.Play:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Play");
                    break;
                case IconCategory.PlayBar:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"PlayBar");
                    break;
                case IconCategory.Power:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Power");
                    break;
                case IconCategory.Radiation:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Radiation");
                    break;
                case IconCategory.Reduce:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 192;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Reduce");
                    break;
                case IconCategory.Shield:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Shield");
                    break;
                case IconCategory.Shot:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Shot");
                    break;
                case IconCategory.Skull:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 288;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Skull");
                    break;
                case IconCategory.Sliders:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Sliders");
                    break;
                case IconCategory.SoundMaximum:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"SoundMaximum");
                    break;
                case IconCategory.SoundMinimum:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 224;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"SoundMinimum");
                    break;
                case IconCategory.Speech:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Speech");
                    break;
                case IconCategory.Star:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Star");
                    break;
                case IconCategory.Stop:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 160;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Stop");
                    break;
                case IconCategory.Temperature:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 64;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Temperature");
                    break;
                case IconCategory.Touch:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 32;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Touch");
                    break;
                case IconCategory.Trash:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Trash");
                    break;
                case IconCategory.Trophy:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 128;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Trophy");
                    break;
                case IconCategory.User:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 288;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"User");
                    break;
                case IconCategory.UserAdd:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"UserAdd");
                    break;
                case IconCategory.UserDelete:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 416;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"UserDelete");
                    break;
                case IconCategory.UserGear:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 352;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"UserGear");
                    break;
                case IconCategory.UserMulti:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 320;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"UserMulti");
                    break;
                case IconCategory.UserRemove:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 0;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"UserRemove");
                    break;
                case IconCategory.Warning:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 448;
                    this.IconSprite.TextureTop = 256;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Warning");
                    break;
                case IconCategory.Wrench:
                    this.IconSprite.TextureHeight = 32;
                    this.IconSprite.TextureLeft = 384;
                    this.IconSprite.TextureTop = 96;
                    this.IconSprite.TextureWidth = 32;
                    this.IconSprite.Visible = true;
                    this.Visual.RecordAppliedState("IconCategory", @"Wrench");
                    break;
            }
        }
    }
    public SpriteRuntime IconSprite { get; protected set; }


    public Icon(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    private static ContainerRuntime CreateRootVisual()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            return new ContainerRuntime();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
    }
    public Icon() : base(CreateRootVisual())
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {

            var elementSave = GetGumElementSave();
            if (elementSave != null)
            {
                this.Visual.Tag = elementSave;
                this.Visual.ElementSave = elementSave;
                global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue(this.Visual, elementSave);
            }
            if (this.Visual.ElementSave != null)
            {
                ((global::Gum.GueDeriving.ContainerRuntime)this.Visual).IsRenderTarget = false;
            }
            this.Visual.Height = 0f;
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
             
            this.Visual.Width = 0f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this.Visual);
            }
            this.Visual.AfterFullCreation();
            ReactToGeneratedVisual();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
        if (!wasSuspended)
        {
            this.Visual.UpdateFontRecursive();
            this.Visual.UpdateLayout();
            this.Visual.ReevaluateLiveLayoutReferences();
        }
        CustomInitialize();
    }
    protected virtual void InitializeInstances()
    {
        IconSprite = new global::Gum.GueDeriving.SpriteRuntime();
        IconSprite.ElementSave = ObjectFinder.Self.GetStandardElement("Sprite");
        if (IconSprite.ElementSave != null) IconSprite.AddStatesAndCategoriesRecursivelyToGue(IconSprite.ElementSave);
        if (IconSprite.ElementSave != null) IconSprite.SetInitialState();
        IconSprite.AfterFullCreation();
        IconSprite.Tag = this.Visual.ElementSave?.GetInstance("IconSprite");
        IconSprite.ElementGueContainingThis = this.Visual;
        IconSprite.Name = "IconSprite";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        IconSprite = this.Visual?.GetGraphicalUiElementByName("IconSprite") as global::Gum.GueDeriving.SpriteRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Elements/Icon");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.IconSprite);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.IconSprite.SetProperty("ColorCategoryState", "White");
        this.IconSprite.Height = 100f;
        this.IconSprite.HeightUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.IconSprite.SourceFileName = @"UISpriteSheet.png";
        this.IconSprite.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
        this.IconSprite.TextureHeight = 32;
        this.IconSprite.TextureLeft = 288;
        this.IconSprite.TextureTop = 0;
        this.IconSprite.TextureWidth = 32;
        this.IconSprite.Width = 100f;
        this.IconSprite.WidthUnits = global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        this.IconSprite.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.IconSprite.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.IconSprite.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.IconSprite.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

    }
    private bool _isGeneratedVisualBuilt;
    protected override void ReactToVisualChanged()
    {
        if (_isGeneratedVisualBuilt) base.ReactToVisualChanged();
    }
    private void ReactToGeneratedVisual()
    {
        _isGeneratedVisualBuilt = true;
        ReactToVisualChanged();
    }
    partial void CustomInitialize();
}
