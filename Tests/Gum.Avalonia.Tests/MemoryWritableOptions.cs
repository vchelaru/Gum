using Gum.Settings;

namespace Gum.Avalonia.Tests;

/// <summary>Settings held in memory, never written to disk.</summary>
internal sealed class MemoryWritableOptions<T> : IWritableOptions<T> where T : class, new()
{
    public T CurrentValue { get; } = new T();
    public T Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
    public void Update(Action<T> applyChanges) => applyChanges(CurrentValue);
}
