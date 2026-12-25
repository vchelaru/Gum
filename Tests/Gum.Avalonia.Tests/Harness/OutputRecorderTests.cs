using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests.Harness;

public class OutputRecorderTests
{
    // The tab drops the first 25000 characters once its text passes 50000. In the first case the text ends up
    // shorter than when the recorder was created, in the second longer, but its start is no longer the same.
    [Theory]
    [InlineData(45000, 10000)]
    [InlineData(30000, 25000)]
    public void Written_WhenTheOutputIsTrimmedInBetween_IsExactlyWhatWasWritten(int lengthBefore, int lengthAdded)
    {
        MainOutputViewModel output = new MainOutputViewModel(echoToConsole: false);
        output.AddOutput(new string('x', lengthBefore));
        string longLine = new string('y', lengthAdded);
        using OutputRecorder recorder = new OutputRecorder(output);

        output.AddOutput("first");
        output.AddOutput(longLine);
        output.AddOutput("last");

        output.OutputText.Length.ShouldBeLessThan(lengthBefore + lengthAdded);
        recorder.Written.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Substring(line.IndexOf("] ", StringComparison.Ordinal) + 2))
            .ShouldBe(new[] { "first", longLine, "last" });
    }
}
