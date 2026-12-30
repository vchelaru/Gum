using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// #9739: a control finds children such as TextInstance by name. A reload that adds, removes, renames or retypes one
/// makes the control use the child that is there now, keeping what the control holds.
/// </summary>
public class HotReloadNamedChildTests : BaseTestClass
{
    private const string ButtonType = "Controls/ButtonStandard";

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    /// <summary>
    /// The shared fixture plus one component, "Controls/Tested", shown as Tested1 in the screen.
    /// Each instance is "Name:Type" or "Name:Type@ParentInstance".
    /// </summary>
    private static GumProjectSave Project(string behavior, params string[] instances)
    {
        GumProjectSave project = HotReloadFormsProjects.Build(HotReloadFormsProjects.First);
        AddTested(project, behavior, instances);
        ScreenSave screen = project.Screens.Single();
        screen.Instances.Add(new InstanceSave { Name = "Tested1", BaseType = "Controls/Tested", ParentContainer = screen });
        project.Initialize();
        return project;
    }

    private static ComponentSave AddTested(GumProjectSave project, string behavior, params string[] instances)
    {
        ComponentSave other = PreviewAccuracyWorld.NewComponent("Controls/OtherButton");
        other.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        ComponentSave panel = PreviewAccuracyWorld.NewComponent("Controls/OtherPanel");
        ComponentSave row = PreviewAccuracyWorld.NewComponent("Controls/Row");
        row.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ListBoxItemBehaviorName });
        ComponentSave bar = PreviewAccuracyWorld.NewComponent("Controls/Bar");
        bar.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ScrollBarBehaviorName });
        ComponentSave list = PreviewAccuracyWorld.NewComponent("Controls/List");
        list.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ListBoxBehaviorName });
        PreviewAccuracyWorld.AddInstance(list, "InnerPanelInstance", "Container");
        ComponentSave otherBar = PreviewAccuracyWorld.NewComponent("Controls/OtherBar");
        otherBar.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ScrollBarBehaviorName });
        project.Components.AddRange(new[] { other, panel, row, bar, otherBar, list });

        ComponentSave tested = PreviewAccuracyWorld.NewComponent("Controls/Tested");
        tested.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
        foreach (string instance in instances)
        {
            string[] nameAndRest = instance.Split(':');
            string[] typeAndParent = nameAndRest[1].Split('@');
            PreviewAccuracyWorld.AddInstance(tested, nameAndRest[0], typeAndParent[0]);
            if (typeAndParent.Length > 1)
            {
                PreviewAccuracyWorld.Set(tested, nameAndRest[0] + ".Parent", "string", typeAndParent[1]);
            }
        }
        project.Components.Add(tested);

        foreach (string name in project.Components.SelectMany(component => component.Behaviors)
            .Select(reference => reference.BehaviorName!).Distinct().ToList())
        {
            if (project.Behaviors.All(existing => existing.Name != name))
            {
                project.Behaviors.Add(new BehaviorSave { Name = name });
            }
        }
        return tested;
    }

    private static GraphicalUiElement TextOf(GraphicalUiElement parent) => HotReloadFormsProjects.Child(parent, "TextInstance");

    private static string? ShownText(GraphicalUiElement parent) => ((Gum.GueDeriving.TextRuntime)TextOf(parent)).Text;

    /// <summary>How many times <paramref name="subscriber"/> is subscribed to any event of the visual.</summary>
    private static int Subscriptions(GraphicalUiElement visual, object subscriber)
    {
        int count = 0;
        for (Type? type = visual.GetType(); type != null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (typeof(Delegate).IsAssignableFrom(field.FieldType) && field.GetValue(visual) is Delegate handlers)
                {
                    count += handlers.GetInvocationList().Count(handler => handler.Target == subscriber);
                }
            }
        }
        return count;
    }

    private static (GraphicalUiElement Screen, GraphicalUiElement Visual, T Control) Show<T>(string behavior, params string[] instances)
        where T : FrameworkElement
    {
        GraphicalUiElement screen = HotReloadFormsProjects.Load(Project(behavior, instances));
        GraphicalUiElement visual = HotReloadFormsProjects.Child(screen, "Tested1");
        return (screen, visual, HotReloadFormsProjects.Control<T>(visual));
    }

    // ---- Text ----

    [Fact]
    public void Button_TextInstanceRemovedThenAddedBack_ShowsTheTextSetInCodeAndLeavesTheOldOneAlone()
    {
        string behavior = StandardFormsBehaviorNames.ButtonBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Button button) = Show<Button>(behavior, "TextInstance:Text");
        button.Text = "Play";
        Gum.GueDeriving.TextRuntime removed = (Gum.GueDeriving.TextRuntime)TextOf(visual);

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));

        ShownText(visual).ShouldBe("Play");
        button.Text = "Stop";
        ShownText(visual).ShouldBe("Stop");
        removed.Text.ShouldBe("Play");
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("textinstance")]
    public void Button_InstanceRenamedToTextInstance_IsUsed(string firstName)
    {
        string behavior = StandardFormsBehaviorNames.ButtonBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Button button) = Show<Button>(behavior, firstName + ":Text");

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));
        button.Text = "Play";

        ShownText(visual).ShouldBe("Play");
    }

    [Fact]
    public void Button_EveryCopyIncludingOneInsideAnotherComponent_UsesTheAddedText()
    {
        static GumProjectSave Build(bool withText)
        {
            GumProjectSave project = HotReloadFormsProjects.Build(HotReloadFormsProjects.First);
            ComponentSave button = PreviewAccuracyWorld.Component(project, ButtonType);
            if (!withText)
            {
                button.Instances.RemoveAll(instance => instance.Name == "TextInstance");
                button.DefaultState!.Variables.RemoveAll(variable => variable.Name.StartsWith("TextInstance."));
            }
            ScreenSave screen = project.Screens.Single();
            for (int i = 0; i < 5; i++)
            {
                PreviewAccuracyWorld.AddInstance(screen, "Copy" + i, ButtonType);
            }
            return project;
        }
        GraphicalUiElement screen = HotReloadFormsProjects.Load(Build(withText: false));

        HotReloadFormsProjects.Reload(screen, Build(withText: true));

        List<GraphicalUiElement> visuals = Enumerable.Range(0, 5).Select(i => HotReloadFormsProjects.Child(screen, "Copy" + i)).ToList();
        visuals.Add(HotReloadFormsProjects.Child(HotReloadFormsProjects.Child(screen, "Panel1"), "Button1"));
        for (int i = 0; i < visuals.Count; i++)
        {
            HotReloadFormsProjects.Control<Button>(visuals[i]).Text = "Copy " + i;
        }
        visuals.Select(ShownText).ShouldBe(new[] { "Copy 0", "Copy 1", "Copy 2", "Copy 3", "Copy 4", "Copy 5" });
    }

    [Theory]
    [InlineData(StandardFormsBehaviorNames.LabelBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.CheckBoxBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.TabItemBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.ExpanderBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.MenuItemBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.TooltipBehaviorName)]
    public void TextInstanceRemovedThenAddedBack_ShowsTheTextSetInCode(string behavior)
    {
        (GraphicalUiElement screen, GraphicalUiElement visual, FrameworkElement control) = Show<FrameworkElement>(behavior, "TextInstance:Text");
        switch (control)
        {
            case Label label: label.Text = "Play"; break;
            case ToggleButton toggle: toggle.Text = "Play"; break;
            case TabItem tab: tab.Header = "Play"; break;
            case Expander expander: expander.Header = "Play"; break;
            case MenuItem menuItem: menuItem.Header = "Play"; break;
            case Tooltip tooltip: tooltip.Content = "Play"; break;
            default: throw new InvalidOperationException(control.GetType().Name);
        }

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));

        ShownText(visual).ShouldBe("Play");
    }

    private sealed class TitleViewModel : Gum.Mvvm.ViewModel
    {
        public string? Title
        {
            get => Get<string?>();
            set => Set(value);
        }
    }

    // A save halfway through an edit must not make the game's own code throw.
    [Theory]
    [InlineData(StandardFormsBehaviorNames.ButtonBehaviorName, false)]
    [InlineData(StandardFormsBehaviorNames.ButtonBehaviorName, true)]
    [InlineData(StandardFormsBehaviorNames.LabelBehaviorName, false)]
    [InlineData(StandardFormsBehaviorNames.LabelBehaviorName, true)]
    [InlineData(StandardFormsBehaviorNames.CheckBoxBehaviorName, false)]
    [InlineData(StandardFormsBehaviorNames.CheckBoxBehaviorName, true)]
    [InlineData(StandardFormsBehaviorNames.MenuItemBehaviorName, false)]
    [InlineData(StandardFormsBehaviorNames.MenuItemBehaviorName, true)]
    public void TextSetWhileAReloadHasRemovedTextInstance_IsShownOnceItIsBack(string behavior, bool isBound)
    {
        (GraphicalUiElement screen, GraphicalUiElement visual, FrameworkElement control) = Show<FrameworkElement>(behavior, "TextInstance:Text");
        PropertyInfo property = control.GetType().GetProperty(control is MenuItem ? "Header" : "Text")!;
        TitleViewModel viewModel = new TitleViewModel { Title = "Play" };
        if (isBound)
        {
            control.BindingContext = viewModel;
            control.SetBinding(property.Name, nameof(TitleViewModel.Title));
        }
        else
        {
            property.SetValue(control, "Play");
        }

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        property.GetValue(control).ShouldBe("Play");
        if (isBound)
        {
            viewModel.Title = "Stop";
        }
        else
        {
            property.SetValue(control, "Stop");
        }
        property.GetValue(control).ShouldBe("Stop");
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));

        ShownText(visual).ShouldBe("Stop");
    }

    [Fact]
    public void DialogBox_ShownWhileAReloadHasRemovedTextInstance_ShowsItsPageOnceItIsBack()
    {
        string behavior = StandardFormsBehaviorNames.DialogBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Gum.Forms.Controls.Games.DialogBox dialogBox) =
            Show<Gum.Forms.Controls.Games.DialogBox>(behavior, "TextInstance:Text");

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        dialogBox.Show(new[] { "Hello" });
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));

        ShownText(visual).ShouldBe("Hello");
    }

    /// <summary>
    /// A visual made from a file lists its instances apart from Children, and a child added in code is only in Children.
    /// </summary>
    [Fact]
    public void DialogBox_IndicatorAddedInCodeToAVisualFromAFile_IsUsedAndSurvivesAReload()
    {
        string behavior = StandardFormsBehaviorNames.DialogBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Gum.Forms.Controls.Games.DialogBox dialogBox) =
            Show<Gum.Forms.Controls.Games.DialogBox>(behavior, "TextInstance:Text");
        Gum.GueDeriving.ContainerRuntime indicator = new() { Name = "ContinueIndicatorInstance" };
        visual.AddChild(indicator);

        dialogBox.Show("Hello");
        indicator.Visible.ShouldBeFalse("the page is typing");
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text", "Added:Container"));
        dialogBox.Advance();

        indicator.Visible.ShouldBeTrue();
    }

    [Fact]
    public void DialogBox_TextInstanceAddedInCodeToAVisualFromAFile_IsUsedAndSurvivesAReload()
    {
        string behavior = StandardFormsBehaviorNames.DialogBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Gum.Forms.Controls.Games.DialogBox dialogBox) =
            Show<Gum.Forms.Controls.Games.DialogBox>(behavior, "Other:Container");
        Gum.GueDeriving.TextRuntime text = new() { Name = "TextInstance" };
        visual.AddChild(text);

        dialogBox.Show(new[] { "Hello", "Bye" });
        text.Text.ShouldBe("Hello");
        HotReloadFormsProjects.Reload(screen, Project(behavior, "Other:Container", "Added:Container"));
        dialogBox.Advance();
        text.MaxLettersToShow.ShouldBe(5);
        dialogBox.Advance();

        text.Text.ShouldBe("Bye");
    }

    [Fact]
    public void ListBoxItem_TextInstanceAdded_ShowsItsItem()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxItemBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBoxItem item) = Show<ListBoxItem>(behavior);
        item.UpdateToObject("Sword");

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));

        ShownText(visual).ShouldBe("Sword");
    }

    [Fact]
    public void TextBox_TextCaretAndSelectionReplaced_KeepsWhatTheUserTyped()
    {
        string behavior = StandardFormsBehaviorNames.TextBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, TextBox textBox) = Show<TextBox>(
            behavior, "Old:Container", "TextInstance:Text@Old", "CaretInstance:Container", "SelectionInstance:ColoredRectangle");
        textBox.Text = "abcd";
        textBox.IsFocused = true;
        textBox.CaretIndex = 2;
        GraphicalUiElement oldText = TextOf(visual);
        int textChanges = 0;
        textBox.TextChanged += (_, _) => textChanges++;

        HotReloadFormsProjects.Reload(screen, Project(
            behavior, "Old:Container", "TextInstance:Text@Old", "CaretInstance:Container", "SelectionInstance:ColoredRectangle"));

        // A removal and an addition under the same name in two saves, since one save keeps the instance.
        HotReloadFormsProjects.Reload(screen, Project(behavior, "SelectionInstance:Container"));
        HotReloadFormsProjects.Reload(screen, Project(
            behavior, "TextInstance:Text", "CaretInstance:ColoredRectangle", "SelectionInstance:ColoredRectangle"));

        TextOf(visual).ShouldNotBe(oldText);
        (textBox.Text, textBox.CaretIndex, textBox.IsFocused, textChanges).ShouldBe(("abcd", 2, true, 0));
        textChanges = 0;
        textBox.HandleCharEntered('X');
        ShownText(visual).ShouldBe("abXcd");
        textChanges.ShouldBe(1);
        Subscriptions(oldText, textBox).ShouldBe(0);
    }

    [Fact]
    public void TextBox_RequiredCaretRemoved_KeepsWorkingIsReportedEachReloadAndRecovers()
    {
        using PreviewAccuracyWorld world = new PreviewAccuracyWorld();
        world.Boot();
        Action<GumProjectSave> With(params string[] instances) => project =>
        {
            AddButtonStandard(project);
            AddTested(project, StandardFormsBehaviorNames.TextBoxBehaviorName, instances);
            PreviewAccuracyWorld.AddInstance(PreviewAccuracyWorld.MainScreen(project), "Tested1", "Controls/Tested");
        };
        world.Save(With("TextInstance:Text", "CaretInstance:ColoredRectangle"));
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        world.Screen = ObjectFinder.Self.GetElementSave("MainScreen")!.ToGraphicalUiElement(RenderingLibrary.SystemManagers.Default, addToManagers: false);
        TextBox textBox = HotReloadFormsProjects.Control<TextBox>(world.Find("Tested1")!);
        textBox.Text = "ab";

        HotReloadResult missing = SaveWithoutFreshLoad(world, With("TextInstance:Text"));
        HotReloadResult stillMissing = SaveWithoutFreshLoad(world, With("TextInstance:Text", "Extra:Container"));
        textBox.HandleCharEntered('c');

        textBox.Text.ShouldContain("c");
        foreach (HotReloadResult result in new[] { missing, stillMissing })
        {
            result.Issues.ShouldContain(issue => issue.Kind == HotReloadIssueKind.ReloadFailed && issue.Message.Contains("CaretInstance"));
        }

        HotReloadResult restored = SaveWithoutFreshLoad(world, With("TextInstance:Text", "CaretInstance:ColoredRectangle"));
        restored.Issues.ShouldBeEmpty();
    }

    private static void AddButtonStandard(GumProjectSave project)
    {
        ComponentSave button = PreviewAccuracyWorld.NewComponent(ButtonType);
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        project.Components.Add(button);
    }

    // The world's comparison loads the files from scratch, which throws for a control missing a required child.
    private static HotReloadResult SaveWithoutFreshLoad(PreviewAccuracyWorld world, Action<GumProjectSave> edit)
    {
        int before = world.Results.Count;
        try
        {
            world.Save(edit);
        }
        catch (Exception) when (world.Results.Count > before)
        {
        }
        return world.Results[world.Results.Count - 1];
    }

    [Theory]
    [InlineData("ScrollViewerBehavior", "InnerPanelInstance", true)]
    [InlineData("ScrollViewerBehavior", "InnerPanelInstance", false)]
    [InlineData("ListBoxBehavior", "InnerPanelInstance", true)]
    [InlineData("ListBoxBehavior", "InnerPanelInstance", false)]
    [InlineData("ExpanderBehavior", "ContentContainer", true)]
    [InlineData("ExpanderBehavior", "ContentContainer", false)]
    public void ContentPanelRemoved_DoesNotMatchARestartWhileItHoldsContent(string behavior, string panel, bool hasContent)
    {
        using PreviewAccuracyWorld world = new PreviewAccuracyWorld();
        world.Boot();
        Action<GumProjectSave> With(params string[] instances) => project =>
        {
            AddButtonStandard(project);
            AddTested(project, behavior, instances);
            PreviewAccuracyWorld.AddInstance(PreviewAccuracyWorld.MainScreen(project), "Tested1", "Controls/Tested");
        };
        world.Save(With(panel + ":Container"));
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        world.Screen = ObjectFinder.Self.GetElementSave("MainScreen")!.ToGraphicalUiElement(RenderingLibrary.SystemManagers.Default, addToManagers: false);
        FrameworkElement control = HotReloadFormsProjects.Control<FrameworkElement>(world.Find("Tested1")!);
        if (hasContent)
        {
            switch (control)
            {
                case ListBox listBox:
                    listBox.Items.Add("a");
                    break;
                case Expander expander:
                    expander.AddContent(new Button());
                    break;
                default:
                    control.AddChild(new Button());
                    break;
            }
        }

        // The second reload changes something else.
        foreach (string[] instances in new[] { new string[0], new[] { "Extra:Container" } })
        {
            HotReloadResult result = SaveWithoutFreshLoad(world, With(instances));
            result.MatchesRestart.ShouldBe(!hasContent);
            result.Issues.Count(issue => issue.Message.Contains(panel) && issue.Message.Contains("Tested1")).ShouldBe(hasContent ? 1 : 0);
        }

        SaveWithoutFreshLoad(world, With(panel + ":Container")).MatchesRestart.ShouldBeTrue();
    }

    // ---- Parts that are controls ----

    [Fact]
    public void Slider_ThumbReplaced_KeepsTheValueAndMovesItsSubscriptions()
    {
        string behavior = StandardFormsBehaviorNames.SliderBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, Slider slider) = Show<Slider>(
            behavior, "TrackInstance:Container", "ThumbInstance:" + ButtonType);
        slider.Maximum = 50;
        slider.Value = 20;
        int changes = 0;
        slider.ValueChanged += (_, _) => changes++;
        GraphicalUiElement track = HotReloadFormsProjects.Child(visual, "TrackInstance");
        GraphicalUiElement oldThumb = HotReloadFormsProjects.Child(visual, "ThumbInstance");
        int trackSubscriptions = Subscriptions(track, slider);
        int thumbSubscriptions = Subscriptions(oldThumb, slider);
        thumbSubscriptions.ShouldBeGreaterThan(0);

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TrackInstance:Container", "ThumbInstance:Controls/OtherButton"));

        GraphicalUiElement newThumb = HotReloadFormsProjects.Child(visual, "ThumbInstance");
        newThumb.ShouldNotBe(oldThumb);
        (slider.Maximum, slider.Value, changes).ShouldBe((50, 20, 0));
        newThumb.X.ShouldBe(40);
        Subscriptions(newThumb, slider).ShouldBe(thumbSubscriptions);
        Subscriptions(oldThumb, slider).ShouldBe(0);
        Subscriptions(track, slider).ShouldBe(trackSubscriptions);
    }

    [Fact]
    public void ScrollViewer_BarAddedThenRemoved_ScrollsWithItThenShowsTheContentFromTheTop()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        string[] panels = { "ClipContainerInstance:Container", "InnerPanelInstance:Container@ClipContainerInstance" };
        string[] withBar = panels.Append("VerticalScrollBarInstance:Controls/Bar").ToArray();
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer viewer) = Show<ScrollViewer>(behavior, panels);

        HotReloadFormsProjects.Reload(screen, Project(behavior, withBar));

        GraphicalUiElement barVisual = HotReloadFormsProjects.Child(visual, "VerticalScrollBarInstance");
        ScrollBar bar = HotReloadFormsProjects.Control<ScrollBar>(barVisual);
        GraphicalUiElement panel = HotReloadFormsProjects.Child(visual, "InnerPanelInstance");
        bar.Maximum = 100;
        bar.Value = 30;
        panel.Y.ShouldBe(-30);

        HotReloadFormsProjects.Reload(screen, Project(behavior, panels));

        panel.Y.ShouldBe(0);
        Subscriptions(barVisual, viewer).ShouldBe(0);
    }

    // ---- Containers ----

    [Fact]
    public void ListBox_InnerPanelReplaced_KeepsRowsAndSelectionAndAddsNewRowsToTheNewPanel()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(behavior, "InnerPanelInstance:Container");
        listBox.Items.Add("one");
        listBox.Items.Add("two");
        listBox.SelectedIndex = 1;
        ListBoxItem[] rows = listBox.ListBoxItems.ToArray();
        int selectionChanges = 0;
        listBox.SelectionChanged += (_, _) => selectionChanges++;

        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Controls/OtherPanel"));

        GraphicalUiElement panel = HotReloadFormsProjects.Child(visual, "InnerPanelInstance");
        listBox.ListBoxItems.ShouldBe(rows);
        panel.Children.ShouldBe(rows.Select(row => (GraphicalUiElement)row.Visual));
        (listBox.SelectedIndex, selectionChanges).ShouldBe((1, 0));
        listBox.Items.Add("three");
        panel.Children.Count.ShouldBe(3);
        listBox.ListBoxItems.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListBox_InnerPanelWithAuthoredRowsReplaced_HasEachRowOnce(bool isItemsAssigned)
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(
            behavior, "InnerPanelInstance:Container", "RowA:Controls/Row@InnerPanelInstance", "RowB:Controls/Row@InnerPanelInstance");
        listBox.ListBoxItems.Count.ShouldBe(2);
        if (isItemsAssigned)
        {
            // Rows from data replace the authored ones.
            listBox.Items = new List<string> { "one", "two" };
        }

        HotReloadFormsProjects.Reload(screen, Project(
            behavior, "InnerPanelInstance:Controls/OtherPanel", "RowA:Controls/Row@InnerPanelInstance", "RowB:Controls/Row@InnerPanelInstance"));

        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(listBox.ListBoxItems.Select(row => (GraphicalUiElement)row.Visual));
        listBox.ListBoxItems.Count.ShouldBe(2);
        listBox.Items.Count.ShouldBe(2);
    }

    [Fact]
    public void ListBox_InnerPanelRemovedThenAddedBack_ShowsItsRowsAgain()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(behavior, "InnerPanelInstance:Container");
        listBox.Items.Add("one");

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children.ShouldBe(new[] { listBox.ListBoxItems[0].Visual });
    }

    [Fact]
    public void ListBox_ItemsChangedWhileAReloadHasRemovedTheInnerPanel_HaveTheirRowsOnceItIsBack()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(behavior, "InnerPanelInstance:Container");
        listBox.Items.Add("one");
        listBox.Items.Add("two");
        listBox.SelectedIndex = 1;

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        listBox.Items.Add("three");
        listBox.Items.RemoveAt(0);
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        listBox.ListBoxItems.Select(row => row.DataObject).ShouldBe(new object[] { "two", "three" });
        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(listBox.ListBoxItems.Select(row => (GraphicalUiElement)row.Visual));
        listBox.SelectedObject.ShouldBe("two");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListBox_InnerPanelAddedToOneThatNeverHadIt_ShowsItsItems(bool isItemsAssigned)
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(behavior);
        if (isItemsAssigned)
        {
            listBox.Items = new System.Collections.ObjectModel.ObservableCollection<object>();
        }
        listBox.Items.Add("A");
        listBox.Items.Add("B");

        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));
        listBox.Items.Add("C");

        listBox.Items.Cast<object>().ShouldBe(new object[] { "A", "B", "C" });
        listBox.ListBoxItems.Select(row => row.DataObject).ShouldBe(new object[] { "A", "B", "C" });
        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(listBox.ListBoxItems.Select(row => (GraphicalUiElement)row.Visual));
    }

    [Fact]
    public void ListBox_ItemMovedWhileAReloadHasRemovedTheInnerPanel_HasItsRowThere()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ListBox listBox) = Show<ListBox>(behavior, "InnerPanelInstance:Container");
        listBox.Items.Add("A");
        listBox.Items.Add("B");
        ListBoxItem held = listBox.ListBoxItems[1];

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        listBox.Items.Add("C");
        ((System.Collections.ObjectModel.ObservableCollection<object>)listBox.Items).Move(2, 0);
        held.IsSelected = true;
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        listBox.ListBoxItems.Select(row => row.DataObject).ShouldBe(new object[] { "C", "A", "B" });
        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(listBox.ListBoxItems.Select(row => (GraphicalUiElement)row.Visual));
        listBox.ListBoxItems[2].ShouldBe(held);
        listBox.SelectedIndex.ShouldBe(2);
    }

    [Fact]
    public void ListBox_SelectedRowAddedAsAnItem_StaysSelectedAfterAChangeWhileThePanelIsMissing()
    {
        string behavior = StandardFormsBehaviorNames.ListBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement _, ListBox listBox) = Show<ListBox>(behavior, "InnerPanelInstance:Container");
        ListBoxItem selected = new ListBoxItem();
        listBox.Items.Add(new ListBoxItem());
        listBox.Items.Add(selected);
        listBox.SelectedIndex = 1;

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        listBox.Items.Add(new ListBoxItem());
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        listBox.SelectedIndex.ShouldBe(1);
        listBox.ListBoxItems[1].ShouldBe(selected);
        selected.IsSelected.ShouldBeTrue();
    }

    [Fact]
    public void ScrollViewer_InnerPanelRemovedThenAddedBack_KeepsTheScrollPosition()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        string[] without = { "ClipContainerInstance:Container", "VerticalScrollBarInstance:Controls/Bar" };
        string[] all = without.Append("InnerPanelInstance:Container@ClipContainerInstance").ToArray();
        (GraphicalUiElement screen, GraphicalUiElement _, ScrollViewer scrollViewer) = Show<ScrollViewer>(behavior, all);
        scrollViewer.AddChild(new Gum.GueDeriving.ContainerRuntime { Height = 1000 });
        scrollViewer.InnerPanel.HeightUnits = DimensionUnitType.RelativeToChildren;
        scrollViewer.InnerPanel.Height = 0;
        scrollViewer.VerticalScrollBarValue = 50;
        scrollViewer.InnerPanel.Y.ShouldBe(-50);

        HotReloadFormsProjects.Reload(screen, Project(behavior, without));
        (scrollViewer.VerticalScrollBarValue, scrollViewer.InnerPanel.Y).ShouldBe((50, -50));
        GumProjectSave returned = Project(behavior, all);
        ComponentSave tested = returned.Components.Single(component => component.Name == "Controls/Tested");
        PreviewAccuracyWorld.Set(tested, "InnerPanelInstance.HeightUnits", "DimensionUnitType", DimensionUnitType.RelativeToChildren);
        PreviewAccuracyWorld.Set(tested, "InnerPanelInstance.Height", "float", 0f);
        HotReloadFormsProjects.Reload(screen, returned);

        (scrollViewer.VerticalScrollBarValue, scrollViewer.InnerPanel.Y).ShouldBe((50, -50));
    }

    // A child added before the panel existed stays on the Visual when a reload adds the panel.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScrollViewer_InnerPanelAddedToOneThatNeverHadIt_StillRemovesAnEarlierChild(bool isVisual)
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) = Show<ScrollViewer>(behavior);
        Button child = new Button();
        scrollViewer.AddChild(child);
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));
        scrollViewer.InnerPanel.ShouldNotBeNull();

        if (isVisual)
        {
            scrollViewer.RemoveChild(child.Visual);
        }
        else
        {
            scrollViewer.RemoveChild(child);
        }

        child.Visual.Parent.ShouldBeNull();
        visual.Children.ShouldNotContain(child.Visual);
    }

    [Fact]
    public void ScrollViewer_InnerPanelAddedToOneThatNeverHadIt_InsertChildMovesAnEarlierChildIntoIt()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) = Show<ScrollViewer>(behavior);
        Button child = new Button();
        scrollViewer.AddChild(child);
        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        scrollViewer.InsertChild(0, child);

        child.Visual.Parent.ShouldBe(scrollViewer.InnerPanel);
        scrollViewer.InnerPanel.Children.ShouldBe(new GraphicalUiElement[] { child.Visual });
        visual.Children.ShouldNotContain(child.Visual);
    }

    [Fact]
    public void ScrollViewer_ClipAndPanelRemovedByAReload_KeepsBothForGameCodeUntilTheyAreBack()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        string[] all = { "ClipContainerInstance:Container", "InnerPanelInstance:Container@ClipContainerInstance" };
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) = Show<ScrollViewer>(behavior, all);
        GraphicalUiElement oldClip = scrollViewer.ClipContainer;
        GraphicalUiElement oldPanel = scrollViewer.InnerPanel;

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        (scrollViewer.ClipContainer, scrollViewer.InnerPanel).ShouldBe((oldClip, oldPanel));

        HotReloadFormsProjects.Reload(screen, Project(behavior, all));
        scrollViewer.ClipContainer.ShouldBe(HotReloadFormsProjects.Child(visual, "ClipContainerInstance"));
        scrollViewer.InnerPanel.ShouldBe(HotReloadFormsProjects.Child(visual, "InnerPanelInstance"));
        (Subscriptions(oldClip, scrollViewer), Subscriptions(oldPanel, scrollViewer)).ShouldBe((0, 0));
    }

    [Theory]
    [InlineData("ContentPanelInstance")]
    [InlineData("InnerPanelInstance")]
    [InlineData("InnerPanelInstance ContentPanelInstance")]
    public void TabControl_TabAddedAndSelectedWhileAReloadHasRemovedAPanel_ShowsItsPageOnceItIsBack(string missing)
    {
        string behavior = StandardFormsBehaviorNames.TabControlBehaviorName;
        string[] all = { "InnerPanelInstance:Container", "ContentPanelInstance:Container" };
        (GraphicalUiElement screen, GraphicalUiElement visual, TabControl tabs) = Show<TabControl>(behavior, all);
        tabs.AddTab("first", new Button());

        HotReloadFormsProjects.Reload(screen, Project(behavior, all.Where(child => !missing.Contains(child.Split(':')[0])).ToArray()));
        Button content = new Button();
        TabItem added = tabs.AddTab("second", content);
        tabs.SelectedIndex = 1;
        HotReloadFormsProjects.Reload(screen, Project(behavior, all));

        tabs.TabItems[1].ShouldBe(added);
        added.IsSelected.ShouldBeTrue();
        added.Visual.Parent.ShouldBe(HotReloadFormsProjects.Child(visual, "InnerPanelInstance"));
        tabs.Pages.Select(page => page.Visual.Parent).ShouldAllBe(parent => parent == HotReloadFormsProjects.Child(visual, "ContentPanelInstance"));
        tabs.Pages.Select(page => page.IsSelected).ShouldBe(new[] { false, true });
        content.Visual.AbsoluteVisible.ShouldBeTrue();
    }

    /// <summary>
    /// Game code that keeps changing a control while its panels go missing and come back, twice, sees what it would see
    /// without any reload, after every single change.
    /// </summary>
    [Theory]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "InnerPanelInstance:Container", "VerticalScrollBarInstance:Controls/Bar")]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "InnerPanelInstance:Container", "StickyHeaderOverlayInstance:Container")]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "ClipContainerInstance:Container InnerPanelInstance:Container@ClipContainerInstance", "VerticalScrollBarInstance:Controls/Bar")]
    [InlineData(StandardFormsBehaviorNames.ItemsControlBehaviorName, "InnerPanelInstance:Container", "")]
    [InlineData(StandardFormsBehaviorNames.ListBoxBehaviorName, "InnerPanelInstance:Container", "VerticalScrollBarInstance:Controls/Bar")]
    [InlineData(StandardFormsBehaviorNames.ListBoxBehaviorName, "ClipContainerInstance:Container InnerPanelInstance:Container@ClipContainerInstance", "VerticalScrollBarInstance:Controls/Bar")]
    [InlineData(StandardFormsBehaviorNames.TabControlBehaviorName, "InnerPanelInstance:Container", "ContentPanelInstance:Container")]
    [InlineData(StandardFormsBehaviorNames.TabControlBehaviorName, "ContentPanelInstance:Container", "InnerPanelInstance:Container")]
    [InlineData(StandardFormsBehaviorNames.TabControlBehaviorName, "InnerPanelInstance:Container ContentPanelInstance:Container", "")]
    [InlineData(StandardFormsBehaviorNames.ExpanderBehaviorName, "ContentContainer:Container", "")]
    public void RandomChanges_WhilePanelsAreRemovedAndReturnedTwice_MatchAControlThatWasNeverReloaded(string behavior, string panels, string others)
    {
        string[] without = others.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] all = panels.Split(' ').Concat(without).ToArray();
        for (int seed = 0; seed < 4; seed++)
        {
            (GraphicalUiElement _, GraphicalUiElement _, FrameworkElement expected) = Show<FrameworkElement>(behavior, all);
            (GraphicalUiElement screen, GraphicalUiElement visual, FrameworkElement actual) = Show<FrameworkElement>(behavior, all);
            Random expectedRandom = new Random(seed);
            Random actualRandom = new Random(seed);
            List<string> history = new List<string>();
            for (int phase = 0; phase < 5; phase++)
            {
                if (phase > 0)
                {
                    HotReloadFormsProjects.Reload(screen, Project(behavior, phase % 2 == 1 ? without : all));
                    history.Add(phase % 2 == 1 ? "panels removed" : "panels returned");
                    Contents(actual).ShouldBe(Contents(expected), $"seed {seed}: {string.Join(", ", history)}");
                }
                for (int step = 0; step < 8; step++)
                {
                    string name = $"{phase}.{step}";
                    history.Add(ChangeRandomly(expected, expectedRandom, name));
                    ChangeRandomly(actual, actualRandom, name).ShouldBe(history.Last(), $"seed {seed}: {string.Join(", ", history)}");
                    Contents(actual).ShouldBe(Contents(expected), $"seed {seed}: {string.Join(", ", history)}");
                }
            }

            history.ShouldAllBe(change => !change.Contains("threw"));
            foreach (GraphicalUiElement panel in PanelsOf(actual))
            {
                panel.ShouldBe(HotReloadFormsProjects.Child(visual, panel.Name!));
            }
        }
    }

    private static IEnumerable<GraphicalUiElement> PanelsOf(FrameworkElement control)
    {
        if (control is ScrollViewer scrollViewer)
        {
            yield return scrollViewer.InnerPanel;
        }
        if (control is TabControl tabs)
        {
            yield return tabs.ContentPanel!;
        }
        if (control is Expander expander)
        {
            yield return (GraphicalUiElement)typeof(Expander)
                .GetField("contentContainer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(expander)!;
        }
    }

    // Does one change, and returns what it did and what it threw.
    private static string ChangeRandomly(FrameworkElement control, Random random, string name)
    {
        int kind = random.Next(8);
        int first = random.Next(1000);
        int second = random.Next(1000);
        Button NewButton() => new Button { Name = name };
        try
        {
            if (control is TabControl tabs && kind < 4)
            {
                tabs.AddTab(name, NewButton());
            }
            else if (control is ItemsControl { Items: System.Collections.ObjectModel.ObservableCollection<object> items } itemsControl)
            {
                int count = items.Count;
                switch (kind)
                {
                    case 0: items.Add(name); break;
                    case 1: items.Add(control is ListBox ? new ListBoxItem { Name = name } : name); break;
                    case 2: items.Insert(first % (count + 1), name); break;
                    case 3 when count > 0: items.Move(first % count, second % count); break;
                    case 4 when count > 0: items.RemoveAt(first % count); break;
                    case 5 when count > 0: items[first % count] = name; break;
                    case 6 when itemsControl is ListBox listBox: listBox.SelectedIndex = first % (count + 1) - 1; break;
                    case 6 when itemsControl is TabControl tabControl && count > 0: tabControl.SelectedIndex = first % count; break;
                    case 7 when first % 5 == 0: items.Clear(); break;
                }
            }
            else if (control is ScrollViewer scrollViewer)
            {
                List<Button> children = scrollViewer.InnerPanel.Children.OfType<InteractiveGue>()
                    .Select(child => child.FormsControlAsObject).OfType<Button>().ToList();
                switch (kind)
                {
                    case 0: case 1: scrollViewer.AddChild(NewButton()); break;
                    case 2: case 3: scrollViewer.InsertChild(first % (scrollViewer.InnerPanel.Children.Count + 1), NewButton()); break;
                    case 4 when children.Count > 0: scrollViewer.RemoveChild(children[first % children.Count]); break;
                    case 5 when children.Count > 0: scrollViewer.RegisterStickyHeader(children[first % children.Count]); break;
                    case 6: scrollViewer.ClearStickyHeaders(); break;
                    case 7 when children.Count > 0: scrollViewer.InsertChild(first % children.Count, children[second % children.Count]); break;
                }
            }
            else if (control is Expander expander)
            {
                IList<GraphicalUiElement> children = PanelsOf(expander).Single().Children;
                if (kind < 5 || children.Count == 0)
                {
                    expander.AddChild(NewButton());
                }
                else
                {
                    children.RemoveAt(first % children.Count);
                }
            }
        }
        catch (Exception exception)
        {
            return $"{kind} {first} {second} threw {exception.GetType().Name}";
        }
        return $"{kind} {first} {second}";
    }

    private static string Contents(FrameworkElement control)
    {
        List<string> parts = PanelsOf(control).Select(panel => panel.Name + "=" + string.Join(",", panel.Children.Select(Describe))).ToList();
        if (control is ItemsControl itemsControl)
        {
            parts.Add("items=" + string.Join(",", itemsControl.Items.Cast<object>().Select(Describe)));
        }
        if (control is ListBox listBox)
        {
            parts.Add("rows=" + string.Join(",", listBox.ListBoxItems.Select(Describe)) + $" selected={listBox.SelectedIndex}");
        }
        if (control is TabControl tabs)
        {
            parts.Add("tabs=" + string.Join(",", tabs.TabItems.Select(Describe)) + " pages=" + string.Join(",", tabs.Pages.Select(Describe))
                + $" selected={tabs.SelectedIndex}");
        }
        return string.Join(" | ", parts);
    }

    private static string Describe(object item) => item switch
    {
        ListBoxItem row => $"{row.Name}/{(row.DataObject is FrameworkElement ? "itself" : row.DataObject)}/{row.IsSelected}",
        TabItem tab => $"{tab.Header}/{tab.IsSelected}",
        TabPage page => $"page({string.Join(",", page.Visual.Children.Select(Describe))})/{page.IsSelected}",
        FrameworkElement control => $"{control.GetType().Name} {control.Name}",
        InteractiveGue { FormsControlAsObject: FrameworkElement control } => Describe(control),
        GraphicalUiElement visual => visual.GetType().Name,
        _ => item.ToString()!
    };

    [Fact]
    public void ScrollViewer_ChildrenChangedWhileAReloadHasRemovedTheInnerPanel_AreInThePanelOnceItIsBack()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) =
            Show<ScrollViewer>(behavior, "InnerPanelInstance:Container");
        Button kept = new Button();
        Button removed = new Button();
        scrollViewer.AddChild(kept);
        scrollViewer.AddChild(removed);

        HotReloadFormsProjects.Reload(screen, Project(behavior));
        Button added = new Button();
        Button inserted = new Button();
        scrollViewer.AddChild(added);
        scrollViewer.InsertChild(0, inserted);
        scrollViewer.RemoveChild(removed);

        HotReloadFormsProjects.Reload(screen, Project(behavior, "InnerPanelInstance:Container"));

        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(new GraphicalUiElement[] { inserted.Visual, kept.Visual, added.Visual });
        removed.Visual.Parent.ShouldBeNull();
    }

    [Fact]
    public void ScrollViewer_StickyHeader_SurvivesAMissingPanelAndScrollsWithTheContentWithoutAnOverlay()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        string panel = "InnerPanelInstance:Container";
        string overlay = "StickyHeaderOverlayInstance:Container";
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) = Show<ScrollViewer>(behavior, panel, overlay);
        Button header = new Button();
        scrollViewer.AddChild(header);
        scrollViewer.RegisterStickyHeader(header);

        HotReloadFormsProjects.Reload(screen, Project(behavior, overlay));
        Button headerAddedMeanwhile = new Button();
        scrollViewer.AddChild(headerAddedMeanwhile);
        scrollViewer.RegisterStickyHeader(headerAddedMeanwhile);
        HotReloadFormsProjects.Reload(screen, Project(behavior, panel, overlay));

        GraphicalUiElement overlayVisual = HotReloadFormsProjects.Child(visual, "StickyHeaderOverlayInstance");
        header.Visual.Parent.ShouldBe(overlayVisual);
        headerAddedMeanwhile.Visual.Parent.ShouldBe(overlayVisual);

        HotReloadFormsProjects.Reload(screen, Project(behavior, panel));

        HotReloadFormsProjects.Child(visual, "InnerPanelInstance").Children
            .ShouldBe(new GraphicalUiElement[] { header.Visual, headerAddedMeanwhile.Visual });
    }

    [Fact]
    public void ScrollViewer_BarPanelAndClipReplaced_AutoBarStillFollowsTheContent()
    {
        string behavior = StandardFormsBehaviorNames.ScrollViewerBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ScrollViewer scrollViewer) = Show<ScrollViewer>(
            behavior, "ClipContainerInstance:Container", "InnerPanelInstance:Container@ClipContainerInstance", "VerticalScrollBarInstance:Controls/Bar");
        InteractiveGue oldPanel = (InteractiveGue)scrollViewer.InnerPanel;
        GraphicalUiElement oldBar = HotReloadFormsProjects.Child(visual, "VerticalScrollBarInstance");
        Gum.GueDeriving.ContainerRuntime content = new Gum.GueDeriving.ContainerRuntime();
        scrollViewer.AddChild(content);

        HotReloadFormsProjects.Reload(screen, Project(
            behavior, "ClipContainerInstance:Controls/OtherPanel", "InnerPanelInstance:Controls/OtherPanel@ClipContainerInstance", "VerticalScrollBarInstance:Controls/OtherBar"));

        InteractiveGue panel = (InteractiveGue)scrollViewer.InnerPanel;
        panel.ShouldNotBe(oldPanel);
        ScrollBar bar = HotReloadFormsProjects.Control<ScrollBar>(HotReloadFormsProjects.Child(visual, "VerticalScrollBarInstance"));
        bar.Visual.ShouldNotBe(oldBar);
        content.Parent.ShouldBe(panel);
        panel.HeightUnits = DimensionUnitType.RelativeToChildren;
        panel.Height = 0;

        content.Height = 1000;
        (bar.IsVisible, scrollViewer.VerticalScrollBarMaximum > 0).ShouldBe((true, true));
        content.Height = 5;
        (bar.IsVisible, scrollViewer.VerticalScrollBarMaximum).ShouldBe((false, 0));

        Subscriptions(oldPanel, scrollViewer).ShouldBe(0);
        Subscriptions(oldBar, scrollViewer).ShouldBe(0);
    }

    // What a reload took away for good must not pile up over an editing session.
    [Theory]
    [InlineData(StandardFormsBehaviorNames.ButtonBehaviorName, "TextInstance:Text", "")]
    [InlineData(StandardFormsBehaviorNames.CheckBoxBehaviorName, "TextInstance:Text", "")]
    [InlineData(StandardFormsBehaviorNames.MenuItemBehaviorName, "TextInstance:Text", "")]
    [InlineData(StandardFormsBehaviorNames.ExpanderBehaviorName, "ContentContainer:Container", "")]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "InnerPanelInstance:Container", "")]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "VerticalScrollBarInstance:Controls/Bar", "InnerPanelInstance:Container")]
    [InlineData(StandardFormsBehaviorNames.ComboBoxBehaviorName, "ListBoxInstance:Controls/List", "TextInstance:Text")]
    [InlineData(StandardFormsBehaviorNames.TextBoxBehaviorName, "PlaceholderTextInstance:Text", "TextInstance:Text CaretInstance:Container")]
    public void ChildRemovedAndAddedBackManyTimes_AtMostOneRemovedChildStaysAlive(string behavior, string child, string others)
    {
        string[] without = others.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        (GraphicalUiElement screen, GraphicalUiElement visual, FrameworkElement control) =
            Show<FrameworkElement>(behavior, without.Append(child).ToArray());

        List<WeakReference> removed = new List<WeakReference>();
        for (int i = 0; i < 5; i++)
        {
            removed.Add(CurrentChild(visual, control, child.Split(':')[0]));
            HotReloadFormsProjects.Reload(screen, Project(behavior, without));
            if (i < 4)
            {
                HotReloadFormsProjects.Reload(screen, Project(behavior, without.Append(child).ToArray()));
            }
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        removed.Count(reference => reference.IsAlive).ShouldBeLessThanOrEqualTo(1);
        GC.KeepAlive(control);
    }

    // Not inlined, so the test method holds no reference to the child itself.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CurrentChild(GraphicalUiElement visual, FrameworkElement control, string name) =>
        new WeakReference(control is ComboBox comboBox && name == "ListBoxInstance"
            ? comboBox.ListBox.Visual
            : HotReloadFormsProjects.Child(visual, name));

    [Theory]
    [InlineData(StandardFormsBehaviorNames.WindowBehaviorName, "InnerPanelInstance")]
    [InlineData(StandardFormsBehaviorNames.ExpanderBehaviorName, "ContentContainer")]
    [InlineData(StandardFormsBehaviorNames.ScrollViewerBehaviorName, "InnerPanelInstance")]
    public void ContentContainerReplaced_HoldsWhatCodeAdded(string behavior, string container)
    {
        (GraphicalUiElement screen, GraphicalUiElement visual, FrameworkElement control) =
            Show<FrameworkElement>(behavior, container + ":Container");
        Button content = new Button();
        if (control is Expander expander)
        {
            expander.AddContent(content);
        }
        else
        {
            control.AddChild(content);
        }

        HotReloadFormsProjects.Reload(screen, Project(behavior, container + ":Controls/OtherPanel"));

        content.Visual.Parent.ShouldBe(HotReloadFormsProjects.Child(visual, container));
    }

    // ---- ComboBox ----

    [Fact]
    public void ComboBox_TextReplacedWhileOpen_StaysOpenAndShowsTheSelection()
    {
        string behavior = StandardFormsBehaviorNames.ComboBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ComboBox comboBox) = Show<ComboBox>(
            behavior, "TextInstance:Text", "ListBoxInstance:Controls/List");
        comboBox.Items.Add("one");
        comboBox.Items.Add("two");
        comboBox.SelectedIndex = 1;
        comboBox.IsDropDownOpen = true;
        ListBox listBox = comboBox.ListBox;

        HotReloadFormsProjects.Reload(screen, Project(behavior, "ListBoxInstance:Controls/List"));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text", "ListBoxInstance:Controls/List"));

        comboBox.ListBox.ShouldBe(listBox);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        ShownText(visual).ShouldBe("two");
        comboBox.SelectedIndex = 0;
        ShownText(visual).ShouldBe("one");
    }

    [Fact]
    public void ComboBox_ListBoxReplaced_KeepsItemsAndSelectionWithoutASelectionChange()
    {
        string behavior = StandardFormsBehaviorNames.ComboBoxBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, ComboBox comboBox) = Show<ComboBox>(
            behavior, "TextInstance:Text", "ListBoxInstance:Controls/List");
        comboBox.Items.Add("one");
        comboBox.Items.Add("two");
        comboBox.SelectedIndex = 1;
        ListBox oldListBox = comboBox.ListBox;
        int selectionChanges = 0;
        comboBox.SelectionChanged += (_, _) => selectionChanges++;

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text", "ListBoxInstance:Controls/List"));

        comboBox.ListBox.ShouldNotBe(oldListBox);
        (comboBox.Items.Count, comboBox.SelectedIndex, comboBox.SelectedObject, selectionChanges).ShouldBe((2, 1, "two", 0));
        ShownText(visual).ShouldBe("two");
        comboBox.SelectedIndex = 0;
        selectionChanges.ShouldBe(1);
        ShownText(visual).ShouldBe("one");
    }

