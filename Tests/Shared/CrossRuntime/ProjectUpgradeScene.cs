using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.ProjectServices.Upgrading;

namespace Gum.Tests.Shared.CrossRuntime;

/// <summary>
/// A project as an older Gum saved it, using every standard element type, for checking that raising the version does not
/// change how it draws (#9460). Linked into each runtime's screenshot test project.
/// </summary>
public static class ProjectUpgradeScene
{
    public const string ScreenName = "Screen";
    public const int Width = 420;
    public const int Height = 200;

    /// <summary>Every version a project can be upgraded from.</summary>
    public static IEnumerable<object[]> OlderVersions =>
        Enumerable.Range(1, GumProjectSave.NativeVersion - 1).Select(version => new object[] { version });

    /// <summary>
    /// Writes the project into <paramref name="folder"/> and returns the .gumx path. Its standards lack the variables that
    /// versions above <paramref name="version"/> add.
    /// </summary>
    /// <param name="hasLegacyShapes">Whether to add the older shapes with a drop shadow, which only Skia draws.</param>
    public static string CreateProject(string folder, int version, bool hasLegacyShapes)
    {
        string projectPath = Path.Combine(folder, "Project.gumx");
        new ProjectCreator().Create(projectPath);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;

        ScreenSave screen = new ScreenSave { Name = ScreenName };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        void Set(string name, string type, object value) =>
            state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
        void Add(string name, string baseType, float x, float y)
        {
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = screen });
            Set($"{name}.X", "float", x);
            Set($"{name}.Y", "float", y);
            Set($"{name}.Width", "float", 60f);
            Set($"{name}.Height", "float", 60f);
        }

        Add("Rectangle", "Rectangle", 20, 20);
        Add("GreenRectangle", "Rectangle", 100, 20);
        Set("GreenRectangle.Red", "int", 0);
        Set("GreenRectangle.Green", "int", 255);
        Add("Circle", "Circle", 180, 20);
        Add("Text", "Text", 260, 20);
        Set("Text.Text", "string", "Score [Color=Red]10[/Color]");
        Set("Text.Width", "float", 140f);
        Add("Polygon", "Polygon", 200, 110);
        Add("Stack", "Container", 280, 110);
        Set("Stack.ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
        foreach (string child in new[] { "First", "Second" })
        {
            Add(child, "Rectangle", 0, 0);
            Set($"{child}.Height", "float", 20f);
            Set($"{child}.Parent", "string", "Stack");
        }

        foreach (StandardElementSave standard in project.StandardElements)
        {
            RemoveVariablesAbove(standard, version);
        }
        // Below version 3 these four colored the outline, and later standards do not have them.
        foreach (string name in version < (int)GumProjectSave.GumxVersions.ShapeVariableExpansion ? new[] { "Rectangle", "Circle" } : Array.Empty<string>())
        {
            StateSave defaults = project.StandardElements.Single(standard => standard.Name == name).DefaultState!;
            foreach ((string channel, int value) in new[] { ("Alpha", 255), ("Red", 230), ("Green", 60), ("Blue", 20) })
            {
                defaults.Variables.Add(new VariableSave { Name = channel, Type = "int", Value = value, SetsValue = true });
            }
        }

        if (hasLegacyShapes)
        {
            StandardElementsManager.Self.RegisterExtendedDefaultStates();
            // One with a different blur on each axis, as those standards were saved, and one with the same.
            AddLegacyStandard(project, version, "RoundedRectangle", blurX: 0, blurY: 3);
            AddLegacyStandard(project, version, "Arc", blurX: 9, blurY: 9);
            Add("RoundedRectangle", "RoundedRectangle", 20, 110);
            Add("Arc", "Arc", 120, 110);
        }

        project.Version = version;
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = ScreenName, ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }

    /// <summary>Upgrades the project the way the tool's menu command does.</summary>
    public static void Upgrade(string projectPath)
    {
        string? error = new ProjectVersionUpgrader(new ProjectLoader(), new ProjectSaver(new StateVariableSorter()))
            .Upgrade(projectPath, GumProjectSave.NativeVersion);
        if (error != null)
        {
            throw new InvalidOperationException(error);
        }
    }

    /// <summary>Changes only the version number in the project file, as a text editor would.</summary>
    public static void RaiseVersionByHand(string projectPath)
    {
        string text = File.ReadAllText(projectPath);
        string raised = text.Replace("<Version>2</Version>", $"<Version>{GumProjectSave.NativeVersion}</Version>");
        if (raised == text)
        {
            throw new InvalidOperationException("The project file has no version 2 tag.");
        }
        File.WriteAllText(projectPath, raised);
    }

    private static void AddLegacyStandard(GumProjectSave project, int version, string name, float blurX, float blurY)
    {
        StandardElementSave standard = new StandardElementSave { Name = name };
        StateSave defaults = StandardElementsManager.Self.GetDefaultStateFor(name)!.Clone();
        defaults.Name = "Default";
        defaults.ParentContainer = standard;
        standard.States.Add(defaults);
        RemoveVariablesAbove(standard, version);

        void Set(string variableName, string type, object value)
        {
            defaults.Variables.RemoveAll(variable => variable.Name == variableName);
            defaults.Variables.Add(new VariableSave { Name = variableName, Type = type, Value = value, SetsValue = true });
        }
        Set("HasDropshadow", "bool", true);
        Set("DropshadowOffsetX", "float", 6f);
        Set("DropshadowOffsetY", "float", 6f);
        Set("DropshadowAlpha", "int", 255);
        Set("DropshadowRed", "int", 255);
        Set("DropshadowGreen", "int", 0);
        Set("DropshadowBlue", "int", 0);
        Set("Red", "int", 20);
        Set("Green", "int", 60);
        Set("DropshadowBlurX", "float", blurX);
        Set("DropshadowBlurY", "float", blurY);

        project.StandardElements.Add(standard);
        project.StandardElementReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Standard });
    }

    private static void RemoveVariablesAbove(StandardElementSave standard, int version)
    {
        StateSave? builtIn = StandardElementsManager.Self.TryGetDefaultStateFor(standard.Name, throwExceptionOnMissing: false);
        if (builtIn == null)
        {
            return;
        }
        string[] newer = builtIn.Variables.Where(variable => variable.MinimumGumxVersion > version).Select(variable => variable.Name).ToArray();
        standard.DefaultState!.Variables.RemoveAll(variable => newer.Contains(variable.Name));
    }
}
