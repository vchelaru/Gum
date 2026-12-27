using System;
using System.Collections.Generic;
using System.CommandLine.Builder;
using System.CommandLine.Help;
using System.Linq;
using System.Text;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;

namespace Gum.Cli.Commands;

/// <summary>
/// The part of <c>gumcli edit --help</c> after the options: a complete operations file and what its values mean.
/// </summary>
public static class EditHelp
{
    /// <summary>
    /// An operations file that works on any new project.
    /// </summary>
    public const string ExampleOperations = """
        {
          "version": 1,
          "operations": [
            { "op": "addComponent", "name": "HealthBar" },
            { "op": "setVariables", "element": "HealthBar", "values": { "Width": 200, "Height": 24 } },
            { "op": "addInstance", "element": "HealthBar", "name": "Fill", "type": "Rectangle", "dock": "Left",
              "values": { "Width": 60, "WidthUnits": "PercentageOfParent", "IsFilled": true, "FillRed": 200, "FillGreen": 0, "FillBlue": 0 } },
            { "op": "exposeVariable", "element": "HealthBar", "instance": "Fill", "variable": "Width", "name": "FillPercent" },
            { "op": "addCategory", "element": "HealthBar", "name": "Level" },
            { "op": "addState", "element": "HealthBar", "category": "Level", "name": "Normal" },
            { "op": "addState", "element": "HealthBar", "category": "Level", "name": "Low" },
            { "op": "setVariables", "element": "HealthBar", "category": "Level", "state": "Low", "instance": "Fill",
              "values": { "FillRed": 255, "FillGreen": 140 } },
            { "op": "addScreen", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "Player", "type": "HealthBar", "anchor": "TopLeft", "margin": 16 },
            { "op": "addInstance", "element": "Hud", "name": "Enemy", "type": "HealthBar", "anchor": "TopRight", "margin": 16,
              "values": { "FillPercent": 15, "LevelState": "Low" } },
            { "op": "setVariables", "element": "Hud", "instance": ["Player", "Enemy"], "add": { "Width": 20, "Y": 10 } }
          ]
        }
        """;

    /// <summary>
    /// Adds the text to <c>edit</c>'s help only, not to the command's description, which <c>gumcli --help</c> prints too.
    /// </summary>
    public static CommandLineBuilder UseEditHelp(this CommandLineBuilder builder) =>
        builder.UseHelp(context =>
        {
            if (context.Command.Name == "edit")
            {
                context.HelpBuilder.CustomizeLayout(_ => HelpBuilder.Default.GetLayout().Append(help => help.Output.WriteLine(GetText())));
            }
        });

    private static string GetText()
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("Example operations file:");
        text.AppendLine(ExampleOperations);
        text.AppendLine();
        text.AppendLine("Setting values (setVariables):");
        text.AppendLine("  instance      One instance or a list. Leave it out to set the element's own variables, or to name them \"Fill.Width\".");
        text.AppendLine("  values        Variables and their new values. gumcli describe lists the names and the current values.");
        text.AppendLine("                A Polygon's Points: [[0, 0], [32, 0], [16, 32], [0, 0]]. The last point repeats the first.");
        text.AppendLine("                A color is one value: \"FillColor\": \"#5C3E2C\". Two more digits set the alpha.");
        text.AppendLine("  add           Numbers to add to the current values. Negative numbers subtract.");
        text.AppendLine("  multiply      Numbers to multiply the current values by. 1.2 is 20% more.");
        text.AppendLine($"  anchor        Sets the position: {string.Join(", ", Enum.GetNames<Anchor>())}.");
        text.AppendLine($"  dock          Sets the position and the size that fills the parent: {string.Join(", ", Enum.GetNames<Dock>())}.");
        text.AppendLine("  margin        Pixels to keep free at the edges that anchor or dock uses.");
        text.AppendLine("  addInstance takes values, anchor, dock and margin too.");
        text.AppendLine("  Its children is a list of instances to put in the new one, with the same fields except op, element and parent:");
        text.AppendLine("  { \"op\": \"addInstance\", \"element\": \"Hud\", \"name\": \"Panel\", \"type\": \"Container\", \"children\": [ { \"name\": \"Label\", \"type\": \"Text\" } ] }");
        text.AppendLine("  An instance can't have the name of a standard variable, such as Red, Width or Text.");
        text.AppendLine();
        text.AppendLine("Copying and moving instances (copyInstance, moveInstanceToElement):");
        text.AppendLine("  { \"op\": \"copyInstance\", \"element\": \"Hud\", \"instance\": \"Player\", \"newName\": \"Second\", \"add\": { \"Y\": 40 } }");
        text.AppendLine("  Children, values and references come along. moveInstanceToElement takes the instance out of its element.");
        text.AppendLine("  newName       One name for each instance. Without it, a taken name gets a number.");
        text.AppendLine("  toElement     The Screen or Component to put it in. copyInstance stays in the same one without it.");
        text.AppendLine("  parent        An instance, a slot (\"Tabs.ContentPanelInstance\"), or \"\" for none.");
        text.AppendLine("  Both take values, add, anchor, dock and margin too.");
        text.AppendLine("  category, state  Make those changes in this state, when the copy is in the same element.");
        text.AppendLine("  A copy in the same element keeps its values in every state. Another element only gets the Default state's.");
        text.AppendLine();
        text.AppendLine("Color sets, for components that come in several color schemes:");
        text.AppendLine("  { \"version\": 1, \"colorSets\": { \"Dark\": { \"accent\": \"#3FA7D6\" }, \"White\": { \"accent\": \"#C2410C\" } }, \"operations\": [ ... ] }");
        text.AppendLine("  A color variable takes a color's name: \"FillColor\": \"@accent\". Every set needs the same names.");
        text.AppendLine("  An instance of the component picks a set with \"ColorSetState\": \"White\". Without it, it shows the first set.");
        text.AppendLine("  The colors are saved in the component Styles, as DarkAccent and WhiteAccent.");
        text.AppendLine();
        text.AppendLine("Category states:");
        text.AppendLine("  An instance picks a state through the variable <Category>State, so the category Level gives \"LevelState\": \"Low\".");
        text.AppendLine("  All states of a category set the same variables. Setting one in Low also gives Normal the default state's value.");
        text.AppendLine();
        text.AppendLine("WidthUnits and HeightUnits, what the number in Width or Height means:");
        AppendTable(text, UnitMeanings.Dimensions.Select(pair => (UnitMeanings.GetName(pair.Key), pair.Value)));
        text.AppendLine("  The size of the content includes the X or Y of the children: a child at Y 12 makes it 12 taller.");
        text.AppendLine();
        text.AppendLine("XUnits and YUnits, what the number in X or Y means. XOrigin and YOrigin pick the point of the object that goes there:");
        AppendTable(text, UnitMeanings.Positions.Select(pair => (pair.Key.ToString(), pair.Value)));
        text.AppendLine();
        text.Append("gumcli edit --schema lists every operation.");
        return text.ToString();
    }

    private static void AppendTable(StringBuilder text, IEnumerable<(string Name, string Meaning)> rows)
    {
        foreach ((string name, string meaning) in rows)
        {
            text.AppendLine($"  {name.PadRight(30)}{meaning}");
        }
    }
}
