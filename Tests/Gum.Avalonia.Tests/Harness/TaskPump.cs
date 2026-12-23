using Avalonia.Threading;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Waits for the tool's async work from a synchronous <c>[AvaloniaFact]</c> test: the work posts to the UI thread
/// the test runs on, so that thread keeps running its jobs until the task ends.
/// </summary>
internal static class TaskPump
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static void Run(Task task)
    {
        DateTime deadline = DateTime.UtcNow + Limit;
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The tool's async work did not finish.");
            }
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        task.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }
}
