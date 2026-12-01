using System;
using System.Collections.Generic;
using System.IO;
using Gum.Diagnostics;
using Shouldly;
using Xunit;

namespace Gum.ProjectServices.Tests;

public class FreezeDiagnosticsInboxTests : IDisposable
{
    private readonly string _directory;
    private readonly List<FreezeDiagnosticsInbox> _inboxes;

    public FreezeDiagnosticsInboxTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumFreezeDiagnosticsInboxTests_" + Guid.NewGuid().ToString("N"));
        _inboxes = new List<FreezeDiagnosticsInbox>();
    }

    /// <summary>Each inbox stands for one running Gum process.</summary>
    private FreezeDiagnosticsInbox CreateInbox()
    {
        FreezeDiagnosticsInbox inbox = new FreezeDiagnosticsInbox(_directory);
        _inboxes.Add(inbox);
        return inbox;
    }

    public void Dispose()
    {
        foreach (FreezeDiagnosticsInbox inbox in _inboxes)
        {
            inbox.ReleaseSessionLock();
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void BeginSession_FirstEverLaunch_IsNotDirty()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();

        inbox.BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void BeginSessionAndEndSessionCleanly_WhenAnotherProcessHoldsTheSentinel_DoNotThrow()
    {
        Directory.CreateDirectory(_directory);
        using FileStream otherInstance = new FileStream(
            Path.Combine(_directory, "session-running"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        FreezeDiagnosticsInbox inbox = CreateInbox();

        Should.NotThrow(() => inbox.BeginSession());
        Should.NotThrow(() => inbox.EndSessionCleanly());
    }

    [Fact]
    public void BeginSession_AfterCleanExit_IsNotDirty()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        inbox.BeginSession();
        inbox.EndSessionCleanly();

        inbox.BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void BeginSession_WithoutCleanExit_IsDirty()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        inbox.BeginSession();
        inbox.ReleaseSessionLock();

        CreateInbox().BeginSession().ShouldBeTrue();
    }

    [Fact]
    public void BeginSession_WhileAnotherInstanceIsRunning_IsNotDirty()
    {
        CreateInbox().BeginSession();

        CreateInbox().BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void BeginSession_WhileAnotherInstanceIsDeletingItsSentinel_IsNotDirty()
    {
        CreateInbox().BeginSession();
        string runningSentinel = Directory.GetFiles(_directory, "session-running*")[0];

        File.Delete(runningSentinel);

        CreateInbox().BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void BeginSession_AfterOneOfTwoInstancesCrashed_IsDirtyOnce()
    {
        FreezeDiagnosticsInbox crashed = CreateInbox();
        crashed.BeginSession();
        CreateInbox().BeginSession();
        crashed.ReleaseSessionLock();

        CreateInbox().BeginSession().ShouldBeTrue();
        CreateInbox().BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void BeginSession_AfterOneInstanceExitedCleanlyAndTheOtherCrashed_IsDirty()
    {
        FreezeDiagnosticsInbox crashed = CreateInbox();
        crashed.BeginSession();
        FreezeDiagnosticsInbox clean = CreateInbox();
        clean.BeginSession();
        clean.EndSessionCleanly();
        crashed.ReleaseSessionLock();

        CreateInbox().BeginSession().ShouldBeTrue();
    }

    [Fact]
    public void BeginSession_LegacySentinelNobodyHolds_IsDirtyOnce()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "session-running"), "");

        CreateInbox().BeginSession().ShouldBeTrue();
        CreateInbox().BeginSession().ShouldBeFalse();
    }

    [Fact]
    public void GetUnreportedFiles_WithTwoRunningInstances_ExcludesBothSentinels()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        inbox.BeginSession();
        CreateInbox().BeginSession();

        inbox.GetUnreportedFiles().ShouldBeEmpty();
    }

    [Fact]
    public void GetUnreportedFiles_ListsOnlyDiagnosticFiles()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        inbox.BeginSession();
        string dump = Path.Combine(_directory, "freeze-2026-09-18_10-00-00.dmp");
        string note = Path.Combine(_directory, "freeze-2026-09-18_10-00-00.txt");
        File.WriteAllText(dump, "");
        File.WriteAllText(note, "");
        Directory.CreateDirectory(Path.Combine(_directory, "Reported"));
        File.WriteAllText(Path.Combine(_directory, "Reported", "freeze-old.dmp"), "");

        IReadOnlyList<string> unreported = inbox.GetUnreportedFiles();

        unreported.ShouldBe(new[] { dump, note }, ignoreOrder: true);
    }

    [Fact]
    public void GetUnreportedFiles_MissingDirectory_IsEmpty()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();

        inbox.GetUnreportedFiles().ShouldBeEmpty();
    }

    [Fact]
    public void MarkReported_MovesFilesOutOfTheUnreportedSet()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        Directory.CreateDirectory(_directory);
        string dump = Path.Combine(_directory, "freeze-2026-09-18_10-00-00.dmp");
        File.WriteAllText(dump, "");

        inbox.MarkReported(new[] { dump });

        inbox.GetUnreportedFiles().ShouldBeEmpty();
        File.Exists(Path.Combine(_directory, "Reported", "freeze-2026-09-18_10-00-00.dmp")).ShouldBeTrue();
    }

    [Fact]
    public void SuppressPrompts_PersistsAcrossInstances()
    {
        FreezeDiagnosticsInbox inbox = CreateInbox();
        inbox.ArePromptsSuppressed.ShouldBeFalse();

        inbox.SuppressPrompts();

        CreateInbox().ArePromptsSuppressed.ShouldBeTrue();
        inbox.GetUnreportedFiles().ShouldBeEmpty();
    }
}
