using Gum.DataTypes;
using Gum.Wireframe;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Shows a variable's uncommitted value on the canvas while it is typed. Only the shown runtime
/// object changes: the element data, undo, saving and the plugins see nothing until the edit is applied.
/// </summary>
public interface ICanvasValuePreviewService
{
    /// <summary>
    /// Sets <paramref name="variableName"/> to <paramref name="value"/> on the canvas object showing
    /// <paramref name="instance"/>, or <paramref name="element"/> itself when there is no instance.
    /// </summary>
    void Show(ElementSave? element, InstanceSave? instance, string variableName, object? value);

    /// <summary>A preview for the variable a Variables tab row edits.</summary>
    IValuePreview CreatePreview(VariableGridEntry entry);
}

/// <inheritdoc/>
public class CanvasValuePreviewService : ICanvasValuePreviewService
{
    private readonly IWireframeObjectManager _wireframeObjectManager;

    public CanvasValuePreviewService(IWireframeObjectManager wireframeObjectManager)
    {
        _wireframeObjectManager = wireframeObjectManager;
    }

    /// <inheritdoc/>
    public void Show(ElementSave? element, InstanceSave? instance, string variableName, object? value)
    {
        GraphicalUiElement? shown = instance != null
            ? _wireframeObjectManager.GetRepresentation(instance)
            : element != null ? _wireframeObjectManager.GetRepresentation(element) : null;
        shown?.SetProperty(variableName, value);
    }

    /// <inheritdoc/>
    public IValuePreview CreatePreview(VariableGridEntry entry) => new EntryPreview(this, entry);

    private sealed class EntryPreview : IValuePreview
    {
        private readonly CanvasValuePreviewService _service;
        private readonly VariableGridEntry _entry;

        public EntryPreview(CanvasValuePreviewService service, VariableGridEntry entry)
        {
            _service = service;
            _entry = entry;
        }

        public void Show(object? value) =>
            _service.Show(_entry.ElementSave ?? _entry.InstanceSave?.ParentContainer, _entry.InstanceSave, _entry.RootVariableName, value);

        public void Revert() => Show(_entry.GetValue(_entry.Instance));
    }
}