#pragma warning disable CS0618 // The obsolete row types are still honored.
    [Theory]
    [InlineData(nameof(ComboBox.VisualTemplate))]
    [InlineData(nameof(ComboBox.FrameworkElementTemplate))]
    [InlineData(nameof(ComboBox.ListBoxItemGumType))]
    [InlineData(nameof(ComboBox.ListBoxItemFormsType))]
    public void ComboBox_ListBoxReplaced_KeepsHowRowsAreMade(string propertyName)
    {
        string behavior = StandardFormsBehaviorNames.ComboBoxBehaviorName;
        (GraphicalUiElement screen, _, ComboBox comboBox) = Show<ComboBox>(
            behavior, "TextInstance:Text", "ListBoxInstance:Controls/List");
        PropertyInfo property = typeof(ComboBox).GetProperty(propertyName)!;
        object value = propertyName switch
        {
            nameof(ComboBox.VisualTemplate) => new VisualTemplate(() => new TemplateRowVisual()),
            nameof(ComboBox.FrameworkElementTemplate) => new FrameworkElementTemplate(() => new TemplateRow()),
            nameof(ComboBox.ListBoxItemGumType) => typeof(TemplateRowVisual),
            _ => typeof(TemplateRow)
        };
        property.SetValue(comboBox, value);
        comboBox.Items.Add("one");
        ListBox oldListBox = comboBox.ListBox;

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text"));
        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text", "ListBoxInstance:Controls/List"));
        comboBox.Items.Add("two");

        comboBox.ListBox.ShouldNotBe(oldListBox);
        property.GetValue(comboBox).ShouldBe(value);
        comboBox.ListBox.ListBoxItems.Count.ShouldBe(2);
        if (propertyName is nameof(ComboBox.VisualTemplate))
        {
            comboBox.ListBox.ListBoxItems.ShouldAllBe(row => row.Visual is TemplateRowVisual);
        }
        if (propertyName is nameof(ComboBox.FrameworkElementTemplate))
        {
            comboBox.ListBox.ListBoxItems.ShouldAllBe(row => row is TemplateRow);
        }
    }
