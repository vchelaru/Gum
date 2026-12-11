using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using System;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// <see cref="Gum.GumService.IsRedrawNeeded"/> (#9119): set by a layout, a state application or a
/// running animation since the last Draw, cleared by Draw, and tracked per service.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceRedrawTests : BaseTestClass
{
    private const double FrameSeconds = 1.0 / 60.0;

    [Fact]
    public void IsRedrawNeeded_ShouldBeFalse_OnIdleFrameAfterDraw()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        game.AddRectangle(game.A);
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeFalse();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterLayoutChange()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);

        rectangle.Width = 123;

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_AfterStateChangesOnlyColor()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangle = game.AddRectangle(game.A);
        game.Settle(game.A);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        rectangle.ApplyState(dim);

        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore, "the state must change appearance only");
        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_WhileAnimationRuns()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        InteractiveGue animated = new InteractiveGue(new InvisibleRenderable());
        animated.FormsControlAsObject = new AlwaysActiveControl();
        game.A.Root.Children.Add(animated);
        game.Settle(game.A);
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        game.Tick(game.A);

        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore, "only the animation should report a change");
        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldBeTrue_WhileLegacySpriteAnimationRuns()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 1);
        game.RunOneFrame();
        Sprite sprite = new Sprite(null) { Animation = new Mock<IAnimation>().Object, Animate = true };
        game.A.SystemManagers.SpriteManager.Add(sprite);
        game.Settle(game.A);

        game.Tick(game.A);

        game.A.IsRedrawNeeded.ShouldBeTrue();
    }

    [Fact]
    public void IsRedrawNeeded_ShouldStayFalse_OnOtherService_WhenFirstServiceChanges()
    {
        using RedrawGame game = new RedrawGame(serviceCount: 2);
        game.RunOneFrame();
        ColoredRectangleRuntime rectangleA = game.AddRectangle(game.A);
        game.AddRectangle(game.B!);
        game.Settle(game.A);
        game.Settle(game.B!);
        StateSave dim = new StateSave { Name = "Dim" };
        dim.Variables.Add(new VariableSave { Name = "Alpha", Value = 100, SetsValue = true });
        RenderingLibrary.IGumService.Default = game.A;

        rectangleA.Width = 123;
        rectangleA.ApplyState(dim);

        game.A.IsRedrawNeeded.ShouldBeTrue();
        game.B!.IsRedrawNeeded.ShouldBeFalse();
    }

    // Reports work every frame, like a DialogBox that is still typing.
    private sealed class AlwaysActiveControl : IUpdateEveryFrame
    {
        public void Activity(double secondDifference) { }

        bool IUpdateEveryFrame.IsActivityNeeded => true;
    }

    private sealed class RedrawGame : SharedGameLease
    {
        private readonly int _serviceCount;
        private double _seconds;

        public Gum.GumService A { get; } = new Gum.GumService();
        public Gum.GumService? B { get; private set; }

        public RedrawGame(int serviceCount)
        {
            _serviceCount = serviceCount;
        }

        protected override void OnInitialize()
        {
            A.Initialize(Game, DefaultVisualsVersion.V3);
            if (_serviceCount > 1)
            {
                B = new Gum.GumService();
                B.Initialize(Game, DefaultVisualsVersion.V3);
            }
        }

        public ColoredRectangleRuntime AddRectangle(Gum.GumService service)
        {
            // Elements are built under the service that will own them.
            RenderingLibrary.IGumService.Default = service;
            ColoredRectangleRuntime rectangle = new ColoredRectangleRuntime { Width = 50, Height = 50 };
            service.Root.Children.Add(rectangle);
            return rectangle;
        }

        /// <summary>Updates, then draws, so the next frame starts with nothing undrawn.</summary>
        public void Settle(Gum.GumService service)
        {
            Tick(service);
            service.Draw();
        }

        public void Tick(Gum.GumService service)
        {
            _seconds += FrameSeconds;
            service.Update(new GameTime(TimeSpan.FromSeconds(_seconds), TimeSpan.FromSeconds(FrameSeconds)));
        }

        protected override void OnDispose()
        {
            if (B?.IsInitialized == true)
            {
                B.Uninitialize();
            }
            if (A.IsInitialized)
            {
                A.Uninitialize();
            }
        }
    }
}
