using System.Text.Json;
using ViWer.Core.Models;
using ViWer.Core.Services;
using Xunit;

namespace ViWer.Tests;

public sealed class LayoutStoreTests
{
    private const string BravePath = @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe";

    [Fact]
    public void SaveAndReload_RoundTripsEveryField()
    {
        using var temp = new TempRoot();
        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());
        var layout = new SavedLayout
        {
            Name = "Video box",
            Mode = ViewerMode.Mirror,
            Chromeless = false,
            Left = 120,
            Top = 140,
            Width = 720,
            Height = 405,
            MonitorDeviceName = @"\\.\DISPLAY1",
            DpiScale = 1.5,
            Crop = new CropFraction(0.08, 0.1, 0.92, 0.86),
            SourceWidth = 1920,
            SourceHeight = 1080,
            Opacity = 0.85,
            AspectLock = true,
        };

        store.SaveLayout(BravePath, layout);
        store.SetLastMode(BravePath, ViewerMode.Mirror);

        var reloaded = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());
        var loaded = reloaded.GetLastUsed(BravePath.ToUpperInvariant());

        Assert.NotNull(loaded);
        Assert.Equal(layout.Id, loaded!.Id);
        Assert.Equal("Video box", loaded.Name);
        Assert.Equal(ViewerMode.Mirror, loaded.Mode);
        Assert.Equal(120, loaded.Left);
        Assert.Equal(405, loaded.Height);
        Assert.Equal(1.5, loaded.DpiScale, 3);
        Assert.Equal(0.85, loaded.Opacity, 3);
        Assert.True(loaded.AspectLock);
        Assert.Equal(new CropFraction(0.08, 0.1, 0.92, 0.86), loaded.Crop);
        Assert.Equal(ViewerMode.Mirror, reloaded.GetLastMode(BravePath));
    }

    [Fact]
    public void KeysAreNormalizedByPath_NotTitle()
    {
        using var temp = new TempRoot();
        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());

        store.SaveLayout(@"C:\Tools\App.exe", new SavedLayout { Name = "One" });
        store.SaveLayout(@"c:\tools\APP.EXE", new SavedLayout { Name = "Two" });

        Assert.Equal(2, store.GetLayouts(@"C:\Tools\app.exe").Count);
    }

    [Fact]
    public void CorruptFile_IsBackedUpAndDefaultsAreUsed()
    {
        using var temp = new TempRoot();
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "layouts.json"), "{ this is not json ");

        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());

        Assert.Empty(store.GetLayouts(BravePath));
        Assert.True(Directory.GetFiles(temp.Path, "layouts.json.corrupt-*").Length == 1);
    }

    [Fact]
    public void NewerSchema_IsReadWithoutCrashing()
    {
        using var temp = new TempRoot();
        Directory.CreateDirectory(temp.Path);
        var document = new
        {
            Version = 99,
            Apps = new Dictionary<string, object>
            {
                [BravePath.ToUpperInvariant()] = new
                {
                    LastMode = "Mirror",
                    LastUsedLayoutId = "layout-1",
                    Layouts = new object[]
                    {
                        new
                        {
                            Id = "layout-1",
                            Name = "Future",
                            Mode = "Mirror",
                            Left = 10,
                            Top = 20,
                            Width = 640,
                            Height = 360,
                            Opacity = 1.0,
                            Crop = new { Left = 0.0, Top = 0.0, Right = 1.0, Bottom = 1.0 },
                        },
                    },
                },
            },
        };
        File.WriteAllText(
            Path.Combine(temp.Path, "layouts.json"),
            JsonSerializer.Serialize(document, JsonFileStore.Options));

        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());
        var layouts = store.GetLayouts(BravePath);

        Assert.Single(layouts);
        Assert.Equal("Future", layouts[0].Name);
        Assert.Equal(ViewerMode.Mirror, store.GetLastMode(BravePath));
    }

    [Fact]
    public void DeleteLayout_ClearsLastUsed()
    {
        using var temp = new TempRoot();
        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());
        var layout = new SavedLayout { Name = "Temp" };
        store.SaveLayout(BravePath, layout);

        Assert.NotNull(store.GetLastUsed(BravePath));

        store.DeleteLayout(BravePath, layout.Id);

        Assert.Null(store.GetLastUsed(BravePath));
        Assert.Empty(store.GetLayouts(BravePath));
    }

    [Fact]
    public void SetLastUsed_RequiresKnownLayout()
    {
        using var temp = new TempRoot();
        var store = new LayoutStore(temp.AppPaths, Logs.For<LayoutStore>());
        var layout = new SavedLayout { Name = "Keep" };
        store.SaveLayout(BravePath, layout);

        store.SetLastUsed(BravePath, "does-not-exist");

        Assert.Equal(layout.Id, store.GetLastUsed(BravePath)!.Id);
    }

    [Fact]
    public void SettingsStore_RoundTripsAndRecovers()
    {
        using var temp = new TempRoot();
        var settings = new SettingsStore(temp.AppPaths, Logs.For<SettingsStore>());
        settings.Current.StartMinimizedToTray = true;
        settings.Current.CloseToTray = false;
        settings.Current.AutoApplyLastLayout = false;
        settings.Save();

        var reloaded = new SettingsStore(temp.AppPaths, Logs.For<SettingsStore>());

        Assert.True(reloaded.Current.StartMinimizedToTray);
        Assert.False(reloaded.Current.CloseToTray);
        Assert.False(reloaded.Current.AutoApplyLastLayout);
    }
}
