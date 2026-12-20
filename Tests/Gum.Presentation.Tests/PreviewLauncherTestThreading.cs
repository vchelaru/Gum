using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Services;

namespace Gum.Presentation.Tests;

/// <summary>Runs every posted action at once, on the posting thread.</summary>
internal sealed class InlineDispatcher : IDispatcher
{
    public void Invoke(Action action) => action();

    public void Post(Action action) => action();
}

/// <summary>Holds posted actions until the test runs them, as the UI thread would after the current click.</summary>
internal sealed class QueuedPreviewDispatcher : IDispatcher
{
    private readonly object _lock = new object();
    private readonly Queue<Action> _queue = new Queue<Action>();
    private TaskCompletionSource _posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Invoke(Action action) => action();

    public void Post(Action action)
    {
        TaskCompletionSource posted;
        lock (_lock)
        {
            _queue.Enqueue(action);
            posted = _posted;
        }
        posted.TrySetResult();
    }

    /// <summary>Completes once something has been posted that has not been run yet.</summary>
    public Task WhenPosted()
    {
        lock (_lock)
        {
            if (_queue.Count > 0)
            {
                return Task.CompletedTask;
            }
            if (_posted.Task.IsCompleted)
            {
                _posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            return _posted.Task;
        }
    }

    /// <summary>Runs everything posted so far.</summary>
    public void RunPosted()
    {
        while (true)
        {
            Action action;
            lock (_lock)
            {
                if (_queue.Count == 0)
                {
                    return;
                }
                action = _queue.Dequeue();
            }
            action();
        }
    }
}

/// <summary>Ways to run the Preview process start in a test.</summary>
internal static class PreviewStartRunners
{
    /// <summary>Runs the start at once on the calling thread; a throw becomes a faulted task, as on the thread pool.</summary>
    public static Task<IPreviewProcess?> Inline(Func<IPreviewProcess?> work)
    {
        Task<IPreviewProcess?> task = new Task<IPreviewProcess?>(work);
        task.RunSynchronously();
        return task;
    }
}
