using System;
using System.IO;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Gum.ProjectServices.Screenshot;
using Gum.StateAnimation.SaveClasses;

namespace Gum.Tests.Shared.CrossRuntime;

/// <summary>
/// A component whose animation a screenshot service renders frame by frame (#9379). Component Bar (32 x 16) holds a
/// filled white Rectangle Fill, and animation Grow takes Fill.Width from 0 at 0 s to 32 at 1 s. Rendered at 4 fps over
/// a black background, frame 0 is black at <see cref="ProbeX"/> and frame 2 (0.5 s, Fill 16 wide) is white there.
/// Linked into each runtime's screenshot test project, which supplies the PNG reader.
/// </summary>
public static class ScreenshotAnimationScene
{
    public const string ElementName = "Bar";
    public const string AnimationName = "Grow";
    public const int ProbeX = 8;
    public const int ProbeY = 8;

    public enum ProjectKind
    {
        /// <summary>Version 10 .gumx: animations are found by the BarAnimations.ganx naming convention.</summary>
        PreVersion11Xml,
        /// <summary>Version 10 .gumj with a BarAnimations.ganj.</summary>
        PreVersion11Json,
        /// <summary>The current version: the component lists its animation file.</summary>
        Current,
    }

    /// <summary>Writes the project into <paramref name="folder"/> and returns the project file path.</summary>
    public static string CreateProject(string folder, ProjectKind kind)
    {
        bool isJson = kind == ProjectKind.PreVersion11Json;
        string projectPath = Path.Combine(folder, "Project." + (isJson ? "gumj" : "gumx"));
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        if (kind != ProjectKind.Current)
        {
            project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences - 1;
        }

        ComponentSave component = new ComponentSave { Name = ElementName, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Fill", BaseType = "Rectangle", ParentContainer = component });
        void Set(StateSave target, string name, string type, object value) =>
            target.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
        Set(state, "Width", "float", 32f);
        Set(state, "WidthUnits", "DimensionUnitType", Gum.DataTypes.DimensionUnitType.Absolute);
        Set(state, "Height", "float", 16f);
        Set(state, "HeightUnits", "DimensionUnitType", Gum.DataTypes.DimensionUnitType.Absolute);
        Set(state, "Fill.IsFilled", "bool", true);
        Set(state, "Fill.Height", "float", 16f);
        Set(state, "Fill.Width", "float", 0f);

        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave shortState = new StateSave { Name = "Short", ParentContainer = component };
        StateSave longState = new StateSave { Name = "Long", ParentContainer = component };
        Set(shortState, "Fill.Width", "float", 0f);
        Set(longState, "Fill.Width", "float", 32f);
        category.States.Add(shortState);
        category.States.Add(longState);
        component.Categories.Add(category);

        string animationFile = $"{ElementReference.ComponentSubfolder}/{ElementName}{ElementAnimationsSave.GetFileNameSuffix(isJson)}";
        if (kind == ProjectKind.Current)
        {
            component.AnimationFiles.Add(animationFile);
        }

        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = ElementName, ElementType = ElementType.Component });
        project.Save(projectPath, saveElements: true);

        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = ElementName };
        AnimationSave grow = new AnimationSave { Name = AnimationName, Loops = true };
        grow.States.Add(new AnimatedStateSave { StateName = "Size/Short", Time = 0 });
        grow.States.Add(new AnimatedStateSave { StateName = "Size/Long", Time = 1 });
        animations.Animations.Add(grow);
        animations.Save(Path.Combine(folder, animationFile));

        return projectPath;
    }

    /// <summary>A request that renders <see cref="AnimationName"/> at 4 fps into <paramref name="outputFolder"/>.</summary>
    public static ScreenshotRequest CreateRequest(string projectPath, string outputFolder) => new ScreenshotRequest
    {
        ProjectPath = projectPath,
        ElementName = ElementName,
        OutputPath = outputFolder,
        Width = 40,
        Height = 16,
        BackgroundColor = new ScreenshotColor(0, 0, 0, 255),
        AnimationName = AnimationName,
        FramesPerSecond = 4,
    };

    /// <summary>The path of frame <paramref name="index"/> in <paramref name="outputFolder"/>.</summary>
    public static string FramePath(string outputFolder, int index) =>
        Path.Combine(outputFolder, $"{AnimationName}_{index:000}.png");
}
