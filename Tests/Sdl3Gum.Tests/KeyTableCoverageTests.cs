using Gum.Input;
using SkiaHost.TestsCommon;

namespace Sdl3Gum.Tests;

public class KeyTableCoverageTests
{
    [Fact]
    public void SdlTable_AccountsForEveryGumKey() =>
        KeyTableCoverage.AssertEveryKeyAccountedFor(Keyboard.GumToSdl, KeyTableCoverage.MediaImeAndLegacyKeys);
}
