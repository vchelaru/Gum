using Gum.StateAnimation.Runtime;
using System.Collections.Generic;
using Gum;
using System;
using System.IO;
using System.Xml.Serialization;
using Gum.DataTypes;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using Shouldly;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Drives the animation side of hot reload through <see cref="GumHotReloadManager.PerformReload"/>
/// directly (bypassing the FileSystemWatcher + debounce). Reload reads animations from the live
/// <em>source</em> directory by enumerating its <c>*Animations.ganx</c> files through a
/// <see cref="Gum.Bundle.LooseFileGumFileProvider"/> — this replaced the old per-element
/// <c>FileManager.FileExists</c> probe + <c>RelativeDirectory</c> swap. Empty roots keep the
/// structural <see cref="GumHotReloadManager.ApplyDiff"/> a no-op so the test isolates the
/// animation-loading path.
/// </summary>
public class HotReloadAnimationReloadTests : BaseTestClass
{
    [Fact]
    public void PerformReload_loads_animations_from_the_source_directory()
    {
        string sourceDirectory = Path.Combine(
            Path.GetTempPath(), "HotReloadAnimationReloadTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);

        try
        {
            // A minimal real project on disk is enough — the reloaded project only needs to load;
            // the animation comes from the sibling .ganx the Gum tool would have just saved.
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            new GumProjectSave().Save(gumxPath, saveElements: false);

            string screensDirectory = Path.Combine(sourceDirectory, "Screens");
            Directory.CreateDirectory(screensDirectory);
            File.WriteAllBytes(Path.Combine(screensDirectory, "MainScreenAnimations.ganx"), Ganx());

            GumHotReloadManager manager = new GumHotReloadManager(
                Gum.GumService.ApplyProjectTextureFilter, GumAnimationLoader.LoadAnimationsFromProvider,
                path => RenderingLibrary.Content.LoaderManager.Self.Dispose(path));
            manager.Start(gumxPath);
            // Release the OS watcher immediately; Start has already recorded the source path.
            manager.Stop();

            manager.PerformReload(Array.Empty<GraphicalUiElement>());

            GumProjectSave reloaded = ObjectFinder.Self.GumProjectSave!;
            reloaded.ShouldNotBeNull();
            ElementAnimationsSave animation = reloaded.ElementAnimations.ShouldHaveSingleItem();
            animation.ElementName.ShouldBe("MainScreen");
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void PerformReload_loads_listed_animations_for_explicit_references_project()
    {
        string sourceDirectory = Path.Combine(
            Path.GetTempPath(), "HotReloadAnimationReloadTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);

        try
        {
            GumProjectSave project = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences };
            ScreenSave screen = new ScreenSave { Name = "MainScreen" };
            screen.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = screen });
            screen.AnimationFiles.Add("Screens/Listed.ganx");
            project.Screens.Add(screen);
            project.ScreenReferences.Add(new ElementReference { Name = "MainScreen", ElementType = ElementType.Screen });
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            project.Save(gumxPath, saveElements: true);
            File.WriteAllBytes(Path.Combine(sourceDirectory, "Screens", "Listed.ganx"), Ganx());
            File.WriteAllBytes(Path.Combine(sourceDirectory, "Screens", "MainScreenAnimations.ganx"), Ganx());

            GumHotReloadManager manager = new GumHotReloadManager(
                Gum.GumService.ApplyProjectTextureFilter, GumAnimationLoader.LoadAnimationsFromProvider,
                path => RenderingLibrary.Content.LoaderManager.Self.Dispose(path));
            manager.Start(gumxPath);
            manager.Stop();

            manager.PerformReload(Array.Empty<GraphicalUiElement>());

            ObjectFinder.Self.GumProjectSave!.ElementAnimations.ShouldHaveSingleItem().ElementName.ShouldBe("MainScreen");
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // A visual already on screen gets the animations the reloaded file has, as one built after the reload does.
    [Fact]
    public void PerformReload_animation_added_to_file_reaches_existing_visual()
    {
        ReloadAfterEdit(GumProjectSave.GumxVersions.ExplicitAnimationFileReferences,
            path => WriteAnimations(path, "Grow", "Shrink"), out GraphicalUiElement visual);

        visual.GetAnimation("Shrink").ShouldNotBeNull();
    }

    // Before version 11 no element lists its animation file, so deleting it is not a missing file.
    [Fact]
    public void PerformReload_animation_file_deleted_removes_its_animations_from_existing_visual()
    {
        HotReloadResult result = ReloadAfterEdit(GumProjectSave.GumxVersions.ExplicitAnimationFileReferences - 1,
            File.Delete, out GraphicalUiElement visual);

        visual.Animations.ShouldBeNull();
        result.IsClean.ShouldBeTrue();
    }

    [Fact]
    public void PerformReload_animation_file_deleted_keeps_animations_added_in_code()
    {
        AnimationRuntime coded = new AnimationRuntime { Name = "Coded" };

        ReloadAfterEdit(GumProjectSave.GumxVersions.ExplicitAnimationFileReferences - 1,
            File.Delete, out GraphicalUiElement visual, beforeReload: built => built.Animations!.Add(coded));

        visual.Animations.ShouldBe(new[] { coded });
    }

    // Builds MyComponent with a Grow animation file, edits that file on disk and reloads.
    private static HotReloadResult ReloadAfterEdit(GumProjectSave.GumxVersions version, Action<string> editAnimationFile,
        out GraphicalUiElement visual, Action<GraphicalUiElement>? beforeReload = null)
    {
        string sourceDirectory = Path.Combine(
            Path.GetTempPath(), "HotReloadAnimationReloadTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);

        try
        {
            GumProjectSave project = new GumProjectSave { Version = (int)version };
            ComponentSave component = new ComponentSave { Name = "MyComponent", BaseType = "Container" };
            component.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = component });
            if (project.UsesExplicitAnimationFileReferences)
            {
                component.AnimationFiles.Add("Components/MyComponentAnimations.ganx");
            }
            project.Components.Add(component);
            project.ComponentReferences.Add(new ElementReference { Name = "MyComponent", ElementType = ElementType.Component });
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            project.Save(gumxPath, saveElements: true);
            string animationPath = Path.Combine(sourceDirectory, "Components", "MyComponentAnimations.ganx");
            WriteAnimations(animationPath, "Grow");

            GumProjectSave loaded = GumProjectSave.Load(gumxPath, out _)!;
            ObjectFinder.Self.GumProjectSave = loaded;
            loaded.Initialize();
            GumAnimationLoader.LoadAnimationsFromProvider(loaded, new Gum.Bundle.LooseFileGumFileProvider(sourceDirectory));
            visual = ObjectFinder.Self.GetComponent("MyComponent")!.ToGraphicalUiElement();
            visual.GetAnimation("Grow").ShouldNotBeNull();
            beforeReload?.Invoke(visual);

            editAnimationFile(animationPath);
            GumHotReloadManager manager = new GumHotReloadManager(
                Gum.GumService.ApplyProjectTextureFilter, GumAnimationLoader.LoadAnimationsFromProvider,
                path => RenderingLibrary.Content.LoaderManager.Self.Dispose(path));
            List<HotReloadResult> results = new List<HotReloadResult>();
            manager.ReloadFinished += results.Add;
            manager.Start(gumxPath);
            manager.Stop();

            manager.PerformReload(new GraphicalUiElement[] { visual });

            return results.ShouldHaveSingleItem();
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    private static void WriteAnimations(string path, params string[] animationNames)
    {
        ElementAnimationsSave save = new ElementAnimationsSave { ElementName = "MyComponent" };
        foreach (string name in animationNames)
        {
            save.Animations.Add(new AnimationSave { Name = name });
        }
        save.Save(path);
    }

    private static byte[] Ganx()
    {
        ElementAnimationsSave save = new ElementAnimationsSave();
        save.ElementName = "WRONG"; // loader must overwrite from the file path
        XmlSerializer serializer = FileManager.GetXmlSerializer(typeof(ElementAnimationsSave));
        using MemoryStream memoryStream = new MemoryStream();
        serializer.Serialize(memoryStream, save);
        return memoryStream.ToArray();
    }
}
