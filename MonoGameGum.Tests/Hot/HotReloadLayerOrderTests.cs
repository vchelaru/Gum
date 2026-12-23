using Gum.DataTypes;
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
    public void StatePickedInCode_AfterAnEditUnderIt_StaysOverTheFilesValue()
    {
        string[] project = { "Card One.Height=5", "Card/On One.Height=7" };

        LayerOrderProject.Reload(project, project.Append("Icon Height=31").ToArray(), card => card.SetProperty("ModeState", "On"))
            .Reloaded["One.Height"].ShouldBe("7");
    }

    [Fact]
    public void StatePickedInCode_WhenTheEditPicksAStateUnderIt_Stays()
    {
        string[] project =
        {
            "Icon/Small Width=97", "Icon/Tall Width=3", "HolderDerived Inner.Width=169", "Card Holder1.InnerStyle=Big",
        };

        LayerOrderProject.Reload(project, project.Append("Icon StyleState=Small").ToArray(),
                card => card.GetGraphicalUiElementByName("Holder1.Inner")!.SetProperty("OtherState", "Tall"))
            .Reloaded["Inner.Width"].ShouldBe("3");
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

    [Theory]
    [InlineData(null)]
    [InlineData("Card")]
    public void InstanceAddedOrRetyped_InTheSaveThatPicksAStateUnderItsValues_MatchesARestart(string? oldType)
    {
        string[] project =
        {
            "Icon/Big Height=44", "CardDerived One.StyleState=Small", "CardDerived One.Height=5",
        };

        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(
            project, project.Append("Icon StyleState=Big").ToArray(), changeFirst: first =>
            {
                InstanceSave card = first.Screens[0].GetInstance("Card1")!;
                if (oldType == null)
                {
                    first.Screens[0].Instances.Remove(card);
                }
                else
                {
                    card.BaseType = oldType;
                }
            });

        restarted["One.Height"].ShouldBe("5");
        reloaded.ShouldBe(restarted);
    }

    private static string HeightAfter(IEnumerable<string> before, IEnumerable<string> after)
    {
        (Dictionary<string, string> reloaded, Dictionary<string, string> restarted) = LayerOrderProject.Reload(before.ToArray(), after.ToArray());
        reloaded.ShouldBe(restarted);
        return reloaded["One.Height"];
    }
}
