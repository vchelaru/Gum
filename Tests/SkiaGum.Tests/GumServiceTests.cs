using System;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

public class GumServiceTests : BaseTestClass
{
    [Fact]
    public void ExportSnapshot_ShouldWriteLoadableProjectFromLiveRoot()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "SkiaExportSnapshotTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(tempDirectory);
        try
        {
            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100);

            ContainerRuntime panel = new() { Name = "Panel" };
            TextRuntime label = new() { Name = "Label" };
            label.Text = "Hi";
            panel.AddChild(label);
            GumService.Default.Root.AddChild(panel);

            string gumxPath = Path.Combine(tempDirectory, "Live." + GumProjectSave.ProjectExtension);
            GumService.Default.ExportSnapshot(gumxPath);

            GumProjectSave loaded = GumProjectSave.Load(gumxPath, out GumLoadResult loadResult);

            loaded.ShouldNotBeNull();
            loadResult.ErrorMessage.ShouldBeNullOrEmpty();
            loadResult.MissingFiles.ShouldBeEmpty();

            // The screen is named after the file; the live tree is flattened into instances.
            ScreenSave loadedScreen = loaded.Screens.First(s => s.Name == "Live");
            loadedScreen.Instances.Select(i => i.Name).ShouldBe(new[] { "Panel", "Label" }, ignoreOrder: true);
        }
        finally
        {
            try { Directory.Delete(tempDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void LoadAnimations_ThrowsException_WhenNoProjectLoaded()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

#pragma warning disable CS0618 // Type or member is obsolete
        var exception = Should.Throw<InvalidOperationException>(() => GumService.Default.LoadAnimations());
#pragma warning restore CS0618

        exception.Message.ShouldContain("You must first load a project before attempting to load its animations");
    }

    [Fact]
    public void LoadAnimations_LoadsAnimationsFromLoadedProjectDirectory()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaLoadAnimationsTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        try
        {
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            new GumProjectSave().Save(gumxPath, saveElements: false);

            string screensDirectory = Path.Combine(sourceDirectory, "Screens");
            Directory.CreateDirectory(screensDirectory);
            var animation = new Gum.StateAnimation.SaveClasses.ElementAnimationsSave { ElementName = "WRONG" };
            var serializer = ToolsUtilities.FileManager.GetXmlSerializer(typeof(Gum.StateAnimation.SaveClasses.ElementAnimationsSave));
            using (var writer = new StreamWriter(Path.Combine(screensDirectory, "MainScreenAnimations.ganx")))
            {
                serializer.Serialize(writer, animation);
            }

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);

#pragma warning disable CS0618 // Type or member is obsolete
            GumService.Default.LoadAnimations();
#pragma warning restore CS0618

            GumProjectSave project = Gum.Managers.ObjectFinder.Self.GumProjectSave!;
            project.ElementAnimations.ShouldHaveSingleItem().ElementName.ShouldBe("MainScreen");
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // Issue #5228: a .gumpkg bundle resolves through GumBundleLoader, and LoadAnimations enumerates
    // the bundle, the same as the MonoGame/raylib GumService. Initializing again restores the stream
    // hook the first bundle replaced instead of stacking a second one on it.
    [Fact]
    public void Initialize_WithGumpkg_LoadsProjectAndAnimationsFromBundle()
    {
        string stagingDirectory = Path.Combine(Path.GetTempPath(), "SkiaBundleStaging_" + Path.GetRandomFileName());
        string bundleDirectory = Path.Combine(Path.GetTempPath(), "SkiaBundle_" + Path.GetRandomFileName());
        Directory.CreateDirectory(stagingDirectory);
        Directory.CreateDirectory(bundleDirectory);
        Func<string, Stream>? hookBefore = ToolsUtilities.FileManager.CustomGetStreamFromFile;
        try
        {
            string gumxPath = Path.Combine(stagingDirectory, "Proj.gumx");
            new GumProjectSave().Save(gumxPath, saveElements: false);
            string animationPath = Path.Combine(stagingDirectory, "Screens", "MainScreenAnimations.ganx");
            Directory.CreateDirectory(Path.GetDirectoryName(animationPath)!);
            var serializer = ToolsUtilities.FileManager.GetXmlSerializer(typeof(Gum.StateAnimation.SaveClasses.ElementAnimationsSave));
            using (var writer = new StreamWriter(animationPath))
            {
                serializer.Serialize(writer, new Gum.StateAnimation.SaveClasses.ElementAnimationsSave());
            }

            string gumpkgPath = Path.Combine(bundleDirectory, "Proj.gumpkg");
            using (FileStream bundleStream = File.Create(gumpkgPath))
            {
                Gum.Bundle.GumBundleWriter.Write(bundleStream, new[]
                {
                    ("Proj.gumx", File.ReadAllBytes(gumxPath)),
                    ("Screens/MainScreenAnimations.ganx", File.ReadAllBytes(animationPath)),
                });
            }

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumpkgPath);

            GumService.Default.CurrentProjectResolution.ShouldNotBeNull();
            GumService.Default.CurrentProjectResolution!.UsedBundle.ShouldBeTrue();
#pragma warning disable CS0618 // Type or member is obsolete
            GumService.Default.LoadAnimations();
#pragma warning restore CS0618
            Gum.Managers.ObjectFinder.Self.GumProjectSave!.ElementAnimations
                .ShouldHaveSingleItem().ElementName.ShouldBe("MainScreen");

            GumService.Default.Initialize(surface.Canvas, 200, 100, gumpkgPath);

            GumService.Default.CurrentProjectResolution!.PreviousHook.ShouldBe(hookBefore);

            // A hook the host installs after the bundle load is the host's; re-initializing keeps it.
            Func<string, Stream> hostHook = path => throw new FileNotFoundException(path);
            ToolsUtilities.FileManager.CustomGetStreamFromFile = hostHook;
            GumService.Default.Initialize(surface.Canvas, 200, 100);
            ToolsUtilities.FileManager.CustomGetStreamFromFile.ShouldBe(hostHook);
        }
        finally
        {
            try { Directory.Delete(stagingDirectory, recursive: true); } catch { /* best-effort */ }
            try { Directory.Delete(bundleDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // Issue #5285: tearing down a bundle-loaded service puts back the stream hook the bundle replaced.
    [Fact]
    public void Uninitialize_AfterGumpkgLoad_RestoresPreviousStreamHook()
    {
        string stagingDirectory = Path.Combine(Path.GetTempPath(), "SkiaBundleUninit_" + Path.GetRandomFileName());
        Directory.CreateDirectory(stagingDirectory);
        Func<string, Stream>? hookBefore = ToolsUtilities.FileManager.CustomGetStreamFromFile;
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        try
        {
            string gumxPath = Path.Combine(stagingDirectory, "Proj.gumx");
            new GumProjectSave().Save(gumxPath, saveElements: false);
            string gumpkgPath = Path.Combine(stagingDirectory, "Proj.gumpkg");
            byte[] gumxBytes = File.ReadAllBytes(gumxPath);
            File.Delete(gumxPath);
            using (FileStream bundleStream = File.Create(gumpkgPath))
            {
                Gum.Bundle.GumBundleWriter.Write(bundleStream, new[] { ("Proj.gumx", gumxBytes) });
            }
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumpkgPath);
            ToolsUtilities.FileManager.CustomGetStreamFromFile.ShouldNotBe(hookBefore);

            GumService.Default.Uninitialize();

            ToolsUtilities.FileManager.CustomGetStreamFromFile.ShouldBe(hookBefore);
            GumService.Default.CurrentProjectResolution.ShouldBeNull();
        }
        finally
        {
            GumService.Default.Initialize(surface.Canvas, 200, 100);
            try { Directory.Delete(stagingDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // Issue #5232: the tool saves a Standard element's animations beside it, as
    // Standards/{Name}Animations.ganx, so loading must map that path back to the element name.
    [Fact]
    public void LoadAnimations_FindsAnimationSavedBesideStandardElement()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaLoadStandardAnimationsTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        try
        {
            GumProjectSave projectToSave = new GumProjectSave();
            StandardElementSave container = new StandardElementSave { Name = "Container" };
            container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
            projectToSave.StandardElements.Add(container);
            projectToSave.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            projectToSave.Save(gumxPath, saveElements: true);

            var animations = new Gum.StateAnimation.SaveClasses.ElementAnimationsSave();
            animations.Animations.Add(new Gum.StateAnimation.SaveClasses.AnimationSave { Name = "Pulse" });
            var serializer = ToolsUtilities.FileManager.GetXmlSerializer(typeof(Gum.StateAnimation.SaveClasses.ElementAnimationsSave));
            using (var writer = new StreamWriter(Path.Combine(sourceDirectory, ElementReference.StandardSubfolder, "ContainerAnimations.ganx")))
            {
                serializer.Serialize(writer, animations);
            }

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);

#pragma warning disable CS0618 // Type or member is obsolete
            GumService.Default.LoadAnimations();
#pragma warning restore CS0618

            StandardElementSave loadedContainer = Gum.Managers.ObjectFinder.Self.GetStandardElement("Container")!;
            GraphicalUiElement visual = GumRuntime.ElementSaveExtensions.ToGraphicalUiElement(loadedContainer, SystemManagers.Default, addToManagers: false);
            visual.GetAnimation("Pulse").ShouldNotBeNull();
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // A version 11+ project lists its animation files, so Initialize loads them and LoadAnimations adds nothing.
    [Fact]
    public void Initialize_ExplicitAnimationReferencesProject_LoadsListedAnimationsAndLoadAnimationsIsNoOp()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaAutoLoadAnimationsTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        try
        {
            GumProjectSave projectToSave = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences };
            StandardElementSave container = new StandardElementSave { Name = "Container" };
            container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
            container.AnimationFiles.Add("Standards/ContainerAnimations.ganx");
            projectToSave.StandardElements.Add(container);
            projectToSave.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            projectToSave.Save(gumxPath, saveElements: true);

            var animations = new Gum.StateAnimation.SaveClasses.ElementAnimationsSave();
            animations.Animations.Add(new Gum.StateAnimation.SaveClasses.AnimationSave { Name = "Pulse" });
            var serializer = ToolsUtilities.FileManager.GetXmlSerializer(typeof(Gum.StateAnimation.SaveClasses.ElementAnimationsSave));
            using (var writer = new StreamWriter(Path.Combine(sourceDirectory, ElementReference.StandardSubfolder, "ContainerAnimations.ganx")))
            {
                serializer.Serialize(writer, animations);
            }

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);

            GumProjectSave project = Gum.Managers.ObjectFinder.Self.GumProjectSave!;
            project.ElementAnimations.ShouldHaveSingleItem().ElementName.ShouldBe("Container");

#pragma warning disable CS0618 // Type or member is obsolete
            GumService.Default.LoadAnimations();
#pragma warning restore CS0618

            project.ElementAnimations.Count.ShouldBe(1);
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // #6881: a project loaded from a file applies its variable references before the first visual is built, so a
    // file edited by hand (only the last box of a chain changed) shows the end of the chain.
    [Fact]
    public void Initialize_TokenRow_ResolvesFromTheTokenFileAndUninitializeRemovesTheResolver()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaTokens8984_" + Path.GetRandomFileName());
        Directory.CreateDirectory(Path.Combine(sourceDirectory, "Tokens"));
        try
        {
            GumProjectSave projectToSave = new GumProjectSave { Version = (int)GumProjectSave.GumxVersions.DesignTokens };
            StandardElementSave container = new StandardElementSave { Name = "Container" };
            container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
            projectToSave.StandardElements.Add(container);
            projectToSave.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });
            projectToSave.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

            ScreenSave screenToSave = new ScreenSave { Name = "TestScreen" };
            screenToSave.States.Add(new StateSave { Name = "Default", ParentContainer = screenToSave });
            screenToSave.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screenToSave });
            screenToSave.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 33f, SetsValue = true });
            VariableListSave<string> rows = new VariableListSave<string> { Type = "string", Name = "Box.VariableReferences" };
            rows.Value.Add("Width = {Brand:spacing.md}");
            screenToSave.DefaultState.VariableLists.Add(rows);
            projectToSave.Screens.Add(screenToSave);
            projectToSave.ScreenReferences.Add(new ElementReference { Name = screenToSave.Name, ElementType = ElementType.Screen });

            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            projectToSave.Save(gumxPath, saveElements: true);
            File.WriteAllText(Path.Combine(sourceDirectory, "Tokens", "Brand.tokens.json"),
                "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } } } }");

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);

            ScreenSave screen = Gum.Managers.ObjectFinder.Self.GumProjectSave!.Screens.Single(item => item.Name == "TestScreen");
            GraphicalUiElement visual = GumRuntime.ElementSaveExtensions.ToGraphicalUiElement(screen, SystemManagers.Default, addToManagers: false);
            float width = visual.GetGraphicalUiElementByName("Box")!.Width;
            GumService.Default.Uninitialize();

            width.ShouldBe(24f);
            GumRuntime.ElementSaveExtensions.CustomResolveDesignTokens.ShouldBeNull();
        }
        finally
        {
            GumRuntime.RuntimeDesignTokens.Uninstall();
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void Initialize_OnlyTheLastBoxOfAChainEdited_ReaderShowsTheEndOfTheChain()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaFreshLoad6881_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        try
        {
            GumProjectSave projectToSave = new GumProjectSave();
            StandardElementSave container = new StandardElementSave { Name = "Container" };
            container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
            projectToSave.StandardElements.Add(container);
            projectToSave.StandardElementReferences.Add(new ElementReference { Name = "Container", ElementType = ElementType.Standard });

            void AddBox(ElementSave owner, string instance, float width, string? row)
            {
                owner.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = owner });
                owner.DefaultState!.Variables.Add(new VariableSave { Name = instance + ".Width", Type = "float", Value = width, SetsValue = true });
                if (row != null)
                {
                    VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = instance + ".VariableReferences" };
                    list.Value.Add(row);
                    owner.DefaultState.VariableLists.Add(list);
                }
            }

            for (int i = 1; i <= 3; i++)
            {
                ComponentSave chain = new ComponentSave { Name = "Chain" + i, BaseType = "Container" };
                chain.States.Add(new StateSave { Name = "Default", ParentContainer = chain });
                AddBox(chain, "Box", i == 3 ? 110 : 10, i == 3 ? null : "Width = Components/Chain" + (i + 1) + ".Box.Width");
                projectToSave.Components.Add(chain);
                projectToSave.ComponentReferences.Add(new ElementReference { Name = chain.Name, ElementType = ElementType.Component });
            }

            ScreenSave screenToSave = new ScreenSave { Name = "TestScreen" };
            screenToSave.States.Add(new StateSave { Name = "Default", ParentContainer = screenToSave });
            AddBox(screenToSave, "Reader", 10, "Width = Components/Chain1.Box.Width");
            projectToSave.Screens.Add(screenToSave);
            projectToSave.ScreenReferences.Add(new ElementReference { Name = screenToSave.Name, ElementType = ElementType.Screen });

            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            projectToSave.Save(gumxPath, saveElements: true);

            using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);

            ScreenSave screen = Gum.Managers.ObjectFinder.Self.GumProjectSave!.Screens.Single(item => item.Name == "TestScreen");
            GraphicalUiElement visual = GumRuntime.ElementSaveExtensions.ToGraphicalUiElement(screen, SystemManagers.Default, addToManagers: false);

            visual.GetGraphicalUiElementByName("Reader")!.Width.ShouldBe(110f);
        }
        finally
        {
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void FrameworkElement_AddToRoot_ShouldAddVisualToRoot()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        ContainerRuntime visual = new ContainerRuntime();
        FrameworkElement element = new FrameworkElement(visual);
        element.AddToRoot();

        GumService.Default.Root.Children.ShouldContain(visual);
    }

    // The render-only service creates no cursor or keyboard (#6322).
    [Fact]
    public void InterfaceCursorAndKeyboard_OnTheRenderOnlyService_ShouldBeNullUntilSomethingIsInstalled()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        IGumService service = GumService.Default;

        service.Cursor.ShouldBeNull();
        service.Keyboard.ShouldBeNull();
    }

    [Fact]
    public void InterfaceCursorAndKeyboard_OnTheRenderOnlyService_ShouldReturnWhatSetCursorAndSetKeyboardInstalled()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        ICursor cursor = new Moq.Mock<ICursor>().Object;
        IInputReceiverKeyboard keyboard = new Moq.Mock<IInputReceiverKeyboard>().Object;
        IGumService service = GumService.Default;
        try
        {
            Gum.Forms.FormsUtilities.SetCursor(cursor);
            Gum.Forms.FormsUtilities.SetKeyboard(keyboard);

            service.Cursor.ShouldBeSameAs(cursor);
            service.Keyboard.ShouldBeSameAs(keyboard);
        }
        finally
        {
            FrameworkElement.MainCursor = null!;
            FrameworkElement.MainKeyboard = null!;
        }
    }

    [Fact]
    public void Initialize_AfterRegistryReset_RegistersStandardRuntimesAgain()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        GumRuntime.ElementSaveExtensions.Reset();

        GumService.Default.Initialize(surface.Canvas, 200, 100);

        GumRuntime.ElementSaveExtensions.CreateGueForElement(new StandardElementSave { Name = "Text" })
            .ShouldBeAssignableTo<TextRuntime>();
    }

    [Fact]
    public void Initialize_Again_KeepsAHostRegistrationForAStandardType()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        GumRuntime.ElementSaveExtensions.RegisterGueInstantiation("Text", () => new HostTextRuntime());

        try
        {
            GumService.Default.Initialize(surface.Canvas, 200, 100);

            GumRuntime.ElementSaveExtensions.CreateGueForElement(new StandardElementSave { Name = "Text" })
                .ShouldBeOfType<HostTextRuntime>();
        }
        finally
        {
#pragma warning disable CS0618 // The SkiaGum.GueDeriving shim is what SystemManagers registers.
            GumRuntime.ElementSaveExtensions.RegisterGueInstantiation("Text", () => new global::SkiaGum.GueDeriving.TextRuntime());
#pragma warning restore CS0618
        }
    }

    private class HostTextRuntime : TextRuntime
    {
    }

    [Fact]
    public void Initialize_ShouldSetIGumServiceDefault()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        IGumService.Default.ShouldNotBeNull();
        IGumService.Default.ShouldBeSameAs(GumService.Default);
    }

    // Pins issue #4452: the render-only Skia GumService.Initialize used to never call
    // FormsUtilities.InitializeDefaults, so a code-only Forms control got no default Visual
    // registered unless a .gumx project happened to be loaded. Initialize now calls it
    // unconditionally, matching every other backend's GumService. Asserted via the
    // DefaultFormsTemplates registration rather than by constructing a Button -- the render-only
    // Skia GumService never assigns FrameworkElement.MainCursor (see GumServiceSkiaBase), which
    // Button construction requires independent of this fix (same reasoning as
    // MenuPasswordBoxTests's PasswordBox case).
    [Fact]
    public void Initialize_WithNoProjectFile_ShouldRegisterCodeOnlyDefaultFormsVisuals()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        FrameworkElement.DefaultFormsTemplates.ShouldContainKey(typeof(Button));
    }

    // PopupRoot and ModalRoot are added to the main layer by FormsUtilities.InitializeDefaults,
    // before Root. The MonoGame/raylib GumService moves Root to the bottom of the layer so popups
    // (ComboBox dropdowns, menus) and modals draw above the screen instead of under it.
    [Fact]
    public void Initialize_ShouldDrawRootBelowPopupAndModalRoots()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        var renderables = SystemManagers.Default.Renderer.MainLayer.Renderables;
        int rootIndex = renderables.IndexOf((GumService.Default.Root.RenderableComponent as IRenderableIpso)!);
        int popupIndex = renderables.IndexOf((GumService.Default.PopupRoot.RenderableComponent as IRenderableIpso)!);
        int modalIndex = renderables.IndexOf((GumService.Default.ModalRoot.RenderableComponent as IRenderableIpso)!);

        rootIndex.ShouldBe(0);
        popupIndex.ShouldBeGreaterThan(rootIndex);
        modalIndex.ShouldBeGreaterThan(rootIndex);
    }

    // Issue #5230: Uninitialize tears down so the same Default instance can be initialized again
    // without stacking new state on the old.
    [Fact]
    public void Uninitialize_ThenInitialize_StartsFromCleanState()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        GumService.Default.Root.AddChild(new ContainerRuntime());
        InteractiveGue oldPopupRoot = GumService.Default.PopupRoot;

        GumService.Default.Uninitialize();

        GumService.Default.IsInitialized.ShouldBeFalse();
        IGumService.Default.ShouldBeNull();
        FrameworkElement.PopupRoot.ShouldBeNull();
        FrameworkElement.ModalRoot.ShouldBeNull();
        FrameworkElement.DefaultFormsTemplates.ShouldBeEmpty();

        GumService.Default.Initialize(surface.Canvas, 200, 100);

        GumService.Default.Root.Children.ShouldBeEmpty();
        GumService.Default.PopupRoot.ShouldNotBeSameAs(oldPopupRoot);
        FrameworkElement.DefaultFormsTemplates.ShouldContainKey(typeof(Button));
    }

    [Fact]
    public void Uninitialize_AfterProjectLoad_ClearsProjectAndRestoresRelativeDirectory()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaUninitializeTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        // Other tests load projects on the shared Default without tearing down; start clean.
        GumService.Default.Uninitialize();
        string relativeDirectoryBefore = ToolsUtilities.FileManager.RelativeDirectory;
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        try
        {
            string gumxPath = Path.Combine(sourceDirectory, "Proj.gumx");
            new GumProjectSave().Save(gumxPath, saveElements: false);
            GumService.Default.Initialize(surface.Canvas, 200, 100, gumxPath);
            ToolsUtilities.FileManager.RelativeDirectory.ShouldNotBe(relativeDirectoryBefore);

            GumService.Default.Uninitialize();

            Gum.Managers.ObjectFinder.Self.GumProjectSave.ShouldBeNull();
            GumService.Default.LastLoadResult.ShouldBeNull();
            ToolsUtilities.FileManager.RelativeDirectory.ShouldBe(relativeDirectoryBefore);
        }
        finally
        {
            GumService.Default.Initialize(surface.Canvas, 200, 100);
            try { Directory.Delete(sourceDirectory, recursive: true); } catch { /* best-effort */ }
        }
    }

    // A project component with a Forms behavior is registered to a from-file Forms runtime on load.
    // Uninitialize must drop that registration, or a same-named plain component in the next project
    // would still be built as the old project's Forms runtime.
    [Fact]
    public void Uninitialize_RemovesProjectFormsRuntimeRegistrations()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        ComponentSave component = new() { Name = "Foo", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new Gum.DataTypes.Behaviors.ElementBehaviorReference
        {
            BehaviorName = Gum.DataTypes.Behaviors.StandardFormsBehaviorNames.PanelBehaviorName
        });
        GumProjectSave project = new();
        project.Components.Add(component);
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        GumRuntime.ElementSaveExtensions.CreateGueForElement(component)
            .ShouldBeOfType<Gum.Forms.DefaultFromFileVisuals.DefaultFromFilePanelRuntime>();

        GumService.Default.Uninitialize();
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        GumRuntime.ElementSaveExtensions.CreateGueForElement(component)
            .ShouldNotBeOfType<Gum.Forms.DefaultFromFileVisuals.DefaultFromFilePanelRuntime>();
    }

    [Fact]
    public void GumService_ShouldDeriveFromGumServiceSkiaBase()
    {
        typeof(GumServiceSkiaBase).IsAssignableFrom(typeof(GumService)).ShouldBeTrue();
    }

    // A host whose canvas is only readable inside a render pass (a SkiaGameRendering target) passes it
    // each frame instead of pointing Gum at one canvas for good.
    [Fact]
    public void Draw_WithACanvas_DrawsIntoThatCanvasAndNotTheInitializeCanvas()
    {
        using SKSurface initializeSurface = SKSurface.Create(new SKImageInfo(100, 100));
        using SKSurface frameSurface = SKSurface.Create(new SKImageInfo(100, 100));
        GumService.Default.Initialize(initializeSurface.Canvas, 100, 100);
        RectangleRuntime rectangle = new() { Width = 100, Height = 100, FillColor = SKColors.Red, IsFilled = true };
        GumService.Default.Root.AddChild(rectangle);

        GumService.Default.Draw(frameSurface.Canvas);

        PixelAt(frameSurface, 50, 50).ShouldBe(SKColors.Red);
        PixelAt(initializeSurface, 50, 50).Alpha.ShouldBe((byte)0);
    }

    [Fact]
    public void Update_AdvancesRootChildrenByTheTimeSinceThePreviousUpdate()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        FrameCounter counter = new FrameCounter();
        counter.AddToRoot();

        GumService.Default.Update(10);
        GumService.Default.Update(10.5);

        counter.Seconds.ShouldBe(0.5);
    }

    private class FrameCounter : FrameworkElement, IUpdateEveryFrame
    {
        public FrameCounter() : base(new ContainerRuntime())
        {
        }

        public double Seconds { get; private set; }

        void IUpdateEveryFrame.Activity(double secondDifference) => Seconds += secondDifference;
    }

    // Game code written for the other runtimes sizes the canvas from the camera when it zooms:
    // CanvasWidth = Camera.ClientWidth / zoom. That reads 0 unless the host reports the canvas size.
    [Fact]
    public void Initialize_ShouldSetCameraClientSizeAndTopLeftOrigin()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(300, 150));

        GumService.Default.Initialize(surface.Canvas, 300, 150);

        Camera camera = SystemManagers.Default.Renderer.Camera;
        camera.ClientWidth.ShouldBe(300);
        camera.ClientHeight.ShouldBe(150);
        camera.CameraCenterOnScreen.ShouldBe(CameraCenterOnScreen.TopLeft);
    }

    [Fact]
    public void HandleResize_ShouldUpdateCameraClientSize()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(300, 150));
        GumService.Default.Initialize(surface.Canvas, 300, 150);

        GumService.Default.HandleResize(640, 480);

        Camera camera = SystemManagers.Default.Renderer.Camera;
        camera.ClientWidth.ShouldBe(640);
        camera.ClientHeight.ShouldBe(480);
    }

    [Fact]
    public void Draw_WithCameraZoomedAfterInitialize_ShouldKeepTopLeftAtOrigin()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(300, 150));
        GumService.Default.Initialize(surface.Canvas, 300, 150);
        Camera camera = SystemManagers.Default.Renderer.Camera;
        camera.Zoom = 3;
        GraphicalUiElement.CanvasWidth = camera.ClientWidth / 3f;
        GraphicalUiElement.CanvasHeight = camera.ClientHeight / 3f;
        RectangleRuntime rectangle = new() { X = 0, Y = 0, Width = 10, Height = 10, FillColor = SKColors.Red, IsFilled = true };
        GumService.Default.Root.AddChild(rectangle);

        GumService.Default.Draw(surface.Canvas);

        // 10 units at zoom 3 cover pixels 0-29.
        PixelAt(surface, 15, 15).ShouldBe(SKColors.Red);
        PixelAt(surface, 40, 40).Alpha.ShouldBe((byte)0);
    }

    // A ColoredRectangle is a hard-edged solid fill on every other runtime, so the pixel row whose center
    // is inside the rectangle is filled completely. Anti-aliased, a rectangle at a fractional edge leaves
    // a partly covered row, which shows as a seam against a sprite that ends at the same edge.
    [Fact]
    public void ColoredRectangle_AtFractionalEdge_FillsWholePixelRows()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(4, 4));
        GumService.Default.Initialize(surface.Canvas, 4, 4);
        ColoredRectangleRuntime rectangle = new()
        {
            X = 0, Y = 1.4f, Width = 4, Height = 2, Color = SKColors.White,
        };
        GumService.Default.Root.AddChild(rectangle);

        GumService.Default.Draw();

        // Rows 1 and 2 have their centers (1.5, 2.5) inside 1.4..3.4.
        PixelAt(surface, 1, 1).ShouldBe(SKColors.White);
        PixelAt(surface, 1, 2).ShouldBe(SKColors.White);
        PixelAt(surface, 1, 0).Alpha.ShouldBe((byte)0);
        PixelAt(surface, 1, 3).Alpha.ShouldBe((byte)0);
    }

    // Games that zoom shrink the canvas coordinate space after Initialize (CanvasWidth = ClientWidth / zoom)
    // and rely on Update to resize Root to it, as MonoGame and raylib do. Without it, a bottom-aligned
    // child is laid out against the full-size root and lands off screen.
    [Fact]
    public void Update_ShouldSizeRootToTheCurrentCanvas()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(300, 150));
        GumService.Default.Initialize(surface.Canvas, 300, 150);
        ContainerRuntime child = new()
        {
            Width = 10, Height = 10, YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Bottom,
            YUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge,
        };
        GumService.Default.Root.AddChild(child);

        GraphicalUiElement.CanvasWidth = 100;
        GraphicalUiElement.CanvasHeight = 50;
        GumService.Default.Update(0);

        GumService.Default.Root.GetAbsoluteWidth().ShouldBe(100);
        GumService.Default.Root.GetAbsoluteHeight().ShouldBe(50);
        child.GetAbsoluteBottom().ShouldBe(50);
    }

    // Issue #6510: Renderer, CanvasWidth and CanvasHeight are public on the Skia GumService, as on MonoGame.
    [Fact]
    public void Renderer_ShouldBeTheSystemManagersRenderer()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        RenderingLibrary.Graphics.Renderer renderer = GumService.Default.Renderer;

        renderer.ShouldBeSameAs(SystemManagers.Default.Renderer);
    }

    [Fact]
    public void CanvasWidthAndHeight_ShouldReadAndWriteTheGraphicalUiElementCanvas()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);

        GumService.Default.CanvasWidth.ShouldBe(200);
        GumService.Default.CanvasHeight.ShouldBe(100);

        GumService.Default.CanvasWidth = 320;
        GumService.Default.CanvasHeight = 240;

        GraphicalUiElement.CanvasWidth.ShouldBe(320);
        GraphicalUiElement.CanvasHeight.ShouldBe(240);
    }

    // Issue #6510: InitializeForTesting matches MonoGame's: marks the service initialized and makes it
    // IGumService.Default without a canvas.
    [Fact]
    public void InitializeForTesting_ShouldMarkInitializedAndSetIGumServiceDefault()
    {
        IGumService? previousDefault = IGumService.Default;
        GumService sut = new();
        try
        {
            sut.InitializeForTesting();

            sut.IsInitialized.ShouldBeTrue();
            IGumService.Default.ShouldBeSameAs(sut);
        }
        finally
        {
            IGumService.Default = previousDefault;
        }
    }

    private static SKColor PixelAt(SKSurface surface, int x, int y)
    {
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.GetPixel(x, y);
    }
}
