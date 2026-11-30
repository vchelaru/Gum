using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;

namespace GumSetPropertyRepro;

/// <summary>
/// #8615 prototype: a per-component-type build plan, computed once from a reference by-name build.
/// A build creates the objects, then assigns only the values that differ from what each constructor set.
/// Typed = each assignment is a precompiled typed setter instead of SetProperty.
/// </summary>
public sealed class PlanPrototype
{
    sealed class Assign { public string Name = ""; public object? Value; public Action<GraphicalUiElement>? Typed; }
    sealed class ChildPlan { public InstanceSave Instance = null!; public ElementSave Std = null!; public List<Assign> Assigns = new(); }

    readonly ElementSave _element;
    readonly List<Assign> _root = new();
    readonly List<ChildPlan> _children = new();
    public int TotalAssigns, TypedAssigns, CheckedVariables, Mismatches;
    public readonly bool AddStates;

    static IEnumerable<string> VariableNames(ElementSave std, ElementSave owner, string? instance)
    {
        var names = new List<string>();
        foreach (var v in std.DefaultState.Variables) if (v.SetsValue && !names.Contains(v.Name)) names.Add(v.Name);
        string prefix = instance == null ? "" : instance + ".";
        foreach (var v in owner.DefaultState.Variables)
        {
            if (!v.SetsValue) continue;
            if (instance == null ? v.Name.Contains('.') : !v.Name.StartsWith(prefix)) continue;
            string n = v.Name.Substring(prefix.Length);
            if (!names.Contains(n)) names.Add(n);
        }
        return names;
    }

    readonly bool _all;
    public PlanPrototype(string elementName, bool addStates, bool all = false)
    {
        AddStates = addStates; _all = all;
        _element = ObjectFinder.Self.GetRequiredElementSave(elementName);
        var reference = new BallGum().Visual;
        var rootStd = ObjectFinder.Self.GetStandardElement(_element.BaseType)!;
        Diff(reference, CreateRaw(rootStd), VariableNames(rootStd, _element, null), _root);
        foreach (var inst in _element.Instances)
        {
            var std = ObjectFinder.Self.GetStandardElement(inst.BaseType)!;
            var cp = new ChildPlan { Instance = inst, Std = std };
            Diff(reference.GetGraphicalUiElementByName(inst.Name)!, CreateRaw(std), VariableNames(std, _element, inst.Name), cp.Assigns);
            _children.Add(cp);
        }
    }

    static GraphicalUiElement CreateRaw(ElementSave std) => ElementSaveExtensions.CreateGueForElement(std, true);

    void Diff(GraphicalUiElement final, GraphicalUiElement fresh, IEnumerable<string> names, List<Assign> into)
    {
        foreach (var n in names)
        {
            if (n == "State" || n.EndsWith("State")) continue;
            if (!final.TryGetProperty(n, out var fv)) continue;
            fresh.TryGetProperty(n, out var nv);
            if (!_all && ElementSaveExtensions.ValueEquality(fv, nv)) continue;
            var a = new Assign { Name = n, Value = fv, Typed = TypedSetter(n, fv) };
            into.Add(a); TotalAssigns++; if (a.Typed != null) TypedAssigns++;
        }
    }

