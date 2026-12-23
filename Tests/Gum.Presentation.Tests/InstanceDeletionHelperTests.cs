using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Gui.Plugins;
using Gum.Managers;
using Moq;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Tests for the file-reconciliation half of InstanceDeletionHelper. An element's XML file is user
/// data, so deleting an element must not destroy it outright.
/// </summary>
public class InstanceDeletionHelperTests : BaseTestClass
{
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly InstanceDeletionHelper _instanceDeletionHelper;
    private readonly string _projectDirectory;

    public InstanceDeletionHelperTests()
    {
        _projectDirectory = Path.Combine(Path.GetTempPath(), "GumInstanceDeletionHelperTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_projectDirectory);

        _instanceDeletionHelper = new InstanceDeletionHelper(
            Mock.Of<IDeleteLogic>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeCommands>(),
            _fileCommands.Object);
    }

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_projectDirectory))
        {
            Directory.Delete(_projectDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Creates the element's XML file on disk and points IFileCommands at it, the way the tool does
    /// for a saved element.
    /// </summary>
    private ComponentSave GivenComponentWithXmlFileOnDisk(string name)
    {
        ComponentSave component = new ComponentSave { Name = name };

        string xmlPath = Path.Combine(_projectDirectory, name + ".gucx");
        File.WriteAllText(xmlPath, "<ComponentSave />");

        _fileCommands
            .Setup(x => x.GetFullPathXmlFile(component, name))
            .Returns(new FilePath(xmlPath));

        return component;
    }

    [Fact]
    public void TryRecycleXmlFileForObject_WhenTheFileCannotBeRemoved_ReturnsAnExplanatoryMessage()
    {
        ComponentSave component = GivenComponentWithXmlFileOnDisk("LockedComponent");
        _fileCommands
            .Setup(x => x.MoveToRecycleBin(It.IsAny<FilePath>()))
            .Throws(new IOException("The process cannot access the file because it is being used by another process."));

        GeneralResponse response = _instanceDeletionHelper.TryRecycleXmlFileForObject(component);

        response.Succeeded.ShouldBeFalse();
        response.Message.ShouldContain("LockedComponent.gucx");
        response.Message.ShouldContain("read-only");
    }

    [Fact]
    public void TryRecycleXmlFileForObject_WhenTheFileExists_MovesItToTheRecycleBin()
    {
        ComponentSave component = GivenComponentWithXmlFileOnDisk("MyComponent");

        GeneralResponse response = _instanceDeletionHelper.TryRecycleXmlFileForObject(component);

        response.Succeeded.ShouldBeTrue();
        _fileCommands.Verify(
            x => x.MoveToRecycleBin(new FilePath(Path.Combine(_projectDirectory, "MyComponent.gucx"))),
            Times.Once);
    }

    [Fact]
    public void DetachChildrenFromInstance_ReparentsChildrenToTheDeletedInstancesOwnParent()
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave a = new InstanceSave { Name = "A", BaseType = "Container", ParentContainer = screen };
        InstanceSave b = new InstanceSave { Name = "B", BaseType = "Container", ParentContainer = screen };
        InstanceSave child1 = new InstanceSave { Name = "Child1", BaseType = "Container", ParentContainer = screen };
        InstanceSave child2 = new InstanceSave { Name = "Child2", BaseType = "Container", ParentContainer = screen };
        screen.Instances.Add(a);
        screen.Instances.Add(b);
        screen.Instances.Add(child1);
        screen.Instances.Add(child2);

        defaultState.Variables.Add(new VariableSave { Name = "B.Parent", Value = "A", Type = "string", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Child1.Parent", Value = "B", Type = "string", SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "Child2.Parent", Value = "B", Type = "string", SetsValue = true });

        _instanceDeletionHelper.DetachChildrenFromInstance(b);

        defaultState.Variables.First(v => v.Name == "Child1.Parent").Value.ShouldBe("A");
        defaultState.Variables.First(v => v.Name == "Child2.Parent").Value.ShouldBe("A");
    }

    [Fact]
    public void DetachChildrenFromInstance_WhenDeletedInstanceHasNoParent_RemovesChildrensParentVariable()
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        InstanceSave b = new InstanceSave { Name = "B", BaseType = "Container", ParentContainer = screen };
        InstanceSave child1 = new InstanceSave { Name = "Child1", BaseType = "Container", ParentContainer = screen };
        screen.Instances.Add(b);
        screen.Instances.Add(child1);

        defaultState.Variables.Add(new VariableSave { Name = "Child1.Parent", Value = "B", Type = "string", SetsValue = true });

        _instanceDeletionHelper.DetachChildrenFromInstance(b);

        defaultState.Variables.Any(v => v.Name == "Child1.Parent").ShouldBeFalse();
    }

    [Theory]
    [InlineData("Host", "Box")]
    [InlineData("Host.Extra", "Box")]
    [InlineData("Box", "")]
    public void RecursivelyDeleteChildrenOf_ParentsThatFormALoop_DeletesEachChildOnceAndKeepsTheInstance(string boxParent, string hostParent)
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        InstanceSave box = new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen };
        InstanceSave host = new InstanceSave { Name = "Host", BaseType = "Container", ParentContainer = screen };
        InstanceSave leaf = new InstanceSave { Name = "Leaf", BaseType = "Container", ParentContainer = screen };
        screen.Instances.AddRange(new[] { box, host, leaf });
        defaultState.SetValue("Box.Parent", boxParent, "string");
        defaultState.SetValue("Host.Parent", hostParent, "string");
        defaultState.SetValue("Leaf.Parent", "Box", "string");
        Mock<IDeleteLogic> deleteLogic = new Mock<IDeleteLogic>();
        InstanceDeletionHelper helper = new InstanceDeletionHelper(deleteLogic.Object, Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeCommands>(), _fileCommands.Object);

        helper.RecursivelyDeleteChildrenOf(box);

        deleteLogic.Verify(x => x.RemoveInstance(box, screen), Times.Never);
        deleteLogic.Verify(x => x.RemoveInstance(leaf, screen), Times.Once);
        deleteLogic.Verify(x => x.RemoveInstance(host, screen), hostParent == "Box" ? Times.Once() : Times.Never());
    }
}
