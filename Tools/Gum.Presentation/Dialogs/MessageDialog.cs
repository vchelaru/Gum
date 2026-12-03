namespace Gum.Services.Dialogs;

public enum MessageDialogResult
{
    Canceled = -1,
    Negative = 0,
    Affirmative = 1,
    /// <summary>The third button, shown only when <see cref="MessageDialogStyle.AlternativeText"/> is set.</summary>
    Alternative = 2,
}

public class MessageDialogStyle
{
    public string? AffirmativeText { get; set; }
    public string? NegativeText { get; set; }
    /// <summary>A third button between the affirmative and negative ones, or null for none.</summary>
    public string? AlternativeText { get; set; }

    public static MessageDialogStyle Ok => new()
    {
        AffirmativeText = "Ok",
    };

    public static MessageDialogStyle OkCancel => new()
    {
        AffirmativeText = "Ok",
        NegativeText = "Cancel",
    };

    public static MessageDialogStyle YesNo => new()
    {
        AffirmativeText = "Yes",
        NegativeText = "No",
    };
}
