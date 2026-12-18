using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;

namespace HaCtrl.Core.Storage;

public sealed class ConfigStore
{
    private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("HACtrl.v2.Token");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed class StoredServerDto
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Url { get; set; }
        public string InternalUrl { get; set; } = string.Empty;
        public string ExternalUrl { get; set; } = string.Empty;
        public string InternalWifiSsid { get; set; } = string.Empty;
        public string? TokenEnc { get; set; }
    }

    private sealed class StoredUiDto
    {
        public string Style { get; set; } = "macos";
    }

    private sealed class StoredDashboardDto
    {
        public List<string>? Hidden { get; set; }
        public Dictionary<string, List<string>>? Order { get; set; }
        public Dictionary<string, string>? Names { get; set; }
        public Dictionary<string, string>? Areas { get; set; }
    }

    private readonly string _directory;
    private StoredServerDto? _cachedServer;

    public ConfigStore(string? directoryPath = null)
    {
        _directory = directoryPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "HA Ctrl",
            "v2");
    }

    public string DirectoryPath => _directory;

    public ServerConnectionConfig GetServerConfig()
    {
        var dto = LoadServerDto();
        string internalUrl = (dto.InternalUrl ?? string.Empty).Trim();
        string externalUrl = (dto.ExternalUrl ?? string.Empty).Trim();
        string wifiSsid = (dto.InternalWifiSsid ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(internalUrl) &&
            string.IsNullOrEmpty(externalUrl) &&
            !string.IsNullOrWhiteSpace(dto.Url))
        {
            string legacy = dto.Url.Trim();
            if (HaUrlHelper.IsLikelyInternalUrl(legacy))
                internalUrl = legacy;
            else
                externalUrl = legacy;
        }

        return new ServerConnectionConfig(internalUrl, externalUrl, wifiSsid);
    }

    public string GetServerUrl()
    {
        var cfg = GetServerConfig();
        return !string.IsNullOrEmpty(cfg.InternalUrl) ? cfg.InternalUrl : cfg.ExternalUrl;
    }

    public bool HasToken() => !string.IsNullOrEmpty(GetToken());

    public string GetToken()
    {
        var dto = LoadServerDto();
        if (string.IsNullOrEmpty(dto.TokenEnc)) return string.Empty;

        try
        {
            byte[] encrypted = Convert.FromBase64String(dto.TokenEnc);
            byte[] plain = ProtectedData.Unprotect(encrypted, DpapiEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return string.Empty;
        }
    }

    public void SaveServerConfig(ServerConnectionConfig config, string? token)
    {
        var current = LoadServerDto();
        string? nextEnc = current.TokenEnc;

        if (!string.IsNullOrEmpty(token))
        {
            byte[] plain = Encoding.UTF8.GetBytes(token);
            byte[] encrypted = ProtectedData.Protect(plain, DpapiEntropy, DataProtectionScope.CurrentUser);
            nextEnc = Convert.ToBase64String(encrypted);
        }

        var next = new StoredServerDto
        {
            Url = null,
            InternalUrl = (config.InternalUrl ?? string.Empty).Trim(),
            ExternalUrl = (config.ExternalUrl ?? string.Empty).Trim(),
            InternalWifiSsid = (config.InternalWifiSsid ?? string.Empty).Trim(),
            TokenEnc = nextEnc
        };

        _cachedServer = next;
        WriteJson("server.json", next);
    }

    public DashboardConfig LoadDashboard()
    {
        var dto = ReadJson<StoredDashboardDto>("dashboard.json");
        if (dto is null) return new DashboardConfig();

        return new DashboardConfig
        {
            Hidden = dto.Hidden ?? [],
            Order = dto.Order is not null
                ? new Dictionary<string, List<string>>(dto.Order, StringComparer.Ordinal)
                : new Dictionary<string, List<string>>(StringComparer.Ordinal),
            Names = dto.Names is not null
                ? new Dictionary<string, string>(dto.Names, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal),
            Areas = dto.Areas is not null
                ? new Dictionary<string, string>(dto.Areas, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal)
        };
    }

    public void SaveDashboard(DashboardConfig config)
    {
        var dto = new StoredDashboardDto
        {
            Hidden = config.Hidden,
            Order = config.Order,
            Names = config.Names,
            Areas = config.Areas
        };
        WriteJson("dashboard.json", dto);
    }

    public UiSettings LoadUiSettings()
    {
        var dto = ReadJson<StoredUiDto>("ui.json");
        var style = string.Equals(dto?.Style, "windows", StringComparison.OrdinalIgnoreCase)
            ? UiStyle.Windows
            : UiStyle.MacOs;
        return new UiSettings(style);
    }

    public void SaveUiSettings(UiSettings settings)
    {
        WriteJson("ui.json", new StoredUiDto
        {
            Style = settings.Style == UiStyle.Windows ? "windows" : "macos"
        });
    }

    private StoredServerDto LoadServerDto()
    {
        if (_cachedServer is not null) return _cachedServer;
        _cachedServer = ReadJson<StoredServerDto>("server.json") ?? new StoredServerDto();
        return _cachedServer;
    }

    private T? ReadJson<T>(string fileName) where T : class
    {
        try
        {
            string path = Path.Combine(_directory, fileName);
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path, Encoding.UTF8);
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private void WriteJson<T>(string fileName, T value)
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, fileName);
        string json = JsonSerializer.Serialize(value, JsonOptions);
        File.WriteAllText(path, json, Encoding.UTF8);
    }
}
