using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Menus;
using Gum.Services.Dialogs;
using Gum.Avalonia.Dialogs;
using Gum.Settings;
using Gum.SettingsWindow;
using WpfDataUi.DataTypes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.CrashReporting;

public class CrashReportingConsentTests
{
    private readonly MemoryWritableOptions<CrashReportingSettings> _settings = new();
    private readonly Mock<IDialogService> _dialogService = new();

    private CrashReportingConsent Create() => new CrashReportingConsent(_settings, _dialogService.Object);

    private void AnswerPromptWith(MessageDialogResult result) =>
        _dialogService.Setup(x => x.ShowMessage(CrashReportingConsent.PromptMessage, CrashReportingConsent.PromptTitle,
                It.Is<MessageDialogStyle>(style => style.AffirmativeText == CrashReportingConsent.SendText
                    && style.NegativeText == CrashReportingConsent.DontSendText)))
            .Returns(result);

    [Theory]
    [InlineData(MessageDialogResult.Affirmative, true)]
    [InlineData(MessageDialogResult.Negative, false)]
    [InlineData(MessageDialogResult.Canceled, false)]
    public void PromptIfUnset_Unset_AsksOnceAndSavesTheAnswer(MessageDialogResult answer, bool expected)
    {
        AnswerPromptWith(answer);
        CrashReportingConsent consent = Create();

        consent.PromptIfUnset(isUnattended: false);
        consent.PromptIfUnset(isUnattended: false);

        _settings.CurrentValue.SendCrashReports.ShouldBe(expected);
        consent.IsSendingAllowed.ShouldBe(expected);
        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    [Fact]
    public void PromptIfUnset_Unset_OffersAskEachTime_AndSavesIt()
    {
        _dialogService.Setup(x => x.ShowMessage(CrashReportingConsent.PromptMessage, CrashReportingConsent.PromptTitle,
                It.Is<MessageDialogStyle>(style => style.AlternativeText == CrashReportingConsent.AskEachTimeText)))
            .Returns(MessageDialogResult.Alternative);
        CrashReportingConsent consent = Create();

        consent.PromptIfUnset(isUnattended: false);

        consent.Choice.ShouldBe(CrashReportingChoice.AskEachTime);
        consent.IsSendingAllowed.ShouldBeFalse();
        // An older Gum that does not know the third answer reads it as don't send.
        _settings.CurrentValue.SendCrashReports.ShouldBe(false);
        _settings.CurrentValue.AskEachTime.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, CrashReportingChoice.Send)]
    [InlineData(false, CrashReportingChoice.DontSend)]
    public void Choice_SavedBeforeAskEachTimeExisted_StillCounts(bool saved, CrashReportingChoice expected)
    {
        _settings.CurrentValue.SendCrashReports = saved;

        Create().Choice.ShouldBe(expected);
    }

    [Fact]
    public void PromptIfUnset_AskEachTimeSaved_DoesNotAsk()
    {
        _settings.CurrentValue.SendCrashReports = false;
        _settings.CurrentValue.AskEachTime = true;

        Create().PromptIfUnset(isUnattended: false);

        _dialogService.VerifyNoOtherCalls();
    }

    [Fact]
    public void SetChoice_FromAskEachTimeToSend_ClearsAskEachTime()
    {
        CrashReportingConsent consent = Create();
        consent.SetChoice(CrashReportingChoice.AskEachTime);

        consent.SetChoice(CrashReportingChoice.Send);

        _settings.CurrentValue.AskEachTime.ShouldBeFalse();
        _settings.CurrentValue.SendCrashReports.ShouldBe(true);
        consent.IsSendingAllowed.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PromptIfUnset_AlreadyAnswered_DoesNotAsk(bool saved)
    {
        _settings.CurrentValue.SendCrashReports = saved;

        Create().PromptIfUnset(isUnattended: false);

        _dialogService.VerifyNoOtherCalls();
        _settings.CurrentValue.SendCrashReports.ShouldBe(saved);
    }

    [Fact]
    public void PromptIfUnset_Unattended_DoesNotAskOrSave()
    {
        Create().PromptIfUnset(isUnattended: true);

        _dialogService.VerifyNoOtherCalls();
        _settings.CurrentValue.SendCrashReports.ShouldBeNull();
    }

    [Fact]
    public void AddServices_EmptyDsn_RegistersNoConsent()
    {
        ServiceCollection services = new ServiceCollection();

        CrashReportingConsent.AddServices(services, "");

        services.ShouldNotContain(descriptor => descriptor.ServiceType == typeof(ICrashReportingConsent));
    }

    [Fact]
    public void AddServices_Dsn_RegistersTheConsent()
    {
        ServiceCollection services = new ServiceCollection();
        services.AddSingleton<IWritableOptions<CrashReportingSettings>>(_settings);
        services.AddSingleton(_dialogService.Object);

        CrashReportingConsent.AddServices(services, "https://key@example.invalid/1");

        services.BuildServiceProvider().GetService<ICrashReportingConsent>().ShouldBeOfType<CrashReportingConsent>();
    }

    [Fact]
    public void HelpMenu_ShowsTheSavedChoice_AndPickingAnItemSavesIt()
    {
        _settings.CurrentValue.SendCrashReports = true;
        MenuModel menu = CreateMenuWithHelp();

        Create().AddHelpMenuItem(menu);
        MenuItemModel submenu = menu.GetItem("Help")!.Items.Single(x => x.Header == CrashReportingConsent.MenuHeader);

        submenu.Items.Select(x => x.Header).ShouldBe(new[]
        {
            CrashReportingConsent.SendAutomaticallyText, CrashReportingConsent.AskEachTimeText, CrashReportingConsent.DontSendText,
        });
        submenu.Items.ShouldAllBe(x => x.IsCheckable);
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.SendAutomaticallyText });

