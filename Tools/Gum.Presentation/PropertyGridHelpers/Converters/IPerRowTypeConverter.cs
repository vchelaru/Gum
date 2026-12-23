using Gum.DataTypes;
using System.ComponentModel;

namespace Gum.PropertyGridHelpers.Converters;

/// <summary>
/// A type converter whose choices depend on the element and instance a Variables row edits. The converter
/// on a standard variable is shared by every row, and the selection can hold instances of several elements.
/// </summary>
public interface IPerRowTypeConverter
{
    /// <summary>A converter for the row of <paramref name="instance"/> in <paramref name="element"/>, or of the element itself.</summary>
    TypeConverter ForRow(ElementSave element, InstanceSave? instance);
}
