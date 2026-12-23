using CodeOutputPlugin.Manager;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class RetryingCodeFileWriterTests
{
    // Waiting does not grant permission, and each retry blocks the UI thread; another program does close its file.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 5)]
    public void TryWrite_RetriesAFileAnotherProgramHasOpen_ButNotOneItMayNotWrite(bool isReadOnly, int expectedAttempts)
    {
        int attempts = 0;
        Mock<IRetryService> retryService = new();
        retryService.Setup(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>())).Callback<Action, int>((action, times) =>
        {
            while (true)
            {
                attempts++;
                try
                {
                    action();
                    return;
                }
                catch (Exception) when (attempts < times)
                {
                }
            }
        });
        Mock<ICodeGenLogger> logger = new();
        string path = Path.GetTempFileName();
        FileStream? otherProgram = null;
        try
        {
            if (isReadOnly)
            {
                File.SetAttributes(path, FileAttributes.ReadOnly);
            }
            else
            {
                otherProgram = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }

            new RetryingCodeFileWriter(retryService.Object, logger.Object).TryWrite(path, "code").ShouldBeFalse();
        }
        finally
        {
            otherProgram?.Dispose();
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }

        attempts.ShouldBe(expectedAttempts);
        logger.Verify(x => x.PrintError(It.Is<string>(message => message.StartsWith($"Error writing \"{path}\": "))), Times.Once);
    }
}
