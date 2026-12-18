namespace HaCtrl.Core.Models;

public enum UiStyle
{
    MacOs,
    Windows
}

public sealed record UiSettings(UiStyle Style = UiStyle.MacOs);

public sealed record ServerConnectionConfig(
    string InternalUrl = "",
    string ExternalUrl = "",
    string InternalWifiSsid = "")
{
    public bool HasAnyUrl =>
        !string.IsNullOrWhiteSpace(InternalUrl) ||
        !string.IsNullOrWhiteSpace(ExternalUrl);
}

public sealed class DashboardConfig
{
    public List<string> Hidden { get; set; } = [];
    public Dictionary<string, List<string>> Order { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Names { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Areas { get; set; } = new(StringComparer.Ordinal);

    public DashboardConfig Clone() => new()
    {
        Hidden = [.. Hidden],
        Order = Order.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value), StringComparer.Ordinal),
        Names = new Dictionary<string, string>(Names, StringComparer.Ordinal),
        Areas = new Dictionary<string, string>(Areas, StringComparer.Ordinal)
    };
}
