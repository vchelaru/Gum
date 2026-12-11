using GumPreview;
using Shouldly;

namespace Gum.Presentation.Tests.GumPreview;

public class PreviewRedrawGateTests
{
    private bool _isGumRedrawNeeded;
    private int _gumReads;

    private PreviewRedrawGate CreateDrawnGate()
    {
        PreviewRedrawGate gate = new PreviewRedrawGate(() =>
        {
            _gumReads++;
            return _isGumRedrawNeeded;
        });
        gate.OnDrawn();
        return gate;
    }

    [Fact]
    public void ShouldDraw_BeforeTheFirstDraw_IsTrue()
    {
        PreviewRedrawGate gate = new PreviewRedrawGate(() => false);

        gate.ShouldDraw(isCapturePending: false).ShouldBeTrue();
    }

    [Fact]
    public void ShouldDraw_Idle_IsFalse()
    {
        PreviewRedrawGate gate = CreateDrawnGate();

        gate.ShouldDraw(isCapturePending: false).ShouldBeFalse();
    }

    [Fact]
    public void ShouldDraw_GumReportsAChange_IsTrue()
    {
        PreviewRedrawGate gate = CreateDrawnGate();
        _isGumRedrawNeeded = true;

        gate.ShouldDraw(isCapturePending: false).ShouldBeTrue();
    }

    [Fact]
    public void ShouldDraw_CapturePending_IsTrue()
    {
        PreviewRedrawGate gate = CreateDrawnGate();

        gate.ShouldDraw(isCapturePending: true).ShouldBeTrue();
    }

    [Fact]
    public void ShouldDraw_PreviewRequested_IsTrueUntilTheNextDraw()
    {
        PreviewRedrawGate gate = CreateDrawnGate();

        gate.Request();

        gate.ShouldDraw(isCapturePending: false).ShouldBeTrue();
        gate.OnDrawn();
        gate.ShouldDraw(isCapturePending: false).ShouldBeFalse();
    }

    [Fact]
    public void ShouldDrawLoadError_GumReportsAChange_IsFalseAndDoesNotReadGum()
    {
        PreviewRedrawGate gate = CreateDrawnGate();
        _isGumRedrawNeeded = true;

        gate.ShouldDrawLoadError().ShouldBeFalse();
        _gumReads.ShouldBe(0);
    }

    [Fact]
    public void ShouldDrawLoadError_PreviewRequested_IsTrueUntilTheNextDraw()
    {
        PreviewRedrawGate gate = CreateDrawnGate();

        gate.Request();

        gate.ShouldDrawLoadError().ShouldBeTrue();
        gate.OnDrawn();
        gate.ShouldDrawLoadError().ShouldBeFalse();
    }

    [Fact]
    public void ShouldDraw_PreviewRequested_DoesNotReadGum()
    {
        PreviewRedrawGate gate = CreateDrawnGate();
        gate.Request();

        gate.ShouldDraw(isCapturePending: false);

        _gumReads.ShouldBe(0);
    }
}
