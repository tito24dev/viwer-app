using ViWer.Core.Models;
using ViWer.Core.Services;
using Xunit;

namespace ViWer.Tests;

public sealed class RestoreJournalTests
{
    private static JournalEntry Entry(string appName = "Notepad") => new()
    {
        ProcessId = 1234,
        AppName = appName,
        ExecutablePath = @"C:\Windows\notepad.exe",
        WindowHandle = 0x123456,
        Style = unchecked((long)0x16CF0000),
        ExStyle = 0x00000100,
        WindowRect = new ScreenRect(100, 200, 900, 700),
        ExtendedFrameBounds = new ScreenRect(108, 231, 884, 661),
        Placement = new WindowPlacementData
        {
            Flags = 0,
            ShowCommand = 1,
            NormalLeft = 100,
            NormalTop = 200,
            NormalRight = 1000,
            NormalBottom = 900,
        },
        IsTopmost = true,
        IsLayered = false,
        LayeredAlpha = 255,
        ChromelessApplied = true,
        TopmostApplied = true,
    };

    [Fact]
    public void AddAndReload_PersistsEntry()
    {
        using var temp = new TempRoot();
        var journal = new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>());
        var entry = Entry();

        journal.Add(entry);

        var reloaded = new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>());
        var loaded = Assert.Single(reloaded.Entries);

        Assert.Equal(entry.Id, loaded.Id);
        Assert.Equal(entry.ProcessId, loaded.ProcessId);
        Assert.Equal(entry.ExecutablePath, loaded.ExecutablePath);
        Assert.Equal(entry.WindowHandle, loaded.WindowHandle);
        Assert.Equal(entry.Style, loaded.Style);
        Assert.Equal(entry.Placement.ShowCommand, loaded.Placement.ShowCommand);
        Assert.Equal(entry.Placement.NormalBottom, loaded.Placement.NormalBottom);
        Assert.True(loaded.ChromelessApplied);
    }

    [Fact]
    public void RemoveAndClear_ArePersisted()
    {
        using var temp = new TempRoot();
        var journal = new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>());
        var first = Entry("First");
        var second = Entry("Second");
        journal.Add(first);
        journal.Add(second);

        journal.Remove(first.Id);
        Assert.Single(journal.Entries);

        journal.Clear();
        Assert.Empty(new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>()).Entries);
    }

    [Fact]
    public void CorruptJournal_IsBackedUpAndIgnored()
    {
        using var temp = new TempRoot();
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "journal.json"), "not json at all");

        var journal = new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>());

        Assert.Empty(journal.Entries);
        Assert.True(Directory.GetFiles(temp.Path, "journal.json.corrupt-*").Length == 1);
    }

    [Fact]
    public void SnapshotRoundTrip_PreservesEverythingNeededToRestore()
    {
        var snapshot = Entry().ToSnapshot();
        snapshot.Handle = (nint)0xABCDEF;
        snapshot.Title = "Title";
        snapshot.MonitorDeviceName = @"\\.\DISPLAY2";
        snapshot.DpiScale = 1.75;
        snapshot.HasLayeredAttributes = true;
        snapshot.LayeredFlags = 2;
        snapshot.LayeredAlpha = 128;

        var entry = JournalEntry.FromSnapshot(snapshot);
        var back = entry.ToSnapshot();

        Assert.Equal(snapshot.Handle, back.Handle);
        Assert.Equal(snapshot.Style, back.Style);
        Assert.Equal(snapshot.WindowRect, back.WindowRect);
        Assert.Equal(snapshot.Placement.NormalLeft, back.Placement.NormalLeft);
        Assert.True(back.IsTopmost);
        Assert.Equal(128, back.LayeredAlpha);
    }

    [Fact]
    public void Entries_AreCloned()
    {
        using var temp = new TempRoot();
        var journal = new RestoreJournal(temp.AppPaths, Logs.For<RestoreJournal>());
        journal.Add(Entry());

        var copy = journal.Entries[0];
        copy.AppName = "Changed";

        Assert.NotEqual("Changed", journal.Entries[0].AppName);
    }
}
