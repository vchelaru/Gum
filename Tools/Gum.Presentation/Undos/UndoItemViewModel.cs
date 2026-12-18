using Gum.Mvvm;

namespace Gum.Plugins.InternalPlugins.Undos;

public enum UndoOrRedo
{
    Undo,
    Redo
}

public class UndoItemViewModel : ViewModel
{
    /// <summary>The step's description.</summary>
    public string Display
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>What the step changed (an element, a behavior, or "Project"); null for a row that is not a project step.</summary>
    public string? Target
    {
        get => Get<string?>();
        set => Set(value);
    }

    /// <summary>The row as the History tab shows it: the target, then the description.</summary>
    [DependsOn(nameof(Target))]
    [DependsOn(nameof(Display))]
    public string Text => Target == null ? Display : $"{Target}: {Display}";

    public UndoOrRedo UndoOrRedo
    {
        get => Get<UndoOrRedo>();
        set => Set(value);
    }

    public override string ToString() => Text;
}
