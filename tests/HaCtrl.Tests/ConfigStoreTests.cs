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

        store.SaveServerConfig(
            new ServerConnectionConfig("http://192.168.1.10:8123", "https://ha.example.com", "Home_5G"),
            secret);

        string json = File.ReadAllText(Path.Combine(_tempDir, "server.json"));
        Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        Assert.True(store.HasToken());

        var cfg = store.GetServerConfig();
        Assert.Equal("http://192.168.1.10:8123", cfg.InternalUrl);
        Assert.Equal("https://ha.example.com", cfg.ExternalUrl);
        Assert.Equal("Home_5G", cfg.InternalWifiSsid);
        Assert.Equal("http://192.168.1.10:8123", store.GetServerUrl());
        Assert.Equal(secret, store.GetToken());

        // Reload in fresh instance and update config without overwriting token.
        var reloaded = new ConfigStore(_tempDir);
        reloaded.SaveServerConfig(
            new ServerConnectionConfig("", "https://ha2.example.com", "Home_5G, Home_2.4G"),
            null);

        var reloadedCfg = reloaded.GetServerConfig();
        Assert.Equal(string.Empty, reloadedCfg.InternalUrl);
        Assert.Equal("https://ha2.example.com", reloadedCfg.ExternalUrl);
        Assert.Equal("Home_5G, Home_2.4G", reloadedCfg.InternalWifiSsid);
        Assert.Equal("https://ha2.example.com", reloaded.GetServerUrl());
        Assert.Equal(secret, reloaded.GetToken());
    }

    [Fact]
    public void ServerConfig_MigratesLegacyUrlIntoInternalOrExternalSlot()
    {
        const string secret = "legacy_token_value";
        var seedStore = new ConfigStore(_tempDir);
        seedStore.SaveServerConfig(new ServerConnectionConfig("http://seed.local:8123", "", ""), secret);

        // Extract DPAPI-encrypted token from seeded file and rewrite as legacy single-url JSON.
        string seedJson = File.ReadAllText(Path.Combine(_tempDir, "server.json"));
        using var doc = System.Text.Json.JsonDocument.Parse(seedJson);
        string tokenEnc = doc.RootElement.GetProperty("tokenEnc").GetString()!;

        string legacyInternalJson = $$"""
        {
          "url": "http://homeassistant.local:8123",
          "tokenEnc": "{{tokenEnc}}"
        }
        """;
        File.WriteAllText(Path.Combine(_tempDir, "server.json"), legacyInternalJson);

        var internalMigrated = new ConfigStore(_tempDir);
        var cfg1 = internalMigrated.GetServerConfig();
        Assert.Equal("http://homeassistant.local:8123", cfg1.InternalUrl);
        Assert.Equal(string.Empty, cfg1.ExternalUrl);
        Assert.Equal(string.Empty, cfg1.InternalWifiSsid);
        Assert.Equal(secret, internalMigrated.GetToken());

        string legacyExternalJson = $$"""
        {
          "url": "https://ha.example.com:8443",
          "tokenEnc": "{{tokenEnc}}"
        }
        """;
        File.WriteAllText(Path.Combine(_tempDir, "server.json"), legacyExternalJson);

        var externalMigrated = new ConfigStore(_tempDir);
        var cfg2 = externalMigrated.GetServerConfig();
        Assert.Equal(string.Empty, cfg2.InternalUrl);
        Assert.Equal("https://ha.example.com:8443", cfg2.ExternalUrl);
        Assert.Equal(secret, externalMigrated.GetToken());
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
