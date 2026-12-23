#pragma warning disable CS0618
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.Linq;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A project whose layers can all set the same variables of an Icon and pick its states: the Icon's own values and states,
/// Holder and HolderDerived around one, Card and CardDerived around both, Card's Mode states, and the screen (#9609).
/// </summary>
internal static class LayerOrderProject
{
    public static void RegisterRuntimes() =>
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());

    /// <summary>
    /// Builds a tree from the first project and reloads it with the second. Values are written as
    /// "Element/State Variable=value", without the state for a default state. <paramref name="code"/> is what the game does
    /// to the Card before the reload, and <paramref name="changeFirst"/> changes the first project before it is loaded.
    /// </summary>
    public static (Dictionary<string, string> Reloaded, Dictionary<string, string> Restarted) Reload(
        string[] before, string[] after, Action<GraphicalUiElement>? code = null, Action<GumProjectSave>? changeFirst = null)
    {
        GumProjectSave running = Build(Parse(before));
        changeFirst?.Invoke(running);
        GraphicalUiElement screen = Load(running);
        code?.Invoke(screen.GetGraphicalUiElementByName("Card1")!);
        GumHotReloadManager.ApplyDiff(new[] { screen }, Build(Parse(after)), SystemManagers.Default, running);
        return (Read(screen), Read(Load(Build(Parse(after)))));
    }

    private static Dictionary<Slot, object> Parse(string[] lines)
    {
        List<Slot> slots = AllSlots();
        Dictionary<Slot, object> values = new Dictionary<Slot, object>();
        foreach (string line in lines)
        {
            string[] halves = line.Split('=');
            Slot slot = slots.Single(candidate => candidate.Key == halves[0]);
            values[slot] = slot.Type == "float" ? float.Parse(halves[1], System.Globalization.CultureInfo.InvariantCulture) : halves[1];
        }
        return values;
    }

    // ---- The project ----

    // One place that can hold a variable: a default state or a category state of an element.
    internal sealed record Slot(string Element, string? State, string Name, string Type, params string[] Choices)
    {
        public object NextValue(Random random) => Choices.Length > 0 ? Choices[random.Next(Choices.Length)] : (float)random.Next(1, 200);

        public string Key => $"{Element}{(State == null ? "" : "/" + State)} {Name}";

        public bool Equals(Slot? other) => other != null && Key == other.Key;

        public override int GetHashCode() => Key.GetHashCode();

        public override string ToString() => Key;
    }

    private static readonly string[] _numbers = { "X", "Width", "Height" };

    internal static List<Slot> AllSlots()
    {
        List<Slot> slots = new List<Slot>();

        // An Icon's variables as a holder writes them, by the instance's name ("One.StyleState") or exposed ("OneStyle").
        void AddIcon(string element, string? state, string prefix, bool isExposed)
        {
            string separator = isExposed ? "" : ".";
            foreach (string number in _numbers)
            {
                slots.Add(new Slot(element, state, prefix + separator + number, "float"));
            }
            slots.Add(new Slot(element, state, prefix + separator + (isExposed ? "Style" : "StyleState"), "Style", "Small", "Big"));
            slots.Add(new Slot(element, state, prefix + separator + (isExposed ? "Other" : "OtherState"), "Other", "Tall", "Wide"));
        }

        foreach (string number in _numbers)
        {
            slots.Add(new Slot("Icon", null, number, "float"));
            foreach (string state in new[] { "Small", "Big", "Tall", "Wide" })
            {
                slots.Add(new Slot("Icon", state, number, "float"));
            }
        }
        slots.Add(new Slot("Icon", null, "StyleState", "Style", "Small", "Big"));
        slots.Add(new Slot("Icon", null, "OtherState", "Other", "Tall", "Wide"));

        AddIcon("Holder", null, "Inner", isExposed: false);
        AddIcon("HolderDerived", null, "Inner", isExposed: false);

        foreach ((string card, string? state) in new (string, string?)[]
            { ("Card", null), ("CardDerived", null), ("Card", "On"), ("Card", "Off") })
        {
            AddIcon(card, state, "One", isExposed: false);
            AddIcon(card, state, "Holder1.Inner", isExposed: true);
            slots.Add(new Slot(card, state, "One.Parent", "string", "BoxA", "BoxB"));
        }

        slots.Add(new Slot("Screen", null, "Card1.ModeState", "Mode", "On", "Off"));
        AddIcon("Screen", null, "Card1.One", isExposed: true);
        slots.Add(new Slot("Screen", null, "Card1.OneParent", "string", "BoxA", "BoxB"));
        return slots;
    }

    internal static GumProjectSave Build(Dictionary<Slot, object> values)
    {
        StandardElementsManager.Self.Initialize();
        GumProjectSave project = new GumProjectSave();
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!.Clone());
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);

        ComponentSave icon = NewComponent("Icon");
        AddCategory(icon, "Style", "Small", "Big");
        AddCategory(icon, "Other", "Tall", "Wide");
        ComponentSave holder = NewComponent("Holder");
        AddInstance(holder, "Inner", "Icon");
        Expose(holder, "Inner", withParent: false);
        ComponentSave card = NewComponent("Card");
        AddInstance(card, "BoxA", "Container");
        AddInstance(card, "BoxB", "Container");
        AddInstance(card, "One", "Icon");
        AddInstance(card, "Holder1", "HolderDerived");
        Expose(card, "One", withParent: true);
        AddCategory(card, "Mode", "On", "Off");
        project.Components.AddRange(new[]
        {
            icon, holder, NewComponent("HolderDerived", "Holder"), card, NewComponent("CardDerived", "Card"),
        });

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        AddInstance(screen, "Card1", "CardDerived");
        project.Screens.Add(screen);

        foreach (Slot slot in AllSlots().Where(values.ContainsKey))
        {
            ElementSave element = project.AllElements.First(candidate => candidate.Name == slot.Element);
            StateSave state = slot.State == null
                ? element.DefaultState!
                : element.Categories.SelectMany(category => category.States).First(candidate => candidate.Name == slot.State);
            VariableSave? variable = state.Variables.Find(candidate => candidate.Name == slot.Name);
            if (variable == null)
            {
                variable = new VariableSave { Name = slot.Name, Type = slot.Type };
                state.Variables.Add(variable);
            }
            variable.Value = values[slot];
            variable.SetsValue = true;
        }
        project.Initialize();
        return project;
    }

    private static void AddCategory(ComponentSave owner, string name, params string[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        category.States.AddRange(states.Select(state => new StateSave { Name = state, ParentContainer = owner }));
        owner.Categories.Add(category);
    }

    private static void Expose(ComponentSave owner, string instance, bool withParent)
    {
        List<(string Name, string Type, string ExposedName)> exposed = _numbers.Select(number => (number, "float", number)).ToList();
        exposed.Add(("StyleState", "Style", "Style"));
        exposed.Add(("OtherState", "Other", "Other"));
        if (withParent)
        {
            exposed.Add(("Parent", "string", "Parent"));
        }
        foreach ((string name, string type, string exposedName) in exposed)
        {
            owner.DefaultState!.Variables.Add(new VariableSave
            {
                Name = instance + "." + name,
                Type = type,
                ExposedAsName = instance + exposedName,
                SetsValue = false,
            });
        }
    }

    // ---- Reading a tree ----

    internal static GraphicalUiElement Load(GumProjectSave project)
    {
        ObjectFinder.Self.GumProjectSave = project;
        return project.Screens[0].ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    }

    internal static Dictionary<string, string> Read(GraphicalUiElement screen)
    {
        Dictionary<string, string> values = new Dictionary<string, string>();
        GraphicalUiElement card = screen.GetGraphicalUiElementByName("Card1")!;
        void AddIcon(string name, GraphicalUiElement icon)
        {
            values[name + ".X"] = icon.X.ToString();
            values[name + ".Width"] = icon.Width.ToString();
            values[name + ".Height"] = icon.Height.ToString();
            values[name + ".Parent"] = icon.Parent?.Name ?? "none";
        }
        AddIcon("One", card.GetGraphicalUiElementByName("One")!);
        AddIcon("Inner", card.GetGraphicalUiElementByName("Holder1")!.GetGraphicalUiElementByName("Inner")!);
        return values;
    }
}
