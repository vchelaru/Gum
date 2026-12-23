using System.Reflection;
using Xunit.v3;

[assembly: Gum.Avalonia.Tests.Harness.UnansweredDialogGuard]

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Fails the test whose harness closed with a dialog nothing answered (<see cref="ScriptedDialogService"/>). It runs
/// after the test rather than in the harness's Dispose, where throwing would replace the test's own exception.
/// </summary>
public sealed class UnansweredDialogGuardAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        IReadOnlyList<string> unanswered = ScriptedDialogService.TakeUnansweredAtClose();
        if (unanswered.Count > 0)
        {
            throw new InvalidOperationException(
                $"{methodUnderTest.Name} closed its harness with an unanswered dialog: {string.Join(" ", unanswered)}");
        }
    }
}
