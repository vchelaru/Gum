using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Managers;
using Shouldly;

namespace Gum.Presentation.Tests.Managers;

/// <summary>
/// ObjectFinder's name lookups must return the same element with <see cref="ObjectFinder.EnableCache"/> on as off.
/// The uncached scan is the reference behavior.
/// </summary>
public class ObjectFinderCacheParityTests : BaseTestClass
{
    private static ObjectFinder CreateFinder(GumProjectSave project) => new() { GumProjectSave = project };

    [Fact]
    public void CachedLookups_ShouldMatchUncachedLookups_OnCollisionsCaseVariantsAndDuplicates()
    {
        GumProjectSave project = new();
        project.Screens.Add(new ScreenSave { Name = "Shared" });
        project.Screens.Add(new ScreenSave { Name = "Dup" });
        project.Screens.Add(new ScreenSave { Name = "dup" });
        project.Screens.Add(new ScreenSave { Name = "ScreenOnly" });
        project.Components.Add(new ComponentSave { Name = "Shared" });
        project.Components.Add(new ComponentSave { Name = "shared" });
        project.Components.Add(new ComponentSave { Name = "Text" });
        project.Components.Add(new ComponentSave { Name = "CompDup" });
        project.Components.Add(new ComponentSave { Name = "CompDup" });
        project.StandardElements.Add(new StandardElementSave { Name = "Shared" });
        project.StandardElements.Add(new StandardElementSave { Name = "Text" });
        project.StandardElements.Add(new StandardElementSave { Name = "text" });
        project.StandardElements.Add(new StandardElementSave { Name = "Sprite" });
        project.StandardElements.Add(new StandardElementSave { Name = "Sprite" });
        project.StandardElements.Add(new StandardElementSave { Name = "Dup" });
        ObjectFinder finder = CreateFinder(project);
        finder.RegisterFallbackStandardElements(new[]
        {
            new StandardElementSave { Name = "Sprite" },
            new StandardElementSave { Name = "FallbackOnly" },
            new StandardElementSave { Name = "ScreenOnly" },
        });
        string?[] names =
        {
            null, "", "Missing", "Shared", "shared", "SHARED", "Dup", "dup", "DUP", "ScreenOnly", "screenonly",
            "Text", "text", "TEXT", "CompDup", "compdup", "Sprite", "sprite", "FallbackOnly", "fallbackonly",
        };

        List<object?[]> uncached = RunEveryLookup(finder, names);
        finder.EnableCache();
        List<object?[]> cached;
        try
        {
            cached = RunEveryLookup(finder, names);
        }
        finally
        {
            finder.DisableCache();
        }

        List<string> mismatches = new();
        for (int i = 0; i < names.Length; i++)
        {
            for (int lookup = 0; lookup < LookupNames.Length; lookup++)
            {
                if (!ReferenceEquals(uncached[i][lookup], cached[i][lookup]))
                {
                    mismatches.Add($"{LookupNames[lookup]}(\"{names[i]}\"): uncached {Describe(uncached[i][lookup])}, cached {Describe(cached[i][lookup])}");
                }
            }
        }
        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public void UncachedLookups_ShouldPreferScreenThenComponentThenStandard_AndIgnoreCaseExceptForStandards()
    {
        ScreenSave screen = new() { Name = "Shared" };
        ComponentSave component = new() { Name = "Shared" };
        ComponentSave textComponent = new() { Name = "Text" };
        StandardElementSave sharedStandard = new() { Name = "Shared" };
        StandardElementSave textStandard = new() { Name = "Text" };
        StandardElementSave lowerTextStandard = new() { Name = "text" };
        GumProjectSave project = new();
        project.Screens.Add(screen);
        project.Components.Add(component);
        project.Components.Add(textComponent);
        project.StandardElements.Add(sharedStandard);
        project.StandardElements.Add(textStandard);
        project.StandardElements.Add(lowerTextStandard);
        ObjectFinder finder = CreateFinder(project);

        finder.GetElementSave("Shared").ShouldBeSameAs(screen);
        finder.GetElementSave("shared").ShouldBeSameAs(screen);
        finder.GetElementSave("Text").ShouldBeSameAs(textComponent);
        finder.GetScreen("SHARED").ShouldBeSameAs(screen);
        finder.GetScreen("Text").ShouldBeNull();
        finder.GetComponent("shared").ShouldBeSameAs(component);
        finder.GetStandardElement("Shared").ShouldBeSameAs(sharedStandard);
        finder.GetStandardElement("text").ShouldBeSameAs(lowerTextStandard);
        finder.GetStandardElement("TEXT").ShouldBeNull();
    }

    [Fact]
    public void UncachedLookups_ShouldReturnFirstMatch_WhenNamesRepeat()
    {
        ScreenSave firstScreen = new() { Name = "Dup" };
        ComponentSave firstComponent = new() { Name = "CompDup" };
        StandardElementSave firstStandard = new() { Name = "Sprite" };
        GumProjectSave project = new();
        project.Screens.Add(firstScreen);
        project.Screens.Add(new ScreenSave { Name = "dup" });
        project.Components.Add(firstComponent);
        project.Components.Add(new ComponentSave { Name = "CompDup" });
        project.StandardElements.Add(firstStandard);
        project.StandardElements.Add(new StandardElementSave { Name = "Sprite" });
        ObjectFinder finder = CreateFinder(project);

        finder.GetScreen("dup").ShouldBeSameAs(firstScreen);
        finder.GetComponent("CompDup").ShouldBeSameAs(firstComponent);
        finder.GetStandardElement("Sprite").ShouldBeSameAs(firstStandard);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetElementSave_Instance_ShouldSkipScreenWithTheSameName(bool cached)
    {
        ComponentSave component = new() { Name = "Inventory" };
        StandardElementSave standard = new() { Name = "Sprite" };
        GumProjectSave project = new();
        project.Screens.Add(new ScreenSave { Name = "Inventory" });
        project.Screens.Add(new ScreenSave { Name = "Sprite" });
        project.Components.Add(component);
        project.StandardElements.Add(standard);
        ObjectFinder finder = CreateFinder(project);
        if (cached)
        {
            finder.EnableCache();
        }

        try
        {
            finder.GetElementSave(new InstanceSave { BaseType = "Inventory" }).ShouldBeSameAs(component);
            finder.GetElementSave(new InstanceSave { BaseType = "Sprite" }).ShouldBeSameAs(standard);
        }
        finally
        {
            if (cached)
            {
                finder.DisableCache();
            }
        }
    }

    private static readonly string[] LookupNames =
    {
        "GetElementSave", "GetScreen", "GetComponent", "GetStandardElement",
        "GetElementSave(InstanceSave)", "GetComponent(InstanceSave)",
    };

    private static List<object?[]> RunEveryLookup(ObjectFinder finder, string?[] names)
    {
        List<object?[]> results = new();
        foreach (string? name in names)
        {
            // A null BaseType is a case the lookups must handle, so the null is passed on purpose.
            InstanceSave instance = new() { BaseType = name! };
            results.Add(new object?[]
            {
                finder.GetElementSave(name),
                finder.GetScreen(name),
                finder.GetComponent(name),
                finder.GetStandardElement(name),
                finder.GetElementSave(instance),
                finder.GetComponent(instance),
            });
        }
        return results;
    }

    private static string Describe(object? element) => element switch
    {
        null => "null",
        ElementSave e => $"{e.GetType().Name} \"{e.Name}\" #{e.GetHashCode()}",
        _ => element.ToString()!,
    };
}
