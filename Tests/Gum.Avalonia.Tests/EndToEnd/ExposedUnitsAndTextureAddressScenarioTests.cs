using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Changing an exposed units or Texture Address variable on an instance of the component gives the same picture as
/// changing the variable behind it, and stores what follows from it under the exposed names on that instance (#9552).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ExposedUnitsAndTextureAddressScenarioTests
{
    private static readonly string[] Values = { "X", "Y", "Width", "Height" };
    private static readonly string[] Coordinates = { "TextureLeft", "TextureTop", "TextureWidth", "TextureHeight" };

    private static readonly (string Variable, object Unit)[] UnitChanges =
    {
        ("XUnits", PositionUnitType.PixelsFromRight),
        ("YUnits", PositionUnitType.PixelsFromBottom),
        ("WidthUnits", DimensionUnitType.PercentageOfParent),
        ("HeightUnits", DimensionUnitType.RelativeToParent),
    };

    [Theory]
    [InlineData("Default", "Front", 1)]
    [InlineData("Default", "Front,Back", 1)]
    [InlineData("Default", "Front", 2)]
    [InlineData("Big", "Front", 1)]
    [InlineData("Big", "Front", 2)]
    [InlineData("Big", "Front,Back", 2)]
    public void ChangingExposedUnits_KeepsTheObjectInPlace(string editedState, string selected, int levels)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, levels, selected, "Container", UnitChanges.Select(change => change.Variable).Concat(Values));
            scene.Select(editedState);
            float[] placeBefore = scene.Places();
            string[] componentsBefore = scene.DescribeComponents();
            string[] defaultBefore = Describe(scene.Card.GetDefaultStateOrThrow());

            foreach ((string variable, object unit) in UnitChanges)
            {
                scene.EditAsOneUndoStep(variable, unit);

                scene.Places().ShouldBe(placeBefore, tolerance: 0.01, $"after changing {variable}");
            }

            // The inner instance's parent is the 200 by 100 Badge, not the 400 by 300 Card.
            foreach (string instance in scene.InstanceNames)
            {
                Values.Select(value => scene.Stored(editedState, $"{instance}.{scene.Exposed(value)}"))
                    .ShouldBe(new object?[] { 30f - 200f, 20f - 100f, 60f * 100f / 200f, 50f - 100f });
                Values.Select(value => scene.Stored(editedState, $"{instance}.{value}")).ShouldAllBe(value => value == null);
            }
            scene.DescribeComponents().ShouldBe(componentsBefore);
            if (editedState != "Default")
            {
                Describe(scene.Card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore);
                Values.Select(value => scene.Stored("Small", $"Front.{scene.Exposed(value)}")).ShouldBe(new object?[] { 30f, 20f, 60f, 50f });
            }
            canvas.AssertOracles();
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ChangingExposedUnits_StoresOnlyTheUnits_WhenTheValueIsNotExposed(int levels)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, levels, "Front", "Container", UnitChanges.Select(change => change.Variable));
            scene.Select("Default");
            string[] componentsBefore = scene.DescribeComponents();
            string[] cardBefore = Describe(scene.Card.GetDefaultStateOrThrow());

            scene.EditAsOneUndoStep("WidthUnits", DimensionUnitType.PercentageOfParent);

            Describe(scene.Card.GetDefaultStateOrThrow()).ShouldBe(
                cardBefore.Append($"Front.{scene.Exposed("WidthUnits")}={DimensionUnitType.PercentageOfParent}").Order());
            scene.DescribeComponents().ShouldBe(componentsBefore);
        });
    }

    [Fact]
    public void ChangingExposedUnits_ConvertsTheValueOfTheComponentStateTheInstanceIsIn()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Container", new[] { "Width", "WidthUnits" });
            StateSaveCategory looks = canvas.Project.AddCategory(scene.Badge, "Looks");
            StateSave wide = canvas.Project.AddState(scene.Badge, looks, "Wide");
            using (canvas.Tree.UndoManager.RequestLock(scene.Badge))
            {
                wide.SetValue("Content.Width", 100f, "float");
                wide.GetVariableSave("Content.Width")!.ExposedAsName = "CWidth";
            }
            using (canvas.Tree.UndoManager.RequestLock(scene.Card))
            {
                scene.Card.GetDefaultStateOrThrow().SetValue("Front.LooksState", "Wide", "Looks");
            }
            canvas.Tree.SaveAll();
            scene.Select("Default");
            scene.Places()[2].ShouldBe(100f);

            scene.EditAsOneUndoStep("WidthUnits", DimensionUnitType.PercentageOfParent);

            scene.Places()[2].ShouldBe(100f, 0.01f);
            scene.Stored("Default", "Front.CWidth").ShouldBe(50f);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingExposedUnits_ConvertsTheValueOfAStatePickedThroughAnotherExposedVariable(bool isPickedByAnOuterState)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 2, "Front", "Container", new[] { "X", "XUnits", "Width", "WidthUnits" });
            scene.PickWideThroughOuter(isPickedByAnOuterState, ("X", 7f, "float"), ("Width", 44f, "float"));
            scene.Select("Default");
            float[] placeBefore = scene.Places();
            placeBefore.ShouldBe(new[] { 7f, 20f, 44f, 50f });

            scene.EditAsOneUndoStep("WidthUnits", DimensionUnitType.PercentageOfParent);
            scene.Places().ShouldBe(placeBefore, tolerance: 0.01);
            scene.EditAsOneUndoStep("XUnits", PositionUnitType.PixelsFromRight);
            scene.Places().ShouldBe(placeBefore, tolerance: 0.01);

            scene.Stored("Default", "Front.OCWidth").ShouldBe(22f);
            scene.Stored("Default", "Front.OCX").ShouldBe(7f - 200f);
        });
    }

    [Fact]
    public void PickingCustomForAnExposedAddress_StartsFromTheAreaOfAStatePickedThroughAnotherExposedVariable()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 2, "Front", "Sprite", Coordinates.Append("TextureAddress"));
            scene.SetOnContent("TextureAddress", TextureAddress.DimensionsBased, "TextureAddress");
            scene.PickWideThroughOuter(isPickedByAnOuterState: false, ("TextureLeft", 7, "int"));
            scene.Select("Default");

            scene.EditAsOneUndoStep("TextureAddress", TextureAddress.Custom);

            scene.SourceArea("Front").ShouldBe(new System.Drawing.Rectangle(7, 0, 60, 50));
        });
    }

    [Fact]
    public void ChangingExposedUnits_ConvertsAValueSetByAReference()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Container", new[] { "Width", "WidthUnits" });
            scene.Select("Default");
            canvas.Tree.Grid.TypeLinesAndApply("VariableReferences", "CWidth = Front.Height");
            canvas.Frame();
            scene.Places()[2].ShouldBe(100f);

            scene.Edit("WidthUnits", DimensionUnitType.PercentageOfParent);

            // The reference keeps setting the number, as it does for a variable that is not exposed.
            scene.Stored("Default", "Front.CWidth").ShouldBe(100f);
        });
    }

    [Theory]
    [InlineData("Front", "Side")]
    [InlineData("Side", "Front")]
    public void ChangingExposedUnits_ConvertsEachInstance_WhenTheSelectionSpansElements(string first, string second)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 2, "Front", "Container", new[] { "Width", "WidthUnits" });
            ComponentSave other = canvas.Project.AddComponent("Other");
            canvas.Project.AddInstance(other, "Side", "Outer");
            scene.PickWideThroughOuter(isPickedByAnOuterState: false, ("Width", 44f, "float"));
            canvas.Tree.SaveAll();
            InstanceSave Find(string name) => scene.Card.GetInstance(name) ?? other.GetInstance(name)!;
            canvas.Tree.Click(canvas.Tree.NodeFor(Find(first).ParentContainer!));
            canvas.Tree.Click(canvas.Tree.NodeFor(Find(first)));
            canvas.Tree.Click(canvas.Tree.NodeFor(Find(second)), RawInputModifiers.Control);
            canvas.Frame();

            scene.Edit("WidthUnits", DimensionUnitType.PercentageOfParent);

            VariableGridHarness.StoredValue(scene.Card, "Front.OCWidth").ShouldBe(22f);
            VariableGridHarness.StoredValue(other, "Side.OCWidth").ShouldBe(30f);
        });
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("Big")]
    public void ChangingUnitsOnAComponentThatInheritsTheExposure_KeepsTheObjectInPlace(string editedState)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Container", new[] { "Width", "WidthUnits" });
            ComponentSave derived = canvas.Project.AddComponent("Derived", "Badge");
            using (canvas.Tree.UndoManager.RequestLock(derived))
            {
                derived.Instances.Add(new InstanceSave { Name = "Content", BaseType = "Container", DefinedByBase = true, ParentContainer = derived });
            }
            StateSaveCategory category = canvas.Project.AddCategory(derived, "Size");
            canvas.Project.AddState(derived, category, "Big");
            canvas.Tree.SaveAll();
            scene.Select("Default"); // so that selecting the new component draws it with its instance
            canvas.Tree.Click(canvas.Tree.NodeFor(derived));
            canvas.Tree.Grid.Select(derived.AllStates.Single(state => state.Name == editedState));
            canvas.Frame();
            float ContentWidth() => canvas.Wireframe.GetRepresentation(
                canvas.Tree.SelectedState.SelectedElement!.GetInstance("Content")!)!.AbsoluteWidth;
            ContentWidth().ShouldBe(60f);
            string[] componentsBefore = scene.DescribeComponents();
            ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

            scene.Edit("WidthUnits", DimensionUnitType.PercentageOfParent);

            ContentWidth().ShouldBe(60f, 0.01f);
            scene.DescribeComponents().ShouldBe(componentsBefore);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            canvas.Tree.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MakeDefaultOnExposedUnits_StoresNoNewValue(bool isValueStored)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Container", new[] { "Width", "WidthUnits" });
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = isValueStored;
            scene.Select("Default");
            scene.Edit("WidthUnits", DimensionUnitType.PercentageOfParent);
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;

            canvas.Tree.Grid.PickRowMenuItem("CWidthUnits", "Make Default");
            canvas.Frame();

            // A stored number is rewritten for the unit that is back, so the object stays; an inherited one is left alone.
            scene.Stored("Default", "Front.CWidth").ShouldBe(isValueStored ? 60f : null);
            scene.Places()[2].ShouldBe(60f, 0.01f);
        });
    }

    [Fact]
    public void AnExposedName_IsNotTakenForTheVariableItIsSpelledLike()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Container", new[] { "Width", "WidthUnits" },
                name => name == "WidthUnits" ? "TextureAddress" : "C" + name);
            scene.Select("Default");

            scene.EditAsOneUndoStep("WidthUnits", DimensionUnitType.PercentageOfParent);

            Describe(scene.Card.GetDefaultStateOrThrow()).Where(line => line.StartsWith("Front.")).ShouldBe(new[]
            {
                "Front.CWidth=30", $"Front.TextureAddress={DimensionUnitType.PercentageOfParent}",
            }, ignoreOrder: true);
        });
    }

    [Theory]
    [InlineData("Default", "Front", 1, TextureAddress.EntireTexture, new[] { 0, 0, 24, 24 })]
    [InlineData("Default", "Front,Back", 2, TextureAddress.EntireTexture, new[] { 0, 0, 24, 24 })]
    [InlineData("Big", "Front", 1, TextureAddress.EntireTexture, new[] { 0, 0, 24, 24 })]
    [InlineData("Big", "Front,Back", 2, TextureAddress.EntireTexture, new[] { 0, 0, 24, 24 })]
    // The 60 by 50 sprite at a texture scale of 1 shows an area of its own size.
    [InlineData("Default", "Front", 1, TextureAddress.DimensionsBased, new[] { 3, 2, 60, 50 })]
    [InlineData("Big", "Front", 2, TextureAddress.DimensionsBased, new[] { 3, 2, 60, 50 })]
    public void PickingCustomForAnExposedAddress_StoresTheShownAreaUnderTheExposedNames(string editedState, string selected,
        int levels, TextureAddress shownBefore, int[] expected)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, levels, selected, "Sprite", Coordinates.Append("TextureAddress"));
            scene.SetOnContent("TextureAddress", shownBefore, "TextureAddress");
            scene.SetOnContent("TextureLeft", 3, "int");
            scene.SetOnContent("TextureTop", 2, "int");
            scene.Select(editedState);
            string[] componentsBefore = scene.DescribeComponents();
            string[] defaultBefore = Describe(scene.Card.GetDefaultStateOrThrow());

            scene.EditAsOneUndoStep("TextureAddress", TextureAddress.Custom);

            foreach (string instance in scene.InstanceNames)
            {
                Coordinates.Select(name => scene.Stored(editedState, $"{instance}.{scene.Exposed(name)}")).ShouldBe(expected.Cast<object?>());
                Coordinates.Select(name => scene.Stored(editedState, $"{instance}.{name}")).ShouldAllBe(value => value == null);
                scene.SourceArea(instance).ShouldBe(new System.Drawing.Rectangle(expected[0], expected[1], expected[2], expected[3]));
            }
            canvas.Tree.Grid.Member(scene.Exposed("TextureWidth")).Value.ShouldBe(expected[2]);
            scene.DescribeComponents().ShouldBe(componentsBefore);
            if (editedState != "Default")
            {
                Describe(scene.Card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore);
            }
            canvas.AssertOracles();
        });
    }

    [Theory]
    [InlineData("", 0, 0, false)]
    [InlineData("TextureLeft,TextureTop", 0, 0, false)]
    [InlineData("TextureLeft,TextureTop", 5, 4, false)]
    // The component's own size is the size that showed.
    [InlineData("TextureLeft,TextureTop", 24, 24, true)]
    [InlineData("TextureWidth,TextureHeight", 0, 0, true)]
    public void PickingCustomForAnExposedAddress_StoresAPartOfTheAreaOnlyWhenTheRestIsRight(string exposedCoordinates,
        int componentWidth, int componentHeight, bool isStored)
    {
        OnCanvas(canvas =>
        {
            string[] exposed = exposedCoordinates.Split(',', StringSplitOptions.RemoveEmptyEntries);
            Scene scene = new Scene(canvas, 1, "Front", "Sprite", exposed.Append("TextureAddress"));
            scene.SetOnContent("TextureWidth", componentWidth, "int");
            scene.SetOnContent("TextureHeight", componentHeight, "int");
            scene.Select("Default");

            scene.EditAsOneUndoStep("TextureAddress", TextureAddress.Custom);

            Describe(scene.Card.GetDefaultStateOrThrow()).Count(line => line.StartsWith("Front.CTexture"))
                .ShouldBe(isStored ? 3 : 1);
            scene.SourceArea("Front").ShouldBe(isStored
                ? new System.Drawing.Rectangle(0, 0, 24, 24)
                : new System.Drawing.Rectangle(0, 0, componentWidth, componentHeight));
        });
    }

    [Fact]
    public void MakeDefaultOnAnExposedAddress_StoresNoCoordinates()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, 1, "Front", "Sprite", Coordinates.Append("TextureAddress"));
            scene.SetOnContent("TextureAddress", TextureAddress.Custom, "TextureAddress");
            scene.SetOnContent("TextureWidth", 5, "int");
            scene.SetOnContent("TextureHeight", 4, "int");
            scene.Select("Default");
            scene.Edit("TextureAddress", TextureAddress.EntireTexture);

            canvas.Tree.Grid.PickRowMenuItem("CTextureAddress", "Make Default");
            canvas.Frame();

            Describe(scene.Card.GetDefaultStateOrThrow()).ShouldNotContain(line => line.StartsWith("Front.C"));
            scene.SourceArea("Front").ShouldBe(new System.Drawing.Rectangle(0, 0, 5, 4));
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnAnimationChainInAnExposedFile_MakesTheExposedAddressCustom(int levels)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, levels, "Front", "Sprite", new[] { "SourceFile", "TextureAddress" });
            File.WriteAllText(Path.Combine(canvas.Project.ProjectFolder, "Walk.achx"),
                "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");
            scene.Select("Default");

            scene.EditAsOneUndoStep("SourceFile", "Walk.achx");

            scene.Stored("Default", $"Front.{scene.Exposed("TextureAddress")}").ShouldBe(TextureAddress.Custom);
            scene.Stored("Default", "Front.TextureAddress").ShouldBeNull();
        });
    }

    private static void OnCanvas(Action<CanvasHarness> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            scenario(canvas);
        });
    }

    private static string[] Describe(StateSave state) =>
        state.Variables.Where(variable => variable.SetsValue).Select(variable => $"{variable.Name}={variable.Value}").Order().ToArray();

    /// <summary>
    /// Card (400 by 300) holds the instances. Badge (200 by 100) holds Content at 30, 20 with a size of 60 by 50 and
    /// exposes its variables as C-names. With two levels the instances are of Outer (250 by 120), which holds the
    /// Badge Mid and exposes the C-names as OC-names.
    /// </summary>
    private sealed class Scene
    {
        private readonly CanvasHarness _canvas;
        private readonly int _levels;
        private readonly Func<string, string> _exposedName;

        public Scene(CanvasHarness canvas, int levels, string selected, string contentType, IEnumerable<string> exposed,
            Func<string, string>? exposedName = null)
        {
            _canvas = canvas;
            _levels = levels;
            _exposedName = exposedName ?? (name => "C" + name);
            InstanceNames = selected.Split(',');
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;
            File.Copy(ExampleImage, Path.Combine(canvas.Project.ProjectFolder, "Hero.png"));
            IExposeVariableLogic expose = TestAppBuilder.Services.GetRequiredService<IExposeVariableLogic>();
            Badge = canvas.Project.AddComponent("Badge");
            SetSize(Badge, 200, 100);
            InstanceSave content = canvas.AddInstance(Badge, "Content", contentType, x: 30, y: 20, width: 60, height: 50);
            using (canvas.Tree.UndoManager.RequestLock(Badge))
            {
                StateSave state = Badge.GetDefaultStateOrThrow();
                state.SetValue("Content.WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
                state.SetValue("Content.HeightUnits", DimensionUnitType.Absolute, "DimensionUnitType");
                if (contentType == "Sprite")
                {
                    state.SetValue("Content.SourceFile", "Hero.png", "string");
                }
                foreach (string name in exposed)
                {
                    expose.Expose(Badge, content, name, _exposedName(name));
                }
            }
            if (levels == 2)
            {
                Outer = canvas.Project.AddComponent("Outer");
                SetSize(Outer, 250, 120);
                InstanceSave mid = canvas.Project.AddInstance(Outer, "Mid", "Badge");
                using (canvas.Tree.UndoManager.RequestLock(Outer))
                {
                    foreach (string name in exposed)
                    {
                        expose.Expose(Outer, mid, _exposedName(name), Exposed(name));
                    }
                }
            }
            Card = canvas.Project.AddComponent("Card");
            SetSize(Card, 400, 300);
            foreach (string instance in InstanceNames)
            {
                canvas.Project.AddInstance(Card, instance, levels == 2 ? "Outer" : "Badge");
            }
            StateSaveCategory category = canvas.Project.AddCategory(Card, "Size");
            canvas.Project.AddState(Card, category, "Big");
            canvas.Project.AddState(Card, category, "Small");
            canvas.Tree.SaveAll();
        }

        private void SetSize(ComponentSave component, float width, float height)
        {
            using IDisposable undoLock = _canvas.Tree.UndoManager.RequestLock(component);
            component.GetDefaultStateOrThrow().SetValue("Width", width, "float");
            component.GetDefaultStateOrThrow().SetValue("Height", height, "float");
        }

        public ComponentSave Badge { get; }

        public ComponentSave? Outer { get; }

        public ComponentSave Card { get; private set; }

        public string[] InstanceNames { get; }

        public string Exposed(string name) => (_levels == 2 ? "O" : "") + _exposedName(name);

        public void SetOnContent(string name, object value, string type)
        {
            using (_canvas.Tree.UndoManager.RequestLock(Badge))
            {
                Badge.GetDefaultStateOrThrow().SetValue("Content." + name, value, type);
            }
            _canvas.Tree.SaveAll();
        }

        /// <summary>
        /// Gives Badge the state Wide with <paramref name="values"/> for Content, exposes the state variable on Outer, and
        /// picks Wide on Front: through that variable, or through a state of Outer that sets it.
        /// </summary>
        public void PickWideThroughOuter(bool isPickedByAnOuterState, params (string Name, object Value, string Type)[] values)
        {
            StateSave wide = _canvas.Project.AddState(Badge, _canvas.Project.AddCategory(Badge, "Looks"), "Wide");
            using (_canvas.Tree.UndoManager.RequestLock(Badge))
            {
                foreach ((string name, object value, string type) in values)
                {
                    wide.SetValue("Content." + name, value, type);
                    wide.GetVariableSave("Content." + name)!.ExposedAsName = _exposedName(name);
                }
            }
            using (_canvas.Tree.UndoManager.RequestLock(Outer!))
            {
                Outer!.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "Mid.LooksState", Type = "Looks", ExposedAsName = "MidLooks" });
            }
            if (isPickedByAnOuterState)
            {
                StateSave broad = _canvas.Project.AddState(Outer!, _canvas.Project.AddCategory(Outer!, "Breadth"), "Broad");
                using IDisposable outerLock = _canvas.Tree.UndoManager.RequestLock(Outer!);
                broad.SetValue("Mid.LooksState", "Wide", "Looks");
                broad.GetVariableSave("Mid.LooksState")!.ExposedAsName = "MidLooks";
            }
            using (_canvas.Tree.UndoManager.RequestLock(Card))
            {
                (string variable, string state, string type) = isPickedByAnOuterState
                    ? ("Front.BreadthState", "Broad", "Breadth")
                    : ("Front.MidLooks", "Wide", "Looks");
                Card.GetDefaultStateOrThrow().SetValue(variable, state, type);
            }
            _canvas.Tree.SaveAll();
        }

        public void Select(string state)
        {
            RawInputModifiers modifiers = RawInputModifiers.None;
            _canvas.Tree.Click(_canvas.Tree.NodeFor(Card));
            foreach (string name in InstanceNames)
            {
                _canvas.Tree.Click(_canvas.Tree.NodeFor(Card.GetInstance(name)!), modifiers);
                modifiers = RawInputModifiers.Control;
            }
            _canvas.Tree.Grid.Select(Card.AllStates.Single(item => item.Name == state));
            _canvas.Frame();
        }

        public void Edit(string variable, object value)
        {
            _canvas.Tree.Grid.Member(Exposed(variable)).Value = value;
            _canvas.Tree.Grid.Settle();
            _canvas.Frame();
        }

        /// <summary>Makes the edit, then undoes and redoes it, checking the files each time.</summary>
        public void EditAsOneUndoStep(string variable, object value)
        {
            ProjectFileSnapshot filesBefore = _canvas.Tree.SnapshotFiles();
            int stepsBefore = _canvas.Tree.UndoManager.History.Actions.Count;
            Edit(variable, value);
            _canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            ProjectFileSnapshot filesAfter = _canvas.Tree.SnapshotFiles();
            _canvas.Tree.Undo();
            _canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, $"undoing {variable} restores the files");
            _canvas.Tree.Redo();
            _canvas.Tree.SnapshotFiles().ShouldMatch(filesAfter, $"redoing {variable} writes what the edit wrote");
            _canvas.Frame();
            Card = (ComponentSave)_canvas.Tree.SelectedState.SelectedElement!;
        }

        public object? Stored(string state, string variable) =>
            VariableGridHarness.StoredValue(Card, variable, Card.AllStates.Single(item => item.Name == state));

        public string[] DescribeComponents() =>
            new[] { Badge, Outer }.OfType<ComponentSave>().SelectMany(component => Describe(component.GetDefaultStateOrThrow())).ToArray();

        /// <summary>Left, top, width and height of the Content of every instance.</summary>
        public float[] Places() => InstanceNames.Select(Content)
            .SelectMany(visual => new[] { visual.AbsoluteLeft, visual.AbsoluteTop, visual.AbsoluteWidth, visual.AbsoluteHeight })
            .ToArray();

        public System.Drawing.Rectangle? SourceArea(string instance) =>
            ((global::RenderingLibrary.Graphics.ITextureCoordinate)Content(instance).RenderableComponent!).SourceRectangle;

        private GraphicalUiElement Content(string instance)
        {
            GraphicalUiElement visual = _canvas.Wireframe.GetRepresentation(Card.GetInstance(instance)!)!;
            if (_levels == 2)
            {
                visual = visual.ContainedElements.Single(item => item.Name == "Mid");
            }
            return visual.ContainedElements.Single(item => item.Name == "Content");
        }

        private static string ExampleImage => Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png");
    }
}
