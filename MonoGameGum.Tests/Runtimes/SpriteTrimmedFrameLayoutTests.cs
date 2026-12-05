using Gum.DataTypes;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Gum.Managers;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A Sprite showing a trimmed atlas frame (#8876) lays out at the frame's original (untrimmed) size:
// PercentageOfSourceFile and MaintainFileAspectRatio read OriginalWidth/OriginalHeight, not the packed region.
public class SpriteTrimmedFrameLayoutTests : BaseTestClass
{
    // The packed region is 20x10 texels; the frame carries whichever trim fields the test gives it.
    private static SpriteRuntime CreateSprite(int? originalWidth, int? originalHeight, int? trimX, int? trimY)
    {
        AnimationChain chain = new() { Name = "c" };
        chain.Add(new AnimationFrame
        {
            FrameLength = 1,
            OriginalWidth = originalWidth,
            OriginalHeight = originalHeight,
            TrimX = trimX,
            TrimY = trimY,
        });

        SpriteRuntime sprite = new();
        sprite.AnimationChains = new AnimationChainList { chain };
        sprite.TextureAddress = TextureAddress.Custom;
        sprite.TextureLeft = 0;
        sprite.TextureTop = 0;
        sprite.TextureWidth = 20;
        sprite.TextureHeight = 10;
        return sprite;
    }

    [Fact]
    public void PercentageOfSourceFile_TrimmedFrame_UsesTheOriginalSize()
    {
        SpriteRuntime sprite = CreateSprite(originalWidth: 32, originalHeight: 30, trimX: 7, trimY: 5);
        sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Width = 200;
        sprite.Height = 100;

        sprite.GetAbsoluteWidth().ShouldBe(64);
        sprite.GetAbsoluteHeight().ShouldBe(30);
    }

    [Fact]
    public void PercentageOfSourceFile_PartialTrim_UsesThePackedSize()
    {
        SpriteRuntime sprite = CreateSprite(originalWidth: 32, originalHeight: 30, trimX: 7, trimY: null);
        sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Width = 100;
        sprite.Height = 100;

        sprite.GetAbsoluteWidth().ShouldBe(20);
        sprite.GetAbsoluteHeight().ShouldBe(10);
    }

    [Fact]
    public void MaintainFileAspectRatio_TrimmedFrame_UsesTheOriginalAspect()
    {
        // Packed 20x10 is 2:1; the original 30x10 is 3:1.
        SpriteRuntime sprite = CreateSprite(originalWidth: 30, originalHeight: 10, trimX: 5, trimY: 0);
        sprite.HeightUnits = DimensionUnitType.Absolute;
        sprite.Height = 20;
        sprite.WidthUnits = DimensionUnitType.MaintainFileAspectRatio;
        sprite.Width = 100;

        sprite.GetAbsoluteWidth().ShouldBe(60);
    }

    [Fact]
    public void MaintainFileAspectRatio_TrimmedFrameDrivingHeight_UsesTheOriginalAspect()
    {
        SpriteRuntime sprite = CreateSprite(originalWidth: 30, originalHeight: 10, trimX: 5, trimY: 0);
        sprite.WidthUnits = DimensionUnitType.Absolute;
        sprite.Width = 60;
        sprite.HeightUnits = DimensionUnitType.MaintainFileAspectRatio;
        sprite.Height = 100;

        sprite.GetAbsoluteHeight().ShouldBe(20);
    }
}
