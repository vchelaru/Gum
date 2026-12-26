#if MONOGAME || KNI || FNA
#define XNALIKE
#endif
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Forms.Controls;
using Gum.Forms.DefaultFromFileVisuals;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;

#if XNALIKE
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Gum.GueDeriving;
#elif SKIA
using Gum.GueDeriving;
using Texture2D = SkiaSharp.SKBitmap;
#else
using Gum.GueDeriving;
#endif
// Concrete per-platform input types (Cursor / Keyboard / GamePadDriver) are no longer referenced
// here: input creation is delegated to IGumService (CreateCursor / CreateKeyboard / ApplyGamePadState)
// so this shared file compiles on backends without those types (e.g. Skia). GamePad is used only as
// the fully-qualified platform-neutral Gum.Input.GamePad holder.

// Unlike the Forms *control* files, this one is never compiled by FlatRedBall: FRB's
// FlatRedBall.Forms.Shared.projitems does not reference it and FRB has no FormsUtilities of
// its own. So FRB is never defined here and `#if FRB` branches are dead -- don't add any.
namespace Gum.Forms;

/// <summary>
/// The version to use for default visuals in a code-only project.
/// </summary>
public enum DefaultVisualsVersion
{
    /// <summary>
    /// The third version introduced end of 2025. This version makes styling with colors easier.
    /// </summary>
    V3,

    /// <summary>
    /// Specifies that the newest version is used.
    /// </summary>
    /// <remarks>This value is an alias for the latest supported version. Use this option to ensure the most
    /// recent features and updates are applied.</remarks>
    Newest = V3,
}

public class FormsUtilities
{
    /// <summary>
    /// The cursor Forms reads each frame. Null before InitializeDefaults and after Uninitialize.
    /// This is <see cref="FrameworkElement.MainCursor"/>.
    /// </summary>
    public static ICursor? Cursor => FrameworkElement.MainCursor;

    public static void SetCursor(ICursor cursor)
    {
        FrameworkElement.MainCursor = cursor;
    }

    /// <summary>
    /// The keyboard Forms reads each frame. Null before InitializeDefaults and after Uninitialize.
    /// This is <see cref="FrameworkElement.MainKeyboard"/>.
    /// </summary>
    public static IInputReceiverKeyboard? Keyboard => FrameworkElement.MainKeyboard;

    /// <summary>
    /// Replaces the keyboard that Forms reads each frame, for example with a replay driver or a
    /// virtual keyboard.
    /// </summary>
    /// <remarks>
    /// This also sets <see cref="FrameworkElement.MainKeyboard"/> and swaps the new keyboard into
    /// <see cref="FrameworkElement.KeyboardsForUiControl"/> wherever the old one was registered, so
    /// neither needs to be updated separately. <c>GumService.Keyboard</c> returns only the built-in
    /// <c>Keyboard</c> type, so it is null while a custom keyboard is installed. <c>IGumService.Keyboard</c>
    /// and <see cref="Keyboard"/> return the installed keyboard whatever its type.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="keyboard"/> is null.</exception>
    public static void SetKeyboard(IInputReceiverKeyboard keyboard)
    {
        if (keyboard == null)
        {
            throw new ArgumentNullException(nameof(keyboard));
        }

        IInputReceiverKeyboard? replaced = FrameworkElement.MainKeyboard;

        var keyboardsForUiControl = FrameworkElement.KeyboardsForUiControl;
        for (int i = 0; i < keyboardsForUiControl.Count; i++)
        {
            if (keyboardsForUiControl[i] == replaced)
            {
                keyboardsForUiControl[i] = keyboard;
            }
        }

        FrameworkElement.MainKeyboard = keyboard;

        // The replaced keyboard stops buffering the window's typed text, and one installed again resumes (#9438).
        if (replaced != keyboard)
        {
#if XNALIKE
            (replaced as Gum.Input.Keyboard)?.StopWindowTextInput();
            (keyboard as Gum.Input.Keyboard)?.ResumeWindowTextInput();
#endif
            if (replaced is Gum.Input.PolledKeyboard replacedPolledKeyboard)
            {
                replacedPolledKeyboard.IsTextInputStopped = true;
            }
            if (keyboard is Gum.Input.PolledKeyboard polledKeyboard)
            {
                polledKeyboard.IsTextInputStopped = false;
            }

            // The focused text control showed the replaced keyboard, so the new one has to be shown too.
            if (InteractiveGue.CurrentInputReceiver is Gum.Forms.Controls.TextBoxBase &&
                keyboard.RequiresShowKeyboardToType)
            {
                keyboard.ShowKeyboard();
            }
        }
    }

    // Typed explicitly as Gum.Input.GamePad (the platform-neutral holder in GumCommon) rather
    // than relying on the per-platform `using` so MonoGame, Raylib, and Sokol resolve to the
    // same type. Each platform is fed by its own same-named GamePadDriver.Apply(GamePad, int,
    // double), resolved unqualified via the per-platform `using` block at the top of this file
    // -- see UpdateGamepads below (issue #3559).
    internal static Gum.Input.GamePad[] _gamepads = new Gum.Input.GamePad[4];

