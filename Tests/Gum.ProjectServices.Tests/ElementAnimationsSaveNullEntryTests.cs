using System.Text;
using Gum.DataTypes;
using Gum.StateAnimation.Runtime;
using Gum.StateAnimation.SaveClasses;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>The animation reader games, the import dialog and the tool share refuses null entries (#9861).</summary>
public class ElementAnimationsSaveNullEntryTests : BaseTestClass
{
    [Theory]
    [InlineData(true, """{"Animations":[{"Name":"Walk","Events":[null]}]}""")]
    [InlineData(false, """<ElementAnimationsSave xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"><Animations><AnimationSave><Name>Walk</Name><Events><NamedEventSave xsi:nil="true" /></Events></AnimationSave></Animations></ElementAnimationsSave>""")]
    public void Load_FromAStream_RefusesANullEntry(bool isJson, string content)
    {
        MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        Should.Throw<IOException>(() => ElementAnimationsSave.Load(stream, isJson)).Message.ShouldContain("\"Events\" of animation \"Walk\"");
    }

    [Fact]
    public void ToRuntime_KeyframeThatNamesNoAnimation_PlaysNothing()
    {
        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = "Button" };
        AnimationSave walk = new AnimationSave { Name = "Walk" };
        walk.Animations.Add(new AnimationReferenceSave { Name = null!, Time = 1 });
        animations.Animations.Add(walk);

        AnimationRuntime runtime = walk.ToRuntime(new ComponentSave { Name = "Button" }, [animations]);

        runtime.Keyframes.ShouldHaveSingleItem().SubAnimation.ShouldBeNull();
    }
}
