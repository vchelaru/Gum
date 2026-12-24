using System;
using System.Collections.Generic;
using System.Linq;

namespace WpfDataUi.DataTypes;

/// <summary>
/// Set as the value of a <see cref="MultiSelectInstanceMember"/> to change part of each wrapped member's value, such as
/// one corner of a corner radius: every member gets <paramref name="Apply"/> of its own current value.
/// </summary>
public sealed record MemberValueEdit(Func<object?, object?> Apply);

public class MultiSelectInstanceMember : InstanceMember
{
    #region Events

    /// <summary>
    /// Raised before setting values on multiple instances. Allows subscribers to prepare for the multi-set operation,
    /// such as requesting undo locks.
    /// </summary>
    public event Action<SetPropertyArgs>? BeforeMultiSet;

    /// <summary>
    /// Raised after setting values on multiple instances. Allows subscribers to clean up after the multi-set operation,
    /// such as disposing undo locks and recording undo.
    /// </summary>
    public event Action<SetPropertyArgs>? AfterMultiSet;

    #endregion

    public override bool IsDefault
    {
        get => InstanceMembers.All(item => item.IsDefault); 

        set => SetEachMember(new SetPropertyArgs { CommitType = SetPropertyCommitType.Full },
            member => member.IsDefault = value);
    }

    public override bool IsIndeterminate
    {
        get
        {
            if(InstanceMembers.Count() < 2)
            {
                return false;
            }
            else
            {
                var firstValue = InstanceMembers[0].Value;
                foreach (var innerMember in InstanceMembers.Skip(1))
                {
                    if (!ValuesEqual(firstValue, innerMember.Value))
                    {
                        return true;
                    }
                }
                return false;
            }

        }
    }

    IReadOnlyList<InstanceMember> instanceMembers;
    public IReadOnlyList<InstanceMember> InstanceMembers 
    {
        get => instanceMembers;
        set
        {
            instanceMembers = value;
            ReactToInstanceMembersSet();
        }
    }

    private void ReactToInstanceMembersSet()
    {
        // we should only allow custom options based on the first instance member
        // This is faster than going through all of them to see what they all have
        if(instanceMembers.Count > 0)
        {
            this.CustomOptions = instanceMembers[0].CustomOptions;
            this.PreferredDisplayer = instanceMembers[0].PreferredDisplayer;
            this.PropertiesToSetOnDisplayer.Clear();
            foreach(var kvp in instanceMembers[0].PropertiesToSetOnDisplayer)
            {
                this.PropertiesToSetOnDisplayer.Add(kvp.Key, kvp.Value);
            }
        }
        else
        {
            this.CustomOptions = new List<object>();
            this.PreferredDisplayer = null;
            this.PropertiesToSetOnDisplayer.Clear();
        }
    }

    public MultiSelectInstanceMember() 
    {
        instanceMembers = new List<InstanceMember>();
        CustomSetPropertyEvent += HandleCustomSetEvent;
        CustomGetEvent += HandleCustomGetEvent;
        CustomGetTypeEvent += HandleCustomGetTypeEvent;

        SetValueError = HandleValueError;
    }

    /// <summary>
    /// Takes what this row shows from <paramref name="other"/>, a fresh build of it, once the wrapped members are re-pointed,
    /// so the row can stay on screen with its editor.
    /// </summary>
    public void CopyDisplayFrom(MultiSelectInstanceMember other)
    {
        ReactToInstanceMembersSet();
        IsReadOnly = other.IsReadOnly;
        SupportsMakeDefault = other.SupportsMakeDefault;
        SimulateValueChanged();
    }

    private void HandleCustomSetEvent(object? owner, SetPropertyArgs value) =>
        SetEachMember(value, member => member.SetValue(
            value.Value is MemberValueEdit edit ? edit.Apply(member.Value) : value.Value, value.CommitType));

    /// <summary>Changes every wrapped member as one edit, between <see cref="BeforeMultiSet"/> and <see cref="AfterMultiSet"/>.</summary>
    private void SetEachMember(SetPropertyArgs args, Action<InstanceMember> set)
    {
        BeforeMultiSet?.Invoke(args);

        try
        {
            foreach(var innerMember in InstanceMembers)
            {
                set(innerMember);
            }
        }
        finally
        {
            // BeforeMultiSet may have opened batches and locks; they must close even if a set throws.
            AfterMultiSet?.Invoke(args);
        }
    }

    private object? HandleCustomGetEvent(object? owner)
    {
        if(InstanceMembers.Count == 0) return null;
        else if (InstanceMembers.Count == 1) return InstanceMembers[0].Value;
        else
        {
            var firstValue = InstanceMembers[0].Value;
            foreach(var innerMember in InstanceMembers.Skip(1))
            {
                if(!ValuesEqual(firstValue, innerMember.Value))
                {
                    return null;
                }
            }
            return firstValue;
        }
    }

    /// <summary>
    /// Compares by value. List-valued members (such as VariableReferences) hold a separate list object per
    /// instance, so reference equality would call two identical lists different.
    /// </summary>
    private static bool ValuesEqual(object? first, object? second)
    {
        if (object.Equals(first, second))
        {
            return true;
        }

        if (first is string || second is string
            || first is not System.Collections.IEnumerable firstItems
            || second is not System.Collections.IEnumerable secondItems)
        {
            return false;
        }

        System.Collections.IEnumerator firstEnumerator = firstItems.GetEnumerator();
        System.Collections.IEnumerator secondEnumerator = secondItems.GetEnumerator();
        while (true)
        {
            bool hasFirst = firstEnumerator.MoveNext();
            bool hasSecond = secondEnumerator.MoveNext();
            if (hasFirst != hasSecond)
            {
                return false;
            }
            if (!hasFirst)
            {
                return true;
            }
            if (!ValuesEqual(firstEnumerator.Current, secondEnumerator.Current))
            {
                return false;
            }
        }
    }

    private Type? HandleCustomGetTypeEvent(object? arg)
    {
        Type? type = InstanceMembers.FirstOrDefault()?.PropertyType;
        // The row can only be emptied to null when every member can be.
        if (type != null && Nullable.GetUnderlyingType(type) is { } plainType &&
            InstanceMembers.Any(member => member.PropertyType == plainType))
        {
            return plainType;
        }
        return type;
    }

    private void HandleValueError(object obj)
    {
        foreach(var innerMember in InstanceMembers)
        {
            innerMember.SetValueError?.Invoke(obj);
        }
    }
}
