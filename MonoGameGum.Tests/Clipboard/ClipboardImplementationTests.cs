using Gum.Clipboard;
using Shouldly;
using TextCopy;
using Xunit;

namespace MonoGameGum.Tests.Clipboard;

/// <summary>
/// The asynchronous clipboards: a browser's, which needs no setup (#9978), and one a game injects.
/// Either may refuse a read or write, which must never throw into the game loop.
/// </summary>
public class ClipboardImplementationTests : BaseTestClass
{
    private readonly IClipboard? _originalInjected = ClipboardImplementation.InjectedClipboard;
    private readonly IClipboard? _originalPlatform = ClipboardImplementation.PlatformClipboard;

    public override void Dispose()
    {
        ClipboardImplementation.InjectedClipboard = _originalInjected;
        ClipboardImplementation.PlatformClipboard = _originalPlatform;
        base.Dispose();
    }

    private sealed class FakeClipboard : IClipboard
    {
        public string Text = "";
        public bool IsRefused;
        // What a missing navigator.clipboard does: the call itself throws, before there is a task.
        public bool ThrowsBeforeTask;
        public int WriteAttempts;
        // The next read finishes when this does.
        public TaskCompletionSource<string?>? HeldRead;

        public Task<string?> GetTextAsync(CancellationToken cancellation = default)
        {
            if (HeldRead is { } held)
            {
                HeldRead = null;
                return held.Task;
            }
            return Refuse() is { } refused ? Task.FromException<string?>(refused) : Task.FromResult<string?>(Text);
        }

        public Task SetTextAsync(string text, CancellationToken cancellation = default)
        {
            WriteAttempts++;
            if (Refuse() is { } refused)
            {
                return Task.FromException(refused);
            }
            Text = text;
            return Task.CompletedTask;
        }

        private Exception? Refuse()
        {
            if (ThrowsBeforeTask)
            {
                throw new InvalidOperationException("No clipboard");
            }
            return IsRefused ? new InvalidOperationException("Refused") : null;
        }

        public string? GetText() => throw new NotSupportedException();

        public void SetText(string text) => throw new NotSupportedException();
    }

    private static void Use(FakeClipboard clipboard, bool isInjected)
    {
        ClipboardImplementation.InjectedClipboard = isInjected ? clipboard : null;
        ClipboardImplementation.PlatformClipboard = isInjected ? null : clipboard;
    }

    // Reads the way a TextBox does: ask once, then ask again from the callback.
    private static async Task<string?> ReadAsync()
    {
        TaskCompletionSource<string?> read = new TaskCompletionSource<string?>();
        ClipboardImplementation.GetText(() =>
        {
            try
            {
                read.SetResult(ClipboardImplementation.GetText(null));
            }
            catch (Exception exception)
            {
                read.SetException(exception);
            }
        }).ShouldBeNull();
        return await read.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task GetText_ReadFails_ReturnsNullAndTheNextReadWorks(bool isInjected, bool throwsBeforeTask)
    {
        FakeClipboard clipboard = new FakeClipboard { Text = "hello", IsRefused = true, ThrowsBeforeTask = throwsBeforeTask };
        Use(clipboard, isInjected);

        (await ReadAsync()).ShouldBeNull();

        clipboard.IsRefused = false;
        clipboard.ThrowsBeforeTask = false;
        (await ReadAsync()).ShouldBe("hello");
    }

    [Fact]
    public async Task GetText_EarlierReadNeverFinishes_TheNextReadWorksAndTheLateResultIsDropped()
    {
        TaskCompletionSource<string?> held = new TaskCompletionSource<string?>();
        FakeClipboard clipboard = new FakeClipboard { Text = "new", HeldRead = held };
        Use(clipboard, isInjected: true);
        int lateCallbacks = 0;
        ClipboardImplementation.GetText(() => lateCallbacks++).ShouldBeNull();
        await WaitUntilAsync(() => clipboard.HeldRead == null);

        (await ReadAsync()).ShouldBe("new");

        held.SetResult("old");
        await Task.Delay(100);
        lateCallbacks.ShouldBe(0);
        (await ReadAsync()).ShouldBe("new");
    }

    // The read starts on another thread.
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(5);
        }
        condition().ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PushStringToClipboard_WriteFails_DoesNotThrow(bool isInjected)
    {
        FakeClipboard clipboard = new FakeClipboard { ThrowsBeforeTask = true };
        Use(clipboard, isInjected);

        Should.NotThrow(() => ClipboardImplementation.PushStringToClipboard("new"));

        clipboard.WriteAttempts.ShouldBe(1);
    }

    [Fact]
    public async Task PlatformClipboard_NothingInjected_IsReadAndWritten()
    {
        FakeClipboard platform = new FakeClipboard();
        Use(platform, isInjected: false);

        ClipboardImplementation.PushStringToClipboard("hello");

        platform.Text.ShouldBe("hello");
        (await ReadAsync()).ShouldBe("hello");
    }

    [Fact]
    public async Task InjectedClipboard_IsUsedInsteadOfThePlatformClipboard()
    {
        FakeClipboard platform = new FakeClipboard { Text = "platform" };
        FakeClipboard injected = new FakeClipboard();
        ClipboardImplementation.PlatformClipboard = platform;
        ClipboardImplementation.InjectedClipboard = injected;

        ClipboardImplementation.PushStringToClipboard("injected");

        platform.Text.ShouldBe("platform");
        (await ReadAsync()).ShouldBe("injected");
    }
}
