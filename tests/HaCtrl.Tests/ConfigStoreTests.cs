using HaCtrl.Core.Models;
using HaCtrl.Core.Storage;
using Xunit;

namespace HaCtrl.Tests;

public sealed class ConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        "HaCtrlTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ServerConfig_EncryptsTokenWithDpapiAndPreservesOnUrlOnlyUpdate()
    {
        var store = new ConfigStore(_tempDir);
        const string secret = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.test_token";

        store.SaveServerConfig("http://ha.local:8123", secret);

        string json = File.ReadAllText(Path.Combine(_tempDir, "server.json"));
        Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        Assert.True(store.HasToken());
        Assert.Equal("http://ha.local:8123", store.GetServerUrl());
        Assert.Equal(secret, store.GetToken());

        // Reload in fresh instance and update URL without overwriting token.
        var reloaded = new ConfigStore(_tempDir);
        reloaded.SaveServerConfig("https://ha.example.com", null);

        Assert.Equal("https://ha.example.com", reloaded.GetServerUrl());
        Assert.Equal(secret, reloaded.GetToken());
    }

    [Fact]
    public void DashboardAndUiSettings_RoundTripCleanly()
    {
        var store = new ConfigStore(_tempDir);

        var dash = new DashboardConfig
        {
            Hidden = ["switch.a"],
            Order = new() { ["living"] = ["light.main", "climate.ac"] },
            Names = new() { ["light.main"] = "吸顶灯" },
            Areas = new() { ["light.main"] = "living" }
        };
        store.SaveDashboard(dash);
        store.SaveUiSettings(new UiSettings(UiStyle.Windows));

        var loadedDash = store.LoadDashboard();
        var loadedUi = store.LoadUiSettings();

        Assert.Equal(["switch.a"], loadedDash.Hidden);
        Assert.Equal(["light.main", "climate.ac"], loadedDash.Order["living"]);
        Assert.Equal("吸顶灯", loadedDash.Names["light.main"]);
        Assert.Equal(UiStyle.Windows, loadedUi.Style);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup lock.
        }
    }
}
