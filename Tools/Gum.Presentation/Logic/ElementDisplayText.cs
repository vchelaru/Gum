using Gum.DataTypes;

namespace Gum.Logic;

/// <summary>
/// How an element's name appears in tool text: the name in double quotes, followed by its base
/// type in parentheses when it has one, such as <c>"Button" (Container)</c>.
/// </summary>
public static class ElementDisplayText
{
    /// <summary>Returns the quoted name plus the base type, if any.</summary>
    public static string QuotedWithBaseType(ElementSave element) =>
        string.IsNullOrEmpty(element.BaseType)
            ? $"\"{element.Name}\""
            : $"\"{element.Name}\" ({element.BaseType})";
}
