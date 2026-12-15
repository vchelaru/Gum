using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using WpfDataUi.DataTypes;

namespace WpfDataUi;

/// <summary>One entry in a displayer's right-click menu.</summary>
public sealed class DataUiContextMenuEntry
{
    /// <summary>Creates an entry.</summary>
    public DataUiContextMenuEntry(string header, Action execute, bool isEnabled = true, string? iconKey = null)
    {
        Header = header;
        Execute = execute;
        IsEnabled = isEnabled;
        IconKey = iconKey;
    }

    /// <summary>The menu text.</summary>
    public string Header { get; }

    /// <summary>What clicking the entry does.</summary>
    public Action Execute { get; }

    /// <summary>Whether the entry should render as clickable.</summary>
    public bool IsEnabled { get; }

    /// <summary>The entry's icon key, or null for none. Each head decides what a key draws.</summary>
    public string? IconKey { get; }
}

public static class IDataUiExtensionMethods
{
    /// <summary>The icon key of every displayer's "Make Default" entry, or null for none. Set once by the host app.</summary>
    public static string? MakeDefaultIconKey { get; set; }

    // The editor whose commit is running. A commit can rebuild the grid (a rejected value refreshes
    // it), and the editor torn down by that rebuild loses focus and would commit again from inside
    // its own commit (#5580), so that editor's nested commit is skipped. Another editor's still commits.
    private static IDataUi? _committingDataUi;

    public static bool HasEnoughInformationToWork(this IDataUi dataUi)
    {
        return dataUi.InstanceMember?.IsDefined == true;
    }

    public static bool TryGetValueOnInstance(this IDataUi dataUi, out object? value)
    {
        InstanceMember? member = dataUi.InstanceMember;
        //////////////////Early Out/////////////////////////////////
        if (member == null || member.IsDefined == false || member.IsWriteOnly)
        {
            value = null;
            return false;
        }
        ////////////////End Early Out///////////////////////////////

        value = member.Value;

        return true;

    }

    public static ApplyValueResult TrySetValueOnInstance(this IDataUi dataUi)
    {
        if (ReferenceEquals(_committingDataUi, dataUi))
        {
            return ApplyValueResult.Skipped;
        }
        IDataUi? outerDataUi = _committingDataUi;
        _committingDataUi = dataUi;
        try
        {
            return SetValueOnUiOnInstance(dataUi);
        }
        finally
        {
            _committingDataUi = outerDataUi;
        }
    }

    private static ApplyValueResult SetValueOnUiOnInstance(IDataUi dataUi)
    {
        if (CanSetValuesOnInstance(dataUi, out ApplyValueResult result, out InstanceMember? member))
        {

            object? valueOnUi;

            result = dataUi.TryGetValueOnUi(out valueOnUi);

            if (result == ApplyValueResult.Success)
            {
                // Why not protect against spammed same-value assignments?
                if(member.Value != valueOnUi)
                {
                    member.OldValue = member.Value;
                    result = member.SetValue(valueOnUi, SetPropertyCommitType.Full);
                    if(result == ApplyValueResult.Success)
                    {
                        member.CallAfterSetByUi();
                    }
                }
                else
                {
                    result = ApplyValueResult.Skipped;
                }
            }
        }

        return result;
    }

    public static ApplyValueResult TrySetValueOnInstance(this IDataUi dataUi, object? valueToSet, SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (ReferenceEquals(_committingDataUi, dataUi))
        {
            return ApplyValueResult.Skipped;
        }
        IDataUi? outerDataUi = _committingDataUi;
        _committingDataUi = dataUi;
        try
        {
            return SetValueOnInstance(dataUi, valueToSet, commitType);
        }
        finally
        {
            _committingDataUi = outerDataUi;
        }
    }

    private static ApplyValueResult SetValueOnInstance(IDataUi dataUi, object? valueToSet, SetPropertyCommitType commitType)
    {
        if (CanSetValuesOnInstance(dataUi, out ApplyValueResult result, out InstanceMember? member))
        {
            if (AreEqual(member.Value, valueToSet) == false || commitType == SetPropertyCommitType.Full)
            {
                member.OldValue = member.Value;
                result = member.SetValue(valueToSet, commitType);
                member.CallAfterSetByUi();
            }
            else
            {
                result = ApplyValueResult.Skipped;
            }

        }

        return result;
    }