    public static Gum.Input.GamePad[] Gamepads
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.Gamepads : _gamepads; }
        private set { GumContext? own = GumContext.Own; if (own != null) { own.Gamepads = value; } else { _gamepads = value; } }
    }


    /// <summary>
    /// Initializes defaults to enable FlatRedBall Forms. This method should be called before using Forms.
    /// </summary>
    /// <remarks>
    /// Projects can make further customization to Forms such as by modifying the FrameworkElement.Root or the DefaultFormsComponents.
    /// </remarks>
    /// <param name="systemManagers">The optional system managers. If not specified, the default system managers are used. Games with a single SystemsManager
    /// do not need to provide one.</param>
    /// <param name="defaultVisualsVersion">The version of visuals. Changing between visuals can change the apperance, as well as the structure of the Visual objects.</param>
    public static void InitializeDefaults(SystemManagers? systemManagers = null, DefaultVisualsVersion defaultVisualsVersion = DefaultVisualsVersion.V3)
    {
        systemManagers = systemManagers ?? SystemManagers.Default;

        if (systemManagers == null)
        {
            throw new InvalidOperationException("" +
                "You must call this method after initializing SystemManagers.Default, or you must explicitly specify a SystemsManager instance");
        }

        // Each backend's GetOrLoadEmbeddedTexture2d returns its own texture type non-nullable, so
        // this needs no per-backend branch even though raylib's Texture2D is a struct and every
        // other backend's is a class.
        Texture2D uiSpriteSheet = systemManagers.GetOrLoadEmbeddedTexture2d("UISpriteSheet.png");

        // DefaultVisualsVersion has only one member (V3, aliased as Newest), so no switch is needed
        // here -- this used to also register V1/V2 legacy default visuals, removed in #4447.
        TryAdd(typeof(Button), (_, c) => new DefaultVisuals.V3.ButtonVisual(tryCreateFormsObject: c));
        TryAdd(typeof(CheckBox), (_, c) => new DefaultVisuals.V3.CheckBoxVisual(tryCreateFormsObject: c));
        TryAdd(typeof(Gum.Forms.Controls.Games.DialogBox), (_, c) => new DefaultVisuals.V3.DialogBoxVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ComboBox), (_, c) => new DefaultVisuals.V3.ComboBoxVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ItemsControl), (_, c) => new DefaultVisuals.V3.ItemsControlVisual(tryCreateFormsObject: c));
        TryAdd(typeof(Label), (_, c) => new DefaultVisuals.V3.LabelVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ListBox), (_, c) => new DefaultVisuals.V3.ListBoxVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ListBoxItem), (_, c) => new DefaultVisuals.V3.ListBoxItemVisual(tryCreateFormsObject: c));
#if !SOKOL
        TryAdd(typeof(Menu), (_, c) => new DefaultVisuals.V3.MenuVisual(tryCreateFormsObject: c));
        // Installing the V3 MenuItem visual installs its popup too: a theme's popup goes with the theme's
        // MenuItem visual, as when a theme is undone by clearing the templates and calling this (#6741).
        if (!FrameworkElement.DefaultFormsTemplates.ContainsKey(typeof(MenuItem)))
        {
            MenuItem.DefaultSubmenuPopupTemplate = null;
        }
        TryAdd(typeof(MenuItem), (_, c) => new DefaultVisuals.V3.MenuItemVisual(tryCreateFormsObject: c));
        TryAdd(typeof(PasswordBox), (_, c) => new DefaultVisuals.V3.PasswordBoxVisual(tryCreateFormsObject: c));
#endif
        TryAdd(typeof(ProgressBar), (_, c) => new DefaultVisuals.V3.ProgressBarVisual(tryCreateFormsObject: c));
        TryAdd(typeof(RadioButton), (_, c) => new DefaultVisuals.V3.RadioButtonVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ScrollBar), (_, c) => new DefaultVisuals.V3.ScrollBarVisual(tryCreateFormsObject: c));
        TryAdd(typeof(ScrollViewer), (_, c) => new DefaultVisuals.V3.ScrollViewerVisual(tryCreateFormsObject: c));
        TryAdd(typeof(TextBox), (_, c) => new DefaultVisuals.V3.TextBoxVisual(tryCreateFormsObject: c));
        TryAdd(typeof(Slider), (_, c) => new DefaultVisuals.V3.SliderVisual(tryCreateFormsObject: c));
#if !SOKOL
        TryAdd(typeof(ColorPicker), (_, c) => new DefaultVisuals.V3.ColorPickerVisual(tryCreateFormsObject: c));
#endif
        TryAdd(typeof(Splitter), (_, c) => new DefaultVisuals.V3.SplitterVisual(tryCreateFormsObject: c));
#if !SOKOL
        TryAdd(typeof(TabControl), (_, c) => new DefaultVisuals.V3.TabControlVisual(tryCreateFormsObject: c));
        TryAdd(typeof(TabItem), (_, c) => new DefaultVisuals.V3.TabItemVisual(tryCreateFormsObject: c));
        TryAdd(typeof(TabPage), (_, c) => new DefaultVisuals.V3.TabPageVisual(tryCreateFormsObject: c));
