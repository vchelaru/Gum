using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// The tool's canvas shows a derived screen filling the canvas, like its base (#9519). Uses the real
/// <see cref="WireframeObjectManager"/> refresh and the editor's real <see cref="EditorRenderableFactory"/>.
/// </summary>
public class DerivedScreenCanvasTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousFunc;
    private readonly float _previousCanvasWidth = GraphicalUiElement.CanvasWidth;
    private readonly float _previousCanvasHeight = GraphicalUiElement.CanvasHeight;

    public DerivedScreenCanvasTests()
    {
        EditorRenderableFactory factory = new EditorRenderableFactory(Mock.Of<IProjectState>());
        _previousFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        // WireframeObjectManager's constructor assigns this too, through its (here mocked) plugin manager,
        // so each test assigns the factory again after creating the session.
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc =
            (type, managers) => factory.CreateRenderableForType(type, managers);
    }

    public override void Dispose()
    {
        GraphicalUiElement.ShowLineRectangles = false;
        GraphicalUiElement.CanvasWidth = _previousCanvasWidth;
        GraphicalUiElement.CanvasHeight = _previousCanvasHeight;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousFunc;
        base.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshAll_DerivedScreen_FillsCanvas(bool showOutlines)
    {
        GraphicalUiElement.ShowLineRectangles = showOutlines;
        ScreenSave baseScreen = new ScreenSave { Name = "BaseMenu" };
        baseScreen.States.Add(new StateSave { Name = "Default", ParentContainer = baseScreen });
        ScreenSave derived = new ScreenSave { Name = "DerivedMenu", BaseType = "BaseMenu" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        GumProjectSave project = new GumProjectSave();
        project.Screens.Add(baseScreen);
        project.Screens.Add(derived);
        ObjectFinder.Self.GumProjectSave = project;
        Func<string, ISystemManagers, IRenderable?>? editorFactory = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        StateSelectionCanvasHarness.CanvasSession session = new(derived, derived.DefaultState!);
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = editorFactory;

        GraphicalUiElement.CanvasWidth = 800;
        GraphicalUiElement.CanvasHeight = 600;

        session.Refresh();

        GraphicalUiElement root = session.Root!;
        root.RenderableComponent.ShouldBeOfType<InvisibleRenderable>();
        root.AbsoluteWidth.ShouldBe(800);
        root.AbsoluteHeight.ShouldBe(600);
    }
}
