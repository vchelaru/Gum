using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// A Screen and a Component may share a name. An instance can only be made from a Component or a
/// Standard element, so building an instance of that name builds the Component, never the Screen.
/// </summary>
public class ScreenComponentNameCollisionRuntimeTests : BaseTestClass
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToGraphicalUiElement_InstanceNamedLikeScreenAndComponent_BuildsComponent(bool isCacheEnabled)
    {
        ScreenSave inventoryScreen = new ScreenSave { Name = "Inventory" };
        inventoryScreen.States.Add(new StateSave { Name = "Default", ParentContainer = inventoryScreen });
        inventoryScreen.Instances.Add(new InstanceSave { Name = "ScreenChild", BaseType = "Container", ParentContainer = inventoryScreen });

        ComponentSave inventoryComponent = new ComponentSave { Name = "Inventory", BaseType = "Container" };
        inventoryComponent.States.Add(new StateSave { Name = "Default", ParentContainer = inventoryComponent });
        inventoryComponent.Instances.Add(new InstanceSave { Name = "CompChild", BaseType = "Container", ParentContainer = inventoryComponent });

        ScreenSave mainScreen = new ScreenSave { Name = "MainScreen" };
        mainScreen.States.Add(new StateSave { Name = "Default", ParentContainer = mainScreen });
        mainScreen.Instances.Add(new InstanceSave { Name = "InventoryInstance", BaseType = "Inventory", ParentContainer = mainScreen });

        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        project.Screens.Add(inventoryScreen);
        project.Screens.Add(mainScreen);
        project.Components.Add(inventoryComponent);
        ObjectFinder.Self.GumProjectSave = project;

        if (isCacheEnabled)
        {
            ObjectFinder.Self.EnableCache();
        }
        try
        {
            GraphicalUiElement main = mainScreen.ToGraphicalUiElement();

            GraphicalUiElement inventory = main.Children.OfType<GraphicalUiElement>().Single(c => c.Name == "InventoryInstance");
            inventory.Children.OfType<GraphicalUiElement>().Select(c => c.Name).ShouldBe(new[] { "CompChild" });
        }
        finally
        {
            if (isCacheEnabled)
            {
                ObjectFinder.Self.DisableCache();
            }
        }
    }
}