#pragma warning restore CS0618

    public sealed class TemplateRowVisual : Gum.Forms.DefaultVisuals.V3.ListBoxItemVisual
    {
        public TemplateRowVisual(bool fullInstantiation = true, bool tryCreateFormsObject = false)
            : base(fullInstantiation, tryCreateFormsObject) { }
    }

    public sealed class TemplateRow : ListBoxItem
    {
        public TemplateRow() { }

        public TemplateRow(InteractiveGue visual) : base(visual) { }
    }

    // ---- What must not change ----

    private sealed class CountingButton : Button
    {
        public int Lookups;

        public CountingButton(InteractiveGue visual) : base(visual) { }

        internal override void RefreshNamedChildren()
        {
            Lookups++;
            base.RefreshNamedChildren();
        }
    }

    [Fact]
    public void Reload_OnlyLooksAgainInControlsWhoseChildrenChanged()
    {
        string behavior = StandardFormsBehaviorNames.ButtonBehaviorName;
        (GraphicalUiElement screen, GraphicalUiElement visual, _) = Show<Button>(behavior, "TextInstance:Text");
        ((InteractiveGue)visual).FormsControlAsObject = null;
        CountingButton button = new CountingButton((InteractiveGue)visual);
        int lookupsAtStart = button.Lookups;

        GumProjectSave valueEdit = Project(behavior, "TextInstance:Text");
        PreviewAccuracyWorld.Std(PreviewAccuracyWorld.Component(valueEdit, "Controls/Tested"), "TextInstance", "X", 12f);
        HotReloadFormsProjects.Reload(screen, valueEdit);

        TextOf(visual).X.ShouldBe(12);
        button.Lookups.ShouldBe(lookupsAtStart);

        HotReloadFormsProjects.Reload(screen, Project(behavior, "TextInstance:Text", "Extra:Container"));

        button.Lookups.ShouldBe(lookupsAtStart + 1);
    }
}