#endif
        TryAdd(typeof(ToggleButton), (_, c) => new DefaultVisuals.V3.ToggleButtonVisual(tryCreateFormsObject: c));
        TryAdd(typeof(Window), (_, c) => new DefaultVisuals.V3.WindowVisual(tryCreateFormsObject: c));
        Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle = new(uiSpriteSheet);

        // Kept separately as the fallback when a project's Tooltip component goes away; being a
        // BuiltInVisualTemplate tells it apart from a template user code registered itself.
        _defaultTooltipTemplate = new BuiltInVisualTemplate((_, c) => new DefaultVisuals.V3.TooltipVisual(tryCreateFormsObject: c));
        if (!FrameworkElement.DefaultFormsTemplates.ContainsKey(typeof(Tooltip)))
        {
            FrameworkElement.DefaultFormsTemplates[typeof(Tooltip)] = _defaultTooltipTemplate;
        }

        void TryAdd(Type formsType, Func<object?, bool, GraphicalUiElement> factory)
        {
            if (!FrameworkElement.DefaultFormsTemplates.ContainsKey(formsType))
            {
                FrameworkElement.DefaultFormsTemplates[formsType] = new BuiltInVisualTemplate(factory);
            }
        }

        // Input creation is delegated to the active runtime's IGumService so this shared file no
        // longer references any concrete per-platform input type (which lets it compile on backends
        // that have no such types, e.g. Skia). The runtime's override bakes in whatever platform
        // context it needs (e.g. MonoGame's Game/GameWindow for touch-offset math). Default is set
        // before this method runs -- see each runtime's Initialize (ordering is asserted there) --
        // and its input-capable runtimes return a non-null cursor/keyboard, hence the null-forgiveness.
        IGumService service = IGumService.Default!;
        ICursor cursor = service.CreateCursor()!;

        // This was added to MonoGame/raylib on 1/22/2026 to support
        // simplified behavior.
        ICursor.VisualOverBehavior = VisualOverBehavior.IfHasEventsIsTrue;

        IInputReceiverKeyboard keyboard = service.CreateKeyboard()!;

        // Repeat starts from the OS settings where Gum can read them. Read once here, so a value the
        // game sets on the keyboard after Initialize wins.
        Gum.Input.KeyRepeatDefaults.ApplyOsSettings(keyboard);

        for (int i = 0; i < Gamepads.Length; i++)
        {
            Gamepads[i] = new Gum.Input.GamePad();
        }

        // Do an initial update to update connectivity
        UpdateGamepads(0);

        FrameworkElement.MainCursor = cursor;
        FrameworkElement.MainKeyboard = keyboard;


        FrameworkElement.PopupRoot = CreateFullscreenContainer(nameof(FrameworkElement.PopupRoot), systemManagers);
        FrameworkElement.ModalRoot = CreateFullscreenContainer(nameof(FrameworkElement.ModalRoot), systemManagers);
    }

    static ContainerRuntime CreateFullscreenContainer(string name, SystemManagers systemManagers)
    {
        var container = new ContainerRuntime();

        container.Children.CollectionChanged += (o, e) => HandleRootCollectionChanged(container, e);
        container.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        container.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        container.Width = GraphicalUiElement.CanvasWidth;
        container.Height = GraphicalUiElement.CanvasHeight;
        container.Name = name;

        container.AddToManagers(systemManagers);

        return container;
    }

    internal static void HandleRootCollectionChanged(InteractiveGue container, NotifyCollectionChangedEventArgs e)
    {
        if (FrameworkElement.IsPlacingPopupAgain)
        {
            return;
        }
        if (e.Action == NotifyCollectionChangedAction.Remove ||
            e.Action == NotifyCollectionChangedAction.Replace ||
            e.Action == NotifyCollectionChangedAction.Reset)
        {
            if (InteractiveGue.CurrentInputReceiver != null)
            {
                var recieverVisual = InteractiveGue.CurrentInputReceiver as InteractiveGue;
                if (InteractiveGue.CurrentInputReceiver is Gum.Forms.Controls.FrameworkElement frameworkElement)
                {
                    recieverVisual = frameworkElement.Visual;
                }

                if (recieverVisual != null)
                {
                    var removedElements = e.OldItems;

                    if (e.Action == NotifyCollectionChangedAction.Reset && GetRootElement(recieverVisual) == container)
                    {
                        InteractiveGue.CurrentInputReceiver = null;
                    }
                    else if (removedElements != null && IsSelfOrDescendantOfAny(recieverVisual, removedElements))
                    {
                        InteractiveGue.CurrentInputReceiver = null;
                    }
                }
            }
        }
    }

    // Walks up from the item rather than comparing its top-most parent: setting Parent = null
    // raises the root's Remove event while the removed element is still parented to the root,
    // so the top-most parent is the root itself and never matches the removed element.
    static bool IsSelfOrDescendantOfAny(GraphicalUiElement item, System.Collections.IList removedElements)
    {
        GraphicalUiElement? current = item;
        while (current != null)
        {
            if (removedElements.Contains(current))
            {
                return true;
            }
            current = current.Parent;
        }
        return false;
    }

    static GraphicalUiElement GetRootElement(GraphicalUiElement item)
    {
        if (item.Parent is GraphicalUiElement parentGue)
        {
            return GetRootElement(parentGue);
        }
        else
        {
            return item;
        }
    }

    // Used when the current service keeps no input block state of its own (a custom IGumService).
    static readonly Gum.Input.InputBlocker _fallbackInputBlocker = new();

    static List<GraphicalUiElement> innerList = new List<GraphicalUiElement>();
    static List<GraphicalUiElement> innerRootList = new List<GraphicalUiElement>();

    /// <summary>
    /// The list of root elements that were tested for events in the most recent Update call.
    /// Used by GetEventFailureReason to provide useful diagnostics in GumBatch scenarios
    /// where elements are not added to managers.
    /// </summary>
    public static IReadOnlyList<GraphicalUiElement> LastEventRoots => _lastEventRoots;

    // Hit-tests the last Update's roots with a cursor other than the one that drives the UI.
    internal static InteractiveGue? FindVisualOver(ICursor cursor) =>
        GueInteractiveExtensionMethods.FindVisualOver(_lastEventRoots, cursor);

    // Per service (#8473): read after Update for diagnostics, so it must answer for the service asking.
    static List<GraphicalUiElement> _lastEventRoots => GumContext.Own?.LastEventRoots ?? _processWideLastEventRoots;
    static readonly List<GraphicalUiElement> _processWideLastEventRoots = new List<GraphicalUiElement>();

#if XNALIKE
    [Obsolete("Use the overload which takes a Game as the first argument, and pass the game instance.")]
    public static void Update(GameTime gameTime, GraphicalUiElement? rootGue)
    {
        Update(null, gameTime, rootGue);
    }
#endif

#if XNALIKE
    public static void Update(Game? game, GameTime gameTime, GraphicalUiElement? rootGue)
#else
    public static void Update(double gameTime, GraphicalUiElement? rootGue)
#endif
    {
        innerRootList.Clear();
        if (rootGue != null)
        {
            innerRootList.Add(rootGue);
        }
#if XNALIKE
        Update(game, gameTime, innerRootList);
#else
        Update(gameTime, innerRootList);
#endif
        innerRootList.Clear();
    }

    // Moves a popup or modal root's renderable to the end of every layer that holds it, so it draws on top.
    // Indexed: foreach over a ReadOnlyCollection boxes an enumerator every frame (#8472).
    static void MoveToTopOfItsLayers(GraphicalUiElement root)
    {
        if (root.RenderableComponent is not IRenderableIpso renderable)
        {
            return;
        }
        var layers = SystemManagers.Default.Renderer.Layers;
        for (int i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            var renderables = layer.Renderables;
            if (renderables.Contains(renderable) && renderables[renderables.Count - 1] != renderable)
            {
                layer.Remove(renderable);
                layer.Add(renderable);
            }
        }
    }

