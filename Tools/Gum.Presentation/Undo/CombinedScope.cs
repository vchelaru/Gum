using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace Gum.Undo;

/// <summary>
/// Several scopes (an undo lock, a save batch) released as one, newest first like nested <c>using</c> statements.
/// Every scope is released even when another one throws; the exception then reaches the caller, or an
/// <see cref="AggregateException"/> when several scopes threw.
/// </summary>
internal sealed class CombinedScope : IDisposable
{
    private readonly Stack<Action> _releases;

    public CombinedScope()
    {
        _releases = new Stack<Action>();
    }

    /// <summary>Adds an open scope, released before the ones already added. Null (nothing was opened) adds nothing.</summary>
    public void Add(IDisposable? scope)
    {
        if (scope != null)
        {
            Add(scope.Dispose);
        }
    }

    /// <summary>Adds work to run on release, before the scopes already added are released.</summary>
    public void Add(Action onRelease) => _releases.Push(onRelease);

    /// <inheritdoc/>
    public void Dispose()
    {
        List<Exception> exceptions = new List<Exception>();
        while (_releases.TryPop(out Action? release))
        {
            try
            {
                release();
            }
            catch (Exception exception)
            {
                exceptions.Add(exception);
            }
        }

        if (exceptions.Count == 1)
        {
            ExceptionDispatchInfo.Throw(exceptions[0]);
        }
        if (exceptions.Count > 1)
        {
            throw new AggregateException(exceptions);
        }
    }
}
