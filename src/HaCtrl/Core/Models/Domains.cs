namespace HaCtrl.Core.Models;

public static class Domains
{
    public static readonly IReadOnlyList<string> Supported =
    [
        "light",
        "switch",
        "climate",
        "fan",
        "cover",
        "scene",
        "script",
        "automation",
        "input_boolean",
        "sensor",
        "binary_sensor"
    ];

    public static readonly IReadOnlyList<string> DisplayOrder =
    [
        "light",
        "climate",
        "cover",
        "switch",
        "input_boolean",
        "fan",
        "scene",
        "script",
        "automation",
        "sensor",
        "binary_sensor"
    ];

    private static readonly HashSet<string> SupportedSet = new(Supported, StringComparer.Ordinal);
    private static readonly HashSet<string> ReadOnlySet = new(["sensor", "binary_sensor"], StringComparer.Ordinal);

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["light"] = "灯光",
        ["switch"] = "开关",
        ["climate"] = "空调",
        ["fan"] = "风扇",
        ["cover"] = "窗帘",
        ["scene"] = "场景",
        ["script"] = "脚本",
        ["automation"] = "自动化",
        ["input_boolean"] = "开关",
        ["sensor"] = "传感器",
        ["binary_sensor"] = "传感器"
    };

    public static bool IsSupportedDomain(string domain) => SupportedSet.Contains(domain);

    public static bool IsReadOnly(string domain) => ReadOnlySet.Contains(domain);

    public static string DomainOf(string entityId)
    {
        int dot = entityId.IndexOf('.');
        return dot > 0 ? entityId[..dot] : string.Empty;
    }

    public static int RankOf(string domain)
    {
        for (int i = 0; i < DisplayOrder.Count; i++)
        {
            if (string.Equals(DisplayOrder[i], domain, StringComparison.Ordinal))
                return i;
        }
        return DisplayOrder.Count;
    }

    public static string LabelOf(string domain) =>
        Labels.TryGetValue(domain, out var label) ? label : domain;
}
