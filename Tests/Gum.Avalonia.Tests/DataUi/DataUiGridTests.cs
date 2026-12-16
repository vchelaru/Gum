using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using AvaloniaDataUi.Controls;
using Shouldly;
using WpfDataUi.DataTypes;
using Avalonia.Controls.Presenters;

namespace Gum.Avalonia.Tests.DataUi;

/// <summary>
/// The Avalonia grid over the neutral model: rows get the editor the registry picks, the filter and
/// empty-category hiding flow through to the view, and a refresh re-reads every row.
/// </summary>
public class DataUiGridTests
{
    private static (DataUiGrid Grid, Window Window) ShowGrid(params MemberCategory[] categories)
    {
        DataUiGrid grid = new DataUiGrid();
        grid.SetCategories(categories.ToList());
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();
        return (grid, window);
    }

    private static (DataUiGrid Grid, Window Window) ShowGridWithDefaultStyling(MemberCategory category, bool overridesIsDefaultStyling)
    {
        DataUiGrid grid = new DataUiGrid();
        DataUiGrid.SetOverridesIsDefaultStyling(grid, overridesIsDefaultStyling);
        grid.SetCategories(new List<MemberCategory> { category });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();
        return (grid, window);
    }

    private static MemberCategory Category(string name, EditorFixture fixture, params string[] propertyNames)
    {
        MemberCategory category = new MemberCategory(name);
        foreach (string propertyName in propertyNames)
        {
            category.Members.Add(fixture.Member(propertyName));
        }
        return category;
    }