#if XNALIKE
    public static void Update(Game? game, GameTime gameTime, IEnumerable<GraphicalUiElement>? roots)
#else
    public static void Update(double gameTime, IEnumerable<GraphicalUiElement>? roots)
#endif
    {
#if XNALIKE
        // tolerate null games for now...
        var shouldProcess = game == null || game.IsActive;
#else
        var shouldProcess = true;
#endif

        if (!shouldProcess)
        {
            return;
        }

        ICursor cursor = FormsUtilities.Cursor
            ?? throw new InvalidOperationException("FormsUtilities.Update was called with no cursor. Initialize Gum before updating Forms.");
        IInputReceiverKeyboard keyboard = FormsUtilities.Keyboard
            ?? throw new InvalidOperationException("FormsUtilities.Update was called with no keyboard. Initialize Gum before updating Forms.");

        var frameworkElementOverBefore =
            cursor.WindowPushed?.FormsControlAsObject as FrameworkElement ??
            cursor.VisualOver?.FormsControlAsObject as FrameworkElement;

#if XNALIKE
        double gameTimeSeconds = gameTime.TotalGameTime.TotalSeconds;
#else
        double gameTimeSeconds = gameTime;
#endif
        (InteractiveGue.CurrentInputReceiver as FrameworkElement)?.LoseFocusIfDetached(roots);

        cursor.Activity(gameTimeSeconds);
        keyboard.Activity(gameTimeSeconds);
        UpdateGamepads(gameTimeSeconds);
        innerList.Clear();

        var didModalsProcessInput = false;

        RefreshPopupModalRootPairs();

        // Sized even while empty: a popup is clamped to its root's bounds the moment it is added,
        // which happens during input handling below, after any size-if-populated check would run.
        foreach (var (popupRoot, modalRoot) in popupModalRootPairs)
        {
            SetDimensionsToCanvas(modalRoot);
            if (roots?.Contains(popupRoot) != true)
            {
                SetDimensionsToCanvas(popupRoot);
            }
        }

        // The global pair is checked first so it keeps priority (matching prior behavior) if a
        // custom pair registered via FrameworkElement.AdditionalPopupRootPairs also has an open modal.
        // A pair is only a candidate winner if it has a visible top child — otherwise (e.g. every
        // child mid fade-out) it wouldn't have received input under the old single-root behavior
        // either, so the search continues to the next pair rather than starving one that does.
        GraphicalUiElement? exclusiveModalItem = null;
        for (int i = 0; i < popupModalRootPairs.Count && exclusiveModalItem == null; i++)
        {
            var modalRoot = popupModalRootPairs[i].modalRoot;
            for (int j = modalRoot.Children.Count - 1; j > -1; j--)
            {
                if (modalRoot.Children[j].Visible)
                {
                    exclusiveModalItem = modalRoot.Children[j];
                    break;
                }
            }
        }

        // Raised in reverse priority order so the highest-priority populated modal root (the one
        // that will actually receive input, i.e. exclusiveModalItem's root) is raised last and ends
        // up visually on top — otherwise a lower-priority pair raised after it would cover it up.
        for (int i = popupModalRootPairs.Count - 1; i > -1; i--)
        {
            var modalRoot = popupModalRootPairs[i].modalRoot;
            if (modalRoot.Children.Count > 0)
            {
#if FULL_DIAGNOSTICS
                if (modalRoot.Managers == null)
                {
                    throw new InvalidOperationException("The ModalRoot has a Managers property of null. Did you accidentally call RemoveFromManagers?");
                }
#endif
                MoveToTopOfItsLayers(modalRoot);
            }
        }

        if (exclusiveModalItem != null)
        {
            didModalsProcessInput = true;
            // only the top-most element receives input
            innerList.Add(exclusiveModalItem);
        }

        if (!didModalsProcessInput)
        {
            if (roots != null)
            {
                innerList.AddRange(roots);
            }

            // Note: like the modal loop above, a later pair's popup root ends up raised on top of
            // an earlier one's when both have children in the same frame — there's no exclusivity
            // concept for popups (unlike modals), so this ordering is unenforced but benign.
            foreach (var (popupRoot, _) in popupModalRootPairs)
            {
                var isRootInRoots = roots?.Contains(popupRoot) == true;

                if (!isRootInRoots && popupRoot.Children.Count > 0)
                {
#if FULL_DIAGNOSTICS
                    if (popupRoot.Managers == null)
                    {
                        throw new InvalidOperationException("The PopupRoot has a Managers property of null. Did you accidentally call RemoveFromManagers?");
                    }
#endif

                    MoveToTopOfItsLayers(popupRoot);

                    // Indexed: foreach over the ObservableCollection boxes an enumerator every frame (#8472).
                    var popupChildren = popupRoot.Children;
                    for (int i = 0; i < popupChildren.Count; i++)
                    {
                        innerList.Add(popupChildren[i]);
                    }
                }
            }
        }

        // InteractiveGue.IsInputBlocked: the walk skips blocked subtrees, and the devices above still poll,
        // so a press made while blocked is consumed rather than saved for later. Focus is left alone.
        Gum.Input.InputBlocker inputBlocker = IGumService.Default?.InputBlocker ?? _fallbackInputBlocker;
        Gum.Input.InputBlocker.ReleaseBlockedPush(cursor);
        GueInteractiveExtensionMethods.DoUiActivityRecursively(
            innerList,
            cursor,
            keyboard,
            gameTimeSeconds,
            dispatchToFocusedReceiver: inputBlocker.CanDispatchToFocusedReceiver(InteractiveGue.CurrentInputReceiver, keyboard));

        List<GraphicalUiElement> lastEventRoots = _lastEventRoots;
        lastEventRoots.Clear();
        lastEventRoots.AddRange(innerList);

        // Scratch for this call only. Shared by every service, so left filled it would keep this service's
        // visuals alive after it uninitializes (#8473).
        innerList.Clear();
        popupModalRootPairs.Clear();

        var frameworkElementOver =
            cursor.WindowPushed?.FormsControlAsObject as FrameworkElement ??
            cursor.VisualOver?.FormsControlAsObject as FrameworkElement;

        // It's possible that a cursor pushes on a control, which would set its state to Pushed. After the cursor releases,
        // the control is no longer pushed, so it should update its state to reflect that it is no longer pushed, such as
        // by showing hover or focused state. This need was uncovered by the MonoGame iOS sample which focused the slider when
        // hovering, but the state never got updated on release.
        if (cursor.PrimaryClick)
        {
            if (InteractiveGue.CurrentInputReceiver is FrameworkElement frameworkElementInputReceiver)
            {
                frameworkElementInputReceiver.UpdateState();
            }
            if (frameworkElementOver != null && frameworkElementOver != InteractiveGue.CurrentInputReceiver)
            {
                frameworkElementOver.UpdateState();
            }
        }

        ToolTipService.Update(cursor, gameTimeSeconds);

        // Only reset to Arrow when leaving an element whose CustomCursor Gum itself was applying --
        // not on every FrameworkElement change. Otherwise hovering onto/off of any plain element
        // (which has no CustomCursor of its own) stomps a cursor a game set directly (e.g. via
        // Mouse.SetCursor or ICursor.CustomCursor), independent of FrameworkElement.CustomCursor
        // (issue #4442).
        var wasApplyingCustomCursor = frameworkElementOverBefore?.IsEnabled == true && frameworkElementOverBefore.CustomCursor != null;

        if (frameworkElementOver?.IsEnabled == true && frameworkElementOver.CustomCursor != null)
        {
            cursor.CustomCursor = frameworkElementOver?.CustomCursor;
        }
        else if (wasApplyingCustomCursor)
        {
            cursor.CustomCursor = Cursors.Arrow;
        }
    }

    private static void UpdateGamepads(double time)
    {
        for (int i = 0; i < Gamepads.Length; i++)
        {
            // The per-frame gamepad driver is delegated to the active runtime's IGumService so this
            // shared file references no concrete per-platform driver type (issue #3559 / Skia support).
            IGumService.Default!.ApplyGamePadState(Gamepads[i], i, time);
        }

#if FULL_DIAGNOSTICS
        // A pairwise scan rather than a HashSet so this per-frame check allocates nothing; the list
        // holds a handful of gamepads at most.
        var gamepads = FrameworkElement.GamePadsForUiControl;
        var comparer = EqualityComparer<Gum.Input.IGamePad>.Default;
        for (int i = 0; i < gamepads.Count; i++)
        {
            for (int j = i + 1; j < gamepads.Count; j++)
            {
                if (comparer.Equals(gamepads[i], gamepads[j]))
                {
                    throw new InvalidOperationException("The same gamepad has been added to FrameworkElement.GamePadsForUiControl multiple times. " +
                        "This should not be done");
                }
            }
        }
#endif
    }

    /// <summary>
    /// The animation tick behind every GumService Update: advances each of <paramref name="roots"/>, then
    /// each popup and modal root (including <see cref="FrameworkElement.AdditionalPopupRootPairs"/>) that is
    /// not among them, the same popup and modal roots <c>Update</c> pumps input for.
    /// </summary>
    /// <param name="roots">The roots passed to Update.</param>
    /// <param name="secondDifference">The seconds to advance.</param>
    /// <param name="snapshot">An empty reusable list, used to copy roots that are not an <see cref="IList{T}"/>.</param>
    internal static void AnimateRoots(IEnumerable<GraphicalUiElement> roots, double secondDifference, List<GraphicalUiElement> snapshot)
    {
        // A list is walked in place by AnimateEach, which tolerates handlers that add or remove roots, and
        // indexing it avoids boxing the enumerator each frame (#1934).
        if (roots is IList<GraphicalUiElement> list)
        {
            GraphicalUiElement.AnimateEach(list, secondDifference);
        }
        else
        {
            // A plain IEnumerable can't be walked while a handler changes it, so animate a copy.
            snapshot.AddRange(roots);
            try
            {
                GraphicalUiElement.AnimateEach(snapshot, secondDifference);
            }
            finally
            {
                snapshot.Clear();
            }
        }

        RefreshPopupModalRootPairs();
        try
        {
            for (int i = 0; i < popupModalRootPairs.Count; i++)
            {
                var (popupRoot, modalRoot) = popupModalRootPairs[i];
                // Null before Initialize creates them.
                if (popupRoot != null && !roots.Contains(popupRoot))
                {
                    popupRoot.AnimateSelf(secondDifference);
                }
                if (modalRoot != null && !roots.Contains(modalRoot))
                {
                    modalRoot.AnimateSelf(secondDifference);
                }
            }
        }
        finally
        {
            // Shared scratch, cleared so it holds no visuals between frames (#8473).
            popupModalRootPairs.Clear();
        }
    }

    static readonly List<(InteractiveGue popupRoot, InteractiveGue modalRoot)> popupModalRootPairs = new();

    static void RefreshPopupModalRootPairs()
    {
        popupModalRootPairs.Clear();
        popupModalRootPairs.Add((FrameworkElement.PopupRoot, FrameworkElement.ModalRoot));
        popupModalRootPairs.AddRange(FrameworkElement.AdditionalPopupRootPairs);
    }

    /// <summary>
    /// Sizes a service's roots and every <see cref="FrameworkElement.AdditionalPopupRootPairs"/> root to the
    /// canvas now, so a canvas change made between two Updates applies to the next draw (#9445).
    /// </summary>
    internal static void SetRootsToCanvas(InteractiveGue? root, InteractiveGue? popupRoot, InteractiveGue? modalRoot)
    {
        if (root != null)
        {
            SetDimensionsToCanvas(root);
        }
        if (popupRoot != null)
        {
            SetDimensionsToCanvas(popupRoot);
        }
        if (modalRoot != null)
        {
            SetDimensionsToCanvas(modalRoot);
        }
        foreach (var (additionalPopupRoot, additionalModalRoot) in FrameworkElement.AdditionalPopupRootPairs)
        {
            SetDimensionsToCanvas(additionalPopupRoot);
            SetDimensionsToCanvas(additionalModalRoot);
        }
    }

    internal static void SetDimensionsToCanvas(InteractiveGue container)
    {
        // Just to be safe, we'll set X and Y:
        container.X = 0;
        container.Y = 0;
        container.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        container.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        bool snaps = container.EffectiveSnapLayoutToWholePixels;
        container.Width = GraphicalUiElement.GetCanvasSize(GraphicalUiElement.CanvasWidth, snaps);
        container.Height = GraphicalUiElement.GetCanvasSize(GraphicalUiElement.CanvasHeight, snaps);
    }

    internal static void Uninitialize()
    {
#if XNALIKE
        // Like a keyboard replaced through SetKeyboard: once uninstalled it stops buffering typed text (#9438).
        (FrameworkElement.MainKeyboard as Gum.Input.Keyboard)?.StopWindowTextInput();
#endif
        FrameworkElement.MainCursor = null!;
        FrameworkElement.MainKeyboard = null!;
        Gamepads = new Gum.Input.GamePad[4];
        _lastEventRoots.Clear();
        ToolTipService.Release();

        // Null the backing field (not just leave the instance) so ActiveStyle's lazy getter
        // (_activeStyle ??= new Styling(null)) rebuilds against the live LoaderManager cache
        // next access, instead of returning a Styling still pointing at the UISpriteSheet
        // texture that GumService.Uninitialize's LoaderManager.Self.DisposeAndClear() just
        // disposed (issue #4626).
        Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle = null;
        _defaultTooltipTemplate = null;
        MenuItem.FromFileSubmenuPopupTemplate = null;
        ComboBox.FromFileDropDownTemplate = null;
    }

    /// <summary>
    /// Undoes <see cref="RegisterFromFileFormRuntimeDefaults"/>: removes the loaded project's
    /// component-to-Forms-runtime registrations and the initial-state notifier, leaving every other
    /// registration in place. For teardown paths that can't clear all registrations.
    /// </summary>
    internal static void UnregisterFromFileFormRuntimeDefaults()
    {
        UnregisterFromFileRuntimes();
        ElementSaveExtensions.InitialStateAppliedNotifier = null;
        ElementSaveExtensions.InitialFormsPropertiesNotifier = null;
        GraphicalUiElement.ReapplyChangedFormsPropertiesAction = null;
        MenuItem.FromFileSubmenuPopupTemplate = null;
        ComboBox.FromFileDropDownTemplate = null;
    }

    /// <summary>
    /// Registers the project in <see cref="ObjectFinder"/> again from scratch: a component whose behaviors changed
    /// since the last registration builds with the control they pick now (#9325). Hot reload calls it after
    /// each project swap. Runtime types registered by game code are kept, as on the first registration.
    /// </summary>
    internal static void ReregisterFromFileFormRuntimeDefaults()
    {
        UnregisterFromFileRuntimes();
        RegisterFromFileFormRuntimeDefaults();
    }

    private static void UnregisterFromFileRuntimes()
    {
        string? fromFileNamespace = typeof(DefaultFromFileButtonRuntime).Namespace;
        ElementSaveExtensions.UnregisterGueInstantiationTypes(type => type.Namespace == fromFileNamespace);
    }

    private static VisualTemplate? _processWideDefaultTooltipTemplate;

    private static VisualTemplate? _defaultTooltipTemplate
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.DefaultTooltipTemplate : _processWideDefaultTooltipTemplate; }
        set { GumContext? own = GumContext.Own; if (own != null) { own.DefaultTooltipTemplate = value; } else { _processWideDefaultTooltipTemplate = value; } }
    }

    // Distinguishes a template this class registered for a project's Tooltip component from one
    // user code registered, so loading another project can replace it.
    private class FromFileTooltipTemplate : VisualTemplate
    {
        public FromFileTooltipTemplate(Func<object?, bool, GraphicalUiElement> creationFunc) : base(creationFunc) { }
    }

    // The by-name visual keeps the component's root standard (#8718, #8725): a Text root builds as a TextRuntime so
    // its Text values (font, ...) have a place to live, and another non-Container root (Sprite, NineSlice, a shape)
    // never gets a behavior runtime that forces a container renderable. Every other component uses defaultRuntime.
    private static void RegisterFromFileRuntime<
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TControl>(
        ComponentSave component,
        string? rootStandard,
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] Type defaultRuntime)
        where TControl : FrameworkElement
    {
        Type runtime = defaultRuntime;
        if (rootStandard == "Text")
        {
            runtime = typeof(DefaultFromFileTextRuntime<TControl>);
        }
        else if (rootStandard != null && rootStandard != "Container" && typeof(ContainerRuntime).IsAssignableFrom(defaultRuntime))
        {
            runtime = typeof(DefaultFromFileRuntime<TControl>);
        }
        ElementSaveExtensions.RegisterGueInstantiationType(component.Name, runtime, overwriteIfAlreadyExists: false);
    }

    public static void RegisterFromFileFormRuntimeDefaults()
    {
        GraphicalUiElement.ReapplyChangedFormsPropertiesAction = (formsObject, visual, oldElement) =>
        {
            if (formsObject is FrameworkElement frameworkElement)
            {
                BehaviorFormsPropertyApplier.ReapplyChanged(frameworkElement, visual, oldElement);
            }
        };

        ElementSaveExtensions.InitialFormsPropertiesNotifier = (gue, isBuiltElement) =>
        {
            if (gue is InteractiveGue igue && igue.FormsControlAsObject is FrameworkElement fe)
            {
                if (isBuiltElement)
                {
                    BehaviorFormsPropertyApplier.ApplyOnceAtBuild(fe, igue);
                }
                else
                {
                    BehaviorFormsPropertyApplier.Apply(fe, igue, authoredOverridesOnly: true);
                }
            }
        };

        ElementSaveExtensions.InitialStateAppliedNotifier = gue =>
        {
            if (gue is InteractiveGue igue && igue.FormsControlAsObject is FrameworkElement fe)
            {
                fe.UpdateState();
            }
        };

#if FULL_DIAGNOSTICS
        if (ObjectFinder.Self.GumProjectSave == null)
        {
            throw new InvalidOperationException("A Gum project (gumx) must be loaded and assigned to" +
                "ObjectFinder.Self.GumProjectSave before making this call");
        }
#endif
        // A component's behavior picks its Forms control. A category decides only for a component with no
        // standard Forms behavior (RegisterFromLegacyCategory).
        foreach (var component in ObjectFinder.Self.GumProjectSave.Components)
        {
            var behaviorNames = component.Behaviors.Select(item => item.BehaviorName).ToList();
            string? rootStandard = ObjectFinder.Self.GetRootStandardElementSave(component)?.Name;
            if (behaviorNames.Contains(StandardFormsBehaviorNames.ButtonBehaviorName))
            {
                RegisterFromFileRuntime<Button>(component, rootStandard, typeof(DefaultFromFileButtonRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.CheckBoxBehaviorName))
            {
                RegisterFromFileRuntime<CheckBox>(component, rootStandard, typeof(DefaultFromFileCheckBoxRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ComboBoxBehaviorName))
            {
                RegisterFromFileRuntime<ComboBox>(component, rootStandard, typeof(DefaultFromFileComboBoxRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.DialogBoxBehaviorName))
            {
                RegisterFromFileRuntime<Gum.Forms.Controls.Games.DialogBox>(component, rootStandard, typeof(DefaultFromFileDialogBoxRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ItemsControlBehaviorName))
            {
                RegisterFromFileRuntime<ItemsControl>(component, rootStandard, typeof(DefaultFromFileItemsControlRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.LabelBehaviorName))
            {
                RegisterFromFileRuntime<Label>(component, rootStandard, typeof(DefaultFromFileLabelRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ListBoxBehaviorName))
            {
                RegisterFromFileRuntime<ListBox>(component, rootStandard, typeof(DefaultFromFileListBoxRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ListBoxItemBehaviorName))
            {
                RegisterFromFileRuntime<ListBoxItem>(component, rootStandard, typeof(DefaultFromFileListBoxItemRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.MenuBehaviorName))
            {
#if !SOKOL
                RegisterFromFileRuntime<Menu>(component, rootStandard, typeof(DefaultFromFileMenuRuntime));
#endif
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.MenuItemBehaviorName))
            {
#if !SOKOL
                RegisterFromFileRuntime<MenuItem>(component, rootStandard, typeof(DefaultFromFileMenuItemRuntime));
#endif
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.PanelBehaviorName))
            {
                RegisterFromFileRuntime<Panel>(component, rootStandard, typeof(DefaultFromFilePanelRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.PasswordBoxBehaviorName))
            {
#if !SOKOL
                RegisterFromFileRuntime<PasswordBox>(component, rootStandard, typeof(DefaultFromFilePasswordBoxRuntime));
#endif
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.RadioButtonBehaviorName))
            {
                RegisterFromFileRuntime<RadioButton>(component, rootStandard, typeof(DefaultFromFileRadioButtonRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ScrollBarBehaviorName))
            {
                RegisterFromFileRuntime<ScrollBar>(component, rootStandard, typeof(DefaultFromFileScrollBarRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ScrollViewerBehaviorName))
            {
                RegisterFromFileRuntime<ScrollViewer>(component, rootStandard, typeof(DefaultFromFileScrollViewerRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.SliderBehaviorName))
            {
                RegisterFromFileRuntime<Slider>(component, rootStandard, typeof(DefaultFromFileSliderRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ProgressBarBehaviorName))
            {
                RegisterFromFileRuntime<ProgressBar>(component, rootStandard, typeof(DefaultFromFileProgressBarRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.SplitterBehaviorName))
            {
                RegisterFromFileRuntime<Splitter>(component, rootStandard, typeof(DefaultFromFileSplitterRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ColorPickerBehaviorName))
            {
                RegisterFromFileRuntime<ColorPicker>(component, rootStandard, typeof(DefaultFromFileColorPickerRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ExpanderBehaviorName))
            {
                RegisterFromFileRuntime<Expander>(component, rootStandard, typeof(DefaultFromFileExpanderRuntime));
            }
#if !SOKOL
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.TabControlBehaviorName))
            {
                RegisterFromFileRuntime<TabControl>(component, rootStandard, typeof(DefaultFromFileTabControlRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.TabItemBehaviorName))
            {
                RegisterFromFileRuntime<TabItem>(component, rootStandard, typeof(DefaultFromFileTabItemRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.TabPageBehaviorName))
            {
                RegisterFromFileRuntime<TabPage>(component, rootStandard, typeof(DefaultFromFileTabPageRuntime));
            }
#endif
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.StackPanelBehaviorName))
            {
                RegisterFromFileRuntime<StackPanel>(component, rootStandard, typeof(DefaultFromFileStackPanelRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.TextBoxBehaviorName))
            {
                RegisterFromFileRuntime<TextBox>(component, rootStandard, typeof(DefaultFromFileTextBoxRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.ToggleBehaviorName))
            {
                RegisterFromFileRuntime<ToggleButton>(component, rootStandard, typeof(DefaultFromFileToggleButtonRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.TooltipBehaviorName))
            {
                RegisterFromFileRuntime<Tooltip>(component, rootStandard, typeof(DefaultFromFileTooltipRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.UserControlBehaviorName))
            {
                RegisterFromFileRuntime<UserControl>(component, rootStandard, typeof(DefaultFromFileUserControlRuntime));
            }
            else if (behaviorNames.Contains(StandardFormsBehaviorNames.WindowBehaviorName))
            {
                RegisterFromFileRuntime<Window>(component, rootStandard, typeof(DefaultFromFileWindowRuntime));
            }
            else
            {
                RegisterFromLegacyCategory(component, rootStandard);
            }
        }

        RegisterFromFileTooltipTemplate(ObjectFinder.Self.GumProjectSave);
        RegisterFromFilePopupTemplates(ObjectFinder.Self.GumProjectSave);
    }

    #region Legacy category-based detection

    // Added for projects created before behaviors, when a ComboBox or Label component was recognized by its
    // category alone. Obsoleted December 2026; remove no earlier than December 2027.
    private static void RegisterFromLegacyCategory(ComponentSave component, string? rootStandard)
    {
        if (component.Categories.Any(item => item.Name == "ComboBoxCategory"))
        {
            RegisterFromFileRuntime<ComboBox>(component, rootStandard, typeof(DefaultFromFileComboBoxRuntime));
        }
        else if (component.Categories.Any(item => item.Name == "LabelCategory"))
        {
            RegisterFromFileRuntime<Label>(component, rootStandard, typeof(DefaultFromFileLabelRuntime));
        }
    }

    #endregion

    // A MenuItem shows its sub-items in the project's MenuItemSubmenuPopupBehavior component (#6720), and a
    // ComboBox with no ListBoxInstance child shows its drop-down in the project's ListBox component (#6728).
    // Each is picked by the same rule as the Tooltip's; the control decides precedence against its other sources.
    private static void RegisterFromFilePopupTemplates(GumProjectSave project)
    {
        MenuItem.FromFileSubmenuPopupTemplate = CreateLazyFromFileComponentTemplate(project, StandardFormsBehaviorNames.MenuItemSubmenuPopupBehaviorName);
        ComboBox.FromFileDropDownTemplate = CreateLazyFromFileComponentTemplate(project, StandardFormsBehaviorNames.ListBoxBehaviorName);
    }

    // A template for the component that implements the behavior (its DefaultImplementation, else the first
    // one), or null when the project has none. The visual is built only when the control first asks for it,
    // from the component resolved by name then, so a hot reload's project is what gets built. CreateContent
    // returns a bare InteractiveGue (no Forms control), or null if the component was removed since.
    private static VisualTemplate? CreateLazyFromFileComponentTemplate(GumProjectSave project, string behaviorName)
    {
        ComponentSave? popupComponent = DefaultImplementationLookup.Find(project, behaviorName);
        if (popupComponent == null)
        {
            return null;
        }

        string componentName = popupComponent.Name;
        return new VisualTemplate((_, _) =>
        {
            ComponentSave? component = ObjectFinder.Self.GetComponent(componentName);
            return component == null ? null! : BuildBareVisual(component);
        });
    }

    /// <summary>
    /// The template a from-file ListBox's FrameworkElementTemplate names by component (#8477), or null when the
    /// project has no such component. Like the popup templates, the component is resolved by name each time a
    /// row is created, so a hot reload's project is what gets built. A component with ListBoxItemBehavior (on
    /// itself or a base) builds with its own ListBoxItem; any other component is wrapped in a new one. A component
    /// removed since (hot reload) gives a default ListBoxItem and a console warning.
    /// </summary>
    internal static FrameworkElementTemplate? CreateFromFileListBoxItemTemplate(string componentName)
    {
        if (string.IsNullOrEmpty(componentName) || ObjectFinder.Self.GetComponent(componentName) == null)
        {
            return null;
        }

        return new FrameworkElementTemplate(() =>
        {
            ComponentSave? component = ObjectFinder.Self.GetComponent(componentName);
            if (component == null)
            {
                // A hot reload deleted it after the template was set: the row gets the default look instead.
                Console.WriteLine($"The ListBox item template names the component {componentName}, which the project no longer has. Using the default ListBoxItem.");
                return new ListBoxItem();
            }

            if (Gum.ProjectServices.FormsBehaviorChain.GetBehaviors(component).Any(item => item.Name == StandardFormsBehaviorNames.ListBoxItemBehaviorName) &&
                component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false) is InteractiveGue { FormsControlAsObject: ListBoxItem listBoxItem })
            {
                return listBoxItem;
            }

            return new ListBoxItem(BuildBareVisual(component));
        });
    }

    // The component's visual with no Forms control of its own.
    private static InteractiveGue BuildBareVisual(ComponentSave component)
    {
        InteractiveGue visual = new InteractiveGue();
        component.SetGraphicalUiElement(visual, SystemManagers.Default);
        return visual;
    }

    // Tooltips are the one Forms control the framework instantiates on its own (FrameworkElement.ToolTip
    // setter -> new Tooltip()), so a from-file project has no instance through which to pick the
    // visual. Point the Tooltip template at the TooltipBehavior's DefaultImplementation (the same
    // rule codegen uses), falling back to the project's first Tooltip-behavior component, unless
    // user code already registered its own template (issue #4856). The component is resolved by
    // name at creation time so a hot reload's freshly loaded project is what gets built. The visual
    // is a bare InteractiveGue rather than the component's registered runtime type
    // (DefaultFromFileTooltipRuntime), which would create a second, orphaned Tooltip of its own.
    private static void RegisterFromFileTooltipTemplate(GumProjectSave project)
    {
        ComponentSave? tooltipComponent = DefaultImplementationLookup.Find(project, StandardFormsBehaviorNames.TooltipBehaviorName);
        if (tooltipComponent == null)
        {
            return;
        }

        bool isUserTemplate = FrameworkElement.DefaultFormsTemplates.TryGetValue(typeof(Tooltip), out VisualTemplate? existing)
            && existing is not BuiltInVisualTemplate
            && existing is not FromFileTooltipTemplate;
        if (isUserTemplate)
        {
            return;
        }

        string componentName = tooltipComponent.Name;
        FrameworkElement.DefaultFormsTemplates[typeof(Tooltip)] = new FromFileTooltipTemplate((_, createForms) =>
        {
            ComponentSave? component = ObjectFinder.Self.GetComponent(componentName);
            if (component == null)
            {
                // The component was removed (or the project unloaded) since registration - fall
                // back to the code-built visual rather than failing every hover.
                return _defaultTooltipTemplate!.CreateContent(null!, createForms);
            }
            InteractiveGue visual = new InteractiveGue();
            component.SetGraphicalUiElement(visual, SystemManagers.Default);
            if (createForms)
            {
                visual.FormsControlAsObject = new Tooltip(visual);
            }
            return visual;
        });
    }
}
