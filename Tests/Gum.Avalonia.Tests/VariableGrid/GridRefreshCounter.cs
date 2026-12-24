using System.Collections.Specialized;
using AvaloniaDataUi;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Counts what a refresh of the Variables tab does to it: categories added, removed or replaced, and rows kept and
/// re-pointed at new data. Zero means nothing was refreshed.
/// </summary>
internal sealed class GridRefreshCounter : IDisposable
{
    private readonly DataUiGrid _grid;
    private readonly List<InstanceMember> _members;

    public GridRefreshCounter(DataUiGrid grid)
    {
        _grid = grid;
        _members = grid.Categories.SelectMany(category => category.Members).ToList();
        _grid.Categories.CollectionChanged += HandleCategoriesChanged;
        foreach (InstanceMember member in _members)
        {
            member.Retargeting += HandleRetargeting;
        }
    }

    public int Count { get; private set; }

    public void Dispose()
    {
        _grid.Categories.CollectionChanged -= HandleCategoriesChanged;
        foreach (InstanceMember member in _members)
        {
            member.Retargeting -= HandleRetargeting;
        }
    }

    private void HandleCategoriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Count++;

    private void HandleRetargeting(object? sender, EventArgs e) => Count++;
}
