using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Services.Dialogs;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.CrashReporting;

public class CrashReportPromptTests
{
    [Theory]
    [InlineData(MessageDialogResult.Affirmative, 1)]
    [InlineData(MessageDialogResult.Negative, 0)]
    [InlineData(MessageDialogResult.Canceled, 0)]
    public void AskToSend_SendsOnlyWhenTheUserPicksSendReport(MessageDialogResult result, int expectedSends)
    {
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(x => x.ShowMessage("message", "Gum Error", It.Is<MessageDialogStyle>(style =>
                style.AffirmativeText == "Send report" && style.NegativeText == "Don't send" && style.AlternativeText == null)))
            .Returns(result);
        int sends = 0;

        CrashReportPrompt.AskToSend(dialogs.Object, "message", () => sends++);

        sends.ShouldBe(expectedSends);
        dialogs.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
    }
}
