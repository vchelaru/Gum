using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Gum.DataTypes.Serialization.Json;
using Gum.StateAnimation.SaveClasses;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests.DataTypes;

public class ElementAnimationsSaveLoadStreamTests
{
    private const string Xml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><ElementAnimationsSave><Animations><AnimationSave><Name>Fade</Name></AnimationSave></Animations></ElementAnimationsSave>";

    private const string NilXml =
        "<ElementAnimationsSave xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:nil=\"true\" />";

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void LoadStream_ReadsBothFormats_WithAndWithoutByteOrderMark(bool isJsonFormat, bool hasByteOrderMark)
    {
        byte[] contents = GetContents(isJsonFormat, "Fade");
        if (hasByteOrderMark)
        {
            contents = Encoding.UTF8.GetPreamble().Concat(contents).ToArray();
        }

        ElementAnimationsSave save = ElementAnimationsSave.Load(new MemoryStream(contents), isJsonFormat);

        save.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Fade" });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void LoadStream_Throws_ForEmptyOrTruncatedContents(bool isJsonFormat, bool isEmpty)
    {
        byte[] complete = GetContents(isJsonFormat, "Fade");
        byte[] contents = isEmpty ? Array.Empty<byte>() : complete.Take(complete.Length / 2).ToArray();
        Type expected = isJsonFormat ? typeof(JsonException) : typeof(InvalidOperationException);

        Exception exception = Should.Throw(
            () => { ElementAnimationsSave.Load(new MemoryStream(contents), isJsonFormat); }, expected);

        exception.ShouldNotBeNull();
    }

    [Fact]
    public void LoadStream_Throws_ForNilXmlRoot()
    {
        Should.Throw<IOException>(() => ElementAnimationsSave.Load(new MemoryStream(Encoding.UTF8.GetBytes(NilXml)), isJsonFormat: false))
            .Message.ShouldContain("holds null");
    }

    private static byte[] GetContents(bool isJsonFormat, string animationName) =>
        Encoding.UTF8.GetBytes(isJsonFormat
            ? GumAnimationJsonFileSerializer.SerializeElementAnimations(
                new ElementAnimationsSave { Animations = { new AnimationSave { Name = animationName } } })
            : Xml.Replace("Fade", animationName));
}
