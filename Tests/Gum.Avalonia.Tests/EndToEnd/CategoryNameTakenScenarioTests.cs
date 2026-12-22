using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The States tab's New Category dialog refuses a name the element already has, own or inherited, and names the
/// element that owns it.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CategoryNameTakenScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Button")]
    [InlineData("IconButton")]
    [InlineData("FancyIconButton")]
    public void NewCategory_NameAlreadyTaken_NamesTheElementThatOwnsIt(string elementName)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddCategory(button, "ButtonCategory");
        tree.Project.AddComponent("IconButton", baseType: "Button");
        tree.Project.AddComponent("FancyIconButton", baseType: "IconButton");
        ComponentSave element = tree.Project.Project.Components.Single(item => item.Name == elementName);
        tree.Click(tree.NodeFor(element));
        string? error = null;
        tree.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog =>
        {
            dialog.Value = "ButtonCategory";
            error = dialog.Error;
            return false;
        });

        tree.States.ClickNewCategory();

        error.ShouldBe("A category with the name \"ButtonCategory\" is already defined in \"Button\"");
    }
}
