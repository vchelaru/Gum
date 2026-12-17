using Gum.ProjectServices.Editing;
using Shouldly;
using Xunit;

namespace Gum.ProjectServices.Tests.Editing;

public class BehaviorNeedsMessageTests
{
    [Fact]
    public void Build_OneBehavior_QuotesTheNameAndTheBehavior()
    {
        string message = BehaviorNeedsMessage.Build("state", "Enabled", "removed", new[] { "SliderBehavior" });

        message.ShouldBe("The state \"Enabled\" cannot be removed because it is needed by the behavior \"SliderBehavior\"");
    }

    [Fact]
    public void Build_TwoBehaviors_ListsThemOnePerLine()
    {
        string message = BehaviorNeedsMessage.Build(
            "category", "ButtonCategory", "renamed", new[] { "ButtonBehavior", "ToggleBehavior" });

        message.ShouldBe(
            "The category \"ButtonCategory\" cannot be renamed because it is needed by the following behavior(s):\nButtonBehavior\nToggleBehavior");
    }
}
