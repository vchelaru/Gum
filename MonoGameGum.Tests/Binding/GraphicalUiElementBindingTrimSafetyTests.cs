using Gum.Forms.Controls;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.BindingTrimSafety;

public class GraphicalUiElementBindingTrimSafetyTests
{
    [Theory]
    [InlineData(typeof(FrameworkElement), DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods)]
    [InlineData(typeof(GraphicalUiElement), DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods)]
    [InlineData(typeof(IRenderableIpso), DynamicallyAccessedMemberTypes.PublicProperties)]
    public void TypesResolvedByName_AreAnnotatedSoTheTrimmerKeepsTheirMembers(Type type, DynamicallyAccessedMemberTypes expected)
    {
        // Bindings, states and Forms properties find properties by name, and an event binding finds a method (#4115, #4116, #10017).
        // The trimmer applies the annotation to every derived type. Tests/NativeAotSmoke.Harness proves it in a trimmed build.
        DynamicallyAccessedMembersAttribute? annotation = type.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();

        annotation.ShouldNotBeNull();
        annotation.MemberTypes.ShouldBe(expected);
    }
}
