using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Gum;
using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Mvvm;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;

namespace NativeAotSmoke.Harness;

/// <summary>
/// The members Gum reaches only through reflection, which the trimmer must be told to keep (#10017). Runs in the NativeAOT
/// build and in the PublishTrimmed one. A failure lists every broken check, not only the first.
/// </summary>
internal static class TrimChecks
{
    public static void Run()
    {
        List<string> failures = new List<string>();
#if NET10_0_OR_GREATER
        // .NET 8's XmlSerializer throws under NativeAOT here: "GetSetMemberValueDelegateWithType ... is missing native code".
        Check(failures, ".achx load", LoadAchx);
        Check(failures, ".ganx load", LoadGanx);
#endif
        Check(failures, "XML .fnt load", LoadXmlFnt);
        Check(failures, "save class clones", CloneSaveClasses);
        Check(failures, "event bound to a Gum control's method", BindEventToGumMethod);
        Check(failures, "event bound to a game control's method", BindEventToGameControlMethod);
        Check(failures, "event bound to a game visual's method", BindEventToGameVisualMethod);
        Check(failures, "properties", FindProperties);
        ThrowIfAny(failures);
    }

    /// <summary>Checks a .gumx project, which only the PublishTrimmed build can load.</summary>
    public static void RunGumx(GumProjectSave project)
    {
        List<string> failures = new List<string>();
        Check(failures, ".gumx load", () =>
        {
            ScreenSave screen = project.Screens.Single();
            Expect(screen.Instances.Single().BaseType, "Container");
            Expect(screen.Categories.Single().States.Single().Name, "On");
            Expect(screen.DefaultState!.VariableLists.Single().ValueAsIList[0], "Y = Box.X");
            GraphicalUiElement visual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
            GraphicalUiElement box = visual.GetGraphicalUiElementByName("Box")!;
            Expect(box.X, 12.5f);
            Expect(box.Y, 12.5f);
            Expect(box.Width, 150f);
            visual.ApplyState(screen.Categories.Single().States.Single());
            Expect(box.X, 40f);
        });
        Check(failures, "unused save class kept for .gumx", () => Expect(FindUnusedSaveClass() != null, true));
        ThrowIfAny(failures);
    }

    /// <summary>Checks what only the NativeAOT build does: it drops the XML save classes and refuses to read or write XML.</summary>
    public static void RunNativeAot()
    {
        List<string> failures = new List<string>();
        Check(failures, "unused save class dropped", () => Expect(FindUnusedSaveClass(), null));
        Check(failures, "XML saving refused", RefuseXmlSaving);
        // Version 1 takes the paths that no other check covers: the compact ones also refuse in GetCompactSerializer.
        const int version = 1;
        Check(failures, "element file refused", () => RefuseXmlFile("Source.gucx", "<ComponentSave />",
            file => ElementReference.DeserializeElement<ComponentSave>(file, version)));
        Check(failures, "behavior file refused", () => RefuseXmlFile("Source.behx", "<BehaviorSave />",
            file => BehaviorReference.DeserializeBehavior(file, version)));
        Check(failures, "element text refused", () => ExpectRefused(nameof(ComponentSave),
            _ => GumFileSerializer.DeserializeElementSave<ComponentSave>("<ComponentSave />", version)));
        Check(failures, "behavior text refused", () => ExpectRefused(nameof(BehaviorSave),
            _ => GumFileSerializer.DeserializeBehaviorSave("<BehaviorSave />", version)));
        Check(failures, "element bytes refused", () => ExpectRefused("Source",
            name => new ComponentSave { Name = name }.GetFileBytes(isJsonFormat: false, useCompactFormat: false)));
        Check(failures, "project bytes refused", () => ExpectRefused(nameof(GumProjectSave),
            _ => new GumProjectSave { Version = version }.GetFileBytes(isJsonFormat: false)));
        Check(failures, ".gumj snapshot", ExportJsonSnapshot);
        ThrowIfAny(failures);
    }

