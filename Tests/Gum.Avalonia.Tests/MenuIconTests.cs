using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Animations;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Menus;
using Gum.ToolStates;
using Gum.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using WpfDataUi;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Every menu-bar and right-click item shows an icon. Items left without one on purpose are the
/// top-level menu-bar headers (no menu bar draws icons there), checkable items (their check takes
/// the icon column), and the data-driven lists named in <see cref="IsExcluded"/>.
/// </summary>
public class MenuIconTests
{
    [AvaloniaFact]
    public void EveryIconKey_ResolvesToAnIcon()
    {
        foreach (System.Reflection.FieldInfo field in typeof(ContextMenuIconKeys).GetFields())
        {
            string key = (string)field.GetValue(null)!;
            AvaloniaContextMenus.CreateIcon(key, AvaloniaContextMenus.DefaultIconSize).ShouldNotBeNull(field.Name);
        }
    }

    [AvaloniaFact]
    public void MainMenu_EveryItemHasAnIcon_InTheWindowAndOnTheMacMenuBar()
    {
        MenuModel model = TestAppBuilder.Services.GetRequiredService<StandardMenuModelBuilder>().Model;
        List<MenuItemModel> items = model.TopLevelItems.SelectMany(top => Descendants(top.Items)).ToList();
        items.ShouldNotBeEmpty();
        items.Where(item => item.IconKey == null).Select(item => item.Header).ShouldBeEmpty();

        Menu menu = AvaloniaMenuBuilder.Build(model);
        List<MenuItem> rendered = menu.Items.OfType<MenuItem>().SelectMany(DescendantsBelow).ToList();
        rendered.Where(item => item.Icon == null && item.ToggleType == MenuItemToggleType.None).Select(item => item.Header?.ToString())
            .ShouldBeEmpty();

        NativeMenu native = AvaloniaNativeMenuBuilder.Build(model);
        List<NativeMenuItem> nativeItems = native.Items.OfType<NativeMenuItem>().SelectMany(top => NativeDescendants(top)).ToList();
        nativeItems.Where(item => item is not NativeMenuItemSeparator && item.Icon == null).Select(item => item.Header).ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void PluginMenuEntry_TakesAnIcon()
    {
        MenuModel model = new MenuModel();
        MenuItemModel item = model.AddMenuItem(new[] { "Tools", "Thing" });
        item.IconKey = ContextMenuIconKeys.Settings;

        Menu menu = AvaloniaMenuBuilder.Build(model);
        MenuItem thing = menu.Items.OfType<MenuItem>().Single().Items.OfType<MenuItem>().Single();
        thing.Icon.ShouldNotBeNull();

        item.IconKey = null;
        thing.Icon.ShouldBeNull();
    }

    [AvaloniaFact]
    public void ElementTreeMenus_EveryItemHasAnIcon()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddScreen("Title");
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        tree.SaveAll();

        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        Gum.DataTypes.Behaviors.BehaviorSave behavior = tree.Project.Project.Behaviors.Single();

        tree.Click(tree.NodeFor(label));
        TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>().OnCopy(CopyType.InstanceOrElement);

        foreach (Gum.Managers.GumTreeNode node in new[]
        {
            tree.NodeFor(label), tree.NodeFor(button), tree.RootNode("Screens"), tree.RootNode("Components"),
            tree.RootNode("Behaviors"), tree.NodeFor(behavior),
        })
        {
            tree.RightClick(node);
            MissingIcons(tree.View.ContextMenu).ShouldBeEmpty(node.Text);
            tree.View.ContextMenu.Close();
        }
    }

    [AvaloniaFact]
    public void StatesTreeMenus_EveryItemHasAnIcon()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        StateSaveCategory look = tree.Project.AddCategory(button, "Look");
        tree.Project.AddState(button, look, "Big");
        tree.Project.AddState(button, look, "Small");
        tree.Project.AddState(button, tree.Project.AddCategory(button, "Other"), "On");
        tree.Click(tree.NodeFor(button));

        tree.States.RightClick(tree.States.ItemFor("Look", "Small"));
        MissingIcons(tree.States.Tree.ContextMenu!).ShouldBeEmpty("state");
        tree.States.Tree.ContextMenu!.Close();

