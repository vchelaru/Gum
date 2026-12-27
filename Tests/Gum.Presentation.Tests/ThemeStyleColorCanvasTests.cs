using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// With Default selected, the canvas shows a theme control in the colors its Enabled state references from the
/// theme's Styles, after a Styles color edit too, whether the Default state repeats the reference or not: viewing
/// the component itself (the Enabled state is layered on Default, #6857) and an instance of it in a screen.
/// </summary>
public class ThemeStyleColorCanvasTests : BaseTestClass
{
    // Each Styles color channel moves by this much, so a value the edit did not reach shows.
    private const int Shift = 101;

    private static readonly string[] Channels = { "Red", "Green", "Blue" };

    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public sealed class ColorRenderable : InvisibleRenderable
    {
        public int Red { get; set; }
        public int Green { get; set; }
        public int Blue { get; set; }
        public int FillRed { get; set; }
        public int FillGreen { get; set; }
        public int FillBlue { get; set; }
        public int StrokeRed { get; set; }
        public int StrokeGreen { get; set; }
        public int StrokeBlue { get; set; }
        public int DropshadowRed { get; set; }
        public int DropshadowGreen { get; set; }
        public int DropshadowBlue { get; set; }
    }

    public ThemeStyleColorCanvasTests()
    {
        GumExpressionService.Initialize();
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new ColorRenderable()
                : null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        base.Dispose();
    }

    public static IEnumerable<object[]> Templates() =>
        new[] { "FormsTemplate" }
            .Concat(new[] { "Base", "Bubblegum", "DarkPro", "Editor", "ForestGlade", "Hazard", "Meadow", "Neon", "Retro95" }
                .Select(theme => Path.Combine("FormsThemes", theme)))
            .Select(template => new object[] { template });

    [Theory]
    [MemberData(nameof(Templates))]
    public void DefaultSelected_StylesColorsEdited_ComponentAndInstanceShowEnabledStateStylesColors(string template)
    {
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), template, "GumProject.gumx"));
        result.Success.ShouldBeTrue(result.ErrorMessage);
        GumProjectSave project = result.Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave styles = Styles(project);

        // The tool's reaction to a Styles edit: every state reading Styles applies its rows again.
        foreach (VariableSave variable in styles.DefaultState!.Variables)
        {
            if (variable.Value is int value && Channels.Any(channel => variable.Name.EndsWith(channel)))
            {
                variable.Value = (value + Shift) % 256;
            }
        }
        new VariableReferenceCascade().ApplyToElementsReading(styles, _ => null, isFullCommit: true);

        List<string> wrong = new List<string>();
        int checkedRows = 0;
        ScreenSave screen = new ScreenSave { Name = "ColorScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        List<(string Instance, string Owner, string Left, string Right)> screenRows = new();
        foreach (ComponentSave component in project.Components)
        {
            List<(string Owner, string Left, string Right)> rows = GetEnabledStylesColorRows(project, component).ToList();
            if (rows.Count == 0)
            {
                continue;
            }

            GraphicalUiElement root = StateSelectionCanvasHarness.Show(component, component.DefaultState!);
            foreach ((string owner, string left, string right) in rows)
            {
                checkedRows++;
                Compare(component.Name, root.GetGraphicalUiElementByName(owner)!, left, ReadStylesColor(project, right), $"{owner}.{left} = {right}", wrong);
            }

            string instanceName = "I" + screen.Instances.Count;
            screen.Instances.Add(new InstanceSave { Name = instanceName, BaseType = component.Name, ParentContainer = screen });
            screenRows.AddRange(rows.Select(row => (instanceName, row.Owner, row.Left, row.Right)));
        }
        project.Screens.Add(screen);

        GraphicalUiElement screenRoot = StateSelectionCanvasHarness.Show(screen, screen.DefaultState!);
        foreach ((string instance, string owner, string left, string right) in screenRows)
        {
            GraphicalUiElement target = screenRoot.GetGraphicalUiElementByName(instance)!.GetGraphicalUiElementByName(owner)!;
            Compare("screen " + instance, target, left, ReadStylesColor(project, right), $"{owner}.{left} = {right}", wrong);
        }

        checkedRows.ShouldBeGreaterThan(0);
        wrong.ShouldBeEmpty(string.Join("\n", wrong));
    }

    private static void Compare(string where, GraphicalUiElement target, string composite, int[] expected, string row, List<string> wrong)
    {
        ColorRenderable renderable = (ColorRenderable)target.RenderableComponent!;
        int[] shown = ChannelNames(composite)
            .Select(name => (int)typeof(ColorRenderable).GetProperty(name)!.GetValue(renderable)!)
            .ToArray();
        if (!shown.SequenceEqual(expected))
        {
            wrong.Add($"{where} {row}: shows {string.Join(",", shown)}, Styles has {string.Join(",", expected)}");
        }
    }

    private static ComponentSave Styles(GumProjectSave project) =>
        project.Components.Single(item => item.Name == "Styles" || item.Name.EndsWith("/Styles"));

    // Rows that read a Styles color, on an instance of a standard element (what the canvas draws), in the state a
    // behavior line reading IsEnabled (or naming a constant) picks with the Forms defaults: Enabled, EnabledOff for a
    // checkable control.
    private static IEnumerable<(string Owner, string Left, string Right)> GetEnabledStylesColorRows(GumProjectSave project, ComponentSave component)
    {
        string stylesName = "Components/" + Styles(project).Name + ".";
        List<string> activeNames = BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(component).Select(item => item.Name).ToList();
        foreach (StateSaveCategory category in component.Categories)
        {
            bool drivenByIsEnabled = component.Behaviors
                .Select(reference => project.Behaviors.FirstOrDefault(item => item.Name == reference.BehaviorName))
                .OfType<BehaviorSave>()
                .SelectMany(behavior => behavior.ToolOnlyVariableReferences)
                .Where(line => line.StartsWith(category.Name + "State "))
                .Select(line => line.Split('=', 2)[1].Trim())
                .Any(right => right.Contains("IsEnabled") || (right.StartsWith('"') && right.Count(item => item == '"') == 2));
            StateSave? enabled = category.States.FirstOrDefault(item => activeNames.Contains(item.Name));
            if (!drivenByIsEnabled || enabled == null)
            {
                continue;
            }

            foreach (VariableListSave list in enabled.VariableLists.Where(item => item.GetRootName() == "VariableReferences" && item.SourceObject != null))
            {
                InstanceSave? owner = component.GetInstance(list.SourceObject!);
                if (owner == null || ObjectFinder.Self.GetElementSave(owner) is not StandardElementSave)
                {
                    continue;
                }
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

    private static int[] ReadStylesColor(GumProjectSave project, string right)
    {
        string path = right.Substring(("Components/" + Styles(project).Name + ".").Length);
        string instance = path.Substring(0, path.LastIndexOf('.'));
        string composite = path.Substring(path.LastIndexOf('.') + 1);
        StateSave stylesDefault = Styles(project).DefaultState!;
        return ChannelNames(composite)
            .Select(name => Convert.ToInt32(stylesDefault.GetValueRecursive($"{instance}.{name}")))
            .ToArray();
    }
}
