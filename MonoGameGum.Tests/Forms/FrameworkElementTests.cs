using Gum.Automation;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Gum.GueDeriving;
using Gum.Input;
using MonoGameGum.Tests.Input;
using GamePad = Gum.Input.GamePad;
using Moq;
using NVorbis.Ogg;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace MonoGameGum.Tests.Forms;
public class FrameworkElementTests : BaseTestClass
{
    // Issue #5406: a render-only host (SkiaGum, headless SVG export) has no cursor. Every control
    // with a default visual must still construct and toggle its enabled state there.
    [Fact]
    public void Constructor_WithNoMainCursor_ShouldNotThrowForAnyDefaultFormsControl()
    {
        FrameworkElement.MainCursor = null!;
        List<string> failures = new();

        foreach (Type controlType in FrameworkElement.DefaultFormsTemplates.Keys.ToList())
        {
            try
            {
                // OptionalParamBinding covers ctors whose only parameters are optional (RadioButton's groupName).
                FrameworkElement control = (FrameworkElement)Activator.CreateInstance(controlType,
                    System.Reflection.BindingFlags.CreateInstance | System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.OptionalParamBinding,
                    binder: null, args: Array.Empty<object>(), culture: null)!;
                control.IsEnabled = false;
                control.IsEnabled = true;
            }
            catch (Exception exception)
            {
                failures.Add($"{controlType.Name}: {exception.GetBaseException().GetType().Name} {exception.GetBaseException().Message}");
            }
        }

        failures.ShouldBeEmpty();
    }

    #region AddToRoot
    [Fact]
    public void AddToRoot_ShouldAddToRootCorrectly()
    {
        Button child = new();
        child.AddToRoot();

        child.Visual.Parent.ShouldBe(Gum.GumService.Default.Root);
        Gum.GumService.Default.Root.Children.ShouldContain(child.Visual);
    }

    #endregion

    [Fact]
    public void CursorOver_ShouldBeThis_IfHasEvents()
    {
        var frameworkElement = new FrameworkElement(new ContainerRuntime());
        // so that it has managers which is needed for proper hit detection:
        frameworkElement.Visual.AddToRoot();

        // So it registers a click:
        frameworkElement.Visual.Click += (_, _) => { };
        frameworkElement.Width = 100;
        frameworkElement.Height = 100;
        GraphicalUiElement.CanvasWidth = 100;
        GraphicalUiElement.CanvasHeight = 100;

        var cursor = new Mock<ICursor>();
        cursor.Setup(x => x.X).Returns(1);
        cursor.Setup(x => x.Y).Returns(1);

        GueInteractiveExtensionMethods.DoUiActivityRecursively(
            frameworkElement.Visual,
            cursor.Object,
            null!,
            0);

        cursor.VerifySet(c => c.VisualOver = frameworkElement.Visual);
    }

    [Fact]
    public void EffectiveManagers_ShouldBeSet_IfAddedToRoot()
    {
        Button button = new();
        button.Visual.EffectiveManagers.ShouldBeNull();
        button.AddToRoot();
        button.Visual.EffectiveManagers.ShouldNotBeNull();
        button.Visual.Parent = null;
        button.Visual.EffectiveManagers.ShouldBeNull();
    }

    // CustomCursor cannot be properly tested because it requires a concrete Cursor class.

    [Fact]
    public void GetGraphicalUiElementForFrameworkElement_ShouldReturnNull_ForTypeWithNoBaseType()
    {
        InteractiveGue? result = FrameworkElement.GetGraphicalUiElementForFrameworkElement(typeof(object));

        result.ShouldBeNull();
    }