    // The typed setter for each name this component needs: what a generated plan would emit.
    static Action<GraphicalUiElement>? TypedSetter(string n, object? v)
    {
        switch (n)
        {
            case "Width": { var f = (float)v!; return g => g.Width = f; }
            case "Height": { var f = (float)v!; return g => g.Height = f; }
            case "X": { var f = (float)v!; return g => g.X = f; }
            case "Y": { var f = (float)v!; return g => g.Y = f; }
            case "Rotation": { var f = (float)v!; return g => g.Rotation = f; }
            case "Visible": { var b = (bool)v!; return g => g.Visible = b; }
            case "WidthUnits": { var u = (DimensionUnitType)v!; return g => g.WidthUnits = u; }
            case "HeightUnits": { var u = (DimensionUnitType)v!; return g => g.HeightUnits = u; }
            case "XUnits": { var u = Gum.Converters.UnitConverter.ConvertToGeneralUnit(v); return g => g.XUnits = u; }
            case "YUnits": { var u = Gum.Converters.UnitConverter.ConvertToGeneralUnit(v); return g => g.YUnits = u; }
            case "XOrigin": { var u = (RenderingLibrary.Graphics.HorizontalAlignment)v!; return g => g.XOrigin = u; }
            case "YOrigin": { var u = (RenderingLibrary.Graphics.VerticalAlignment)v!; return g => g.YOrigin = u; }
            case "IsFilled": { var b = (bool)v!; return g => { if (g is CircleRuntime c) c.IsFilled = b; else ((RectangleRuntime)g).IsFilled = b; }; }
            case "StrokeWidth": { var f = (float)v!; return g => { if (g is CircleRuntime c) c.StrokeWidth = f; else ((RectangleRuntime)g).StrokeWidth = f; }; }
            case "CornerRadius": { var f = (float)v!; return g => ((RectangleRuntime)g).CornerRadius = f; }
            case "FillRed": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.FillRed = i; else ((RectangleRuntime)g).FillRed = i; }; }
            case "FillGreen": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.FillGreen = i; else ((RectangleRuntime)g).FillGreen = i; }; }
            case "FillBlue": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.FillBlue = i; else ((RectangleRuntime)g).FillBlue = i; }; }
            case "FillAlpha": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.FillAlpha = i; else ((RectangleRuntime)g).FillAlpha = i; }; }
            case "StrokeRed": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.StrokeRed = i; else ((RectangleRuntime)g).StrokeRed = i; }; }
            case "StrokeGreen": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.StrokeGreen = i; else ((RectangleRuntime)g).StrokeGreen = i; }; }
            case "StrokeBlue": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.StrokeBlue = i; else ((RectangleRuntime)g).StrokeBlue = i; }; }
            case "StrokeAlpha": { var i = (int)v!; return g => { if (g is CircleRuntime c) c.StrokeAlpha = i; else ((RectangleRuntime)g).StrokeAlpha = i; }; }
        }
        return null;
    }

    public ContainerRuntime Build(bool typed, bool wrapForms = true)
    {
        bool was = GraphicalUiElement.IsAllLayoutSuspended;
        GraphicalUiElement.IsAllLayoutSuspended = true;
        var root = new ContainerRuntime();
        root.Name = _element.Name;
        if (AddStates) root.AddStatesAndCategoriesRecursivelyToGue(_element);
        foreach (var a in _root) { if (typed && a.Typed != null) a.Typed(root); else root.SetProperty(a.Name, a.Value); }
        foreach (var cp in _children)
        {
            var child = CreateRaw(cp.Std);
            child.Name = cp.Instance.Name;
            child.Tag = cp.Instance;
            child.Parent = root;
            foreach (var a in cp.Assigns) { if (typed && a.Typed != null) a.Typed(child); else child.SetProperty(a.Name, a.Value); }
        }
        root.Tag = _element;
        root.ElementSave = _element;
        GraphicalUiElement.IsAllLayoutSuspended = was;
        root.UpdateLayout();
        if (wrapForms) root.FormsControlAsObject = new BallGum(root);
        return root;
    }

    // Every variable of every object, plus the laid-out absolute rectangle, compared with a by-name build.
    public void Verify(Action<string> line, bool typed)
    {
        var a = new BallGum { BallColorCategoryState = BallGum.BallColorCategory.Pink }.Visual;
        var built = Build(typed);
        ((BallGum)built.FormsControlAsObject!).BallColorCategoryState = BallGum.BallColorCategory.Pink;
        var rootStd = ObjectFinder.Self.GetStandardElement(_element.BaseType)!;
        Compare(line, a, built, VariableNames(rootStd, _element, null));
        foreach (var inst in _element.Instances)
        {
            var std = ObjectFinder.Self.GetStandardElement(inst.BaseType)!;
            Compare(line, a.GetGraphicalUiElementByName(inst.Name)!, built.GetGraphicalUiElementByName(inst.Name)!, VariableNames(std, _element, inst.Name));
        }
    }

    void Compare(Action<string> line, GraphicalUiElement x, GraphicalUiElement y, IEnumerable<string> names)
    {
        foreach (var n in names.Concat(new[] { "AbsoluteLeft", "AbsoluteTop", "AbsoluteWidth", "AbsoluteHeight" }))
        {
            object? xv, yv;
            bool xr = n.StartsWith("Absolute") ? Abs(x, n, out xv) : x.TryGetProperty(n, out xv);
            bool yr = n.StartsWith("Absolute") ? Abs(y, n, out yv) : y.TryGetProperty(n, out yv);
            if (!xr) continue;
            CheckedVariables++;
            if (!(xv == null && yv == null) && !ElementSaveExtensions.ValueEquality(xv, yv)) { Mismatches++; line($"MISMATCH {x.Name}.{n}: by-name {xv} plan {yv}"); }
        }
    }

    static bool Abs(GraphicalUiElement g, string n, out object? v)
    {
        v = n switch { "AbsoluteLeft" => g.AbsoluteLeft, "AbsoluteTop" => g.AbsoluteTop, "AbsoluteWidth" => g.GetAbsoluteWidth(), _ => g.GetAbsoluteHeight() };
        return true;
    }
}
