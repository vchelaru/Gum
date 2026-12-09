namespace WpfDataUi.DataTypes;

/// <summary>
/// Shows a member's uncommitted value while it is being typed, without setting it: nothing is stored,
/// saved or recorded for undo. See <see cref="InstanceMember.ValuePreview"/>.
/// </summary>
public interface IValuePreview
{
    /// <summary>Shows <paramref name="value"/> in place of the member's current value.</summary>
    void Show(object? value);

    /// <summary>Shows the member's current (committed) value again.</summary>
    void Revert();
}
