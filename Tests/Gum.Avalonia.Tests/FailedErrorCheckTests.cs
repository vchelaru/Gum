using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>An error check that throws is one row in the Errors tab, which stays on (#9872).</summary>
public class FailedErrorCheckTests
{
    [AvaloniaFact]
    public void ACheckThatThrows_IsOneRow_LeavesTheTabOn_AndGoesAwayWhenItWorksAgain()
    {
        using ToolProjectFixture tool = new ToolProjectFixture("FailedErrorCheck");
        ComponentSave button = tool.AddComponent("Button");
        tool.AddInstance(button, "Child", "NoSuchType");
        ThrowingSource source = new ThrowingSource();
        IServiceProvider services = TestAppBuilder.Services;
        HeadlessErrorChecker checker = new HeadlessErrorChecker(services.GetRequiredService<ITypeResolver>(), [source]);
        AllErrorsViewModel? tab = null;
        Mock<ITabManager> tabs = new Mock<ITabManager>();
        tabs.Setup(manager => manager.AddControl(It.IsAny<object>(), It.IsAny<string>(), It.IsAny<TabLocation>()))
            .Callback((object control, string _, TabLocation _) => tab = control as AllErrorsViewModel)
            .Returns(Mock.Of<IPluginTab>());
        MainErrorsPlugin plugin = ActivatorUtilities.CreateInstance<MainErrorsPlugin>(services,
            ActivatorUtilities.CreateInstance<ErrorChecker>(services, checker));
        plugin.TabManager = tabs.Object;
        PluginManager pluginManager = services.GetRequiredService<PluginManager>();
        PluginContainer container = new PluginContainer(plugin);
        container.StartUpIfNeeded();
        pluginManager.PluginContainers[plugin] = container;
        pluginManager.Plugins = [plugin];
        try
        {
            for (int i = 0; i < 3; i++)
            {
                pluginManager.ElementSelected(button);
            }

            container.IsEnabled.ShouldBeTrue(container.FailureDetails);
            ErrorViewModel row = tab!.Errors.Where(error => error.Code == "GUM0056").ShouldHaveSingleItem();
            row.Message.ShouldContain(nameof(ThrowingSource));
            row.Message.ShouldContain("\"Button\"");
            tab.Errors.ShouldContain(error => error.Message.Contains("NoSuchType"));

            source.Throws = false;
            pluginManager.ElementSelected(button);

            tab.Errors.ShouldNotContain(error => error.Code == "GUM0056");
        }
        finally
        {
            // The fixture puts the plugin set back.
            pluginManager.PluginContainers.Remove(plugin);
        }
    }

    private class ThrowingSource : IAdditionalErrorSource
    {
        public bool Throws { get; set; } = true;

        public IEnumerable<ErrorResult> GetErrors(ElementSave element, GumProjectSave project) =>
            Throws ? throw new InvalidOperationException("unexpected") : [];
    }
}