        ItemNamed(submenu, CrashReportingConsent.DontSendText).Invoke();
        _settings.CurrentValue.SendCrashReports.ShouldBe(false);
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.DontSendText });

        ItemNamed(submenu, CrashReportingConsent.AskEachTimeText).Invoke();
        _settings.CurrentValue.AskEachTime.ShouldBeTrue();
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.AskEachTimeText });

        ItemNamed(submenu, CrashReportingConsent.SendAutomaticallyText).Invoke();
        _settings.CurrentValue.SendCrashReports.ShouldBe(true);
        _settings.CurrentValue.AskEachTime.ShouldBeFalse();
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.SendAutomaticallyText });
    }

    [Fact]
    public void HelpMenu_PickingTheCheckedItem_KeepsItChecked()
    {
        _settings.CurrentValue.SendCrashReports = true;
        MenuModel menu = CreateMenuWithHelp();
        Create().AddHelpMenuItem(menu);
        MenuItemModel submenu = menu.GetItem("Help")!.Items.Single(x => x.Header == CrashReportingConsent.MenuHeader);

        ItemNamed(submenu, CrashReportingConsent.SendAutomaticallyText).Invoke();

        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.SendAutomaticallyText });
        _settings.CurrentValue.SendCrashReports.ShouldBe(true);
    }

    [Theory]
    [InlineData(MessageDialogResult.Affirmative, CrashReportingConsent.SendAutomaticallyText)]
    [InlineData(MessageDialogResult.Alternative, CrashReportingConsent.AskEachTimeText)]
    [InlineData(MessageDialogResult.Negative, CrashReportingConsent.DontSendText)]
    public void HelpMenu_AddedBeforeTheStartupPrompt_FollowsTheAnswer(MessageDialogResult answer, string checkedHeader)
    {
        // The head adds the item before it asks, so the item starts out with no saved choice.
        _dialogService.Setup(x => x.ShowMessage(CrashReportingConsent.PromptMessage, CrashReportingConsent.PromptTitle, It.IsAny<MessageDialogStyle>()))
            .Returns(answer);
        MenuModel menu = CreateMenuWithHelp();
        CrashReportingConsent consent = Create();
        consent.AddHelpMenuItem(menu);
        MenuItemModel submenu = menu.GetItem("Help")!.Items.Single(x => x.Header == CrashReportingConsent.MenuHeader);
        CheckedHeaders(submenu).ShouldBeEmpty();

        consent.PromptIfUnset(isUnattended: false);

        CheckedHeaders(submenu).ShouldBe(new[] { checkedHeader });
    }

    [Fact]
    public void SettingsPage_ShowsAndChangesTheSavedChoice_AndTheHelpMenuFollows()
    {
        _settings.CurrentValue.SendCrashReports = true;
        MenuModel menu = CreateMenuWithHelp();
        CrashReportingConsent consent = Create();
        consent.AddHelpMenuItem(menu);
        MenuItemModel submenu = menu.GetItem("Help")!.Items.Single(x => x.Header == CrashReportingConsent.MenuHeader);
        SettingsPageRegistry registry = new SettingsPageRegistry();

        consent.AddSettingsPage(registry);

        SettingsPage page = registry.Pages.Single(x => x.Id == CrashReportingConsent.SettingsPageId);
        page.Section.ShouldBe(SettingsSection.Application);
        new SettingsPageViewRegistry().HasView(page.Content.GetType()).ShouldBeTrue();
        InstanceMember row = ((IRowsSettingsPage)page.Content).BuildCategories().SelectMany(x => x.Members).Single();
        row.CustomOptions.ShouldBe(new object[]
        {
            CrashReportingConsent.SendAutomaticallyText, CrashReportingConsent.AskEachTimeText, CrashReportingConsent.DontSendText,
        });
        row.Value.ShouldBe(CrashReportingConsent.SendAutomaticallyText);
        row.Value = CrashReportingConsent.AskEachTimeText;
        consent.Choice.ShouldBe(CrashReportingChoice.AskEachTime);
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.AskEachTimeText });
        row.Value = CrashReportingConsent.DontSendText;
        _settings.CurrentValue.SendCrashReports.ShouldBe(false);
        _settings.CurrentValue.AskEachTime.ShouldBeFalse();
        CheckedHeaders(submenu).ShouldBe(new[] { CrashReportingConsent.DontSendText });
    }

    private static MenuModel CreateMenuWithHelp()
    {
        MenuModel menu = new MenuModel();
        menu.TopLevelItems.Add(new MenuItemModel("Help"));
        return menu;
    }

    private static MenuItemModel ItemNamed(MenuItemModel submenu, string header) => submenu.Items.Single(x => x.Header == header);

    private static string[] CheckedHeaders(MenuItemModel submenu) =>
        submenu.Items.Where(x => x.IsChecked).Select(x => x.Header).ToArray();
}
