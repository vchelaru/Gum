using System.Reflection;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// The code-only V3 default visuals and every theme's visuals list the states of a category in
/// <see cref="FrameworkElement.CanonicalStateOrder"/>, matching the tool's Forms templates.
/// </summary>
public class VisualStateOrderTests
{
    public static IEnumerable<object[]> VisualAssemblies()
    {
        yield return new object[] { "V3", typeof(Gum.Forms.DefaultVisuals.V3.ButtonVisual) };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ButtonVisual) };
        yield return new object[] { "DarkPro", typeof(DarkPro.ButtonVisual) };
        yield return new object[] { "Editor", typeof(Editor.ButtonVisual) };
        yield return new object[] { "ForestGlade", typeof(ForestGlade.ButtonVisual) };
        yield return new object[] { "Hazard", typeof(Hazard.ButtonVisual) };
        yield return new object[] { "Mainframe", typeof(Mainframe.ButtonVisual) };
        yield return new object[] { "Meadow", typeof(Meadow.ButtonVisual) };
        yield return new object[] { "Neon", typeof(Neon.ButtonVisual) };
        yield return new object[] { "Retro95", typeof(Retro95.ButtonVisual) };
        yield return new object[] { "Template", typeof(Template.ButtonVisual) };
    }

    [Theory]
    [MemberData(nameof(VisualAssemblies))]
    public void Visuals_ShouldListCategoryStatesInCanonicalOrder(string name, Type typeInAssembly)
    {
        List<string> canonical = FrameworkElement.CanonicalStateOrder.ToList();
        IEnumerable<Type> visualTypes = typeInAssembly.Assembly.GetTypes()
            .Where(type => type.IsPublic && !type.IsAbstract && !type.ContainsGenericParameters
                && typeof(GraphicalUiElement).IsAssignableFrom(type)
                && type.Namespace != null && type.Namespace.StartsWith(typeInAssembly.Namespace!));

        List<string> outOfOrder = new();
        int checkedCategories = 0;
        foreach (Type type in visualTypes)
        {
            ConstructorInfo? constructor = type.GetConstructors()
                .FirstOrDefault(c => c.GetParameters().All(p => p.IsOptional));
            if (constructor == null)
            {
                continue;
            }
            GraphicalUiElement visual = (GraphicalUiElement)constructor.Invoke(
                constructor.GetParameters().Select(p => p.DefaultValue).ToArray());

            foreach (StateSaveCategory category in visual.Categories.Values)
            {
                checkedCategories++;
                List<string> known = category.States.Select(state => state.Name).Where(canonical.Contains).ToList();
                List<string> sorted = known.OrderBy(state => canonical.IndexOf(state)).ToList();
                if (!known.SequenceEqual(sorted))
                {
                    outOfOrder.Add($"{type.Name} {category.Name}: {string.Join(", ", known)}");
                }
            }
        }

        checkedCategories.ShouldBeGreaterThan(0, name);
        outOfOrder.ShouldBeEmpty(name);
    }
}
