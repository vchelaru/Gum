using CommunityToolkit.Mvvm.Input;

namespace Gum.Services.Dialogs;

public class MessageDialogViewModel : DialogViewModel
{
    public string? Title { get => Get<string>(); set => Set(value); }
    public string Message { get => Get<string>(); set => Set(value); }

    /// <summary>The text of a third button between the affirmative and negative ones, or null for none.</summary>
    public string? AlternativeText { get => Get<string>(); set => Set(value); }

    /// <summary>True once the third button closed the dialog.</summary>
    public bool IsAlternativeChosen { get; private set; }

    /// <summary>Picks the third button.</summary>
    public RelayCommand AlternativeCommand { get; }

    public MessageDialogViewModel()
    {
        AlternativeCommand = new RelayCommand(OnAlternative);
    }

    // Closes as a negative answer for windows that know only two; the dialog service reads IsAlternativeChosen.
    private void OnAlternative()
    {
        IsAlternativeChosen = true;
        OnNegative();
    }
}
