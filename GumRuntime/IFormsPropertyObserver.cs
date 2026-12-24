namespace Gum.Wireframe;

/// <summary>Sees the points of a build at which a Forms control is created and gets its properties.</summary>
internal interface IFormsPropertyObserver
{
    /// <summary><paramref name="visual"/> has its own Default state; its control, if any, now exists.</summary>
    void HandleBuilt(GraphicalUiElement visual);

    /// <summary>The element holding <paramref name="visual"/> has applied its own Default state.</summary>
    void HandleContainerBuilt(GraphicalUiElement visual);

    /// <summary>A variable that is not one of the visual's own was set on <paramref name="visual"/>.</summary>
    void HandlePropertySet(GraphicalUiElement visual, string propertyName, object? value);
}
