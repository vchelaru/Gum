using Gum.DataTypes;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Gum.PropertyGridHelpers.Converters;

/// <summary>
/// Lists an empty entry followed by every component in the project, for a variable whose type is
/// <see cref="Gum.DataTypes.Variables.VariableSave.ComponentType"/> (#8477).
/// </summary>
public class AvailableComponentsConverter : TypeConverter
{
    private readonly Func<GumProjectSave?> _getProject;

    public AvailableComponentsConverter(Func<GumProjectSave?> getProject)
    {
        _getProject = getProject;
    }

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        List<string> values = new List<string> { "" };
        values.AddRange(_getProject()?.Components.Select(item => item.Name) ?? Enumerable.Empty<string>());
        return new StandardValuesCollection(values);
    }
}
