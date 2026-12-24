using System.Reflection;
using GumTestSupport;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestFramework(typeof(MonoGameGum.IntegrationTests.MainThreadTestFramework))]

namespace MonoGameGum.IntegrationTests;

// Runs every test on the process main thread, which MainThreadTestHost.cs pumps. xunit's execution
// pipeline keeps its continuations on the current SynchronizationContext, so each test's
// constructor, body, and Dispose run there. Harmless on Windows and Linux, so every OS takes the
// same path.
public class MainThreadTestFramework : XunitTestFramework
{
    protected override ITestFrameworkExecutor CreateExecutor(Assembly assembly) =>
        new MainThreadTestFrameworkExecutor(
            new XunitTestAssembly(assembly, configFileName: null, assembly.GetName().Version));
}

public class MainThreadTestFrameworkExecutor : XunitTestFrameworkExecutor
{
    public MainThreadTestFrameworkExecutor(IXunitTestAssembly testAssembly) : base(testAssembly)
    {
    }

    public override ValueTask RunTestCases(
        IReadOnlyCollection<IXunitTestCase> testCases,
        IMessageSink executionMessageSink,
        ITestFrameworkExecutionOptions executionOptions,
        CancellationToken cancellationToken)
    {
        // Every class is in the one SharedGame collection, so this is the only place the class order
        // can change (#6106). The collection runner takes the classes in the order they first appear.
        if (TestShuffle.TryReadSeed(out int seed))
        {
            testCases = TestShuffle.OrderByShuffledKey(testCases, testCase => testCase.TestClassName ?? "", seed, out List<string> classOrder);
            TestShuffle.WriteOrderFile(classOrder);
        }

        TaskCompletionSource completion = new TaskCompletionSource();

        MainThreadSynchronizationContext.Instance.Post(async _ =>
        {
            try
            {
                await base.RunTestCases(testCases, executionMessageSink, executionOptions, cancellationToken);
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }, null);

        return new ValueTask(completion.Task);
    }
}
