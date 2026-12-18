namespace HaCtrl.Core.Models;

public static class HvacLabels
{
    public static readonly IReadOnlyList<string> HvacOrder =
    [
        "off",
        "cool",
        "heat",
        "heat_cool",
        "auto",
        "dry",
        "fan_only"
    ];

    public static readonly IReadOnlyDictionary<string, string> Modes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["off"] = "关闭",
        ["heat"] = "制热",
        ["cool"] = "制冷",
        ["heat_cool"] = "自动",
        ["auto"] = "自动",
        ["dry"] = "除湿",
        ["fan_only"] = "送风"
    };

    public static readonly IReadOnlyDictionary<string, string> FanModes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["auto"] = "自动",
        ["off"] = "关闭",
        ["on"] = "开启",
        ["low"] = "低速",
        ["middle"] = "中速",
        ["medium"] = "中速",
        ["high"] = "高速",
        ["silent"] = "静音",
        ["turbo"] = "强劲",
        ["focus"] = "专注",
        ["diffuse"] = "柔风"
    };

    public static readonly IReadOnlyDictionary<string, string> PresetModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["auto"] = "自动",
        ["silent"] = "静音",
        ["sleep"] = "睡眠",
        ["favorite"] = "最爱",
        ["fan"] = "送风",
        ["normal"] = "标准",
        ["nature"] = "自然风",
        ["natural"] = "自然风",
        ["turbo"] = "强劲",
        ["strong"] = "强劲",
        ["low"] = "低速",
        ["medium"] = "中速",
        ["middle"] = "中速",
        ["high"] = "高速",
        ["smart"] = "智能",
        ["manual"] = "手动"
    };

    public static string TranslateMode(string mode) =>
        Modes.TryGetValue(mode, out var label) ? label : mode;

    public static string TranslateFanMode(string fanMode) =>
        FanModes.TryGetValue(fanMode, out var label) ? label : fanMode;

    public static string TranslatePresetMode(string mode) =>
        PresetModes.TryGetValue(mode, out var label) ? label : mode;
}
