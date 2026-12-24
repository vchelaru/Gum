using Gum.Services.Dialogs;
using Gum.SettingsWindow;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// An <see cref="IDialogService"/> a scenario scripts ahead of time: each dialog the code under test
/// opens is answered by a handler the test queued, the way a user would fill it in and press OK or
/// Cancel. A dialog nothing answers fails the test instead of blocking the headless run, since the
/// real service parks in a nested main loop until a person closes the window.
/// </summary>
internal sealed class ScriptedDialogService : IDialogService
{
    // A null answer means the dialog was answered in its own window, which already closed it.
    private readonly Queue<Func<DialogViewModel, bool?>> _dialogAnswers;
    private readonly Queue<Func<MessageDialogViewModel, MessageDialogResult>> _messageAnswers;
    private readonly Queue<Func<string?>> _userStrings;
    private readonly List<string> _messages;
    private readonly Queue<List<string>?> _openFiles;
    private readonly Queue<string?> _saveFiles;
    private readonly Queue<string?> _folders;
    private readonly List<OpenFolderDialogOptions?> _folderRequests;
    private static readonly List<string> UnansweredAtClose = new List<string>();
    private bool _isCanceling;

    public ScriptedDialogService()
    {
        _dialogAnswers = new Queue<Func<DialogViewModel, bool?>>();
        _messageAnswers = new Queue<Func<MessageDialogViewModel, MessageDialogResult>>();
        _userStrings = new Queue<Func<string?>>();
        _messages = new List<string>();
        _openFiles = new Queue<List<string>?>();
        _saveFiles = new Queue<string?>();
        _folders = new Queue<string?>();
        _folderRequests = new List<OpenFolderDialogOptions?>();
    }

    /// <summary>
    /// Cancels every dialog from here on. A harness calls it before it closes its windows: in a failed test a field can
    /// still hold typed text, which is applied when the window closes, and a dialog that throws then leaves the window
    /// open and breaks every later test. <see cref="UnansweredDialogGuardAttribute"/> fails the test for each one that
    /// nothing answered.
    /// </summary>
    public void CancelEverythingFromHere() => _isCanceling = true;

    /// <summary>What went wrong in each dialog canceled since the last call because nothing answered it.</summary>
    public static IReadOnlyList<string> TakeUnansweredAtClose()
    {
        string[] unanswered = UnansweredAtClose.ToArray();
        UnansweredAtClose.Clear();
        return unanswered;
    }

    private T AnswerOrCancel<T>(Func<T> answer, T canceled)
    {
        if (!_isCanceling)
        {
            return answer();
        }
        try
        {
            return answer();
        }
        catch (Exception e)
        {
            UnansweredAtClose.Add(e.Message);
            return canceled;
        }
    }

    /// <summary>Every message the code under test showed, in order.</summary>
    public IReadOnlyList<string> Messages => _messages;

    /// <summary>
    /// Queues the answer to the next dialog of type <typeparamref name="T"/>: the handler fills the
    /// view model in and returns whether the user presses OK (true) or Cancel.
    /// </summary>
    public void AnswerNext<T>(Func<T, bool> fill) where T : DialogViewModel
    {
        _dialogAnswers.Enqueue(viewModel => viewModel is T typed
            ? fill(typed)
            : throw new InvalidOperationException($"Expected a {typeof(T).Name} dialog but the code opened a {viewModel.GetType().Name}."));
    }

    /// <summary>
    /// Queues the answer to the next dialog of type <typeparamref name="T"/>, given in the head's own
    /// dialog window and view: <paramref name="interact"/> clicks, types and presses keys in it until
    /// it closes. A window it leaves open fails the test.
    /// </summary>
    public void AnswerNextInWindow<T>(Action<DialogWindowDriver> interact) where T : DialogViewModel
    {
        _dialogAnswers.Enqueue(viewModel =>
        {
            if (viewModel is not T)
            {
                throw new InvalidOperationException($"Expected a {typeof(T).Name} dialog but the code opened a {viewModel.GetType().Name}.");
            }
            AnswerInWindow(viewModel, interact);
            return null;
        });
    }

