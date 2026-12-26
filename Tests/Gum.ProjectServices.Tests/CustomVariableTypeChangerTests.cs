using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests;

public class CustomVariableTypeChangerTests
{
    [Theory]
    [InlineData(DimensionUnitType.Ratio, "DimensionUnitType")]
    [InlineData(DimensionUnitType.Ratio, "Gum.DataTypes.DimensionUnitType")]
    [InlineData(2.5, "Double")]
    public void Convert_ToTheTypeTheValueHas_ReturnsIt(object value, string type)
    {
        CustomVariableTypeChanger.Convert(value, type).ShouldBe(value);
    }
}
