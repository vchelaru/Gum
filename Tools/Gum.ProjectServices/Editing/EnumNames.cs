using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The names of an enum's values without the obsolete ones. <see cref="Enum.ToString()"/> picks any of the names that
/// share a number, such as <c>Percentage</c> for <c>PercentageOfParent</c>.
/// </summary>
internal static class EnumNames
{
    public static IEnumerable<string> GetAll(Type enumType) =>
        Enum.GetNames(enumType).Where(name => !enumType.GetField(name)!.IsDefined(typeof(ObsoleteAttribute), inherit: false));

    public static string Get(Enum value) =>
        GetAll(value.GetType()).FirstOrDefault(name => Enum.Parse(value.GetType(), name).Equals(value)) ?? value.ToString();
}
