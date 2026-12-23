using Avalonia.Headless.XUnit;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>The sizes that are unset until typed: Min and Max Width and Height, and a NineSlice's shared source cut (#9470).</summary>
public class NullableSizeRowScenarioTests
{
    [AvaloniaTheory]
    [InlineData("MinWidth")]
    [InlineData("MinHeight")]
    [InlineData("MaxWidth")]
    [InlineData("MaxHeight")]
    public void SizeOnAnInstance_ShowsUnset_TypingStoresIt_AndIsNullClearsIt(string variable)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clip = grid.Project.AddInstance(list, "Clip", "Container");
        grid.Select(clip);
        grid.Member(variable).Value.ShouldBeNull();
        grid.ShowsSetMarker(variable).ShouldBeFalse();
        grid.TextField(variable).IsEffectivelyEnabled.ShouldBeFalse();

        grid.ClickIsNull(variable);
        grid.TypeAndEnter(variable, "120");

        VariableSave stored = list.DefaultState!.GetVariableSave("Clip." + variable)!;
        // ShouldBeOfType because ShouldBe on an object takes 120.0 for 120f.
        stored.Value.ShouldBeOfType<float>().ShouldBe(120f);
        stored.Type.ShouldBe("float?");
        VariableGridHarness.StoredValue(grid.ReadSaved(list), "Clip." + variable).ShouldBeOfType<float>().ShouldBe(120f);

        grid.ClickIsNull(variable);

        grid.Member(variable).Value.ShouldBeNull();
        VariableGridHarness.StoredValue(list, "Clip." + variable).ShouldBeNull();
        VariableGridHarness.StoredValue(grid.ReadSaved(list), "Clip." + variable).ShouldBeNull();
    }

    [AvaloniaFact]
    public void NineSliceSharedSourceWidthStoredAsFloat_ShowsLinked_AndATypedWidthReloads()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = grid.Project.AddComponent("Panel");
        grid.Project.AddInstance(panel, "Frame", "NineSlice");
        panel.DefaultState!.SetValue("Frame.CustomFrameTextureCoordinateWidth", 6f, "float");
        ReloadAndSelectFrame(grid);
        SourceCut(grid).UniformTextBox.Text.ShouldBe("6");
        SourceCut(grid).IsLinked.ShouldBeTrue();

        grid.Input.TypeAndEnter(SourceCut(grid).UniformTextBox, "4");
        grid.Settle();

        VariableGridHarness.StoredValue(grid.ReadSaved(panel), "Frame.CustomFrameTextureCoordinateWidth").ShouldBeOfType<float>().ShouldBe(4f);
        ReloadAndSelectFrame(grid);
        SourceCut(grid).UniformTextBox.Text.ShouldBe("4");
        SourceCut(grid).IsLinked.ShouldBeTrue();
    }

    private static FrameTextureCoordinateDisplay SourceCut(VariableGridHarness grid) =>
        grid.Editor<FrameTextureCoordinateDisplay>("CustomFrameTextureCoordinateWidth");

    private static void ReloadAndSelectFrame(VariableGridHarness grid)
    {
        grid.Project.SaveAndReload();
        grid.Select(grid.Project.Project.Components.Single().GetInstance("Frame")!);
    }
}
