using Gum.Managers;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.Dialogs;
using Microsoft.Extensions.DependencyInjection;
namespace Gum.Avalonia.Tests.EndToEnd;
// WIP probe for #9561. Turn the cases that failed (cat, delkids, move, del) into tests, then delete this file.
public class ParentLoopProbe
{
    private static IEnumerable<string> Dump(GumTreeNode n) => n.Nodes.Cast<GumTreeNode>().Select(c => c.Text + "(" + string.Join(" ", Dump(c)) + ")");
    [AvaloniaFact(Skip = "WIP probe: set LOOP (slot, plain, self), ACT (a case below) and LOOP_LOG (a file), and remove this Skip.")]
    public void Run()
    {
        string log = Environment.GetEnvironmentVariable("LOOP_LOG")!; string loop = Environment.GetEnvironmentVariable("LOOP")!; string act = Environment.GetEnvironmentVariable("ACT")!;
        void L(string s) => File.AppendAllText(log, s + "\n");
        L($"[{loop}/{act}] start");
        try {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave slotted = tree.Project.AddComponent("Slotted");
        tree.Project.AddInstance(slotted, "Extra", "Container").IsSlot = true;
        ComponentSave page = tree.Project.AddComponent("Page");
        tree.Project.AddInstance(page, "Host", "Slotted");
        tree.Project.AddInstance(page, "Box", "Container");
        tree.Project.AddInstance(page, "Plain", "Container");
        tree.Project.AddInstance(page, "Leaf", "Text");
        StateSaveCategory cat = new StateSaveCategory { Name = "Cat" }; cat.States.Add(new StateSave { Name = "S", ParentContainer = page }); page.Categories.Add(cat);
        StateSave d = page.GetDefaultStateOrThrow();
        d.SetValue("Leaf.Parent", "Box", "string");
        if (loop == "slot") { d.SetValue("Box.Parent", "Host.Extra", "string"); d.SetValue("Host.Parent", "Box", "string"); }
        if (loop == "plain") { d.SetValue("Box.Parent", "Host", "string"); d.SetValue("Host.Parent", "Box", "string"); }
        if (loop == "self") { d.SetValue("Box.Parent", "Box", "string"); }
        tree.SaveAll();
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        page = tree.Project.Project.Components.Single(c => c.Name == "Page");
        string Par() => string.Join(",", page.Instances.Select(i => i.Name + "<" + page.DefaultState!.GetValue(i.Name + ".Parent")));
        for (int i = 0; i < 4; i++) if (!act.StartsWith("del") && act != "extract") tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        L("  loaded");
        tree.Click(tree.NodeFor(page)); L("  selected page; " + tree.VisibleNodes().Count + " visible; under page: " + string.Join(" ", Dump(tree.NodeFor(page))));
        foreach (InstanceSave i in page.Instances) { try { tree.Click(tree.NodeFor(i)); L("  node ok " + i.Name); } catch (Exception e) { L("  NO NODE " + i.Name + " " + e.Message.Split('\n')[0]); } }
        InstanceSave box = page.GetInstance("Box")!;
        tree.Project.SelectedState.SelectedInstance = box; Dispatcher.UIThread.RunJobs();
        switch (act)
        {
            case "none": tree.Grid.PickComboItem("Parent", "<NONE>"); break;
            case "plain": tree.Grid.PickComboItem("Parent", "Plain"); break;
            case "cat": tree.Project.SelectedState.SelectedStateSave = page.Categories[0].States[0]; Dispatcher.UIThread.RunJobs(); tree.Grid.PickComboItem("Parent", "Plain"); break;
            case "default": tree.Grid.PickSetMarkerMenuItem("Parent", "Make Default"); break;
            case "drag": tree.Drag(tree.NodeFor(box), tree.NodeFor(page.GetInstance("Plain")!)); break;
            case "dragroot": tree.Drag(tree.NodeFor(box), tree.NodeFor(page)); break;
            case "dragin": tree.Drag(tree.NodeFor(page.GetInstance("Plain")!), tree.NodeFor(box)); break;
            case "copy": tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control); L("  copied"); tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control); break;
            case "cut": tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control); L("  cut"); tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control); break;
            case "del": tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true); tree.Press(Key.Delete, PhysicalKey.Delete); break;
            case "delkids": new Gum.Gui.Plugins.InstanceDeletionHelper(TestAppBuilder.Services.GetRequiredService<IDeleteLogic>(), TestAppBuilder.Services.GetRequiredService<IGuiCommands>(), TestAppBuilder.Services.GetRequiredService<IWireframeCommands>(), TestAppBuilder.Services.GetRequiredService<IFileCommands>()).RecursivelyDeleteChildrenOf(box); break;
            case "move": tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt); tree.TreeManager.RefreshUi(); break;
            case "add": TestAppBuilder.Services.GetRequiredService<IAddInstanceLogic>().AddInstance(ObjectFinder.Self.GetElementSave("Text")!, box, "New1"); break;
            case "rename": tree.Grid.TypeAndEnter("Name", "Boxy"); break;
            case "undo": tree.Grid.PickComboItem("Parent", "<NONE>"); tree.Undo(); break;
            case "duplicate": tree.Click(tree.NodeFor(page)); tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control); tree.Dialogs.AnswerNextUserString("Page2"); tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control); break;
            case "use": ComponentSave user = tree.Project.AddComponent("User"); tree.Project.AddInstance(user, "P", "Page"); tree.TreeManager.RefreshUi(); tree.Click(tree.NodeFor(user)); break;
        }
        Dispatcher.UIThread.RunJobs();
        L("  done " + Par() + " tree " + string.Join(" ", Dump(tree.NodeFor(page)))); foreach (string m in tree.Dialogs.Messages) L("  DIALOG " + m.Replace("\n", " "));
        foreach (InstanceSave i in page.Instances) { try { tree.NodeFor(i); } catch (Exception) { L("  AFTER NO NODE " + i.Name); } }
        tree.ThrowIfCrashed();
        } catch (Exception e) { L("  THREW " + e.Message.Split('\n')[0] + " @ " + e.StackTrace?.Split('\n').FirstOrDefault(x => x.Contains("Gum"))); }
        L("  end");
    }
}
