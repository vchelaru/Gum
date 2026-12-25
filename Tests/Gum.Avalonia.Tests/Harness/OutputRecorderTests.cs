using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests.Harness;

public class OutputRecorderTests
{
    // The tab keeps the last 25000 characters once its text passes 50000. In the first case the text is then shorter
    // than at the start, in the second it is longer but no longer continues from there.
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

        output.OutputText.ShouldNotContain("first");
        recorder.Written.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Substring(line.IndexOf("] ", StringComparison.Ordinal) + 2))
            .ShouldBe(new[] { "first", longLine, "last" });
    }
}
