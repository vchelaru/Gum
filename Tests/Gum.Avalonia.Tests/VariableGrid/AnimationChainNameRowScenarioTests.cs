using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Shouldly;
using System.IO;
using System.Linq;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>The Current Chain Name row, whose options come from the chain file in Source File.</summary>
public class AnimationChainNameRowScenarioTests
{
    [AvaloniaFact]
    public void SettingSourceFileToAChainFile_TurnsCurrentChainNameIntoADropDown_WithoutReselecting()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Hero.achx"), """
            <AnimationChainArraySave>
              <AnimationChain>
                <Name>Walk</Name>
              </AnimationChain>
              <AnimationChain>
                <Name>Run</Name>
              </AnimationChain>
            </AnimationChainArraySave>
            """);
        ComponentSave component = grid.Project.AddComponent("Hero");
        InstanceSave sprite = grid.Project.AddInstance(component, "SpriteInstance", "Sprite");
        InstanceSave nineSlice = grid.Project.AddInstance(component, "NineSliceInstance", "NineSlice");

        foreach (InstanceSave instance in new[] { sprite, nineSlice })
        {
            grid.Select(instance);
            grid.Row("CurrentChainName").Displayer.ShouldBeOfType<TextBoxDisplay>();

            grid.TypeAndEnter("SourceFile", "Hero.achx");
            VariableGridHarness.StoredValue(component, instance.Name + ".SourceFile").ShouldBe("Hero.achx");

            grid.Combo("CurrentChainName").Items.Cast<object>().Select(item => item.ToString())
                .ShouldBe(new[] { "Walk", "Run" });

            grid.TypeAndEnter("SourceFile", "");
            grid.Row("CurrentChainName").Displayer.ShouldBeOfType<TextBoxDisplay>();
        }
    }

    [AvaloniaFact]
    public void SelectingAnotherSprite_ShowsThatSpritesCurrentChainNameEditor()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Hero.achx"), """
            <AnimationChainArraySave>
              <AnimationChain>
                <Name>Walk</Name>
              </AnimationChain>
            </AnimationChainArraySave>
            """);
        ComponentSave component = grid.Project.AddComponent("Hero");
        InstanceSave animated = grid.Project.AddInstance(component, "Animated", "Sprite");
        InstanceSave still = grid.Project.AddInstance(component, "Still", "Sprite");
        component.GetDefaultStateOrThrow().SetValue("Animated.SourceFile", "Hero.achx", "string");

        grid.Select(animated);
        grid.Row("CurrentChainName").Displayer.ShouldBeOfType<ComboBoxDisplay>();

        grid.Select(still);
        grid.Row("CurrentChainName").Displayer.ShouldBeOfType<TextBoxDisplay>();

        grid.Select(animated);
        grid.Combo("CurrentChainName").Items.Cast<object>().Select(item => item.ToString())
            .ShouldBe(new[] { "Walk" });
    }
}
