using System;
using System.IO;
using System.Xml.Serialization;
using Gum.Content.AnimationChain;
using Gum.Graphics.Animation;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Content;

// Trimmed-atlas frame data (#8876, the format FlatRedBall2 defined in vchelaru/FlatRedBall2#2266):
// OriginalWidth/OriginalHeight/TrimX/TrimY load from .achx (PascalCase) and .achj (camelCase), are
// written only when set, and reach the runtime AnimationFrame.
public class AnimationFrameTrimFormatTests
{
    private static string ToXml(AnimationChainListSave save)
    {
        XmlSerializer serializer = new(typeof(AnimationChainListSave));
        using StringWriter writer = new();
        serializer.Serialize(writer, save);
        return writer.ToString();
    }

    private static AnimationChainListSave FromXml(string xml)
    {
        XmlSerializer serializer = new(typeof(AnimationChainListSave));
        using StringReader reader = new(xml);
        return (AnimationChainListSave)serializer.Deserialize(reader)!;
    }

    private static AnimationChainListSave SaveWithFrame(AnimationFrameSave frame)
    {
        AnimationChainListSave save = new();
        AnimationChainSave chain = new() { Name = "c" };
        chain.Frames.Add(frame);
        save.AnimationChains.Add(chain);
        return save;
    }

    private static AnimationFrameSave LoadAchjFrame(string frameJson)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".achj");
        File.WriteAllText(path, "{ \"animationChains\": [ { \"name\": \"c\", \"frames\": [ " + frameJson + " ] } ] }");
        try
        {
            return AnimationChainListSave.FromFile(path).AnimationChains[0].Frames[0];
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Achx_TrimElements_LoadOntoTheFrame()
    {
        string xml = """
            <AnimationChainArraySave>
              <AnimationChain>
                <Name>c</Name>
                <Frame>
                  <FrameLength>0.1</FrameLength>
                  <OriginalWidth>32</OriginalWidth>
                  <OriginalHeight>30</OriginalHeight>
                  <TrimX>7</TrimX>
                  <TrimY>5</TrimY>
                </Frame>
              </AnimationChain>
            </AnimationChainArraySave>
            """;

        AnimationFrameSave frame = FromXml(xml).AnimationChains[0].Frames[0];

        frame.OriginalWidth.ShouldBe(32);
        frame.OriginalHeight.ShouldBe(30);
        frame.TrimX.ShouldBe(7);
        frame.TrimY.ShouldBe(5);
    }

    [Fact]
    public void Achx_TrimmedFrame_WritesPascalCaseElementsAndUntrimmedWritesNone()
    {
        string trimmed = ToXml(SaveWithFrame(new AnimationFrameSave
        {
            FrameLength = 0.1f, OriginalWidth = 32, OriginalHeight = 30, TrimX = 7, TrimY = 5,
        }));
        string untrimmed = ToXml(SaveWithFrame(new AnimationFrameSave { FrameLength = 0.1f }));

        trimmed.ShouldContain("<OriginalWidth>32</OriginalWidth>");
        trimmed.ShouldContain("<OriginalHeight>30</OriginalHeight>");
        trimmed.ShouldContain("<TrimX>7</TrimX>");
        trimmed.ShouldContain("<TrimY>5</TrimY>");
        untrimmed.ShouldNotContain("Original");
        untrimmed.ShouldNotContain("Trim");
    }

    [Fact]
    public void Achj_TrimProperties_LoadOntoTheFrame()
    {
        AnimationFrameSave frame = LoadAchjFrame(
            "{ \"frameLength\": 0.1, \"originalWidth\": 32, \"originalHeight\": 30, \"trimX\": 7, \"trimY\": 5 }");

        frame.OriginalWidth.ShouldBe(32);
        frame.OriginalHeight.ShouldBe(30);
        frame.TrimX.ShouldBe(7);
        frame.TrimY.ShouldBe(5);
    }

    [Fact]
    public void Achj_NoTrimProperties_LeavesTheFieldsNull()
    {
        AnimationFrameSave frame = LoadAchjFrame("{ \"frameLength\": 0.1 }");

        frame.OriginalWidth.ShouldBeNull();
        frame.OriginalHeight.ShouldBeNull();
        frame.TrimX.ShouldBeNull();
        frame.TrimY.ShouldBeNull();
    }

    [Fact]
    public void ToAnimationFrame_TrimFields_AreCopiedAndMakeACompleteTrim()
    {
        AnimationFrameSave save = new()
        {
            FrameLength = 0.1f, OriginalWidth = 32, OriginalHeight = 30, TrimX = 7, TrimY = 5,
        };

        AnimationFrame frame = save.ToAnimationFrame(loadTexture: false);

        frame.OriginalWidth.ShouldBe(32);
        frame.OriginalHeight.ShouldBe(30);
        frame.TrimX.ShouldBe(7);
        frame.TrimY.ShouldBe(5);
        frame.TryGetTrim(out global::RenderingLibrary.Graphics.FrameTrim trim).ShouldBeTrue();
        trim.OriginalWidth.ShouldBe(32);
        trim.TrimY.ShouldBe(5);
    }

    [Fact]
    public void TryGetTrim_PartialSet_IsIgnored()
    {
        AnimationFrame frame = new() { OriginalWidth = 32, OriginalHeight = 30, TrimX = 7 };

        frame.TryGetTrim(out _).ShouldBeFalse();
    }
}