    [Theory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(Label))]
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(TextBox))]
    public void Visual_ShouldAcceptNull_ToDetachVisual(Type controlType)
    {
        FrameworkElement control = (FrameworkElement)Activator.CreateInstance(controlType)!;

        Should.NotThrow(() => control.Visual = null);
    }

    [Fact]
    public void Visual_ShouldReleaseOldVisual_WhenSwapped()
    {
        Button sut = new();
        InteractiveGue oldVisual = sut.Visual;

        sut.Visual = new ButtonVisual(tryCreateFormsObject: false);

        oldVisual.FormsControlAsObject.ShouldBeNull();
        Should.NotThrow(() => sut.Visual = oldVisual);
        oldVisual.FormsControlAsObject.ShouldBe(sut);
    }

    #region HandleTab

    [Fact]
    public void HandleTab_ShouldNotThrow_WhenLoopingFromUnparentedContainedVisual()
    {
        ContainerRuntime screen = new();
        Button button = new();
        button.Visual.ElementGueContainingThis = screen;
        button.IsFocused = true;

        Should.NotThrow(() => button.HandleTab(loop: true));
        button.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldSelectNextItem_InSameContainer()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        stackPanel.AddChild(button2);

        button1.IsFocused = true;
        button1.HandleTab();
        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldSelectNextItem_InDifferentSameContainers()
    {
        StackPanel stackPanel1 = new();
        stackPanel1.AddToRoot();

        StackPanel stackPanel2 = new();
        stackPanel2.AddToRoot();

        Button button1 = new();
        stackPanel1.AddChild(button1);
        Button button2 = new();
        stackPanel2.AddChild(button2);

        button1.IsFocused = true;
        button1.HandleTab();
        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldLoopBackToFirstItem()
    {
        var stack1 = new StackPanel();
        stack1.Name = "Stack1";
        stack1.AddToRoot();
        for (int i = 0; i < 2; i++)
        {
            var textBox = new TextBox();
            textBox.Name = "TextBox1:" + i;
            textBox.Width = 200;
            stack1.AddChild(textBox);
        }

        var stack2 = new StackPanel();
        stack2.Name = "Stack2";
        stack2.AddToRoot();
        stack2.Anchor(Anchor.TopRight);
        for (int i = 0; i < 2; i++)
        {
            var textBox = new TextBox();
            textBox.Name = "TextBox2:" + i;
            textBox.Width = 200;

            stack2.AddChild(textBox);
        }

        stack2.Children[1].IsFocused = true;
        stack2.Children[1].HandleTab(loop:true);

        stack2.Children[0].IsFocused.ShouldBeFalse();
        stack2.Children[1].IsFocused.ShouldBeFalse();
        stack1.Children[0].IsFocused.ShouldBeTrue();
    }


    [Fact]
    public void HandleTab_ShouldSkipDisabledControl_WhenTabbingDown()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsEnabled = false;
        stackPanel.AddChild(button2);
        Button button3 = new();
        stackPanel.AddChild(button3);

        button1.IsFocused = true;
        button1.HandleTab();

        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
        button3.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldSkipDisabledControl_WhenTabbingUp()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsEnabled = false;
        stackPanel.AddChild(button2);
        Button button3 = new();
        stackPanel.AddChild(button3);

        button3.IsFocused = true;
        button3.HandleTab(TabDirection.Up);

        button3.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
        button1.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_WhenOnlyNextControlIsDisabled()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsEnabled = false;
        stackPanel.AddChild(button2);

        button1.IsFocused = true;
        button1.HandleTab();

        button1.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_WhenOnlyPreviousControlIsDisabled()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        button1.IsEnabled = false;
        stackPanel.AddChild(button1);
        Button button2 = new();
        stackPanel.AddChild(button2);

        button2.IsFocused = true;
        button2.HandleTab(TabDirection.Up);

        button2.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotFocusControl_InInvisibleParentContainer()
    {
        StackPanel container1 = new();
        container1.AddToRoot();
        Button button1 = new();
        container1.AddChild(button1);

        StackPanel container2 = new();
        container2.IsVisible = false;
        container2.AddToRoot();
        Button button2 = new();
        container2.AddChild(button2);

        button1.IsFocused = true;
        button1.HandleTab();

        button1.IsFocused.ShouldBeTrue();
        button2.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotFocusControl_InInvisibleParentContainer_WhenLooping()
    {
        // Reproduces: invisible container1 with buttons is first child of root,
        // visible container2 with a focused button is second. Tabbing Up with
        // loop should NOT jump into the invisible container's children.
        StackPanel container1 = new();
        container1.IsVisible = false;
        container1.AddToRoot();
        Button button1 = new();
        container1.AddChild(button1);
        Button button2 = new();
        container1.AddChild(button2);

        StackPanel container2 = new();
        container2.AddToRoot();
        Button button3 = new();
        container2.AddChild(button3);

        button3.IsFocused = true;
        button3.HandleTab(TabDirection.Up, loop: true);

        button3.IsFocused.ShouldBeTrue();
        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotFocusControl_InDisabledParentContainer_WhenLooping()
    {
        StackPanel container1 = new();
        container1.IsEnabled = false;
        container1.AddToRoot();
        Button button1 = new();
        container1.AddChild(button1);
        Button button2 = new();
        container1.AddChild(button2);

        StackPanel container2 = new();
        container2.AddToRoot();
        Button button3 = new();
        container2.AddChild(button3);

        button3.IsFocused = true;
        button3.HandleTab(TabDirection.Up, loop: true);

        button3.IsFocused.ShouldBeTrue();
        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotFocusControl_InInvisibleParentContainer_WhenLoopingDown()
    {
        StackPanel container1 = new();
        container1.AddToRoot();
        Button button1 = new();
        container1.AddChild(button1);

        StackPanel container2 = new();
        container2.IsVisible = false;
        container2.AddToRoot();
        Button button2 = new();
        container2.AddChild(button2);
        Button button3 = new();
        container2.AddChild(button3);

        button1.IsFocused = true;
        button1.HandleTab(TabDirection.Down, loop: true);

        button1.IsFocused.ShouldBeTrue();
        button2.IsFocused.ShouldBeFalse();
        button3.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotFocusControl_WhenGrandparentIsInvisible()
    {
        StackPanel grandparent = new();
        grandparent.IsVisible = false;
        grandparent.AddToRoot();

        StackPanel parent = new();
        grandparent.AddChild(parent);

        Button button1 = new();
        parent.AddChild(button1);

        StackPanel visibleContainer = new();
        visibleContainer.AddToRoot();
        Button button2 = new();
        visibleContainer.AddChild(button2);

        button2.IsFocused = true;
        button2.HandleTab(TabDirection.Up, loop: true);

        button2.IsFocused.ShouldBeTrue();
        button1.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldSkipInvisibleControl_WhenTabbingDown()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsVisible = false;
        stackPanel.AddChild(button2);
        Button button3 = new();
        stackPanel.AddChild(button3);

        button1.IsFocused = true;
        button1.HandleTab();

        button1.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
        button3.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldSkipInvisibleControl_WhenTabbingUp()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsVisible = false;
        stackPanel.AddChild(button2);
        Button button3 = new();
        stackPanel.AddChild(button3);

        button3.IsFocused = true;
        button3.HandleTab(TabDirection.Up);

        button3.IsFocused.ShouldBeFalse();
        button2.IsFocused.ShouldBeFalse();
        button1.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_WhenOnlyNextControlIsInvisible()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        stackPanel.AddChild(button1);
        Button button2 = new();
        button2.IsVisible = false;
        stackPanel.AddChild(button2);

        button1.IsFocused = true;
        button1.HandleTab();

        button1.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_WhenOnlyPreviousControlIsInvisible()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();

        Button button1 = new();
        button1.IsVisible = false;
        stackPanel.AddChild(button1);
        Button button2 = new();
        stackPanel.AddChild(button2);

        button2.IsFocused = true;
        button2.HandleTab(TabDirection.Up);

        button2.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotEscapeModal_WhenTabbingPastEndOfModal()
    {
        // Non-modal controls behind the modal, under the regular Root:
        StackPanel rootStack = new();
        rootStack.AddToRoot();
        TextBox usernameTextBox = new() { Name = "Username" };
        rootStack.AddChild(usernameTextBox);
        TextBox passwordTextBox = new() { Name = "Password" };
        rootStack.AddChild(passwordTextBox);
        Button loginButton = new() { Name = "Login" };
        rootStack.AddChild(loginButton);

        // Modal controls under ModalRoot:
        StackPanel modalStack = new() { Name = "ModalStack" };
        FrameworkElement.ModalRoot.Children.Add(modalStack.Visual);
        Button okButton = new() { Name = "Ok" };
        modalStack.AddChild(okButton);
        Button cancelButton = new() { Name = "Cancel" };
        modalStack.AddChild(cancelButton);

        okButton.IsFocused = true;

        // Ok -> Cancel:
        okButton.HandleTab(TabDirection.Down, loop: true);
        cancelButton.IsFocused.ShouldBeTrue();

        // Cancel is the last modal control. Tabbing past it must wrap back into the
        // modal, never escaping to the non-modal controls under Root.
        cancelButton.HandleTab(TabDirection.Down, loop: true);
        okButton.IsFocused.ShouldBeTrue();

        usernameTextBox.IsFocused.ShouldBeFalse();
        passwordTextBox.IsFocused.ShouldBeFalse();
        loginButton.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotEscapeModal_WhenShiftTabbingPastStartOfModal()
    {
        // Non-modal controls behind the modal, under the regular Root:
        StackPanel rootStack = new();
        rootStack.AddToRoot();
        TextBox usernameTextBox = new() { Name = "Username" };
        rootStack.AddChild(usernameTextBox);
        TextBox passwordTextBox = new() { Name = "Password" };
        rootStack.AddChild(passwordTextBox);
        Button loginButton = new() { Name = "Login" };
        rootStack.AddChild(loginButton);

        // Modal controls under ModalRoot:
        StackPanel modalStack = new() { Name = "ModalStack" };
        FrameworkElement.ModalRoot.Children.Add(modalStack.Visual);
        Button okButton = new() { Name = "Ok" };
        modalStack.AddChild(okButton);
        Button cancelButton = new() { Name = "Cancel" };
        modalStack.AddChild(cancelButton);

        okButton.IsFocused = true;

        // Ok is the first modal control. Shift+Tabbing past it must wrap to the last
        // modal control, never escaping to the non-modal controls under Root.
        okButton.HandleTab(TabDirection.Up, loop: true);
        cancelButton.IsFocused.ShouldBeTrue();

        usernameTextBox.IsFocused.ShouldBeFalse();
        passwordTextBox.IsFocused.ShouldBeFalse();
        loginButton.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldTrapFocusInTopMostModal_WhenTabbingPastEnd()
    {
        // Background modal (added first):
        StackPanel backgroundModal = new() { Name = "BackgroundModal" };
        FrameworkElement.ModalRoot.Children.Add(backgroundModal.Visual);
        Button backgroundOk = new() { Name = "BackgroundOk" };
        backgroundModal.AddChild(backgroundOk);
        Button backgroundCancel = new() { Name = "BackgroundCancel" };
        backgroundModal.AddChild(backgroundCancel);

        // Top-most modal (added last) — only this one should be interactive:
        StackPanel topModal = new() { Name = "TopModal" };
        FrameworkElement.ModalRoot.Children.Add(topModal.Visual);
        Button topOk = new() { Name = "TopOk" };
        topModal.AddChild(topOk);
        Button topCancel = new() { Name = "TopCancel" };
        topModal.AddChild(topCancel);

        topCancel.IsFocused = true;

        // Tabbing past the last control of the top-most modal must wrap back into the
        // top-most modal, never falling through to the background modal behind it.
        topCancel.HandleTab(TabDirection.Down, loop: true);
        topOk.IsFocused.ShouldBeTrue();

        backgroundOk.IsFocused.ShouldBeFalse();
        backgroundCancel.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldTrapFocusInTopMostModal_WhenShiftTabbingPastStart()
    {
        // Background modal (added first):
        StackPanel backgroundModal = new() { Name = "BackgroundModal" };
        FrameworkElement.ModalRoot.Children.Add(backgroundModal.Visual);
        Button backgroundOk = new() { Name = "BackgroundOk" };
        backgroundModal.AddChild(backgroundOk);
        Button backgroundCancel = new() { Name = "BackgroundCancel" };
        backgroundModal.AddChild(backgroundCancel);

        // Top-most modal (added last) — only this one should be interactive:
        StackPanel topModal = new() { Name = "TopModal" };
        FrameworkElement.ModalRoot.Children.Add(topModal.Visual);
        Button topOk = new() { Name = "TopOk" };
        topModal.AddChild(topOk);
        Button topCancel = new() { Name = "TopCancel" };
        topModal.AddChild(topCancel);

        topOk.IsFocused = true;

        // Shift+Tabbing before the first control of the top-most modal must wrap to the
        // last control of the top-most modal, never falling through to the background modal.
        topOk.HandleTab(TabDirection.Up, loop: true);
        topCancel.IsFocused.ShouldBeTrue();

        backgroundOk.IsFocused.ShouldBeFalse();
        backgroundCancel.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_OnTabOfOnlyElement()
    {
        Button playButton = new ();
        playButton.AddToRoot();

        playButton.IsFocused = true;

        playButton.HandleTab(loop: true);

        playButton.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_OnTabOfOnlyElementInStack()
    {
        StackPanel mainPanel = new ();
        mainPanel.AddToRoot();

        Button playButton = new ();
        mainPanel.AddChild(playButton);

        playButton.IsFocused = true;

        playButton.HandleTab(loop: true);

        playButton.IsFocused.ShouldBeTrue();
    }

    // A menu screen is typically a background that holds nothing focusable, followed by the
    // container with the buttons. Wrapping must work in both directions regardless of what
    // sits before or after the buttons among the top-level siblings.
    private static void AddNonFocusableContainerToRoot()
    {
        ContainerRuntime background = new();
        background.AddToRoot();
    }

    private static void AddBackgroundRectangleToRoot()
    {
        ColoredRectangleRuntime background = new();
        background.AddToRoot();
    }

    private static (Button First, Button Middle, Button Last) AddThreeButtonStackToRoot()
    {
        StackPanel stackPanel = new();
        stackPanel.AddToRoot();
        Button first = new();
        stackPanel.AddChild(first);
        Button middle = new();
        stackPanel.AddChild(middle);
        Button last = new();
        stackPanel.AddChild(last);
        return (first, middle, last);
    }

    [Fact]
    public void HandleTab_ShouldWrapToLast_WhenTabbingUpFromFirst()
    {
        var (first, _, last) = AddThreeButtonStackToRoot();

        first.IsFocused = true;
        first.HandleTab(TabDirection.Up, loop: true);

        first.IsFocused.ShouldBeFalse();
        last.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldWrapToLast_WhenTabbingUpFromFirst_AndFirstRootSiblingHasNoFocusables()
    {
        AddNonFocusableContainerToRoot();
        var (first, _, last) = AddThreeButtonStackToRoot();

        first.IsFocused = true;
        first.HandleTab(TabDirection.Up, loop: true);

        first.IsFocused.ShouldBeFalse();
        last.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldWrapToLast_WhenTabbingUpFromFirst_AndFirstRootSiblingIsNotInteractive()
    {
        AddBackgroundRectangleToRoot();
        var (first, _, last) = AddThreeButtonStackToRoot();

        first.IsFocused = true;
        first.HandleTab(TabDirection.Up, loop: true);

        first.IsFocused.ShouldBeFalse();
        last.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldWrapToFirst_WhenTabbingDownFromLast_AndFirstRootSiblingHasNoFocusables()
    {
        AddNonFocusableContainerToRoot();
        var (first, _, last) = AddThreeButtonStackToRoot();

        last.IsFocused = true;
        last.HandleTab(TabDirection.Down, loop: true);

        last.IsFocused.ShouldBeFalse();
        first.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldWrapInBothDirections_WhenLastRootSiblingHasNoFocusables()
    {
        var (first, _, last) = AddThreeButtonStackToRoot();
        AddNonFocusableContainerToRoot();

        last.IsFocused = true;
        last.HandleTab(TabDirection.Down, loop: true);
        first.IsFocused.ShouldBeTrue();
        last.IsFocused.ShouldBeFalse();

        first.HandleTab(TabDirection.Up, loop: true);
        last.IsFocused.ShouldBeTrue();
        first.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldWrapBetweenContainers_WhenTabbingUpFromFirstOfFirstContainer()
    {
        AddNonFocusableContainerToRoot();

        StackPanel panelA = new();
        panelA.AddToRoot();
        Button a1 = new();
        panelA.AddChild(a1);
        Button a2 = new();
        panelA.AddChild(a2);

        StackPanel panelB = new();
        panelB.AddToRoot();
        Button b1 = new();
        panelB.AddChild(b1);
        Button b2 = new();
        panelB.AddChild(b2);

        a1.IsFocused = true;
        a1.HandleTab(TabDirection.Up, loop: true);

        a1.IsFocused.ShouldBeFalse();
        b2.IsFocused.ShouldBeTrue();

        // And back the other way:
        b2.HandleTab(TabDirection.Down, loop: true);
        b2.IsFocused.ShouldBeFalse();
        a1.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldWrapToDeepestLast_WhenTabbingUpAndLastContainerIsNested()
    {
        AddNonFocusableContainerToRoot();

        StackPanel first = new();
        first.AddToRoot();
        Button firstButton = new();
        first.AddChild(firstButton);

        StackPanel outer = new();
        outer.AddToRoot();
        Button outerButton = new();
        outer.AddChild(outerButton);
        StackPanel inner = new();
        outer.AddChild(inner);
        Button innerButton1 = new();
        inner.AddChild(innerButton1);
        Button innerButton2 = new();
        inner.AddChild(innerButton2);

        firstButton.IsFocused = true;
        firstButton.HandleTab(TabDirection.Up, loop: true);

        firstButton.IsFocused.ShouldBeFalse();
        innerButton2.IsFocused.ShouldBeTrue();
        innerButton1.IsFocused.ShouldBeFalse();
        outerButton.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotWrapToInvisibleOrDisabledLastContainer_WhenTabbingUp()
    {
        AddNonFocusableContainerToRoot();
        var (first, _, last) = AddThreeButtonStackToRoot();

        StackPanel invisibleContainer = new();
        invisibleContainer.IsVisible = false;
        invisibleContainer.AddToRoot();
        Button hiddenButton = new();
        invisibleContainer.AddChild(hiddenButton);

        StackPanel disabledContainer = new();
        disabledContainer.IsEnabled = false;
        disabledContainer.AddToRoot();
        Button disabledButton = new();
        disabledContainer.AddChild(disabledButton);

        first.IsFocused = true;
        first.HandleTab(TabDirection.Up, loop: true);

        last.IsFocused.ShouldBeTrue();
        hiddenButton.IsFocused.ShouldBeFalse();
        disabledButton.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void HandleTab_ShouldNotUnfocus_OnTabUpOfOnlyElementAfterBackground()
    {
        AddNonFocusableContainerToRoot();
        Button playButton = new();
        playButton.AddToRoot();

        playButton.IsFocused = true;
        playButton.HandleTab(TabDirection.Up, loop: true);

        playButton.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void HandleTab_ShouldNotWrap_WhenTabbingUpFromFirstWithoutLoop()
    {
        AddNonFocusableContainerToRoot();
        var (first, _, last) = AddThreeButtonStackToRoot();

        first.IsFocused = true;
        first.HandleTab(TabDirection.Up);

        first.IsFocused.ShouldBeTrue();
        last.IsFocused.ShouldBeFalse();
    }

    #endregion

    #region Loaded

    [Fact]
    public void Loaded_ShouldBeCalled_WhenAddedToRoot()
    {
        Button button = new ();
        bool loadedCalled = false;
        button.Loaded += (_,_) => loadedCalled = true;
        button.AddToRoot();
        loadedCalled.ShouldBeTrue();
    }

    [Fact]
    public void Loaded_ShouldBeCalled_WhenParentIsAddedToRoot()
    {
        Button button = new();
        bool loadedCalled = false;
        button.Loaded += (_, _) => loadedCalled = true;
        Panel parent = new ();
        parent.AddChild(button);
        parent.AddToRoot();
        loadedCalled.ShouldBeTrue();
    }

    [Fact]
    public void Loaded_ShouldBeCalledMultipleTimes_IfAddedMultipleTimes()
    {
        Button button = new();
        int loadCallCount = 0;
        button.Loaded += (_, _) => loadCallCount++;
        Panel parent = new();
        parent.AddToRoot();
        parent.AddChild(button);

        button.Visual.Parent = null;
        parent.AddChild(button);

        loadCallCount.ShouldBe(2);

    }

    #endregion

    #region OnFocusUpdate

    [Fact]
    public void OnFocusUpdate_ShouldFocusNextItem_IfTabIsPressed()
    {
        // Many controls support focus, but they all implement their own logic so
        // we have to use a specific control and not just FrameworkElement.
        TextBox textBox1 = new ();
        textBox1.AddToRoot();

        TextBox textBox2 = new ();
        textBox2.AddToRoot();

        textBox1.IsFocused = true;

        var keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        // KeyCombo.IsComboPushed (used for Tab navigation) now routes through
        // the shared IInputReceiverKeyboard.KeyPushed(Gum.Forms.Input.Keys) overload.
        keyboard.As<IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Tab))
            .Returns(true);
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        textBox1.OnFocusUpdate();

        textBox1.IsFocused.ShouldBeFalse();
        textBox2.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void OnFocusUpdate_ShouldFocusNextItem_IfGamepadDownIsPressed()
    {
        // Many controls support focus, but they all implement their own logic so
        // we have to use a specific control and not just FrameworkElement.
        TextBox textBox1 = new();
        textBox1.AddToRoot();

        TextBox textBox2 = new();
        textBox2.AddToRoot();
        textBox1.IsFocused = true;

        GamePad gamepad = new GamePad();
        gamepad.Activity(new Microsoft.Xna.Framework.Input.GamePadState(), 0);

        var newGamepadState = new Microsoft.Xna.Framework.Input.GamePadState(
            new Microsoft.Xna.Framework.Input.GamePadThumbSticks(),
            new Microsoft.Xna.Framework.Input.GamePadTriggers(),
            new Microsoft.Xna.Framework.Input.GamePadButtons(),
            new Microsoft.Xna.Framework.Input.GamePadDPad(
                Microsoft.Xna.Framework.Input.ButtonState.Released,
                // down state is pressed:
                Microsoft.Xna.Framework.Input.ButtonState.Pressed,
                Microsoft.Xna.Framework.Input.ButtonState.Released,
                Microsoft.Xna.Framework.Input.ButtonState.Released));
        gamepad.Activity(
            newGamepadState, 
            .0667);

        FrameworkElement.GamePadsForUiControl.Add(gamepad);

        textBox1.OnFocusUpdate();

        textBox1.IsFocused.ShouldBeFalse();
        textBox2.IsFocused.ShouldBeTrue();

    }

    #endregion

    [Fact]
    public void PositionValues_ShouldApplyToVisual()
    {
        Button button = new ();

        button.X = 12;
        button.Y = 14;

        button.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        button.YUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge;

        button.Visual.X.ShouldBe(12);
        button.Visual.Y.ShouldBe(14);
        button.Visual.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        button.Visual.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
    }

    #region RemoveChild

    [Fact]
    public void RemoveChild_ShouldRemoveFromParentCorrectly()
    {
        Panel parent = new();
        parent.AddToRoot();
        Button child = new();
        parent.AddChild(child);
        parent.RemoveChild(child);
        child.Visual.Parent.ShouldBeNull();
        parent.Visual.Children.ShouldNotContain(child.Visual);
    }

    #endregion

    [Fact]
    public void RemoveFromRoot_ShouldRemoveFromRootCorrectly()
    {
        Button child = new();
        child.AddToRoot();
        child.RemoveFromRoot();
        child.Visual.Parent.ShouldBeNull();
        Gum.GumService.Default.Root.Children.ShouldNotContain(child.Visual);
    }

    #region RepositionToKeepInScreen

    [Fact]
    public void RepositionToKeepInScreen_WithBoundsRoot_ClampsAgainstRootBounds_NotGlobalCanvas()
    {
        // Issue #3591: a popup routed to a per-camera/viewport root must clamp against
        // that root's bounds, not the global canvas, or it can overflow the smaller root.
        GraphicalUiElement.CanvasWidth = 800;
        GraphicalUiElement.CanvasHeight = 600;

        ContainerRuntime boundsRoot = new();
        boundsRoot.X = 100;
        boundsRoot.Y = 50;
        boundsRoot.Width = 200;
        boundsRoot.Height = 150;

        FrameworkElement frameworkElement = new(new ContainerRuntime());
        frameworkElement.Width = 100;
        frameworkElement.Height = 50;
        // Fits within the 800x600 global canvas, but overflows boundsRoot's right/bottom edges (300, 200):
        frameworkElement.X = 250;
        frameworkElement.Y = 180;

        frameworkElement.RepositionToKeepInScreen(boundsRoot);

        (frameworkElement.Visual.AbsoluteX + frameworkElement.Visual.AbsoluteWidth)
            .ShouldBeLessThanOrEqualTo(boundsRoot.X + boundsRoot.AbsoluteWidth);
        (frameworkElement.Visual.AbsoluteY + frameworkElement.Visual.AbsoluteHeight)
            .ShouldBeLessThanOrEqualTo(boundsRoot.Y + boundsRoot.AbsoluteHeight);
    }

    [Fact]
    public void RepositionToKeepInScreen_WithBoundsRoot_ClampsUnderflowAgainstRootOrigin_NotZero()
    {
        // Companion to the overflow test above: boundsRoot has a non-zero origin (100, 50), so the
        // left/top clamp must compare against boundsRoot's origin, not the literal 0 the global-canvas
        // path uses.
        GraphicalUiElement.CanvasWidth = 800;
        GraphicalUiElement.CanvasHeight = 600;

        ContainerRuntime boundsRoot = new();
        boundsRoot.X = 100;
        boundsRoot.Y = 50;
        boundsRoot.Width = 200;
        boundsRoot.Height = 150;

        FrameworkElement frameworkElement = new(new ContainerRuntime());
        frameworkElement.Width = 20;
        frameworkElement.Height = 10;
        // Positive (so it would pass a "< 0" underflow check), but still left/above boundsRoot's origin:
        frameworkElement.X = 10;
        frameworkElement.Y = 5;

        frameworkElement.RepositionToKeepInScreen(boundsRoot);

        frameworkElement.Visual.AbsoluteX.ShouldBeGreaterThanOrEqualTo(boundsRoot.X);
        frameworkElement.Visual.AbsoluteY.ShouldBeGreaterThanOrEqualTo(boundsRoot.Y);
    }

    #endregion

    [Fact]
    public void SizeValues_ShouldApplyToVisual()
    {
        Button button = new();

        button.Width = 123;
        button.Height = 456;

        button.MinWidth = 12;
        button.MaxWidth = 2345;

        button.MinHeight = 14;
        button.MaxHeight = 3456;

        button.WidthUnits = Gum.DataTypes.DimensionUnitType.Ratio;
        button.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;

        button.Visual.Width.ShouldBe(123);
        button.Visual.Height.ShouldBe(456);
        button.Visual.MinWidth.ShouldBe(12);
        button.Visual.MaxWidth.ShouldBe(2345);
        button.Visual.MinHeight.ShouldBe(14);
        button.Visual.MaxHeight.ShouldBe(3456);
        button.Visual.WidthUnits.ShouldBe(Gum.DataTypes.DimensionUnitType.Ratio);
        button.Visual.HeightUnits.ShouldBe(Gum.DataTypes.DimensionUnitType.RelativeToParent);
    }

#pragma warning disable CS0618 // Show is obsolete but still public
    [Fact]
    public void Show_WhenAncestorIsManaged_ShouldNotRegisterRenderableAsTopLevel()
    {
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        Button button = new();
        ContainerRuntime container = new();
        Gum.GumService.Default.Root.AddChild(container);
        container.AddChild(button.Visual);
        container.EffectiveManagers.ShouldNotBeNull("the container is under the managed Root");

        button.Show();

        registered.ShouldNotContain((RenderingLibrary.Graphics.IRenderableIpso)button.Visual.RenderableComponent,
            "because the button is already drawn through its managed parent");
    }

    [Theory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(Label))]
    [InlineData(typeof(CheckBox))]
    [InlineData(typeof(ToggleButton))]
    [InlineData(typeof(TextBox))]
    [InlineData(typeof(PasswordBox))]
    [InlineData(typeof(Slider))]
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(ComboBox))]
    [InlineData(typeof(ScrollViewer))]
    [InlineData(typeof(StackPanel))]
    public void Show_ForEachControlType_WhenAncestorIsManaged_ShouldNotRegisterRenderableAsTopLevel(Type controlType)
    {
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        FrameworkElement control = (FrameworkElement)Activator.CreateInstance(controlType)!;
        ContainerRuntime container = new();
        Gum.GumService.Default.Root.AddChild(container);
        container.AddChild(control.Visual);

        control.Show();

        registered.ShouldNotContain((RenderingLibrary.Graphics.IRenderableIpso)control.Visual.RenderableComponent);
    }

    [Theory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(Label))]
    [InlineData(typeof(CheckBox))]
    [InlineData(typeof(TextBox))]
    [InlineData(typeof(Slider))]
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(ScrollViewer))]
    [InlineData(typeof(StackPanel))]
    public void Show_ForEachControlType_WhenNoAncestorIsManaged_ShouldRegisterRenderableExactlyOnce(Type controlType)
    {
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        FrameworkElement control = (FrameworkElement)Activator.CreateInstance(controlType)!;

        control.Show();
        control.Show();

        registered.Count(renderable => ReferenceEquals(renderable, control.Visual.RenderableComponent)).ShouldBe(1);
    }

    [Fact]
    public void Show_WhenVisualHasNoParentButRootIsManaged_ShouldStillRegisterRenderable()
    {
        // Pins that the guard keys on the visual's own ancestry, not on Root existing:
        // an unparented visual is not drawn by Root, so Show must put it on a layer.
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        Gum.GumService.Default.Root.EffectiveManagers.ShouldNotBeNull();
        Button button = new();

        button.Show();

        registered.ShouldContain((RenderingLibrary.Graphics.IRenderableIpso)button.Visual.RenderableComponent);
    }

    [Fact]
    public void Show_WhenAncestorWasManagedThenRemoved_ShouldRegisterRenderable()
    {
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        Button button = new();
        ContainerRuntime container = new();
        Gum.GumService.Default.Root.AddChild(container);
        container.AddChild(button.Visual);
        container.Parent = null;
        container.EffectiveManagers.ShouldBeNull("the container left the managed Root");

        button.Show();

        registered.ShouldContain((RenderingLibrary.Graphics.IRenderableIpso)button.Visual.RenderableComponent);
    }

    [Fact]
    public void Show_WhenNoAncestorIsManaged_ShouldRegisterRenderableAsTopLevel()
    {
        List<RenderingLibrary.Graphics.IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, managers, layer) => registered.Add(renderable);
        Button button = new();

        button.Show();

        registered.ShouldContain((RenderingLibrary.Graphics.IRenderableIpso)button.Visual.RenderableComponent);
    }
#pragma warning restore CS0618

    [Fact]
    public void WrappedFullSizeContainer_InFrontOfAButton_TakesTheCursorAndTheButtonGetsNoInput()
    {
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        Gum.Forms.FormsUtilities.SetCursor(driver.Cursor);
        Button button = new Button { X = 20, Y = 20, Width = 40, Height = 20 };
        button.AddToRoot();
        List<string> buttonInput = new List<string>();
        button.Visual.RollOn += (_, _) => buttonInput.Add("RollOn");
        button.Push += (_, _) => buttonInput.Add("Push");
        button.Click += (_, _) => buttonInput.Add("Click");
        ContainerRuntime container = new ContainerRuntime { HasEvents = true };
        container.Dock(Dock.Fill);
        FrameworkElement blocker = new FrameworkElement(container);
        blocker.AddToRoot();
        int blockerClicks = 0;
        container.Click += (_, _) => blockerClicks++;

        driver.Click(30, 30);

        driver.Cursor.VisualOver.ShouldBeSameAs(container);
        driver.Cursor.FrameworkElementOver.ShouldBeSameAs(blocker);
        blockerClicks.ShouldBe(1);
        buttonInput.ShouldBeEmpty();

        container.Parent = null;
        driver.Click(30, 30);

        blockerClicks.ShouldBe(1);
        buttonInput.ShouldBe(new[] { "RollOn", "Push", "Click" });
    }
}
