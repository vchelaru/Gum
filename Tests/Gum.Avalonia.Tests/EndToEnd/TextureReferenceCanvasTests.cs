using Avalonia;
using Avalonia.Media.Imaging;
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

    private static void SavePng(string path, int width, int height)
    {
        using RenderTargetBitmap bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        bitmap.Save(path);
    }
}
