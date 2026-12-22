using CodeOutputPlugin.Manager;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;

namespace Gum.Presentation.Tests.Plugins.CodeOutputPlugins;

/// <summary>
/// An automatic edit skips the derived classes when <see cref="DerivedCodeInputs"/> did not change (#9498), so a save
/// class member it leaves out must be one no derived class is written from.
/// </summary>
public class DerivedCodeInputsTests : BaseTestClass
{
    // Members no generated class reads from the element it derives from. Before adding one here, check that
    // CodeGenerator does not use it; otherwise add it to DerivedCodeInputs.
    private static readonly HashSet<string> Ignored = new HashSet<string>
    {
        "ElementSave.Events",
        "ElementSave.AnimationFiles",
        "InstanceSave.Locked",
        "InstanceSave.IsSlot",
        "StateSaveCategory.ColorName",
        "VariableSave.IsFile",
        "VariableSave.IsFont",
        "VariableSave.StandardizedName",
        "VariableSave.Category",
        "VariableSave.IsHiddenInPropertyGrid",
        "VariableSave.Description",
        "VariableListSave.Category",
        "VariableListSave.IsFile",
        "VariableListSave.IsHiddenInPropertyGrid",
    };

    private static readonly Type[] SaveTypes =
    {
        typeof(ElementSave), typeof(InstanceSave), typeof(StateSave), typeof(StateSaveCategory), typeof(VariableSave),
        typeof(VariableListSave<string>),
    };

    [Fact]
    public void EverySavedMember_ChangesTheText_OrIsListedAsIgnored()
    {
        List<string> missing = new List<string>();
        List<string> needlesslyIgnored = new List<string>();
        List<string> all = new List<string>();

        foreach (Type type in SaveTypes)
        {
            foreach (MemberInfo member in SavedMembers(type))
            {
                string name = $"{type.Name.Split('`')[0]}.{member.Name}";
                all.Add(name);
                bool changes = ChangesTheText(type, member);
                if (!changes && !Ignored.Contains(name))
                {
                    missing.Add(name);
                }
                if (changes && Ignored.Contains(name))
                {
                    needlesslyIgnored.Add(name);
                }
            }
        }

        missing.ShouldBeEmpty("Add each to DerivedCodeInputs, or to Ignored if no derived class is written from it.");
        needlesslyIgnored.ShouldBeEmpty();
        Ignored.Except(all).ShouldBeEmpty("Ignored names a member that no longer exists.");
    }

    // What a file holds: public, writable and not XmlIgnored.
    private static IEnumerable<MemberInfo> SavedMembers(Type type) => type
        .GetMembers(BindingFlags.Public | BindingFlags.Instance)
        .Where(member => member is FieldInfo or PropertyInfo { SetMethod.IsPublic: true })
        .Where(member => member.GetCustomAttribute<XmlIgnoreAttribute>() == null);

    private static bool ChangesTheText(Type type, MemberInfo member)
    {
        ComponentSave element = CreateElement();
        string before = DerivedCodeInputs.Describe(element, OutputLibrary.GumForms);
        object target = type == typeof(ElementSave) ? element
            : type == typeof(InstanceSave) ? element.Instances[0]
            : type == typeof(StateSave) ? element.States[0]
            : type == typeof(StateSaveCategory) ? element.Categories[0]
            : type == typeof(VariableSave) ? element.States[0].Variables[0]
            : element.States[0].VariableLists[0];

        if (member is FieldInfo field)
        {
            field.SetValue(target, Changed(field.FieldType, field.GetValue(target)));
        }
        else
        {
            PropertyInfo property = (PropertyInfo)member;
            property.SetValue(target, Changed(property.PropertyType, property.GetValue(target)));
        }
        return DerivedCodeInputs.Describe(element, OutputLibrary.GumForms) != before;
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

    private static ComponentSave CreateElement()
    {
        ComponentSave element = new ComponentSave { Name = "Card", BaseType = "Container" };
        element.Instances.Add(new InstanceSave { Name = "A", BaseType = "Sprite", ParentContainer = element });
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        state.Variables.Add(new VariableSave { Name = "A.SourceFile", Type = "string", Value = "a.png", SetsValue = true });
        state.VariableLists.Add(new VariableListSave<string> { Name = "A.VariableReferences", Type = "string" });
        element.States.Add(state);
        element.Categories.Add(new StateSaveCategory { Name = "Look" });
        return element;
    }
}