    static bool AreEqual(object? object1, object? object2)
    {
        if(object1 is float && object2 is float)
        {
            return (float)object1 == (float)object2;
        }
        else if (object1 is double && object2 is double)
        {
            return (double)object1 == (double)object2;
        }
        else if (object1 is decimal && object2 is decimal)
        {
            return (decimal)object1 == (decimal)object2;
        }

        else if (object1 is int && object2 is int)
        {
            return (int)object1 == (int)object2;
        }
        else if (object1 is long && object2 is long)
        {
            return (long)object1 == (long)object2;
        }
        else if (object1 is short && object2 is short)
        {
            return (short)object1 == (short)object2;
        }

        else if (object1 is bool && object2 is bool)
        {
            return (bool)object1 == (bool)object2;
        }
        else if (object1 is char && object2 is char)
        {
            return (char)object1 == (char)object2;
        }
        else if (object1 is string && object2 is string)
        {
            return (string)object1 == (string)object2;
        }
        else
        {
            return object1 == object2;
        }

    }

    private static bool CanSetValuesOnInstance(IDataUi dataUi, out ApplyValueResult result, [NotNullWhen(true)] out InstanceMember? member)
    {
        result = ApplyValueResult.UnknownError;
        bool hasErrorOccurred = false;
        member = dataUi.InstanceMember;

        if (member == null || member.IsDefined == false)
        {
            result = ApplyValueResult.NotEnoughInformation;
            hasErrorOccurred = true;
        }
        if (member?.IsReadOnly == true)
        {
            result = ApplyValueResult.NotSupported;
            hasErrorOccurred = true;
        }
        if (dataUi.SuppressSettingProperty)
        {
            result = ApplyValueResult.NotEnabled;
            hasErrorOccurred = true;
        }
        return member != null && !hasErrorOccurred;
    }

    public static Type? GetPropertyType(this IDataUi dataUi)
    {
        return dataUi.InstanceMember?.PropertyType;
    }

    public static Type? GetPropertyType(string propertyName, Type instanceType)
    {
        Type? type;

        type = null;
        var fieldInfo = instanceType.GetField(propertyName);

        if (fieldInfo != null)
        {
            type = fieldInfo.FieldType;
        }

        // if we haven't found it yet
        if (type == null)
        {
            var propertyInfo = instanceType.GetProperty(propertyName);

            if (propertyInfo != null)
            {
                type = propertyInfo.PropertyType;
            }
        }
        return type;
    }

    /// <summary>
    /// The "Make Default" action: resets the member to its default, refreshes the displayer, clears
    /// any in-progress edit state, and reports the change as a UI set.
    /// </summary>
    public static void MakeDefault(this IDataUi dataUi)
    {
        InstanceMember? member = dataUi.InstanceMember;
        if (member == null)
        {
            return;
        }

        member.OldValue = member.Value;
        member.IsDefault = true;
        dataUi.Refresh();

        // The instance member may have undone the IsDefault, so only clear edit state if it held.
        if (dataUi is ISetDefaultable setDefaultable && member.IsDefault)
        {
            setDefaultable.SetToDefault();
        }

        member.CallAfterSetByUi();
    }

    /// <summary>
    /// The displayer's right-click entries: "Make Default" when the member supports it, then the
    /// member's <see cref="InstanceMember.ContextMenuEvents"/> in order.
    /// </summary>
    public static List<DataUiContextMenuEntry> GetContextMenuEntries(this IDataUi dataUi)
    {
        List<DataUiContextMenuEntry> entries = new List<DataUiContextMenuEntry>();
        InstanceMember? member = dataUi.InstanceMember;

        bool shouldAddMakeDefault = member == null || member.SupportsMakeDefault;
        if (shouldAddMakeDefault)
        {
            bool isEnabled = member == null || !member.IsDefault;
            entries.Add(new DataUiContextMenuEntry(GetMakeDefaultHeader(member), dataUi.MakeDefault, isEnabled, MakeDefaultIconKey));
        }

        if (member != null)
        {
            foreach (KeyValuePair<string, EventHandler> kvp in member.ContextMenuEvents)
            {
                EventHandler handler = kvp.Value;
                member.ContextMenuIcons.TryGetValue(kvp.Key, out string? iconKey);
                entries.Add(new DataUiContextMenuEntry(kvp.Key, () => handler(member, EventArgs.Empty), iconKey: iconKey));
            }
        }

        return entries;
    }

    /// <summary>
    /// "Make Default", or "Make Default (value)" when <paramref name="member"/> exposes the value it
    /// would restore (#4893). A collection-valued preview (e.g. a VariableList) is left out - its
    /// ToString() is an unhelpful type name, not a value a user would recognize.
    /// </summary>
    private static string GetMakeDefaultHeader(InstanceMember? member)
    {
        object? previewValue = member?.MakeDefaultPreviewValue;
        bool showValue = previewValue != null &&
            (previewValue is string || previewValue is not System.Collections.IEnumerable);

        return showValue ? $"Make Default ({previewValue})" : "Make Default";
    }
}
