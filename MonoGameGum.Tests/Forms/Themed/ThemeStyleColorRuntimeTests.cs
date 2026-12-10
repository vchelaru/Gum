using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// A theme control shows the Styles colors its Enabled state references, also after the Styles colors change,
/// whether or not its Default state repeats the reference: the Forms control applies its category state when it
/// is created, after a <c>RefreshStyles</c> and after a hot reload.
/// </summary>
public class ThemeStyleColorRuntimeTests : FileThemeInputTestBase
{
    // Each Styles color channel moves by this much, so a value the Styles change did not reach shows.
    private const int Shift = 101;

    private static readonly string[] Channels = { "Red", "Green", "Blue" };

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void EveryControl_StylesColorsChanged_ShowsTheNewColorsItsEnabledStateReferences(string theme)
    {
        GumProjectSave project = LoadFresh(theme);
        ShiftStylesColors(project);
        project.ApplyAllVariableReferences();

        List<string> wrong = new List<string>();
        int checkedRows = 0;
        foreach (ComponentSave component in project.Components)
        {
            List<(string Owner, string Left, string Right)> rows = GetEnabledStylesColorRows(project, component).ToList();
            if (rows.Count == 0)
            {
                continue;
            }

            GraphicalUiElement visual = component.ToGraphicalUiElement();
            foreach ((string owner, string left, string right) in rows)
            {
                // Text holds its color as channels on every runtime; the headless shape renderables here drop fill colors.
                if (visual.GetGraphicalUiElementByName(owner) is not Gum.GueDeriving.TextRuntime target)
                {
                    continue;
                }
                int[] shown = ReadColor(target, left);
                int[] expected = ReadStylesColor(project, right);
                checkedRows++;
                if (!shown.SequenceEqual(expected))
                {
                    wrong.Add($"{component.Name} {owner}.{left} = {right}: shows {string.Join(",", shown)}, Styles has {string.Join(",", expected)}");
                }
            }
        }

        checkedRows.ShouldBeGreaterThan(0);
        wrong.ShouldBeEmpty(string.Join("\n", wrong));
    }

    [Fact]
    public void HazardButton_StylesColorChangedThenRefreshStyles_ShowsNewColor()
    {
        GumProjectSave project = LoadFresh("Hazard");
        Button button = PlaceButton(project);
        ComponentSave styles = Styles(project);
        SetColor(styles, "Background", "Fill", (11, 22, 33));

        project.ApplyAllVariableReferences();
        Gum.GumService.Default.RefreshStyles();

        ReadColor(button.Visual.GetGraphicalUiElementByName("TextInstance")!, "Color").ShouldBe(new[] { 11, 22, 33 });
    }

    [Fact]
    public void HazardButton_StylesColorChangedThenHotReload_ShowsNewColor()
    {
        GumProjectSave oldProject = LoadFresh("Hazard");
        Button button = PlaceButton(oldProject);
        GraphicalUiElement screenVisual = button.Visual.Parent as GraphicalUiElement ?? button.Visual;

        // What the tool saves after a Styles edit: the new Styles value, and every reference row re-applied.
        GumProjectSave newProject = LoadFresh("Hazard");
        newProject.Screens.Add(CopyScreen(oldProject.Screens.Last()));
        SetColor(Styles(newProject), "Background", "Fill", (11, 22, 33));
        newProject.ApplyAllVariableReferences();
        Gum.GumHotReloadManager.ApplyDiff(new[] { screenVisual }, newProject, RenderingLibrary.SystemManagers.Default, oldProject);
        Driver.Step(2);

        ReadColor(button.Visual.GetGraphicalUiElementByName("TextInstance")!, "Color").ShouldBe(new[] { 11, 22, 33 });
    }

