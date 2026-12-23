using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A picked state and an explicit value for the same variable in different layers. From low to high: the base's default
/// state, the derived component's, the category state it is in, the container. A state wins over the layers under the
/// one that picks it, and loses to the values of that one and of the layers above (#9609).
/// </summary>
public class HotReloadLayerOrderTests : BaseTestClass
{
    private static readonly string[] _icon = { "Icon/Small Height=11", "Icon/Big Height=44" };

    public HotReloadLayerOrderTests()
    {
        LayerOrderProject.RegisterRuntimes();
    }

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    // The issue's steps.
    [InlineData("44", "Card One.Height=5", "CardDerived One.StyleState=Big")]
    [InlineData("44", "Card One.Height=5", "Card/On One.StyleState=Big", "Screen Card1.ModeState=On")]
    [InlineData("44", "CardDerived One.Height=5", "Card/On One.StyleState=Big", "Screen Card1.ModeState=On")]
    [InlineData("44", "CardDerived One.Height=5", "Screen Card1.OneStyle=Big")]
    [InlineData("44", "Card/On One.Height=5", "Screen Card1.OneStyle=Big", "Screen Card1.ModeState=On")]
    [InlineData("5", "Card/On One.StyleState=Big", "Screen Card1.OneHeight=5", "Screen Card1.ModeState=On")]
    [InlineData("5", "CardDerived One.StyleState=Big", "Screen Card1.OneHeight=5")]
    public void StateAndValueInDifferentLayers_AfterAnEditOfTheComponent_TheHigherLayerWins(string expected, params string[] layers)
    {
        string[] project = _icon.Concat(layers).ToArray();

        HeightAfter(project.Append("Icon Height=30"), project.Append("Icon Height=31")).ShouldBe(expected);
    }

    [Fact]
    public void ValueInACategoryState_OverAStateTheDefaultPicks_WinsAfterAnEditOfThePickedState()
    {
        string[] layers = { "CardDerived One.StyleState=Big", "Card/On One.Height=5", "Screen Card1.ModeState=On" };

        HeightAfter(layers.Append("Icon/Big Height=44"), layers.Append("Icon/Big Height=45")).ShouldBe("5");
    }

    [Fact]
    public void AnotherStatePicked_WhatOnlyTheOldStateSetGoesBack()
    {
        string[] states = { "Icon/Big X=54", "Icon/Small Height=11" };

        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(
            states.Append("Card One.StyleState=Big").ToArray(), states.Append("Card One.StyleState=Small").ToArray());

        restarted["One.X"].ShouldBe("0");
        reloaded.ShouldBe(restarted);
    }

    [Fact]
    public void AnotherStatePicked_WhereOnlyTheOldStateMovedTheInstance_MovesItBack()
    {
        string[] states = { "Card/On One.Parent=BoxA", "Card/Off One.X=3" };

        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(
            states.Append("Screen Card1.ModeState=On").ToArray(), states.Append("Screen Card1.ModeState=Off").ToArray());

        restarted["One.Parent"].ShouldBe("Card1");
        reloaded.ShouldBe(restarted);
    }

    [Fact]
    public void StatePickRemoved_WhatTheStateSetGoesBack_AndTheVisualIsInNoState()
    {
        GraphicalUiElement? one = null;

        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(
            _icon.Append("Card One.StyleState=Big").ToArray(), _icon, card => one = card.GetGraphicalUiElementByName("One"));

        reloaded.ShouldBe(restarted);
        one!.GetAppliedState("Style").ShouldBeNull();
    }

    [Fact]
    public void StatePickedInCode_AfterAnEditUnderIt_Stays()
    {
        string[] project = { "Card One.Height=5", "Card/On One.Height=7", "Icon/Tall Height=22" };

        LayerOrderProject.Reload(project, project.Append("Icon OtherState=Tall").ToArray(), card => card.SetProperty("ModeState", "On"))
            .Reloaded["One.Height"].ShouldBe("7");
    }

    [Fact]
    public void ValueSetInCode_WhenAnotherStateIsPicked_Stays()
    {
        (Dictionary<string, string> reloaded, _) = LayerOrderProject.Reload(
            _icon.Append("Card One.StyleState=Big").ToArray(),
            _icon.Append("Card One.StyleState=Small").ToArray(),
            card => card.GetGraphicalUiElementByName("One")!.X = 99f);

        reloaded["One.X"].ShouldBe("99");
        reloaded["One.Height"].ShouldBe("11");
    }

    private static string HeightAfter(IEnumerable<string> before, IEnumerable<string> after)
    {
        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(before.ToArray(), after.ToArray());
        reloaded.ShouldBe(restarted);
        return reloaded["One.Height"];
    }
}
