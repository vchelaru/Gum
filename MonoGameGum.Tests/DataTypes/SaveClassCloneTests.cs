using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// The members to compare come from reflection, so one added later fails here if a clone drops or shares it.
/// </summary>
public class SaveClassCloneTests
{
    private static readonly Type[] SaveTypes =
    {
        typeof(ComponentSave), typeof(InstanceSave), typeof(StateSave), typeof(StateSaveCategory), typeof(VariableSave),
        typeof(VariableListSave<string>), typeof(EventSave), typeof(ElementBehaviorReference),
    };

    public static TheoryData<string, Type, string> SavedMemberCases()
    {
        TheoryData<string, Type, string> cases = new TheoryData<string, Type, string>();
        foreach (Type type in SaveTypes)
        {
            foreach (MemberInfo member in SavedMembers(type))
            {
                cases.Add("element", type, member.Name);
                cases.Add("element under NativeAOT", type, member.Name);
                if (type != typeof(ComponentSave) && type != typeof(EventSave) && type != typeof(ElementBehaviorReference))
                {
                    cases.Add("own", type, member.Name);
                }
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(SavedMemberCases))]
    public void Clone_CopiesEverySavedMemberAndSharesNone(string cloneKind, Type type, string memberName)
    {
        ComponentSave element = CreateElement();
        object target = Find(element, type);
        MemberInfo member = SavedMembers(type).Single(item => item.Name == memberName);
        string before = ToXml(target);
        SetValue(member, target, Changed(MemberType(member), GetValue(member, target)));
        ToXml(target).ShouldNotBe(before, "The test did not change what the file holds.");

        object original = cloneKind == "own" ? target : element;
        object clone = cloneKind switch
        {
            "own" => CloneItself(target),
            "element" => element.Clone(),
            _ => ElementSave.CloneFileContents(element, isNativeAot: true),
        };

        ToXml(clone).ShouldBe(ToXml(original));
        HashSet<object> originalObjects = new HashSet<object>(ReferenceEqualityComparer.Instance);
        HashSet<object> cloneObjects = new HashSet<object>(ReferenceEqualityComparer.Instance);
        CollectObjects(original, originalObjects);
        CollectObjects(clone, cloneObjects);
        cloneObjects.Where(originalObjects.Contains).Select(item => item.GetType().Name).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ElementClone_DropsWhatTheFileDoesNotHold(bool isNativeAot)
    {
        ComponentSave element = CreateElement();
        element.FileName = "C:/Project/Source.gucx";
        element.IsSourceFileMissing = true;
        element.States[0].Apply = () => { };
        element.States[0].VariableLists[0].DetailText = "Set by the standard element";
        element.States[0].Variables[0].DetailText = "Set by the standard element";

        ComponentSave clone = ElementSave.CloneFileContents(element, isNativeAot);

        clone.FileName.ShouldBeNull();
        clone.IsSourceFileMissing.ShouldBeFalse();
        clone.States[0].Apply.ShouldBeNull();
        clone.States[0].ParentContainer.ShouldBeNull();
        clone.States[0].Variables[0].DetailText.ShouldBeEmpty();
        clone.States[0].VariableLists[0].DetailText.ShouldBeEmpty();
        clone.Instances[0].ParentContainer.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ElementClone_NullLists_BecomeEmpty(bool isNativeAot)
    {
        ComponentSave element = new ComponentSave { Name = "Source" };
        ComponentSave withEmptyCategory = new ComponentSave();
        withEmptyCategory.Categories.Add(new StateSaveCategory { States = null! });
        PropertyInfo[] lists = typeof(ComponentSave).GetProperties()
            .Where(property => property.SetMethod?.IsPublic == true && typeof(IList).IsAssignableFrom(property.PropertyType))
            .ToArray();
        lists.Length.ShouldBeGreaterThan(5);
        foreach (PropertyInfo list in lists)
        {
            list.SetValue(element, null);
        }

        ComponentSave clone = ElementSave.CloneFileContents(element, isNativeAot);

        lists.Where(list => list.GetValue(clone) is not IList { Count: 0 }).Select(list => list.Name).ShouldBeEmpty();
        ElementSave.CloneFileContents(withEmptyCategory, isNativeAot).Categories[0].States.ShouldBeEmpty();
    }

    [Fact]
    public void InstanceSaveClone_KeepsTheParent()
    {
        ComponentSave parent = CreateElement();

        parent.Instances[0].Clone().ParentContainer.ShouldBeSameAs(parent);
    }

    [Fact]
    public void ScreenSaveClone_KeepsEverythingInTheFile()
    {
        ScreenSave screen = new ScreenSave { Name = "Main" };
        screen.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Sprite" });

        ToXml(screen.Clone()).ShouldBe(ToXml(screen));
        ToXml(ElementSave.CloneFileContents(screen, isNativeAot: true)).ShouldBe(ToXml(screen));
    }

    private static ComponentSave CreateElement()
    {
        ComponentSave element = new ComponentSave { Name = "Folder/Source", BaseType = "Container" };
        element.States.Add(CreateState("Default", element));
        StateSaveCategory category = new StateSaveCategory { Name = "Mode", ColorName = "Indigo" };
        category.States.Add(CreateState("On", element));
        element.Categories.Add(category);
        element.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Sprite", ParentContainer = element });
        element.Events.Add(new EventSave { Name = "Child.Click", Enabled = true, ExposedAsName = "ChildClick" });
        element.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior", ProjectName = "Other" });
        element.VariablesHiddenFromInstances.Add("Height");
        element.AnimationFiles.Add("Components/SourceAnimations.ganx");
        return element;
    }

    private static StateSave CreateState(string name, ElementSave parent)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = parent };
        state.Variables.Add(new VariableSave { Name = "Child.Text", Type = "string", Value = "Hi", SetsValue = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Y = X");
        state.VariableLists.Add(references);
        return state;
    }

    private static object Find(ComponentSave element, Type type) =>
        type == typeof(ComponentSave) ? element
        : type == typeof(InstanceSave) ? element.Instances[0]
        : type == typeof(StateSave) ? element.States[0]
        : type == typeof(StateSaveCategory) ? element.Categories[0]
        : type == typeof(VariableSave) ? element.States[0].Variables[0]
        : type == typeof(EventSave) ? element.Events[0]
        : type == typeof(ElementBehaviorReference) ? element.Behaviors[0]
        : element.States[0].VariableLists[0];

    private static object CloneItself(object save) => save switch
    {
        InstanceSave instance => instance.Clone(),
        StateSave state => state.Clone(),
        StateSaveCategory category => category.Clone(),
        VariableSave variable => variable.Clone(),
        VariableListSave<string> list => list.Clone(),
        _ => throw new NotSupportedException($"{save.GetType()} has no Clone."),
    };

    // What a file holds: public, writable (or a get-only list, which XmlSerializer fills) and not XmlIgnored.
    private static IEnumerable<MemberInfo> SavedMembers(Type type) => type
        .GetMembers(BindingFlags.Public | BindingFlags.Instance)
        .Where(member => member is FieldInfo or PropertyInfo { SetMethod.IsPublic: true }
            || member is PropertyInfo { SetMethod: null } property && typeof(IList).IsAssignableFrom(property.PropertyType))
        .Where(member => member.GetCustomAttribute<XmlIgnoreAttribute>() == null);

    private static Type MemberType(MemberInfo member) =>
        member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;

    private static object? GetValue(MemberInfo member, object owner) =>
        member is FieldInfo field ? field.GetValue(owner) : ((PropertyInfo)member).GetValue(owner);

    private static void SetValue(MemberInfo member, object owner, object value)
    {
        if (member is FieldInfo field)
        {
            field.SetValue(owner, value);
        }
        else if (((PropertyInfo)member).CanWrite)
        {
            ((PropertyInfo)member).SetValue(owner, value);
        }
    }

    private static object Changed(Type type, object? value)
    {
        if (type == typeof(bool))
        {
            return !(bool)value!;
        }
        if (type == typeof(string) || type == typeof(object))
        {
            return value + "Changed";
        }
        if (type.IsArray)
        {
            return Array.CreateInstance(type.GetElementType()!, 0);
        }
        if (value is IList list)
        {
            Type item = type.GetGenericArguments()[0];
            list.Add(item == typeof(string) ? "Changed" : Activator.CreateInstance(item));
            return list;
        }
        throw new NotSupportedException($"This test cannot change a {type}; teach it how.");
    }

    // Every object the saved members reach, except strings, boxed values and empty arrays, which can't change.
    private static void CollectObjects(object? value, HashSet<object> found)
    {
        if (value == null || value is string or Array { Length: 0 } || value.GetType().IsValueType || !found.Add(value))
        {
            return;
        }
        if (value is IEnumerable items)
        {
            foreach (object? item in items)
            {
                CollectObjects(item, found);
            }
            return;
        }
        foreach (MemberInfo member in SavedMembers(value.GetType()))
        {
            CollectObjects(GetValue(member, value), found);
        }
    }

    private static string ToXml(object save)
    {
        using StringWriter writer = new StringWriter();
        new XmlSerializer(save.GetType()).Serialize(writer, save);
        return writer.ToString();
    }
}