    /// <summary>
    /// Queues the answer to the next Settings window: it opens on <paramref name="pageId"/>, and the
    /// handler gets that page's content (a view model) and returns what the user closes it with.
    /// </summary>
    public void AnswerNextSettingsPage<TContent>(string pageId, Func<TContent, bool> fill) where TContent : class
    {
        AnswerNext<SettingsDialogViewModel>(settings =>
        {
            settings.SelectPage(pageId);
            return fill((TContent)settings.SelectedPage!.Content);
        });
    }

    /// <summary>
    /// Queues the answer to the next Settings window, given in its own window: it opens on
    /// <paramref name="pageId"/>, and <paramref name="interact"/> gets the window and that page's
    /// content, then clicks and types until the window closes.
    /// </summary>
    public void AnswerNextSettingsPageInWindow<TContent>(string pageId, Action<DialogWindowDriver, TContent> interact) where TContent : class
    {
        AnswerNextInWindow<SettingsDialogViewModel>(window =>
        {
            SettingsDialogViewModel settings = (SettingsDialogViewModel)window.Window.DataContext!;
            settings.SelectPage(pageId);
            window.Layout();
            interact(window, (TContent)settings.SelectedPage!.Content);
        });
    }

    /// <summary>Queues the button the user presses on the next message box.</summary>
    public void AnswerNextMessage(MessageDialogResult result) => _messageAnswers.Enqueue(_ => result);

    /// <summary><see cref="AnswerNextMessage"/>, with something happening while the message box is open.</summary>
    public void AnswerNextMessageAfter(Action whileOpen, MessageDialogResult result) => _messageAnswers.Enqueue(_ =>
    {
        whileOpen();
        return result;
    });

    /// <summary>
    /// Queues the answer to the next message box, given in the head's own message window: the
    /// window closes with what <paramref name="interact"/> presses in it.
    /// </summary>
    public void AnswerNextMessageInWindow(Action<DialogWindowDriver> interact) =>
        _messageAnswers.Enqueue(viewModel => AnswerInWindow(viewModel, interact) switch
        {
            true => MessageDialogResult.Affirmative,
            false => MessageDialogResult.Negative,
            _ => MessageDialogResult.Canceled,
        });

    private static bool? AnswerInWindow(DialogViewModel viewModel, Action<DialogWindowDriver> interact)
    {
        using DialogWindowDriver window = new DialogWindowDriver(viewModel);
        interact(window);
        if (window.IsOpen)
        {
            throw new InvalidOperationException($"The {viewModel.GetType().Name} window is still open after the scripted input.");
        }
        return window.Result;
    }

    /// <summary>Queues the text the user types into the next text prompt, or null for Cancel.</summary>
    public void AnswerNextUserString(string? value) => _userStrings.Enqueue(() => value);

    /// <summary><see cref="AnswerNextUserString"/>, with something happening while the prompt is open.</summary>
    public void AnswerNextUserStringAfter(Action whileOpen, string? value) => _userStrings.Enqueue(() =>
    {
        whileOpen();
        return value;
    });

    /// <summary>The last text prompt asked, so a screenshot can show it in the head's prompt window with its own validator.</summary>
    public (string Message, string? Title, GetUserStringOptions? Options)? LastUserStringPrompt { get; private set; }

    /// <inheritdoc/>
    public MessageDialogResult ShowMessage(string message, string? title = null, MessageDialogStyle? style = null) =>
        AnswerOrCancel(() => AnswerMessage(message, title, style), MessageDialogResult.Canceled);

    private MessageDialogResult AnswerMessage(string message, string? title, MessageDialogStyle? style)
    {
        _messages.Add(message);
        if (_messageAnswers.Count == 0)
        {
            throw new InvalidOperationException($"No answer was queued for the message \"{message}\".");
        }
        MessageDialogViewModel viewModel = Gum.Avalonia.Dialogs.AvaloniaDialogService.CreateMessageViewModel(
            message, title, style ?? MessageDialogStyle.Ok);
        LastMessage = viewModel;
        return _messageAnswers.Dequeue()(viewModel);
    }

    /// <summary>The last message box, built as the head's dialog service builds it (title and buttons included).</summary>
    public MessageDialogViewModel? LastMessage { get; private set; }

