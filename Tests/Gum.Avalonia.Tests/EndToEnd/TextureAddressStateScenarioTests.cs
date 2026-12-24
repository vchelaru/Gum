using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Graphics;
using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Picking a Texture Address in a category state stores the texture coordinates in that state and leaves the
/// Default state alone (#9537).
/// </summary>
[Trait("Category", "EndToEnd")]
public class TextureAddressStateScenarioTests
{
    private static readonly string[] Coordinates = { "TextureLeft", "TextureTop", "TextureWidth", "TextureHeight" };

    public static TheoryData<string, TextureAddress, bool> Edits
    {
        get
        {
            TheoryData<string, TextureAddress, bool> edits = new TheoryData<string, TextureAddress, bool>();
            foreach (string selected in new[] { "Front", "Front,Back", "Card" })
            {
                foreach (TextureAddress address in Enum.GetValues<TextureAddress>())
                {
                    edits.Add(selected, address, true);
                    edits.Add(selected, address, false);
                }
            }
            return edits;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void PickingAnAddressInACategoryState_StoresTheShownCoordinatesInThatStateOnly(string selected, TextureAddress address, bool defaultHasCrop)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string[] prefixes = selected == "Card" ? new[] { "" } : selected.Split(',').Select(name => name + ".").ToArray();
        ComponentSave card = BuildCard(tree, prefixes, defaultHasCrop);
        SelectInBig(tree, card, selected);
        string[] defaultBefore = Describe(Default(tree));
        string[] savedDefaultBefore = Describe(tree.Grid.ReadSaved(card).GetDefaultStateOrThrow());
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        // Through the row, because a drop-down already showing the address raises nothing when it is picked again.
        tree.Grid.Member("TextureAddress").Value = address;
        tree.Grid.Settle();

        System.Drawing.Size size = ImageHeader.GetDimensions(ExampleImage)!.Value;
        object?[] expected = address != TextureAddress.Custom ? new object?[] { null, null, null, null }
            : defaultHasCrop ? new object?[] { 3, 2, 5, 4 }
            : new object?[] { 0, 0, size.Width, size.Height };
        foreach (string prefix in prefixes)
        {
            Stored(tree, "Big", prefix + "TextureAddress").ShouldBe(address);
            Coordinates.Select(name => Stored(tree, "Big", prefix + name)).ShouldBe(expected);
            // Every state of a category sets what one of them sets; the others keep showing the default.
            Coordinates.Select(name => Stored(tree, "Small", prefix + name) != null).ShouldAllBe(isSet => isSet == (address == TextureAddress.Custom));
        }
        Describe(Default(tree)).ShouldBe(defaultBefore);
        Describe(tree.Grid.ReadSaved(card).GetDefaultStateOrThrow()).ShouldBe(savedDefaultBefore);

        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(filesAfter, "redo writes what the edit wrote");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("Front")]
    [InlineData("Front,Back")]
    public void AnAnimationChainFileInACategoryState_MakesTheAddressCustomThroughoutTheCategory(string selected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string[] prefixes = selected.Split(',').Select(name => name + ".").ToArray();
        ComponentSave card = BuildCard(tree, prefixes, defaultHasCrop: false);
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Walk.achx"),
            "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");
        SelectInBig(tree, card, selected);
        string[] defaultBefore = Describe(Default(tree));
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        tree.Grid.TypeAndEnter("SourceFile", "Walk.achx");

        foreach (string prefix in prefixes)
        {
            Stored(tree, "Big", prefix + "TextureAddress").ShouldBe(TextureAddress.Custom);
            Stored(tree, "Small", prefix + "TextureAddress").ShouldBe(TextureAddress.EntireTexture);
        }
        Describe(Default(tree)).ShouldBe(defaultBefore);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(filesAfter, "redo writes what the edit wrote");
    }