    [AvaloniaFact]
    public void WidthChange_KeepsTheTopVisibleRowInPlace_WhenRowsAboveItChangeHeight()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory category = new MemberCategory("GridResizeAnchor");
        for (int i = 0; i < 40; i++)
        {
            category.Members.Add(fixture.Member(nameof(EditorFixture.Text)));
        }
        DataUiGrid grid = new DataUiGrid();
        // Each row carries a wrapping caption, so its height depends on the grid's width.
        grid.RowDecorator = editor => new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "A long caption that wraps onto more lines as the grid gets narrower.", TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                editor,
            },
        };
        grid.SetCategories(new List<MemberCategory> { category });
        Window window = new Window { Content = grid, Width = 500, Height = 400 };
        window.Show();
        window.UpdateLayout();
        ScrollViewer scrollViewer = window.GetVisualDescendantsOfType<ScrollViewer>().First();
        scrollViewer.Offset = new Vector(0, 600);
        window.UpdateLayout();
        SingleDataUiContainer anchor = grid.LiveContainers
            .Where(container => container.IsVisible)
            .OrderBy(container => container.TranslatePoint(new global::Avalonia.Point(0, 0), scrollViewer)!.Value.Y)
            .First(container => container.TranslatePoint(new global::Avalonia.Point(0, container.Bounds.Height), scrollViewer)!.Value.Y > 0);
        double topBefore = anchor.TranslatePoint(new global::Avalonia.Point(0, 0), scrollViewer)!.Value.Y;
        double extentBefore = scrollViewer.Extent.Height;

        grid.Width = 250;
        window.UpdateLayout();
        window.UpdateLayout();

        scrollViewer.Extent.Height.ShouldBeGreaterThan(extentBefore);
        double topAfter = anchor.TranslatePoint(new global::Avalonia.Point(0, 0), scrollViewer)!.Value.Y;
        topAfter.ShouldBe(topBefore, 1.0);
        window.Close();
    }

    [AvaloniaFact]
    public void Rows_GetTheEditorForTheirType()
    {
        EditorFixture fixture = new EditorFixture();
        (DataUiGrid grid, Window window) = ShowGrid(Category("GridEditors", fixture,
            nameof(EditorFixture.Text), nameof(EditorFixture.Flag), nameof(EditorFixture.Maybe), nameof(EditorFixture.Choice)));

        Dictionary<string, Type> editorByMember = grid.LiveContainers
            .ToDictionary(container => container.Member!.Name, container => container.Displayer!.GetType());

        editorByMember[nameof(EditorFixture.Text)].ShouldBe(typeof(TextBoxDisplay));
        editorByMember[nameof(EditorFixture.Flag)].ShouldBe(typeof(CheckBoxDisplay));
        editorByMember[nameof(EditorFixture.Maybe)].ShouldBe(typeof(NullableBoolDisplay));
        editorByMember[nameof(EditorFixture.Choice)].ShouldBe(typeof(ComboBoxDisplay));
        window.Close();
    }

    [AvaloniaFact]
    public void PreferredDisplayerKey_ResolvesThroughTheGridsRegistry_AndAppliesDisplayerProperties()
    {
        EditorFixture fixture = new EditorFixture();
        InstanceMember member = fixture.Member(nameof(EditorFixture.Number));
        member.PreferredDisplayer = typeof(StandardDisplayers.Slider);
        member.PropertiesToSetOnDisplayer["MaxValue"] = 5.0;
        MemberCategory category = new MemberCategory("GridPreferred");
        category.Members.Add(member);

        (DataUiGrid grid, Window window) = ShowGrid(category);

        SliderDisplay slider = grid.LiveContainers.Single().Displayer.ShouldBeOfType<SliderDisplay>();
        slider.MaxValue.ShouldBe(5.0);
        window.Close();
    }

    [AvaloniaFact]
    public void Filter_RemovesRows_AndAnEmptyCategoryHidesItsHeader()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory kept = Category("GridFilterKept", fixture, nameof(EditorFixture.Text), nameof(EditorFixture.Number));
        MemberCategory emptied = Category("GridFilterEmptied", fixture, nameof(EditorFixture.Flag));
        (DataUiGrid grid, Window window) = ShowGrid(kept, emptied);

        grid.ApplyMemberFilter(member => member.Name == nameof(EditorFixture.Text));
        window.UpdateLayout();

        grid.LiveContainers.Select(container => container.Member!.Name).ShouldBe(new[] { nameof(EditorFixture.Text) });
        emptied.IsVisible.ShouldBeFalse();
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Count(view => view.IsVisible).ShouldBe(1);
        window.Close();
    }

    [AvaloniaFact]
    public void Refresh_RereadsEveryRow()
    {
        EditorFixture fixture = new EditorFixture { Text = "before" };
        (DataUiGrid grid, Window window) = ShowGrid(Category("GridRefresh", fixture, nameof(EditorFixture.Text)));
        TextBoxDisplay display = grid.LiveContainers.Single().Displayer.ShouldBeOfType<TextBoxDisplay>();

        fixture.Text = "after";
        grid.Refresh();

        display.TextBox.Text.ShouldBe("after");
        window.Close();
    }

    [AvaloniaFact]
    public void SettingAValueThroughARow_RaisesPropertyChangeWithTheOldValue()
    {
        EditorFixture fixture = new EditorFixture { Count = 3 };
        (DataUiGrid grid, Window window) = ShowGrid(Category("GridPropertyChange", fixture, nameof(EditorFixture.Count)));
        TextBoxDisplay display = grid.LiveContainers.Single().Displayer.ShouldBeOfType<TextBoxDisplay>();
        object? oldValue = null;
        grid.PropertyChange += (_, args) => oldValue = args.OldValue;

        display.TextBox.Text = "9";
        WpfDataUi.IDataUiExtensionMethods.TrySetValueOnInstance(display);

        fixture.Count.ShouldBe(9);
        oldValue.ShouldBe(3);
        window.Close();
    }

    [AvaloniaFact]
    public void CategoryHeader_ClickCollapsesAndExpandsItsRows()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory category = Category("GridToggle", fixture, nameof(EditorFixture.Text));
        (DataUiGrid _, Window window) = ShowGrid(category);
        DataUiCategoryView view = window.GetVisualDescendantsOfType<DataUiCategoryView>().Single();
        global::Avalonia.Point header = view.Header.TranslatePoint(new global::Avalonia.Point(20, 5), window)!.Value;

        window.MouseDown(header, MouseButton.Left);
        window.MouseUp(header, MouseButton.Left);
        window.UpdateLayout();

        category.IsExpanded.ShouldBeFalse();
        view.Rows.IsVisible.ShouldBeFalse();

        window.MouseDown(header, MouseButton.Left);
        window.MouseUp(header, MouseButton.Left);
        window.UpdateLayout();

        category.IsExpanded.ShouldBeTrue();
        view.Rows.IsVisible.ShouldBeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void HideLoneCategoryHeader_HidesTheHeaderOfASingleCategory_AndKeepsItsRowsShown()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory category = Category("GridLone", fixture, nameof(EditorFixture.Text));
        category.IsExpanded = false;
        DataUiGrid grid = new DataUiGrid { HideLoneCategoryHeader = true };
        grid.SetCategories(new List<MemberCategory> { category });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();

        DataUiCategoryView view = window.GetVisualDescendantsOfType<DataUiCategoryView>().Single();

        view.Header.IsVisible.ShouldBeFalse("a lone category's header is a label for nothing");
        view.Rows.IsVisible.ShouldBeTrue("a collapsed category with no header to expand it would hide its rows for good");
        window.Close();
    }

    [AvaloniaFact]
    public void HideLoneCategoryHeader_KeepsTheHeadersOfSeveralCategories()
    {
        EditorFixture fixture = new EditorFixture();
        DataUiGrid grid = new DataUiGrid { HideLoneCategoryHeader = true };
        grid.SetCategories(new List<MemberCategory>
        {
            Category("GridFirst", fixture, nameof(EditorFixture.Text)),
            Category("GridSecond", fixture, nameof(EditorFixture.Count)),
        });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();

        window.GetVisualDescendantsOfType<DataUiCategoryView>().ShouldAllBe(view => view.Header.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void HideLoneCategoryHeader_ShowsTheHeaderAgain_WhenASecondCategoryArrives()
    {
        EditorFixture fixture = new EditorFixture();
        DataUiGrid grid = new DataUiGrid { HideLoneCategoryHeader = true };
        grid.SetCategories(new List<MemberCategory> { Category("GridOnly", fixture, nameof(EditorFixture.Text)) });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Single().Header.IsVisible.ShouldBeFalse();

        grid.SetCategories(new List<MemberCategory>
        {
            Category("GridOnly", fixture, nameof(EditorFixture.Text)),
            Category("GridOther", fixture, nameof(EditorFixture.Count)),
        });
        window.UpdateLayout();

        window.GetVisualDescendantsOfType<DataUiCategoryView>().ShouldAllBe(view => view.Header.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void CategoryHeader_UsesTheHeaderColor_OrTheGridsHeaderBrush_AndLeavesTheRowsUnpainted()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory colored = Category("GridColored", fixture, nameof(EditorFixture.Text));
        colored.HeaderColor = System.Drawing.Color.FromArgb(255, 10, 20, 30);
        MemberCategory plain = Category("GridPlain", fixture, nameof(EditorFixture.Flag));
        DataUiGrid grid = new DataUiGrid { CategoryHeaderBackground = global::Avalonia.Media.Brushes.Orange };
        grid.SetCategories(new List<MemberCategory> { colored, plain });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();

        DataUiCategoryView[] views = window.GetVisualDescendantsOfType<DataUiCategoryView>().ToArray();
        DataUiCategoryView coloredView = views.Single(view => view.DataContext == colored);
        DataUiCategoryView plainView = views.Single(view => view.DataContext == plain);

        coloredView.Header.Background.ShouldBeAssignableTo<global::Avalonia.Media.ISolidColorBrush>()!
            .Color.ShouldBe(global::Avalonia.Media.Color.FromRgb(10, 20, 30));
        plainView.Header.Background.ShouldBe(global::Avalonia.Media.Brushes.Orange);
        coloredView.Background.ShouldBeNull();
        coloredView.Rows.Background.ShouldBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void Refresh_NotifiesIsDefaultChanged_EvenWhenTheRowAlreadyHasALiveDisplayer()
    {
        EditorFixture fixture = new EditorFixture { Text = "before" };
        ToggleableDefaultMember member = new ToggleableDefaultMember(nameof(EditorFixture.Text), fixture);
        MemberCategory category = new MemberCategory("GridIsDefaultNotify");
        category.Members.Add(member);
        DataUiGrid grid = new DataUiGrid();
        grid.SetCategories(new List<MemberCategory> { category });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();
        grid.LiveContainers.Single().Member.ShouldBe(member);

        bool notifiedIsDefault = false;
        member.PropertyChanged += (_, args) => notifiedIsDefault |= args.PropertyName == nameof(InstanceMember.IsDefault);
        member.IsDefaultValue = false;
        fixture.Text = "after";

        grid.Refresh();

        notifiedIsDefault.ShouldBeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void OverridesIsDefaultStyling_LeavesDefaultValuedFieldsUntinted()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory tinted = new MemberCategory("GridDefaultTinted");
        tinted.Members.Add(new DefaultValuedMember(nameof(EditorFixture.Text), fixture));
        MemberCategory untinted = new MemberCategory("GridDefaultUntinted");
        untinted.Members.Add(new DefaultValuedMember(nameof(EditorFixture.Text), fixture));
        // Set on both grids: the head's styles turn it on for every grid in the app.
        (DataUiGrid tintingGrid, Window tintingWindow) = ShowGridWithDefaultStyling(tinted, overridesIsDefaultStyling: false);
        (DataUiGrid overridingGrid, Window overridingWindow) = ShowGridWithDefaultStyling(untinted, overridesIsDefaultStyling: true);

        TextBox tintedBox = tintingGrid.LiveContainers.Single().Displayer.ShouldBeOfType<TextBoxDisplay>().TextBox;
        TextBox untintedBox = overridingGrid.LiveContainers.Single().Displayer.ShouldBeOfType<TextBoxDisplay>().TextBox;

        tintedBox.Background.ShouldBe(DataUiValueStateBrushes.DefaultValueBackground);
        untintedBox.Background.ShouldNotBe(DataUiValueStateBrushes.DefaultValueBackground);
        tintingWindow.Close();
        overridingWindow.Close();
    }

    [AvaloniaFact]
    public void RowDecorator_FramesEachRow_AndTheStripesCanBeTurnedOff()
    {
        EditorFixture fixture = new EditorFixture();
        DataUiGrid grid = new DataUiGrid
        {
            RowDecorator = editor => new Border { Tag = "frame", Child = editor },
            AlternatesRowBackgrounds = false,
        };
        grid.SetCategories(new List<MemberCategory> { Category("GridFramed", fixture, nameof(EditorFixture.Text), nameof(EditorFixture.Flag)) });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();

        grid.LiveContainers.Count.ShouldBe(2);
        foreach (SingleDataUiContainer container in grid.LiveContainers)
        {
            container.Parent.ShouldBeOfType<Border>().Tag.ShouldBe("frame");
        }
        DataUiCategoryView view = window.GetVisualDescendantsOfType<DataUiCategoryView>().Single();
        view.Rows.ContainerFromIndex(0).ShouldBeOfType<ContentPresenter>().Background.ShouldBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void KeepsReplacedCategories_GivesACategoryShownAgainItsRows_UntilTheNextReplacement()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory first = Category("GridKeptFirst", fixture, nameof(EditorFixture.Text));
        MemberCategory second = Category("GridKeptSecond", fixture, nameof(EditorFixture.Flag));
        MemberCategory third = Category("GridKeptThird", fixture, nameof(EditorFixture.Text));
        DataUiGrid grid = new DataUiGrid { KeepsReplacedCategories = true };
        grid.SetCategories(new List<MemberCategory> { first });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();
        SingleDataUiContainer firstRow = grid.LiveContainers.Single();

        grid.SetCategories(new List<MemberCategory> { second });
        window.UpdateLayout();
        grid.LiveContainers.Single().Member.ShouldBe(second.Members.Single());
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Count(view => view.IsEffectivelyVisible).ShouldBe(1);

        grid.SetCategories(new List<MemberCategory> { first });
        window.UpdateLayout();
        grid.LiveContainers.Single().ShouldBeSameAs(firstRow);

        grid.SetCategories(new List<MemberCategory> { second });
        grid.SetCategories(new List<MemberCategory> { third });
        window.UpdateLayout();
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Select(view => view.Category)
            .ShouldBe(new[] { third, second }, ignoreOrder: true);
        window.Close();
    }

    [AvaloniaFact]
    public void KeepsReplacedCategories_ShowsTheModelsOrder_AndDropsARemovedCategory()
    {
        EditorFixture fixture = new EditorFixture();
        MemberCategory first = Category("GridOrderFirst", fixture, nameof(EditorFixture.Text));
        MemberCategory second = Category("GridOrderSecond", fixture, nameof(EditorFixture.Flag));
        DataUiGrid grid = new DataUiGrid { KeepsReplacedCategories = true };
        grid.SetCategories(new List<MemberCategory> { first, second });
        Window window = new Window { Content = grid, Width = 500, Height = 700 };
        window.Show();
        window.UpdateLayout();

        grid.SetCategories(new List<MemberCategory> { second, first });
        window.UpdateLayout();
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Select(view => view.Category).ShouldBe(new[] { second, first });

        grid.Categories.Remove(second);
        window.UpdateLayout();
        window.GetVisualDescendantsOfType<DataUiCategoryView>().Select(view => view.Category).ShouldBe(new[] { first });
        window.Close();
    }

    private sealed class DefaultValuedMember : InstanceMember
    {
        public DefaultValuedMember(string name, object instance) : base(name, instance)
        {
        }

        public override bool IsDefault
        {
            get => true;
            set { }
        }
    }

    private sealed class ToggleableDefaultMember : InstanceMember
    {
        public ToggleableDefaultMember(string name, object instance) : base(name, instance)
        {
        }

        public bool IsDefaultValue { get; set; } = true;

        public override bool IsDefault
        {
            get => IsDefaultValue;
            set { }
        }
    }
}

internal static class VisualTreeTestExtensions
{
    public static IEnumerable<T> GetVisualDescendantsOfType<T>(this global::Avalonia.Visual root) where T : global::Avalonia.Visual =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();
}