    /// <inheritdoc/>
    public bool Show<T>(T dialogViewModel) where T : DialogViewModel =>
        AnswerOrCancel(() => AnswerDialog(dialogViewModel), canceled: false);

    private bool AnswerDialog<T>(T dialogViewModel) where T : DialogViewModel
    {
        if (_dialogAnswers.Count == 0)
        {
            throw new InvalidOperationException($"No answer was queued for the {typeof(T).Name} dialog.");
        }

        // The real dialog window closes with the value OnAffirmative/OnNegative raise, so the
        // affirmative command's CanExecute gate applies here too.
        bool? closedWith = null;
        dialogViewModel.RequestClose += (_, result) => closedWith = result;
        bool? answer = _dialogAnswers.Dequeue()(dialogViewModel);
        if (answer == null)
        {
            return closedWith == true;
        }
        if (answer == true)
        {
            if (!dialogViewModel.AffirmativeCommand.CanExecute(null))
            {
                throw new InvalidOperationException($"The {typeof(T).Name} dialog's OK button is disabled with the scripted values.");
            }
            dialogViewModel.AffirmativeCommand.Execute(null);
        }
        else
        {
            dialogViewModel.NegativeCommand.Execute(null);
        }
        return closedWith == true;
    }

    /// <inheritdoc/>
    public bool Show<T>(Action<T>? initializer, out T viewModel) where T : DialogViewModel
    {
        // As the head: the view model comes from the container, so one with dependencies builds too.
        viewModel = ActivatorUtilities.GetServiceOrCreateInstance<T>(TestAppBuilder.Services);
        initializer?.Invoke(viewModel);
        return Show(viewModel);
    }

    /// <inheritdoc/>
    public string? GetUserString(string message, string? title = null, GetUserStringOptions? options = null) =>
        AnswerOrCancel(() => AnswerUserString(message, title, options), canceled: null);

    private string? AnswerUserString(string message, string? title, GetUserStringOptions? options)
    {
        if (_userStrings.Count == 0)
        {
            throw new InvalidOperationException($"No answer was queued for the text prompt \"{message}\".");
        }
        LastUserStringPrompt = (message, title, options);
        string? answer = _userStrings.Dequeue()();
        // The real prompt keeps OK disabled while the validator objects, so a script cannot get past it.
        if (answer != null && options?.Validator?.Invoke(answer) is { } objection)
        {
            throw new InvalidOperationException($"The text prompt \"{message}\" rejects \"{answer}\": {objection}");
        }
        return answer;
    }

    /// <summary>Queues the files the user picks in the next open-file picker, or null for Cancel.</summary>
    public void AnswerNextOpenFile(params string[]? paths) => _openFiles.Enqueue(paths?.ToList());

    /// <summary>Queues the path the user picks in the next save-file picker, or null for Cancel.</summary>
    public void AnswerNextSaveFile(string? path) => _saveFiles.Enqueue(path);

    /// <inheritdoc/>
    public List<string>? OpenFile(OpenFileDialogOptions? options = null) =>
        _openFiles.Count > 0 ? _openFiles.Dequeue() : throw new InvalidOperationException("No answer was queued for the open-file picker.");

    /// <inheritdoc/>
    public string? SaveFile(SaveFileDialogOptions? options = null) =>
        _saveFiles.Count > 0 ? _saveFiles.Dequeue() : throw new InvalidOperationException("No answer was queued for the save-file picker.");

    /// <summary>Queues the folder the user picks in the next folder picker, or null for Cancel.</summary>
    public void AnswerNextFolder(string? path) => _folders.Enqueue(path);

    /// <summary>What each folder picker that opened was asked to show, in order.</summary>
    public IReadOnlyList<OpenFolderDialogOptions?> FolderRequests => _folderRequests;

    /// <inheritdoc/>
    public string? OpenFolder(OpenFolderDialogOptions? options = null)
    {
        _folderRequests.Add(options);
        return _folders.Count > 0 ? _folders.Dequeue() : throw new InvalidOperationException("No answer was queued for the folder picker.");
    }
}
