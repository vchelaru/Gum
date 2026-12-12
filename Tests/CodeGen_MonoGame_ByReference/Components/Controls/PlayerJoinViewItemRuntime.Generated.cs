//Code for Controls/PlayerJoinViewItem (Container)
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
namespace CodeGen_MonoGame_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/PlayerJoinViewItem")]
partial class PlayerJoinViewItemRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/PlayerJoinViewItem", typeof(PlayerJoinViewItemRuntime));
    }
    public enum PlayerJoinCategory
    {
        NotConnected,
        Connected,
        ConnectedAndJoined,
    }
    public enum PlayerIndexCategory
    {
        Player1,
        Player2,
        Player3,
        Player4,
    }
    public enum GamepadLayoutCategory
    {
        Unknown,
        Keyboard,
        NES,
        SuperNintendo,
        Nintendo64,
        GameCube,
        SwitchPro,
        Genesis,
        Xbox360,
        PlayStationDualShock,
    }

    PlayerJoinCategory? _playerJoinCategoryState;
    public PlayerJoinCategory? PlayerJoinCategoryState
    {
        get => _playerJoinCategoryState;
        set
        {
            _playerJoinCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case PlayerJoinCategory.NotConnected: stateName = @"NotConnected"; break;
                    case PlayerJoinCategory.Connected: stateName = @"Connected"; break;
                    case PlayerJoinCategory.ConnectedAndJoined: stateName = @"ConnectedAndJoined"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("PlayerJoinCategory"))
                {
                    this.ApplyState("PlayerJoinCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "PlayerJoinCategory");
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

    PlayerIndexCategory? _playerIndexCategoryState;
    public PlayerIndexCategory? PlayerIndexCategoryState
    {
        get => _playerIndexCategoryState;
        set
        {
            _playerIndexCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case PlayerIndexCategory.Player1: stateName = @"Player1"; break;
                    case PlayerIndexCategory.Player2: stateName = @"Player2"; break;
                    case PlayerIndexCategory.Player3: stateName = @"Player3"; break;
                    case PlayerIndexCategory.Player4: stateName = @"Player4"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("PlayerIndexCategory"))
                {
                    this.ApplyState("PlayerIndexCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "PlayerIndexCategory");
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

    GamepadLayoutCategory? _gamepadLayoutCategoryState;
    public GamepadLayoutCategory? GamepadLayoutCategoryState
    {
        get => _gamepadLayoutCategoryState;
        set
        {
            _gamepadLayoutCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case GamepadLayoutCategory.Unknown: stateName = @"Unknown"; break;
                    case GamepadLayoutCategory.Keyboard: stateName = @"Keyboard"; break;
                    case GamepadLayoutCategory.NES: stateName = @"NES"; break;
                    case GamepadLayoutCategory.SuperNintendo: stateName = @"SuperNintendo"; break;
                    case GamepadLayoutCategory.Nintendo64: stateName = @"Nintendo64"; break;
                    case GamepadLayoutCategory.GameCube: stateName = @"GameCube"; break;
                    case GamepadLayoutCategory.SwitchPro: stateName = @"SwitchPro"; break;
                    case GamepadLayoutCategory.Genesis: stateName = @"Genesis"; break;
                    case GamepadLayoutCategory.Xbox360: stateName = @"Xbox360"; break;
                    case GamepadLayoutCategory.PlayStationDualShock: stateName = @"PlayStationDualShock"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("GamepadLayoutCategory"))
                {
                    this.ApplyState("GamepadLayoutCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "GamepadLayoutCategory");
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
    public TextRuntime ControllerDisplayNameTextInstance { get; protected set; }
    public IconRuntime InputDeviceIcon { get; protected set; }

    public PlayerJoinViewItemRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/PlayerJoinViewItem");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        ControllerDisplayNameTextInstance = this.GetGraphicalUiElementByName("ControllerDisplayNameTextInstance") as global::Gum.GueDeriving.TextRuntime;
        InputDeviceIcon = this.GetGraphicalUiElementByName("InputDeviceIcon") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