    // Joined at runtime: a constant name would make the trimmer keep the class. Nothing in the harness uses it.
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Checks whether the trimmer kept the class.")]
    private static Type? FindUnusedSaveClass() =>
        typeof(GumProjectSave).Assembly.GetType(string.Join(".", "Gum", "DataTypes", "PluginSettingsSave"));

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "GumTrimChecks_" + Guid.NewGuid());

    private static void RefuseXmlSaving()
    {
        string folder = TempFolder();
        ExpectRefused(Path.Combine(folder, "Snap.gumx"), file => GumService.Default.ExportSnapshot(file));
        ExpectRefused(Path.Combine(folder, "Project.gumx"), file => new GumProjectSave().Save(file, saveElements: true));
        foreach (bool useCompactFormat in new[] { false, true })
        {
            ExpectRefused(Path.Combine(folder, "Source.gucx"), file => new ComponentSave { Name = "Source" }.Save(file, useCompactFormat));
            ExpectRefused(Path.Combine(folder, "Source.behx"), file => new BehaviorSave { Name = "Source" }.Save(file, useCompactFormat));
        }
        Expect(Directory.Exists(folder), false);
    }

    private static void RefuseXmlFile(string name, string xml, Action<string> load)
    {
        string folder = TempFolder();
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, name);
            File.WriteAllText(file, xml);
            ExpectRefused(file, load);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void ExpectRefused(string fileOrTypeName, Action<string> action)
    {
        try
        {
            action(fileOrTypeName);
        }
        catch (NotSupportedException ex) when (ex.Message.Contains(fileOrTypeName) && ex.Message.Contains(".gumj"))
        {
            return;
        }
        throw new InvalidOperationException($"{fileOrTypeName} was not refused");
    }

    private static void ExportJsonSnapshot()
    {
        string folder = TempFolder();
        ContainerRuntime box = new ContainerRuntime { Name = "Box", Width = 123 };
        box.AddToRoot();
        try
        {
            string file = Path.Combine(folder, "Snap.gumj");
            GumService.Default.ExportSnapshot(file);
            InstanceSave instance = GumProjectSave.Load(file)!.Screens.Single().Instances.Single(item => item.Name == "Box");
            Expect(instance.BaseType, "Container");
        }
        finally
        {
            box.RemoveFromRoot();
            Directory.Delete(folder, recursive: true);
        }
    }

#if NET10_0_OR_GREATER
    private static string AnimationFile(string name) => Path.Combine(AppContext.BaseDirectory, "Content", "Animations", name);

    private static void LoadAchx()
    {
        AnimationChainListSave list = AnimationChainListSave.FromFile(AnimationFile("Walk.achx"));
        AnimationChainSave chain = list.AnimationChains.Single();
        Expect(chain.Name, "Walk");
        Expect(chain.Frames.Count, 2);
        Expect(chain.Frames[1].LeftCoordinate, 16f);
        Expect(chain.Frames[1].FrameLength, .1f);
    }

    private static void LoadGanx()
    {
        AnimationSave animation = ElementAnimationsSave.Load(AnimationFile("IconAnimations.ganx")).Animations.Single();
        Expect(animation.Name, "Go");
        Expect(animation.States[1].StateName, "Mode/On");
        Expect(animation.States[1].Time, 1.5f);
        Expect(animation.Animations.Single().Name, "Other");
        Expect(animation.Events.Single().Name, "Done");
    }