        tree.States.RightClick(tree.States.ItemFor("Look"));
        MissingIcons(tree.States.Tree.ContextMenu!).ShouldBeEmpty("category");
        tree.States.Tree.ContextMenu!.Close();
    }

    [AvaloniaFact]
    public void CanvasMenu_EveryItemHasAnIcon()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        tree.Project.AddInstance(button, "Background", "Rectangle");
        tree.SaveAll();
        tree.Click(tree.NodeFor(label));

        RightClickViewModel viewModel = ActivatorUtilities.CreateInstance<RightClickViewModel>(TestAppBuilder.Services, Gum.Managers.ObjectFinder.Self);
        MissingIcons(viewModel.GetMenuItems()).ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void AnimationMenus_EveryItemHasAnIcon()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave component = editor.AddComponent("Button", "Look", "Pressed");
        editor.Select(component);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe("Look/Pressed");

        MissingIcons(editor.ViewModel.AnimationRightClickItems).ShouldBeEmpty("animation list");
        MissingIcons(editor.ViewModel.AnimationStateRightClickItems).ShouldBeEmpty("keyframes");
    }

    [AvaloniaFact]
    public void VariableRowAndCategoryMenus_EveryItemHasAnIcon()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);

        List<string> missing = new List<string>();
        foreach (MemberCategory category in grid.Grid.Categories)
        {
            missing.AddRange(category.ContextMenuItems.Where(item => item.IconKey == null).Select(item => $"{category.Name}: {item.Header}"));
            foreach (InstanceMember member in category.Members)
            {
                missing.AddRange(member.ContextMenuEvents.Keys.Where(header => !member.ContextMenuIcons.ContainsKey(header))
                    .Select(header => $"{member.Name}: {header}"));
            }
        }
        missing.ShouldBeEmpty();
        IDataUiExtensionMethods.MakeDefaultIconKey.ShouldBe(ContextMenuIconKeys.ResetToDefault);
    }

    [AvaloniaFact]
    public void ProjectTitleMenu_EveryItemHasAnIcon()
    {
        List<ContextMenuItemViewModel> items = ProjectTitleContextMenuBuilder.Build("/made/up/Project.gumx",
            TestAppBuilder.Services.GetRequiredService<Gum.Services.IFileSystemRevealService>(),
            TestAppBuilder.Services.GetRequiredService<Gum.Services.IClipboardService>());
        MissingIcons(items).ShouldBeEmpty();
    }

    // Lists built from project data, which carry their own marker or none: the States tree's color
    // rows (a color dot and check mark), and the canvas's Move In Front Of targets (instance names).
    private static bool IsExcluded(MenuItem item) =>
        item.Parent is MenuItem { Header: "Color" } ||
        item.Parent is MenuItem { Header: "Move In Front Of" };

    private static List<string> MissingIcons(IReadOnlyList<ContextMenuItemViewModel> items)
    {
        ContextMenu menu = new ContextMenu();
        AvaloniaContextMenus.Populate(menu, items);
        return MissingIcons(menu);
    }

    private static List<string> MissingIcons(ContextMenu menu) =>
        menu.Items.OfType<MenuItem>().SelectMany(Descendants)
            .Where(item => item.Icon == null && !IsExcluded(item))
            .Select(item => item.Header?.ToString() ?? "")
            .ToList();

    private static IEnumerable<MenuItem> Descendants(MenuItem item) =>
        new[] { item }.Concat(item.Items.OfType<MenuItem>().SelectMany(Descendants));

    // Under a top-level menu; the top-level headers themselves are not included.
    private static IEnumerable<MenuItem> DescendantsBelow(MenuItem top) => top.Items.OfType<MenuItem>().SelectMany(Descendants);

    private static IEnumerable<MenuItemModel> Descendants(IEnumerable<MenuItemModel> items) =>
        items.Where(item => !item.IsSeparator && !item.IsCheckable)
            .SelectMany(item => new[] { item }.Concat(Descendants(item.Items)));

    private static IEnumerable<NativeMenuItem> NativeDescendants(NativeMenuItem item) =>
        item.Menu?.Items.OfType<NativeMenuItem>().SelectMany(child => new[] { child }.Concat(NativeDescendants(child)))
        ?? Enumerable.Empty<NativeMenuItem>();
}
