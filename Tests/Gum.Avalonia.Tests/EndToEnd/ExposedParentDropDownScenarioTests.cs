using Gum.Avalonia.Tests.VariableGrid;
using Gum.Presentation.Tests;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.Undo;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A drop-down reached through an exposed name lists what the variable behind it can have inside the component, and
/// a parent picked there gets the checks of an ordinary Parent (#9563).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ExposedParentDropDownScenarioTests
{
    private static readonly string[] Parents = { "<NONE>", "Box", "Host", "Host.Slot", "TextsOnly", "Nest", "Chip" };

    [Theory]
    [InlineData("Badge", "Default")]
    [InlineData("Outer", "Default")]
    [InlineData("Derived", "Default")]
    [InlineData("Badge", "Big")]
    [InlineData("Outer", "Big")]
    [InlineData("Derived", "Big")]
    public void ExposedDropDowns_ListWhatIsInsideTheComponent(string type, string editedState)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            scene.Select(editedState);

            scene.Choices("Parent").ShouldBe(Parents);
            scene.Choices("RenderTargetTextureSource").ShouldBe(new[] { "<NONE>", "Box" });
            scene.Choices("CurrentChainName").ShouldBe(new[] { "Walk" });
            scene.Choices("LookState").ShouldBe(new[] { "Bright", "Dark" });
            // The type of a child the container has comes first.
            scene.Choices("ContainedType").First().ShouldBe("Chip");
        });
    }

    [Fact]
    public void ExposedDropDowns_OnTheComponentItself_ListTheSameChoices()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, "Badge");
            canvas.Tree.Click(canvas.Tree.NodeFor(scene.Badge));
            canvas.Frame();

            scene.Choices("Parent").ShouldBe(Parents);
            scene.Choices("RenderTargetTextureSource").ShouldBe(new[] { "<NONE>", "Box" });
            scene.Choices("CurrentChainName").ShouldBe(new[] { "Walk" });
            scene.Choices("LookState").ShouldBe(new[] { "Bright", "Dark" });
            scene.Choices("ContainedType").First().ShouldBe("Chip");
        });
    }

    [Theory]
    [InlineData("Badge", "Default", "Box")]
    [InlineData("Outer", "Default", "Host.Slot")]
    [InlineData("Derived", "Default", "Host.Slot")]
    [InlineData("Badge", "Big", "Host.Slot")]
    [InlineData("Outer", "Big", "Box")]
    public void PickingAParent_MovesTheInnerInstance_AsOneUndoStep(string type, string editedState, string parent)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            scene.Select(editedState);
            scene.IconParent().ShouldBeNull();
            ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), parent);
            canvas.Frame();

            scene.Stored(editedState, "Parent").ShouldBe(parent);
            scene.IconParent().ShouldBe(parent.Split('.').Last());
            canvas.AssertOracles();
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            ProjectFileSnapshot filesAfter = canvas.Tree.SnapshotFiles();
            canvas.Tree.Undo();
            canvas.Frame();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
            scene.IconParent().ShouldBeNull();
            canvas.Tree.Redo();
            canvas.Frame();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesAfter, "redo writes what the edit wrote");
            scene.IconParent().ShouldBe(parent.Split('.').Last());

            scene.Select(editedState);
            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), "<NONE>");
            canvas.Frame();

            scene.Stored(editedState, "Parent").ShouldBe("");
            scene.IconParent().ShouldBeNull();
        });
    }

    [Theory]
    [InlineData("Badge", "Default")]
    [InlineData("Outer", "Default")]
    [InlineData("Derived", "Default")]
    [InlineData("Badge", "Big")]
    [InlineData("Outer", "Big")]
    public void PickingNone_TakesTheInnerInstanceOutOfTheComponentsParent_UntilMadeDefault(string type, string editedState)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            scene.PutIconInBox();
            scene.Select(editedState);
            string row = scene.Exposed("Parent");
            scene.IconParent().ShouldBe("Box");
            canvas.Tree.Grid.ComboText(row).ShouldBe("Box");
            canvas.Tree.Grid.ShowsSetMarker(row).ShouldBeFalse();
            ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

            canvas.Tree.Grid.PickComboItem(row, "<NONE>");
            canvas.Frame();

            ShouldBeOut();
            canvas.AssertOracles();
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            ProjectFileSnapshot filesAfter = canvas.Tree.SnapshotFiles();
            canvas.Tree.Undo();
            canvas.Frame();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, "undo restores the files");
            scene.IconParent().ShouldBe("Box");
            canvas.Tree.Redo();
            canvas.Frame();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesAfter, "redo writes what the edit wrote");
            scene.IconParent().ShouldBeNull();

            canvas.Project.SaveAndReload();
            canvas.Tree.TreeManager.RefreshUi();
            scene.Select(editedState);
            ShouldBeOut();

            canvas.Tree.Grid.PickRowMenuItem(row, "Make Default");
            canvas.Frame();
            // A category state always sets the variable, so there Make Default stores the value below.
            scene.Stored(editedState, "Parent").ShouldBe(editedState == "Default" ? null : "Box");
            scene.IconParent().ShouldBe("Box");
            canvas.Tree.Grid.ComboText(row).ShouldBe("Box");

            void ShouldBeOut()
            {
                scene.Stored(editedState, "Parent").ShouldBe("");
                scene.IconParent().ShouldBeNull();
                canvas.Tree.Grid.ComboText(row).ShouldBe("<NONE>");
                canvas.Tree.Grid.ShowsSetMarker(row).ShouldBeTrue();
            }
        });
    }

    // Where nothing below gives a parent, clearing the variable is enough, as it has always been.
    [Theory]
    [InlineData("Default", null)]
    [InlineData("Big", "")]
    public void PickingNone_OnAPlainParent_StoresAnEmptyParentOnlyOverOneGivenBelow(string editedState, string? stored)
    {
        OnCanvas(canvas =>
        {
            ComponentSave page = canvas.Project.AddComponent("Page");
            canvas.Project.AddInstance(page, "Box", "Container");
            canvas.Project.AddInstance(page, "Label", "Text");
            using (canvas.Tree.UndoManager.RequestLock(page))
            {
                page.GetDefaultStateOrThrow().SetValue("Label.Parent", "Box", "string");
            }
            StateSaveCategory category = canvas.Project.AddCategory(page, "Size");
            canvas.Project.AddState(page, category, "Big");
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Tree.NodeFor(page.GetInstance("Label")!).Parent!.Text.ShouldBe("Box");
            canvas.Tree.Click(canvas.Tree.NodeFor(page));
            canvas.Tree.Click(canvas.Tree.NodeFor(page.GetInstance("Label")!));
            canvas.Tree.Grid.Select(page.AllStates.Single(item => item.Name == editedState));
            canvas.Frame();

            canvas.Tree.Grid.PickComboItem("Parent", "<NONE>");
            // The tree shows the default state.
            canvas.Tree.NodeFor(page.GetInstance("Label")!).Parent!.Text.ShouldBe(editedState == "Default" ? "Page" : "Box");
            canvas.Frame();

            VariableGridHarness.StoredValue(page, "Label.Parent", page.AllStates.Single(item => item.Name == editedState)).ShouldBe(stored);
            GraphicalUiElement label = canvas.Wireframe.GetRepresentation(page.GetInstance("Label")!)!;
            label.Parent.ShouldBe(label.ElementGueContainingThis);
            canvas.AssertOracles();
        });
    }

    // The Variables tab has no Parent row for an inherited instance, so only gumcli or a file edit stores this.
    [Fact]
    public void AnEmptyParentOverTheBaseComponentsOne_IsOutsideItInTheTree()
    {
        OnCanvas(canvas =>
        {
            ComponentSave page = canvas.Project.AddComponent("Page");
            canvas.Project.AddInstance(page, "Box", "Container");
            canvas.Project.AddInstance(page, "Label", "Text");
            page.GetDefaultStateOrThrow().SetValue("Label.Parent", "Box", "string");
            ComponentSave derived = canvas.Project.AddComponent("PageDerived");
            derived.BaseType = "Page";
            foreach (InstanceSave instance in page.Instances)
            {
                InstanceSave inherited = instance.Clone();
                inherited.DefinedByBase = true;
                inherited.ParentContainer = derived;
                derived.Instances.Add(inherited);
            }
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            InstanceSave label = derived.GetInstance("Label")!;
            canvas.Tree.NodeFor(label).Parent!.Text.ShouldBe("Box");

            derived.GetDefaultStateOrThrow().SetValue("Label.Parent", "", "string");
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();

            canvas.Tree.NodeFor(label).Parent!.Text.ShouldBe("PageDerived");
            canvas.Tree.NodeFor(page.GetInstance("Label")!).Parent!.Text.ShouldBe("Box");
        });
    }

    [Theory]
    // Nest is inside Icon.
    [InlineData("Badge", "Default", "Nest", "circular reference")]
    [InlineData("Outer", "Default", "Nest", "circular reference")]
    [InlineData("Derived", "Big", "Nest", "circular reference")]
    [InlineData("Badge", "Default", "Icon", "cannot set itself")]
    [InlineData("Badge", "Default", "TextsOnly", "type restriction of Text")]
    [InlineData("Outer", "Big", "TextsOnly", "type restriction of Text")]
    [InlineData("Derived", "Default", "TextsOnly", "type restriction of Text")]
    public void AParentTheInnerInstanceCannotHave_IsRefused(string type, string editedState, string parent, string reason)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            scene.Select(editedState);
            canvas.Tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

            canvas.Tree.Grid.TypeAndEnter(scene.Exposed("Parent"), parent);
            canvas.Frame();

            scene.Stored(editedState, "Parent").ShouldBeNull();
            scene.IconParent().ShouldBeNull();
            canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, "a refused parent is not saved");
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore);
            if (reason != "cannot set itself")
            {
                (string.Join("\n", canvas.Tree.Dialogs.Messages) + canvas.Tree.OutputWritten).ShouldContain(reason);
            }
        });
    }

    [Fact]
    public void AParentThatLoopsThroughAnotherExposedParent_IsRefused()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, "Outer");
            scene.Expose("Box", "Parent", "BoxParent");
            scene.Select("Default");
            canvas.Tree.Grid.PickComboItem("OBoxParent", "Icon");
            canvas.Frame();
            canvas.Tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), "Box");

            scene.Stored("Default", "Parent").ShouldBeNull();
            canvas.Tree.Dialogs.Messages.Count(message => message.Contains("circular reference")).ShouldBe(1);
        });
    }

    [Theory]
    [InlineData("Badge")]
    [InlineData("Outer")]
    public void SeveralInstances_ShowTheRowsBehindTheirExposedNames(string type)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            InstanceSave second = canvas.Project.AddInstance(scene.Card, "Second", type);
            canvas.Tree.SaveAll();
            canvas.Tree.Grid.Select(scene.Card.GetInstance("Front")!, second);
            canvas.Frame();

            scene.Choices("Parent").ShouldBe(Parents);
            scene.Choices("RenderTargetTextureSource").ShouldBe(new[] { "<NONE>", "Box" });
            scene.Choices("CurrentChainName").ShouldBe(new[] { "Walk" });
            scene.Choices("ContainedType").First().ShouldBe("Chip");
            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), "Box");

            scene.Stored("Default", "Parent").ShouldBe("Box");
            VariableGridHarness.StoredValue(scene.Card, "Second." + scene.Exposed("Parent")).ShouldBe("Box");
        });
    }

    [Fact]
    public void ContainersWithDifferentChildren_StillShowContainedType()
    {
        OnCanvas(canvas =>
        {
            ComponentSave panel = canvas.Project.AddComponent("Panel");
            InstanceSave first = canvas.Project.AddInstance(panel, "First", "Container");
            InstanceSave second = canvas.Project.AddInstance(panel, "Second", "Container");
            canvas.Project.AddInstance(panel, "Icon", "Sprite");
            canvas.Project.AddInstance(panel, "Label", "Text");
            panel.GetDefaultStateOrThrow().SetValue("Icon.Parent", "First", "string");
            panel.GetDefaultStateOrThrow().SetValue("Label.Parent", "Second", "string");
            canvas.Tree.SaveAll();

            canvas.Tree.Grid.Select(first, second);
            canvas.Tree.Grid.Combo("ContainedType").Items.First().ShouldBe("Sprite");
            canvas.Tree.Grid.PickComboItem("ContainedType", "Text");

            VariableGridHarness.StoredValue(panel, "First.ContainedType").ShouldBe("Text");
            VariableGridHarness.StoredValue(panel, "Second.ContainedType").ShouldBe("Text");
        });
    }

    [Theory]
    [InlineData("Badge")]
    [InlineData("Outer")]
    public void AParent_IsCheckedAgainstTheContainedTypeSetOnTheInstance(string type)
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, type);
            scene.Expose("TextsOnly", "ContainedType", "CTextsType");
            scene.Select("Default");
            canvas.Tree.Grid.PickComboItem(scene.Exposed("TextsType"), "Sprite");
            canvas.Tree.Grid.PickComboItem(scene.Exposed("ContainedType"), "Text");

            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), "Box");
            scene.Stored("Default", "Parent").ShouldBeNull();
            canvas.Tree.OutputWritten.ShouldContain("\"Box\" has a type restriction of Text");

            canvas.Tree.Grid.PickComboItem(scene.Exposed("Parent"), "TextsOnly");
            canvas.Frame();
            scene.Stored("Default", "Parent").ShouldBe("TextsOnly");
            scene.IconParent().ShouldBe("TextsOnly");
        });
    }

    [Fact]
    public void TheLog_NamesTheParentPicked_AndWhyOneWasRefused()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, "Badge");
            scene.Select("Default");
            using CapturedToolLog log = new CapturedToolLog();

            canvas.Tree.Grid.PickComboItem("CParent", "TextsOnly");
            canvas.Tree.Grid.PickComboItem("CParent", "Host.Slot");
            canvas.Tree.Grid.PickComboItem("CParent", "<NONE>");

            string[] lines = log.Lines("edit.parent");
            lines.Length.ShouldBe(3, string.Join("\n", lines));
            lines[0].ShouldContain("Card: Front.CParent refused \"TextsOnly\" in Default: The instance \"TextsOnly\" has a type restriction of Text");
            lines[1].ShouldContain("Card: Front.CParent set to \"Host.Slot\" in Default");
            lines[2].ShouldContain("Card: Front.CParent set to <NONE> in Default");
        });
    }

    [Fact]
    public void PickingARenderTarget_ShowsTheContainerInsideTheComponent()
    {
        OnCanvas(canvas =>
        {
            Scene scene = new Scene(canvas, "Outer");
            scene.Select("Default");

            canvas.Tree.Grid.PickComboItem(scene.Exposed("RenderTargetTextureSource"), "Box");
            canvas.Frame();

            scene.Stored("Default", "RenderTargetTextureSource").ShouldBe("Box");
            ((global::RenderingLibrary.Graphics.Sprite)scene.Visual("Icon").RenderableComponent!)
                .RenderTargetTextureSource.ShouldNotBeNull().Name.ShouldBe("Box");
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

    /// <summary>
    /// Card holds Front, next to Sibling. Front is a Badge, a component deriving from it, or an Outer, which holds the
    /// Badge Mid and exposes Badge's exposed names again with an O in front.
    /// </summary>
    private sealed class Scene
    {
        private readonly CanvasHarness _canvas;
        private readonly string _type;
        private readonly IExposeVariableLogic _expose;
        private readonly ComponentSave? _outer;

        public Scene(CanvasHarness canvas, string type)
        {
            _canvas = canvas;
            _type = type;
            _expose = TestAppBuilder.Services.GetRequiredService<IExposeVariableLogic>();
            File.WriteAllText(Path.Combine(canvas.Project.ProjectFolder, "Walk.achx"),
                "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");

            ComponentSave slotted = canvas.Project.AddComponent("Slotted");
            canvas.Project.AddInstance(slotted, "Slot", "Container").IsSlot = true;
            ComponentSave chip = canvas.Project.AddComponent("Chip");
            StateSaveCategory look = canvas.Project.AddCategory(chip, "Look");
            canvas.Project.AddState(chip, look, "Bright");
            canvas.Project.AddState(chip, look, "Dark");

            Badge = canvas.Project.AddComponent("Badge");
            foreach ((string name, string instanceType) in new[]
            {
                ("Box", "Container"), ("Host", "Slotted"), ("TextsOnly", "Container"), ("Icon", "Sprite"), ("Nest", "Container"), ("Chip", "Chip"),
            })
            {
                canvas.Project.AddInstance(Badge, name, instanceType);
            }
            using (canvas.Tree.UndoManager.RequestLock(Badge))
            {
                StateSave state = Badge.GetDefaultStateOrThrow();
                state.SetValue("Box.X", 40f, "float");
                state.SetValue("Box.IsRenderTarget", true, "bool");
                state.SetValue("TextsOnly.ContainedType", "Text", "string");
                state.SetValue("Chip.Parent", "Box", "string");
                state.SetValue("Nest.Parent", "Icon", "string");
                state.SetValue("Icon.SourceFile", "Walk.achx", "string");
            }
            if (type == "Outer")
            {
                _outer = canvas.Project.AddComponent("Outer");
                canvas.Project.AddInstance(_outer, "Mid", "Badge");
            }
            Expose("Icon", "Parent", "CParent");
            Expose("Icon", "RenderTargetTextureSource", "CRenderTargetTextureSource");
            Expose("Icon", "CurrentChainName", "CCurrentChainName");
            Expose("Chip", "LookState", "CLookState");
            Expose("Box", "ContainedType", "CContainedType");
            if (type == "Derived")
            {
                ComponentSave derived = canvas.Project.AddComponent("Derived", "Badge");
                using IDisposable undoLock = canvas.Tree.UndoManager.RequestLock(derived);
                derived.Instances.Clear();
                derived.Instances.AddRange(Badge.Instances.Select(item =>
                    new InstanceSave { Name = item.Name, BaseType = item.BaseType, DefinedByBase = true, ParentContainer = derived }));
            }
            Card = canvas.Project.AddComponent("Card");
            canvas.Project.AddInstance(Card, "Sibling", "Container");
            canvas.Project.AddInstance(Card, "Front", type);
            using (canvas.Tree.UndoManager.RequestLock(Card))
            {
                Card.GetDefaultStateOrThrow().SetValue("Sibling.IsRenderTarget", true, "bool");
            }
            StateSaveCategory category = canvas.Project.AddCategory(Card, "Size");
            canvas.Project.AddState(Card, category, "Big");
            canvas.Tree.SaveAll();
        }

        public ComponentSave Badge { get; }

        public ComponentSave Card { get; }

        private bool IsComponentShown => _canvas.Tree.SelectedState.SelectedElement == Badge;

        public string Exposed(string name) => (_type == "Outer" && !IsComponentShown ? "OC" : "C") + name;

        public void Expose(string instance, string variable, string exposedName)
        {
            using (_canvas.Tree.UndoManager.RequestLock(Badge))
            {
                _expose.Expose(Badge, Badge.GetInstance(instance)!, variable, exposedName);
            }
            if (_outer != null)
            {
                using IDisposable undoLock = _canvas.Tree.UndoManager.RequestLock(_outer);
                _expose.Expose(_outer, _outer.GetInstance("Mid")!, exposedName, "O" + exposedName);
            }
            _canvas.Tree.SaveAll();
        }

        /// <summary>Makes Badge itself put Icon in Box.</summary>
        public void PutIconInBox()
        {
            using (_canvas.Tree.UndoManager.RequestLock(Badge))
            {
                Badge.GetDefaultStateOrThrow().SetValue("Icon.Parent", "Box", "string");
            }
            _canvas.Tree.SaveAll();
            _canvas.Tree.TreeManager.RefreshUi();
        }

        public void Select(string state)
        {
            // Undo can replace the element.
            ComponentSave card = _canvas.Project.Project.Components.Single(item => item.Name == "Card");
            _canvas.Tree.Click(_canvas.Tree.NodeFor(card));
            _canvas.Tree.Click(_canvas.Tree.NodeFor(card.GetInstance("Front")!));
            _canvas.Tree.Grid.Select(card.AllStates.Single(item => item.Name == state));
            _canvas.Frame();
        }

        public string[] Choices(string variable) =>
            _canvas.Tree.Grid.Combo(Exposed(variable)).Items.Select(item => item?.ToString() ?? "").ToArray();

        public object? Stored(string state, string variable)
        {
            ElementSave card = _canvas.Tree.SelectedState.SelectedElement!;
            return VariableGridHarness.StoredValue(card, "Front." + Exposed(variable), card.AllStates.Single(item => item.Name == state));
        }

        /// <summary>The instance Icon is in, or null when it is at the root of the component.</summary>
        public string? IconParent()
        {
            GraphicalUiElement icon = Visual("Icon");
            return icon.Parent == icon.ElementGueContainingThis ? null : ((GraphicalUiElement)icon.Parent!).Name;
        }

        public GraphicalUiElement Visual(string name)
        {
            GraphicalUiElement visual = _canvas.Wireframe.GetRepresentation(_canvas.Tree.SelectedState.SelectedElement!.GetInstance("Front")!)!;
            if (_type == "Outer")
            {
                visual = visual.ContainedElements.Single(item => item.Name == "Mid");
            }
            return visual.ContainedElements.Single(item => item.Name == name);
        }
    }
}