    private Button PlaceButton(GumProjectSave project)
    {
        ScreenSave screen = new ScreenSave { Name = "AloneScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Hazard/Button", ParentContainer = screen });
        // Off the cursor, so the button shows Enabled rather than Highlighted.
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.X", Type = "float", Value = 300f, SetsValue = true });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Y", Type = "float", Value = 300f, SetsValue = true });
        project.Screens.Add(screen);
        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement();
        screenVisual.AddToRoot();
        Driver.Step(2);
        return (Button)((InteractiveGue)screenVisual.GetGraphicalUiElementByName("Box")!).FormsControlAsObject!;
    }

    private static ScreenSave CopyScreen(ScreenSave screen)
    {
        ScreenSave copy = new ScreenSave { Name = screen.Name };
        StateSave state = screen.DefaultState!.Clone();
        state.ParentContainer = copy;
        copy.States.Add(state);
        foreach (InstanceSave instance in screen.Instances)
        {
            copy.Instances.Add(new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, ParentContainer = copy });
        }
        return copy;
    }

    // A project of its own: these tests change the Styles values, so the shared cached project is not used.
    private static GumProjectSave LoadFresh(string theme)
    {
        string themeFolder = theme.Length == 0 ? "FormsTemplate" : System.IO.Path.Combine("FormsThemes", theme);
        string gumx = System.IO.Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", themeFolder, "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        project.ApplyAllVariableReferences();
        StandardRuntimeRegistrations.Register();
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        return project;
    }

    private static ComponentSave Styles(GumProjectSave project) =>
        project.Components.Single(item => item.Name == "Styles" || item.Name.EndsWith("/Styles"));

    private static void ShiftStylesColors(GumProjectSave project)
    {
        foreach (VariableSave variable in Styles(project).DefaultState!.Variables)
        {
            if (variable.Value is int value && Channels.Any(channel => variable.Name.EndsWith(channel)))
            {
                variable.Value = (value + Shift) % 256;
            }
        }
    }

    private static void SetColor(ComponentSave styles, string instance, string prefix, (int Red, int Green, int Blue) color)
    {
        styles.DefaultState!.SetValue($"{instance}.{prefix}Red", color.Red, "int");
        styles.DefaultState!.SetValue($"{instance}.{prefix}Green", color.Green, "int");
        styles.DefaultState!.SetValue($"{instance}.{prefix}Blue", color.Blue, "int");
    }

    // Rows that read a Styles color in the state a behavior line reading IsEnabled (or naming a constant) picks with
    // the Forms defaults: Enabled, EnabledOff for a checkable control.
    private static IEnumerable<(string Owner, string Left, string Right)> GetEnabledStylesColorRows(GumProjectSave project, ComponentSave component)
    {
        string stylesName = "Components/" + Styles(project).Name + ".";
        List<BehaviorSave> behaviors = component.Behaviors
            .Select(reference => project.Behaviors.FirstOrDefault(item => item.Name == reference.BehaviorName))
            .OfType<BehaviorSave>()
            .ToList();
        Dictionary<string, object?> formsDefaults = new();
        foreach (VariableSave property in behaviors.SelectMany(behavior => behavior.FormsProperties))
        {
            formsDefaults.TryAdd(property.Name, property.Value);
        }
        foreach (StateSaveCategory category in component.Categories)
        {
            string? categoryLine = behaviors.SelectMany(behavior => behavior.ToolOnlyVariableReferences)
                .Where(line => line.StartsWith(category.Name + "State "))
                .Select(line => line.Split('=', 2)[1].Trim())
                .FirstOrDefault(item => item.Contains("IsEnabled") || (item.StartsWith('"') && item.Count(c => c == '"') == 2));
            if (categoryLine == null)
            {
                continue;
            }
            Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax syntax = Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseExpression(
                Gum.Expressions.EvaluatedSyntax.ConvertToCSharpSyntax(categoryLine));
            string? stateName = Gum.Expressions.EvaluatedSyntax.FromSyntaxNodeUsingDefaultsOnly(syntax,
                name => formsDefaults.TryGetValue(name, out object? value) ? value : null)?.Value as string;
            StateSave? enabled = category.States.FirstOrDefault(item => item.Name == stateName);
            if (enabled == null)
            {
                continue;
            }

            foreach (VariableListSave list in enabled.VariableLists.Where(item => item.GetRootName() == "VariableReferences" && item.SourceObject != null))
            {
                foreach (string line in list.ValueAsIList!.OfType<string>())
                {
                    string[] parts = line.Split('=', 2);
                    if (parts.Length < 2) { continue; }
                    string left = parts[0].Trim();
                    string right = parts[1].Trim();
                    if (left.EndsWith("Color") && right.StartsWith(stylesName) && right.EndsWith("Color"))
                    {
                        yield return (list.SourceObject!, left, right);
                    }
                }
            }
        }
    }

    // FillColor reads FillRed/FillGreen/FillBlue, Color reads Red/Green/Blue.
    private static string[] ChannelNames(string composite)
    {
        string prefix = composite.Substring(0, composite.Length - "Color".Length);
        return Channels.Select(channel => prefix + channel).ToArray();
    }

    // The runtime holds the color as channels or as one Color, on the visual or on its renderable.
    private static int[] ReadColor(GraphicalUiElement target, string composite)
    {
        foreach (object? holder in new object?[] { target, target.RenderableComponent })
        {
            if (holder?.GetType().GetProperty(composite)?.GetValue(holder) is Microsoft.Xna.Framework.Color color)
            {
                return new int[] { color.R, color.G, color.B };
            }
        }

        return ChannelNames(composite).Select(name =>
        {
            target.TryGetProperty(name, out object? value).ShouldBeTrue($"{target.Name}.{name} on {target.GetType().Name}/{target.RenderableComponent?.GetType().Name}");
            return System.Convert.ToInt32(value);
        }).ToArray();
    }

    private static int[] ReadStylesColor(GumProjectSave project, string right)
    {
        // Components/Hazard/Styles.Accent.FillColor
        string path = right.Substring(("Components/" + Styles(project).Name + ".").Length);
        string instance = path.Substring(0, path.LastIndexOf('.'));
        string composite = path.Substring(path.LastIndexOf('.') + 1);
        StateSave stylesDefault = Styles(project).DefaultState!;
        return ChannelNames(composite)
            .Select(name => System.Convert.ToInt32(stylesDefault.GetValueRecursive($"{instance}.{name}")))
            .ToArray();
    }
}
