using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A <see cref="CustomSetPropertyOnRenderable.PropertyAssignmentError"/> subscriber that throws is caught and written to
/// <see cref="Console.Error"/> on every report path, so it never breaks the assignment that reported (#9205).
/// </summary>
public class PropertyAssignmentErrorThrowingSubscriberTests : BaseTestClass
{
    [Fact]
    public void ToGraphicalUiElement_UnresolvableFontAndThrowingSubscriber_CompletesAndWritesTheFailureToConsoleError()
    {
        StandardElementsManager.Self.Initialize();
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(
            VariableReferenceLiveReadTests.NewProject(useExpressions: false), "Card", "Container", withInstances: false, targetRow: null);
        component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Label.Font", Type = "string", Value = "Unresolvable_" + Guid.NewGuid().ToString("N"), SetsValue = true
        });

        Action<string> throwing = _ => throw new InvalidOperationException("the subscriber failed");
        TextWriter originalError = Console.Error;
        StringWriter captured = new StringWriter();
        Console.SetError(captured);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += throwing;
        try
        {
            Should.NotThrow(() => component.ToGraphicalUiElement());
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= throwing;
            Console.SetError(originalError);
        }

        captured.ToString().ShouldContain("No usable font");
        captured.ToString().ShouldContain("the subscriber failed");
    }
}