#endif

    private static void LoadXmlFnt()
    {
        ParsedFontFile font = new ParsedFontFile(
            "<font><info face=\"Arial\" size=\"18\" outline=\"0\"/><common lineHeight=\"21\" base=\"17\" scaleW=\"256\" scaleH=\"256\" pages=\"1\"/>" +
            "<pages><page id=\"0\" file=\"a.png\"/></pages><chars count=\"1\">" +
            "<char id=\"65\" x=\"1\" y=\"2\" width=\"3\" height=\"4\" xoffset=\"0\" yoffset=\"0\" xadvance=\"5\" page=\"0\" chnl=\"15\"/></chars></font>");
        Expect(font.Common?.LineHeight, 21);
        Expect(font.Chars.Single().XAdvance, 5);
    }

    private static void CloneSaveClasses()
    {
        ComponentSave component = new ComponentSave { Name = "Source", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default" };
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 5f, SetsValue = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Y = X");
        state.VariableLists.Add(references);
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Sprite" });

        ComponentSave clone = component.Clone();
        Expect(clone.Name, "Source");
        Expect(clone.States.Single().Variables.Single().Value, 5f);
        Expect(clone.States.Single().VariableLists.Single().ValueAsIList.Count, 1);
        Expect(clone.Instances.Single().Name, "Child");
        Expect(new ScreenSave { Name = "Main" }.Clone().Name, "Main");
        Expect(new InstanceSave { Name = "Child" }.Clone().Name, "Child");
        Expect(references.Clone().Value.Single(), "Y = X");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "EventViewModel keeps its event.")]
    private static void BindEventToGumMethod()
    {
        EventViewModel viewModel = new EventViewModel();
        ListBox listBox = new ListBox { Height = 50, BindingContext = viewModel };
        listBox.AddToRoot();
        for (int i = 0; i < 20; i++)
        {
            listBox.Items.Add(i);
        }
        listBox.SetBinding(nameof(ListBox.ScrollToBottom), nameof(EventViewModel.Raised));
        viewModel.Raise();
        listBox.RemoveFromRoot();
        Expect(listBox.VerticalScrollBarValue > 0, true);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "EventViewModel keeps its event.")]
    private static void BindEventToGameControlMethod()
    {
        EventViewModel viewModel = new EventViewModel();
        GameControl control = new GameControl { BindingContext = viewModel };
        control.SetBinding(nameof(GameControl.HandleRaised), nameof(EventViewModel.Raised));
        viewModel.Raise();
        Expect(control.RaisedCount, 1);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "EventViewModel keeps its event.")]
    private static void BindEventToGameVisualMethod()
    {
        EventViewModel viewModel = new EventViewModel();
        GameVisual visual = new GameVisual { BindingContext = viewModel };
        visual.SetBinding(nameof(GameVisual.HandleRaised), nameof(EventViewModel.Raised));
        viewModel.Raise();
        Expect(visual.RaisedCount, 1);
    }

    // Names only: reading or setting one of these properties here would keep it and disarm the check.
    private static void FindProperties()
    {
        List<string> missing = new List<string>();
        void Find(object owner, Func<string, bool> has, params string[] names) =>
            missing.AddRange(names.Where(name => !has(name)).Select(name => $"{owner.GetType().Name}.{name}"));
        void FindOnControl(FrameworkElement control, params string[] names) =>
            Find(control, name => control.GetType().GetProperty(name) != null, names);
        void FindOnVisual(GraphicalUiElement visual, params string[] names) =>
            Find(visual, name => visual.GetType().GetProperty(name) != null, names);
        void FindOnRenderable(IRenderableIpso renderable, params string[] names) =>
            Find(renderable, name => renderable.GetType().GetProperty(name) != null, names);

        FindOnControl(new Slider(), nameof(Slider.IsMoveToPointEnabled), nameof(Slider.TicksFrequency), nameof(Slider.IsSnapToTickEnabled));
        FindOnControl(new TextBox(), nameof(TextBox.MaxLength), nameof(TextBox.CaretIndex), nameof(TextBox.AcceptsReturn));
        FindOnControl(new Splitter(), nameof(Splitter.ResizeBehavior));
        FindOnVisual(new TextRuntime(), nameof(TextRuntime.OutlineThickness), nameof(TextRuntime.LineHeightMultiplier));
        SpriteRuntime sprite = new SpriteRuntime();
        FindOnVisual(sprite, nameof(SpriteRuntime.FlipVertical), nameof(SpriteRuntime.AnimationChainSpeed));
        FindOnRenderable((IRenderableIpso)sprite.RenderableComponent!, nameof(Sprite.FlipVertical), nameof(Sprite.Animate));
        if (missing.Count > 0)
        {
            throw new InvalidOperationException("missing " + string.Join(", ", missing));
        }
    }

    private static void Check(List<string> failures, string name, Action check)
    {
        try
        {
            check();
            Console.WriteLine($"[native-aot-smoke] trim check ok: {name}");
        }
        catch (Exception ex)
        {
            failures.Add($"{name}: {ex.GetType().Name}: {ex.Message} ({ex.GetBaseException().Message})");
        }
    }

    private static void Expect<T>(T actual, T expected)
    {
        if (!Equals(actual, expected))
        {
            throw new InvalidOperationException($"expected {expected?.ToString() ?? "null"}, got {actual?.ToString() ?? "null"}");
        }
    }

    private static void ThrowIfAny(List<string> failures)
    {
        if (failures.Count > 0)
        {
            throw new InvalidOperationException("trim checks failed:\n  " + string.Join("\n  ", failures));
        }
    }

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicEvents)]
    private sealed class EventViewModel : ViewModel
    {
        public event Action? Raised;

        public void Raise() => Raised?.Invoke();
    }

    private sealed class GameControl : FrameworkElement
    {
        public GameControl() : base(new ContainerRuntime())
        {
        }

        public int RaisedCount { get; private set; }

        public void HandleRaised() => RaisedCount++;
    }

    private sealed class GameVisual : ContainerRuntime
    {
        public int RaisedCount { get; private set; }

        public void HandleRaised() => RaisedCount++;
    }
}
