using System.Collections.Generic;
using System.Linq;
using Gum.Menus;
using Gum.Services.Dialogs;
using Gum.Settings;
using Gum.SettingsWindow;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <inheritdoc/>
public class CrashReportingConsent : ICrashReportingConsent
{
    /// <summary>The prompt's window title.</summary>
    public const string PromptTitle = "Help fix crashes in Gum";

    /// <summary>The prompt's text.</summary>
    public const string PromptMessage =
        "When Gum hits an error, it can send a report to the Gum developers automatically.\n\n" +
        "A report includes:\n" +
        "• The error and where in Gum it happened\n" +
        "• Gum version, OS, and .NET version\n\n" +
        "Your project files are never sent, and file paths have your username and project name removed. " +
        "You can change this anytime in Settings or in Help > Crash reporting.";

    /// <summary>The button that opts in.</summary>
    public const string SendText = "Send crash reports";

    /// <summary>The button that opts out.</summary>
    public const string DontSendText = "Don't send";

    /// <summary>The answer that asks at each error.</summary>
    public const string AskEachTimeText = "Ask each time";

    /// <summary>The Help > Crash reporting item that sends every report.</summary>
    public const string SendAutomaticallyText = "Send automatically";

    /// <summary>The Help menu item's header.</summary>
    public const string MenuHeader = "Crash reporting";

    /// <summary>The id of the Application > Crash reporting page of the Settings window.</summary>
    public const string SettingsPageId = "crash-reporting";

    // After Plugins (3), so Gum's own pages keep their places.
    private const int SettingsPageOrder = 4;

    private readonly IWritableOptions<CrashReportingSettings> _settings;
    private readonly IDialogService _dialogService;
    private readonly List<(CrashReportingChoice Choice, MenuItemModel Item)> _menuItems = new();

    /// <summary>Creates the consent over the saved setting.</summary>
    public CrashReportingConsent(IWritableOptions<CrashReportingSettings> settings, IDialogService dialogService)
    {
        _settings = settings;
        _dialogService = dialogService;
    }

    /// <summary>Registers the consent, unless <paramref name="dsn"/> is empty, which leaves crash reporting off.</summary>
    public static void AddServices(IServiceCollection services, string dsn)
    {
        if (!string.IsNullOrWhiteSpace(dsn))
        {
            services.AddSingleton<ICrashReportingConsent, CrashReportingConsent>();
        }
    }

    /// <summary>The menu and Settings label of each answer, in display order.</summary>
    public static IReadOnlyList<(CrashReportingChoice Choice, string Label)> Labels { get; } = new[]
    {
        (CrashReportingChoice.Send, SendAutomaticallyText),
        (CrashReportingChoice.AskEachTime, AskEachTimeText),
        (CrashReportingChoice.DontSend, DontSendText),
    };

    /// <inheritdoc/>
    public bool IsSendingAllowed => Choice == CrashReportingChoice.Send;

    /// <inheritdoc/>
    public CrashReportingChoice? Choice
    {
        get
        {
            CrashReportingSettings settings = _settings.CurrentValue;
            if (settings.AskEachTime)
            {
                return CrashReportingChoice.AskEachTime;
            }
            return settings.SendCrashReports switch
            {
                true => CrashReportingChoice.Send,
                false => CrashReportingChoice.DontSend,
                null => null,
            };
        }
    }

    /// <inheritdoc/>
    public void PromptIfUnset(bool isUnattended)
    {
        if (isUnattended || Choice != null)
        {
            return;
        }

        MessageDialogResult result = _dialogService.ShowMessage(PromptMessage, PromptTitle,
            new MessageDialogStyle { AffirmativeText = SendText, AlternativeText = AskEachTimeText, NegativeText = DontSendText });
        SetChoice(result switch
        {
            MessageDialogResult.Affirmative => CrashReportingChoice.Send,
            MessageDialogResult.Alternative => CrashReportingChoice.AskEachTime,
            _ => CrashReportingChoice.DontSend,
        });
    }

    /// <inheritdoc/>
    public void SetChoice(CrashReportingChoice choice)
    {
        _settings.Update(settings =>
        {
            settings.SendCrashReports = choice == CrashReportingChoice.Send;
            settings.AskEachTime = choice == CrashReportingChoice.AskEachTime;
        });
        // Every change goes through here, the startup prompt's answer included, so the checks never go stale.
        UpdateMenuChecks();
    }

    /// <inheritdoc/>
    public void AddHelpMenuItem(MenuModel menu)
    {
        _menuItems.Clear();
        foreach ((CrashReportingChoice choice, string label) in Labels)
        {
            MenuItemModel item = menu.AddMenuItem(new[] { "Help", MenuHeader, label }, () => SetChoice(choice));
            item.IsCheckable = true;
            _menuItems.Add((choice, item));
        }
        menu.GetItem("Help")!.Items.Single(x => x.Header == MenuHeader).ToolTip =
            "Whether to send a report to the Gum developers when Gum hits an error";
        UpdateMenuChecks();
    }

    private void UpdateMenuChecks()
    {
        CrashReportingChoice? current = Choice;
        foreach ((CrashReportingChoice choice, MenuItemModel item) in _menuItems)
        {
            item.IsChecked = choice == current;
        }
    }

    /// <inheritdoc/>
    public void AddSettingsPage(ISettingsPageRegistry registry)
    {
        CrashReportingRows rows = new CrashReportingRows(this);
        registry.Register(new SettingsPage(SettingsPageId, "Crash reporting", SettingsSection.Application, rows, SettingsPageOrder)
        {
            Keywords = new[] { "Sentry", "error", "privacy" },
            SearchTerms = rows.SearchTerms,
        });
    }
}
