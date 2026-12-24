using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// <c>@Texture.Width</c> against the tool's real wireframe tree: the row reads the texture the Sprite shows, and a
/// change of the Sprite's SourceFile re-applies it. Same conventions as <see cref="CanvasScenarioTests"/>.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class TextureReferenceCanvasTests
{
    private const string PixelArtRow =
        "Width = (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width) * Floor(@Parent.Width / (@TextureAddress == TextureAddress.Custom ? @TextureWidth : @Texture.Width))";

    [Fact]
    public void SourceFileChange_OfASpriteReadingItsTexture_ReappliesTheRow()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            SavePng(Path.Combine(canvas.Project.ProjectFolder, "a.png"), 30, 20);
            SavePng(Path.Combine(canvas.Project.ProjectFolder, "b.png"), 25, 10);

            ComponentSave button = canvas.Project.AddComponent("Button");
            TestAppBuilder.Services.GetRequiredService<ISelectedState>().SelectedElement = button;
            canvas.AddInstance(button, "Holder", "Container", x: 0, y: 0, width: 100, height: 100);
            InstanceSave sprite = canvas.AddInstance(button, "Spr", "Sprite", x: 0, y: 0, width: 10, height: 10);
            StateSave state = button.DefaultState!;
            state.SetValue("Holder.WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
            state.SetValue("Spr.WidthUnits", DimensionUnitType.Absolute, "DimensionUnitType");
            state.SetValue("Spr.Parent", "Holder", "string");
            SetSourceFile(state, sprite, "a.png", oldValue: null);

            VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Spr.VariableReferences" };
            list.Value.Add(PixelArtRow);
            state.VariableLists.Add(list);
            TestAppBuilder.Services.GetRequiredService<IVariableReferenceLogic>()
                .DoVariableReferenceReaction(button, sprite, "VariableReferences", state, "Spr.VariableReferences", trySave: false);

            // 30 * Floor(100 / 30)
            state.GetValue("Spr.Width").ShouldBe(90f);
            list.Value.ShouldBe([PixelArtRow], "a valid row is never commented out");

            SetSourceFile(state, sprite, "b.png", oldValue: "a.png");

            // 25 * Floor(100 / 25)
            state.GetValue("Spr.Width").ShouldBe(100f);
        });
    }

    private static void SetSourceFile(StateSave state, InstanceSave sprite, string value, string? oldValue)
    {
        state.SetValue("Spr.SourceFile", value, "string");
        TestAppBuilder.Services.GetRequiredService<ISetVariableLogic>()
            .PropertyValueChanged("SourceFile", oldValue, sprite, state);
    }

    // A blank RGBA PNG of the given size, written by hand so the test needs no image library.
    private static void SavePng(string path, int width, int height)
    {
        using MemoryStream pixels = new MemoryStream();
        using (System.IO.Compression.ZLibStream zlib = new System.IO.Compression.ZLibStream(pixels, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            byte[] row = new byte[1 + width * 4];
            for (int y = 0; y < height; y++)
            {
                zlib.Write(row);
            }
        }

        using FileStream file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", pixels.ToArray());
        WriteChunk(file, "IEND", []);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        byte[] length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        byte[] typeAndData = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        stream.Write(typeAndData);
        byte[] crc = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeAndData));
        stream.Write(crc);
    }

    private static uint Crc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }
        return ~crc;
    }
}