    [AvaloniaFact]
    public void PickingCustomAgainInACategoryState_StartsFromTheWholeTextureThatWasShown()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildCard(tree, new[] { "Front." }, defaultHasCrop: true);
        SelectInBig(tree, card, "Front");
        tree.Grid.Member("TextureAddress").Value = TextureAddress.Custom;
        tree.Grid.Settle();
        tree.Grid.TypeAndEnter("TextureLeft", "7");

        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.EntireTexture));
        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.Custom));

        System.Drawing.Size size = ImageHeader.GetDimensions(ExampleImage)!.Value;
        Coordinates.Select(name => Stored(tree, "Big", "Front." + name)).ShouldBe(new object?[] { 0, 0, size.Width, size.Height });
        Stored(tree, "Default", "Front.TextureLeft").ShouldBe(3);
    }

    [Theory]
    [NeedsDisplay]
    [InlineData("Big", "Front", TextureAddress.EntireTexture, null, new[] { 0, 0, 24, 24 })]
    [InlineData("Big", "Card", TextureAddress.EntireTexture, null, new[] { 0, 0, 24, 24 })]
    [InlineData("Big", "Front", TextureAddress.DimensionsBased, null, new[] { 3, 2, 24, 24 })]
    [InlineData("Big", "Front,Back", TextureAddress.DimensionsBased, null, new[] { 3, 2, 24, 24 })]
    [InlineData("Big", "Card", TextureAddress.DimensionsBased, null, new[] { 3, 2, 24, 24 })]
    [InlineData("Big", "Front", TextureAddress.DimensionsBased, 60f, new[] { 3, 2, 30, 24 })]
    [InlineData("Default", "Front", TextureAddress.DimensionsBased, 60f, new[] { 3, 2, 30, 24 })]
    public void PickingCustom_StartsFromTheAreaThatWasShown_NotFromAnOldCrop(string editedState, string selected, TextureAddress shownBefore, float? width, int[] expected)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            string[] prefixes = selected == "Card" ? new[] { "" } : selected.Split(',').Select(name => name + ".").ToArray();
            ComponentSave card = BuildCard(tree, prefixes, defaultHasCrop: true);
            using (tree.UndoManager.RequestLock(card))
            {
                StateSave state = card.GetDefaultStateOrThrow();
                foreach (string prefix in prefixes)
                {
                    state.SetValue(prefix + "TextureAddress", shownBefore, "TextureAddress");
                    if (width != null)
                    {
                        state.SetValue(prefix + "Width", width.Value, "float");
                        state.SetValue(prefix + "WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
                        state.SetValue(prefix + "TextureWidthScale", 2f, "float");
                    }
                }
            }
            tree.SaveAll();
            SelectInBig(tree, card, selected);
            tree.Grid.Select(card.AllStates.Single(state => state.Name == editedState));
            canvas.Frame();
            float[] sizeBefore = Sizes(canvas, card, prefixes);

            tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.Custom));
            canvas.Frame();

            foreach (string prefix in prefixes)
            {
                Coordinates.Select(name => Stored(tree, editedState, prefix + name)).ShouldBe(expected.Cast<object?>());
            }
            Sizes(canvas, card, prefixes).ShouldBe(sizeBefore);
        });
    }

    [Fact]
    [NeedsDisplay]
    public void PickingCustom_StartsFromTheAreaThatWasShown_ForAnInstanceTheCanvasDoesNotShow()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave card = BuildCard(tree, new[] { "Front." }, defaultHasCrop: true);
            ComponentSave other = tree.Project.AddComponent("Other");
            tree.Project.AddInstance(other, "Side", "Sprite");
            foreach ((ComponentSave owner, string prefix, float width) in new[] { (card, "Front.", 60f), (other, "Side.", 80f) })
            {
                using IDisposable undoLock = tree.UndoManager.RequestLock(owner);
                StateSave state = owner.GetDefaultStateOrThrow();
                state.SetValue(prefix + "SourceFile", "Hero.png", "string");
                state.SetValue(prefix + "TextureAddress", TextureAddress.DimensionsBased, "TextureAddress");
                state.SetValue(prefix + "Width", width, "float");
                state.SetValue(prefix + "WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
            }
            tree.SaveAll();
            tree.Click(tree.NodeFor(card));
            tree.Click(tree.NodeFor(card.GetInstance("Front")!));
            tree.Click(tree.NodeFor(other.GetInstance("Side")!), RawInputModifiers.Control);
            canvas.Frame();

            tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.Custom));

            VariableGridHarness.StoredValue(card, "Front.TextureWidth").ShouldBe(60);
            VariableGridHarness.StoredValue(other, "Side.TextureWidth").ShouldBe(80);
        });
    }

    [Theory]
    [NeedsDisplay]
    [InlineData("Big", "Front")]
    [InlineData("Big", "Front,Back")]
    [InlineData("Big", "Card")]
    [InlineData("Default", "Front")]
    public void MakeDefault_ShowsTheInheritedCropAgain_AndStoresNoCoordinates(string editedState, string selected)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            string[] prefixes = selected == "Card" ? new[] { "" } : selected.Split(',').Select(name => name + ".").ToArray();
            // In a category state the crop comes from Default, in Default from the component the instance is of.
            ComponentSave card = BuildCard(tree, editedState == "Default" ? new[] { "" } : prefixes, defaultHasCrop: true);
            if (editedState == "Default")
            {
                ComponentSave holder = tree.Project.AddComponent("Holder");
                tree.Project.AddInstance(holder, "Front", "Card");
                tree.SaveAll();
                card = holder;
                tree.Click(tree.NodeFor(card));
                tree.Click(tree.NodeFor(card.GetInstance("Front")!));
            }
            else
            {
                SelectInBig(tree, card, selected);
            }
            canvas.Frame();
            tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.EntireTexture));

            tree.Grid.PickRowMenuItem("TextureAddress", "Make Default");
            canvas.Frame();

            foreach (string prefix in prefixes)
            {
                Coordinates.Select(name => Stored(tree, editedState, prefix + name)).ShouldAllBe(value => value == null);
                Gum.Wireframe.GraphicalUiElement visual = Visual(canvas, card, prefix);
                visual.TextureAddress.ShouldBe(TextureAddress.Custom);
                new[] { visual.TextureLeft, visual.TextureTop, visual.TextureWidth, visual.TextureHeight }.ShouldBe(new[] { 3, 2, 5, 4 });
            }
        });
    }

    private static Gum.Wireframe.GraphicalUiElement Visual(CanvasHarness canvas, ComponentSave card, string prefix) =>
        prefix == ""
            ? canvas.Wireframe.GetRepresentation(card)!
            : canvas.Wireframe.GetRepresentation(card.GetInstance(prefix.TrimEnd('.'))!)!;

    private static float[] Sizes(CanvasHarness canvas, ComponentSave card, string[] prefixes) =>
        prefixes.Select(prefix => Visual(canvas, card, prefix))
            .SelectMany(visual => new[] { visual.AbsoluteWidth, visual.AbsoluteHeight })
            .ToArray();

    [AvaloniaFact]
    public void PickingCustomInTheDefaultState_FillsInTheWholeTexture_AndKeepsAnExposedName()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildCard(tree, new[] { "Front." }, defaultHasCrop: true);
        card.GetDefaultStateOrThrow().GetVariableSave("Front.TextureLeft")!.ExposedAsName = "Crop";
        tree.SaveAll();
        tree.Click(tree.NodeFor(card));
        tree.Click(tree.NodeFor(card.GetInstance("Front")!));
        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.EntireTexture));

        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.Custom));

        System.Drawing.Size size = ImageHeader.GetDimensions(ExampleImage)!.Value;
        Coordinates.Select(name => Stored(tree, "Default", "Front." + name)).ShouldBe(new object?[] { 0, 0, size.Width, size.Height });
        Default(tree).GetVariableSave("Front.TextureLeft")!.ExposedAsName.ShouldBe("Crop");
    }

    [AvaloniaFact]
    public void MakeDefaultInACategoryState_IsOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = BuildCard(tree, new[] { "Front." }, defaultHasCrop: true);
        SelectInBig(tree, card, "Front");
        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.EntireTexture));
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        tree.Grid.PickRowMenuItem("TextureAddress", "Make Default");

        Stored(tree, "Big", "Front.TextureAddress").ShouldBe(TextureAddress.Custom);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
    }

    private static string ExampleImage => Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png");

    // Card (a Sprite) holds the sprites Front and Back, and the category Size with the states Big and Small.
    private static ComponentSave BuildCard(ProjectTreeHarness tree, string[] prefixes, bool defaultHasCrop)
    {
        File.Copy(ExampleImage, Path.Combine(tree.Project.ProjectFolder, "Hero.png"));
        ComponentSave card = tree.Project.AddComponent("Card", "Sprite");
        tree.Project.AddInstance(card, "Front", "Sprite");
        tree.Project.AddInstance(card, "Back", "Sprite");
        StateSaveCategory category = tree.Project.AddCategory(card, "Size");
        tree.Project.AddState(card, category, "Big");
        tree.Project.AddState(card, category, "Small");
        using (tree.UndoManager.RequestLock(card))
        {
            StateSave state = card.GetDefaultStateOrThrow();
            foreach (string prefix in prefixes)
            {
                state.SetValue(prefix + "SourceFile", "Hero.png", "string");
                if (defaultHasCrop)
                {
                    state.SetValue(prefix + "TextureAddress", TextureAddress.Custom, "TextureAddress");
                    state.SetValue(prefix + "TextureLeft", 3, "int");
                    state.SetValue(prefix + "TextureTop", 2, "int");
                    state.SetValue(prefix + "TextureWidth", 5, "int");
                    state.SetValue(prefix + "TextureHeight", 4, "int");
                }
            }
        }
        tree.SaveAll();
        _ = tree.Grid;
        return card;
    }

    private static void SelectInBig(ProjectTreeHarness tree, ComponentSave card, string selected)
    {
        tree.Click(tree.NodeFor(card));
        RawInputModifiers modifiers = RawInputModifiers.None;
        foreach (string name in selected.Split(',').Where(name => name != "Card"))
        {
            tree.Click(tree.NodeFor(card.GetInstance(name)!), modifiers);
            modifiers = RawInputModifiers.Control;
        }
        tree.Grid.Select(card.Categories.Single().States.Single(state => state.Name == "Big"));
    }

    private static StateSave Default(ProjectTreeHarness tree) => tree.SelectedState.SelectedElement!.GetDefaultStateOrThrow();

    private static object? Stored(ProjectTreeHarness tree, string state, string variable) =>
        VariableGridHarness.StoredValue(tree.SelectedState.SelectedElement!, variable,
            tree.SelectedState.SelectedElement!.AllStates.Single(item => item.Name == state));

    private static string[] Describe(StateSave state) =>
        state.Variables.Select(variable => $"{variable.Name}={variable.Value} set={variable.SetsValue}").Order().ToArray();
}
