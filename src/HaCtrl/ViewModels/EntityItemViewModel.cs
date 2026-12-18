using CommunityToolkit.Mvvm.ComponentModel;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;

namespace HaCtrl.ViewModels;

public enum EntityControlKind
{
    DimmableLight,
    Climate,
    PositionCover,
    SimpleCover,
    SpeedFan,
    CompactTile,
    Sensor
}

public partial class EntityItemViewModel : ObservableObject
{
    private readonly Func<ServiceCall, Task<ServiceResult>> _callService;
    private readonly DebounceDispatcher _debouncer;

    private CancellationTokenSource? _pendingBrightnessReset;
    private CancellationTokenSource? _pendingKelvinReset;
    private CancellationTokenSource? _triggerFlashCts;

    public EntityMeta Meta { get; private set; }

    public EntityState State { get; private set; }

    [ObservableProperty]
    public partial bool IsEditMode { get; set; }

    [ObservableProperty]
    public partial bool IsLightTempMode { get; set; }

    [ObservableProperty]
    public partial bool IsClimateFanExpanded { get; set; }

    [ObservableProperty]
    public partial bool JustTriggered { get; set; }

    private double? _pendingBrightnessPct;
    private double? _pendingKelvin;
    private double? _pendingTargetTemp;
    private double? _pendingCoverPos;
    private double? _pendingFanPct;

    public EntityItemViewModel(
        EntityMeta meta,
        EntityState state,
        Func<ServiceCall, Task<ServiceResult>> callService,
        DebounceDispatcher debouncer)
    {
        Meta = meta;
        State = state;
        _callService = callService;
        _debouncer = debouncer;
        IsLightTempMode = !SupportsBrightness && SupportsColorTemp;
    }

    public string EntityId => Meta.EntityId;
    public string Domain => Meta.Domain;
    public string Name => Meta.Name;
    public string? DeviceClass => State.GetString("device_class");

    public EntityControlKind ControlKind => ResolveControlKind(Domain, State);

    internal static EntityControlKind ResolveControlKind(string domain, EntityState state) => domain switch
    {
        "climate" => EntityControlKind.Climate,
        "light" => (ComputeSupportsBrightness(domain, state) || ComputeSupportsColorTemp(domain, state))
            ? EntityControlKind.DimmableLight
            : EntityControlKind.CompactTile,
        "cover" => state.GetDouble("current_position").HasValue
            ? EntityControlKind.PositionCover
            : EntityControlKind.SimpleCover,
        "fan" => state.GetDouble("percentage").HasValue
            ? EntityControlKind.SpeedFan
            : EntityControlKind.CompactTile,
        "sensor" or "binary_sensor" => EntityControlKind.Sensor,
        _ => EntityControlKind.CompactTile
    };

    private static bool ComputeSupportsBrightness(string domain, EntityState state)
    {
        if (domain != "light") return false;
        if (state.GetDouble("brightness").HasValue) return true;
        var modes = state.GetStringArray("supported_color_modes");
        return modes.Count == 0 || modes.Any(m => m != "onoff");
    }

    private static bool ComputeSupportsColorTemp(string domain, EntityState state)
    {
        if (domain != "light") return false;
        if (state.GetDouble("color_temp_kelvin").HasValue ||
            state.GetDouble("color_temp").HasValue ||
            state.GetDouble("min_color_temp_kelvin").HasValue)
        {
            return true;
        }
        return state.GetStringArray("supported_color_modes").Contains("color_temp");
    }

    public bool IsUnavailable => Domain == "scene" ? State.State == "unavailable" : State.State is "unavailable" or "unknown";
    public bool IsUnknown => Domain != "scene" && State.State == "unknown";
    public string UnavailableLabel => IsUnknown ? "未知" : "不可用";
    public bool IsControllable => Domain is not ("sensor" or "binary_sensor");
    public bool IsInteractive => !IsEditMode && !IsUnavailable;
    public bool CanQuickToggle => IsControllable && !IsEditMode && !IsUnavailable;
    public bool HasCoverPosition => State.GetDouble("current_position").HasValue;
    public bool HasFanPercentage => State.GetDouble("percentage").HasValue;
    public IReadOnlyList<string> AvailableFanPresetModes => State.GetStringArray("preset_modes");
    public string? CurrentFanPresetMode => State.GetString("preset_mode");
    public bool HasFanPresetModes => AvailableFanPresetModes.Count > 0;

    public string? LastUpdatedDisplay
    {
        get
        {
            string? raw = State.LastUpdated ?? State.LastChanged;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (!DateTimeOffset.TryParse(raw, out var dto)) return null;
            var local = dto.ToLocalTime();
            return local.Date == DateTimeOffset.Now.Date
                ? $"今天 {local:HH:mm}"
                : $"{local:MM-dd HH:mm}";
        }
    }

    partial void OnIsEditModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsInteractive));
        OnPropertyChanged(nameof(CanQuickToggle));
    }

    public bool IsOn
    {
        get
        {
            return Domain switch
            {
                "climate" => State.State is not ("off" or "unavailable" or "unknown"),
                "cover" => State.State is "open" or "opening",
                _ => State.State == "on"
            };
        }
    }

    public bool SupportsBrightness => ComputeSupportsBrightness(Domain, State);

    public bool SupportsColorTemp => ComputeSupportsColorTemp(Domain, State);

    public double MinKelvin
    {
        get
        {
            double? direct = State.GetDouble("min_color_temp_kelvin");
            if (direct is > 0) return direct.Value;
            double? maxMireds = State.GetDouble("max_mireds");
            return maxMireds is > 0 ? Math.Round(1_000_000.0 / maxMireds.Value) : 2000;
        }
    }

    public double MaxKelvin
    {
        get
        {
            double? direct = State.GetDouble("max_color_temp_kelvin");
            if (direct is > 0) return direct.Value;
            double? minMireds = State.GetDouble("min_mireds");
            return minMireds is > 0 ? Math.Round(1_000_000.0 / minMireds.Value) : 6500;
        }
    }

    public double BrightnessPct
    {
        get
        {
            if (_pendingBrightnessPct.HasValue) return _pendingBrightnessPct.Value;
            double? raw = State.GetDouble("brightness");
            return raw.HasValue ? Math.Round(raw.Value / 255.0 * 100.0) : 100;
        }
    }

    public double ColorTempKelvin
    {
        get
        {
            if (_pendingKelvin.HasValue) return _pendingKelvin.Value;
            double? direct = State.GetDouble("color_temp_kelvin");
            if (direct.HasValue) return direct.Value;
            double? mired = State.GetDouble("color_temp");
            if (mired is > 0) return Math.Round(1_000_000.0 / mired.Value);
            return Math.Round((MinKelvin + MaxKelvin) / 2.0);
        }
    }

    public string TemperatureUnit =>
        State.GetString("unit_of_measurement") == "°F" ? "°F" : "°";

    public double? CurrentTemperature => State.GetDouble("current_temperature");

    public string CurrentTempText =>
        CurrentTemperature.HasValue
            ? $"{Math.Round(CurrentTemperature.Value * 10) / 10}{TemperatureUnit}"
            : $"--{TemperatureUnit}";

    public double ClimateMinTemp => State.GetDouble("min_temp") ?? 7;
    public double ClimateMaxTemp => State.GetDouble("max_temp") ?? 35;
    public double ClimateStep => State.GetDouble("target_temp_step") ?? 0.5;

    public double? TargetTemperature => _pendingTargetTemp ?? State.GetDouble("temperature");

    public string TargetTempText =>
        TargetTemperature.HasValue
            ? $"{Math.Round(TargetTemperature.Value * 10) / 10}{TemperatureUnit}"
            : $"--{TemperatureUnit}";

    public string CurrentHvacMode => State.State;

    public IReadOnlyList<string> AvailableHvacModes
    {
        get
        {
            var raw = State.GetStringArray("hvac_modes");
            var ordered = HvacLabels.HvacOrder.Where(raw.Contains).Take(6).ToList();
            foreach (var m in raw)
            {
                if (ordered.Count >= 6) break;
                if (!ordered.Contains(m)) ordered.Add(m);
            }
            return ordered;
        }
    }

    public IReadOnlyList<string> AvailableFanModes => State.GetStringArray("fan_modes");
    public string? CurrentFanMode => State.GetString("fan_mode");
    public bool HasFanModes => AvailableFanModes.Count > 1;

    public double CoverPosition => _pendingCoverPos ?? State.GetDouble("current_position") ?? (IsOn ? 100 : 0);
    public double FanPercentage => _pendingFanPct ?? State.GetDouble("percentage") ?? 100;

    public string StatusText
    {
        get
        {
            if (IsUnavailable) return UnavailableLabel;
            return Domain switch
            {
                "light" => !IsOn
                    ? "关闭"
                    : (IsLightTempMode && SupportsColorTemp)
                        ? $"{Math.Round(ColorTempKelvin)}K"
                        : SupportsBrightness
                            ? $"{Math.Round(BrightnessPct)}%"
                            : "开启",
                "climate" => FormatClimateStatus(),
                "cover" => State.GetDouble("current_position").HasValue
                    ? $"{Math.Round(CoverPosition)}%"
                    : (IsOn ? "已打开" : "已关闭"),
                "fan" => !IsOn
                    ? "关闭"
                    : State.GetDouble("percentage").HasValue
                        ? $"{Math.Round(FanPercentage)}%"
                        : "开启",
                "scene" => JustTriggered ? "已执行" : "场景",
                "script" => JustTriggered ? "已执行" : (State.State == "on" ? "运行中" : "脚本"),
                "sensor" or "binary_sensor" => EntityGroupingService.FormatSensorValue(State),
                _ => IsOn ? "开启" : "关闭"
            };
        }
    }

    private string FormatClimateStatus()
    {
        if (IsUnavailable) return UnavailableLabel;
        if (State.State == "off") return "关闭";
        string mode = HvacLabels.TranslateMode(State.State);
        double? val = CurrentTemperature ?? TargetTemperature;
        return val.HasValue
            ? $"{Math.Round(val.Value * 10) / 10}{TemperatureUnit} {mode}"
            : mode;
    }

    public string SensorDisplayText => EntityGroupingService.FormatSensorValue(State);

    public void UpdateMeta(EntityMeta meta)
    {
        if (Meta == meta) return;
        Meta = meta;
        OnPropertyChanged(nameof(Name));
    }

    public void UpdateState(EntityState next)
    {
        double? prevBrightness = State.GetDouble("brightness");
        double? nextBrightness = next.GetDouble("brightness");
        if (prevBrightness != nextBrightness)
            _pendingBrightnessPct = null;

        double? prevKelvin = State.GetDouble("color_temp_kelvin") ?? State.GetDouble("color_temp");
        double? nextKelvin = next.GetDouble("color_temp_kelvin") ?? next.GetDouble("color_temp");
        if (prevKelvin != nextKelvin)
            _pendingKelvin = null;

        if (State.GetDouble("temperature") != next.GetDouble("temperature"))
            _pendingTargetTemp = null;

        if (State.GetDouble("current_position") != next.GetDouble("current_position"))
            _pendingCoverPos = null;

        if (State.GetDouble("percentage") != next.GetDouble("percentage"))
            _pendingFanPct = null;

        State = next;
        OnPropertyChanged(string.Empty);
    }

    public void ToggleLightMode()
    {
        if (!SupportsBrightness || !SupportsColorTemp) return;
        IsLightTempMode = !IsLightTempMode;
        OnPropertyChanged(nameof(StatusText));
    }

    public void ToggleClimateFanExpanded()
    {
        if (!HasFanModes) return;
        IsClimateFanExpanded = !IsClimateFanExpanded;
    }

    public void ActivateQuickAction()
    {
        if (IsUnavailable) return;
        switch (Domain)
        {
            case "light":
                _ = _callService(new ServiceCall("light", IsOn ? "turn_off" : "turn_on", EntityId));
                break;
            case "climate":
                _ = _callService(new ServiceCall("climate", IsOn ? "turn_off" : "turn_on", EntityId));
                break;
            case "cover":
                _ = _callService(new ServiceCall("cover", IsOn ? "close_cover" : "open_cover", EntityId));
                break;
            case "scene":
            case "script":
                TriggerFlashFeedback();
                _ = _callService(new ServiceCall(Domain, "turn_on", EntityId));
                break;
            case "sensor":
            case "binary_sensor":
                break;
            default:
                _ = _callService(new ServiceCall(Domain, "toggle", EntityId));
                break;
        }
    }

    public void ScrubLightBrightness(double pct)
    {
        if (IsUnavailable) return;
        double clamped = Math.Clamp(Math.Round(pct), 1, 100);
        _pendingBrightnessPct = clamped;
        OnPropertyChanged(nameof(BrightnessPct));
        OnPropertyChanged(nameof(StatusText));

        _pendingBrightnessReset?.Cancel();
        _pendingBrightnessReset?.Dispose();
        var cts = new CancellationTokenSource();
        _pendingBrightnessReset = cts;
        _ = ClearAfterDelayAsync(cts.Token, () =>
        {
            _pendingBrightnessPct = null;
            OnPropertyChanged(nameof(BrightnessPct));
            OnPropertyChanged(nameof(StatusText));
        });

        _debouncer.Debounce($"{EntityId}:brightness", 120, () =>
            _callService(new ServiceCall(
                "light",
                "turn_on",
                EntityId,
                new Dictionary<string, object?> { ["brightness_pct"] = (int)clamped })));
    }

    public void ScrubLightKelvin(double kelvin)
    {
        if (IsUnavailable) return;
        double clamped = Math.Clamp(Math.Round(kelvin / 50.0) * 50.0, MinKelvin, MaxKelvin);
        _pendingKelvin = clamped;
        OnPropertyChanged(nameof(ColorTempKelvin));
        OnPropertyChanged(nameof(StatusText));

        _pendingKelvinReset?.Cancel();
        _pendingKelvinReset?.Dispose();
        var cts = new CancellationTokenSource();
        _pendingKelvinReset = cts;
        _ = ClearAfterDelayAsync(cts.Token, () =>
        {
            _pendingKelvin = null;
            OnPropertyChanged(nameof(ColorTempKelvin));
            OnPropertyChanged(nameof(StatusText));
        });

        _debouncer.Debounce($"{EntityId}:kelvin", 120, () =>
            _callService(new ServiceCall(
                "light",
                "turn_on",
                EntityId,
                new Dictionary<string, object?> { ["color_temp_kelvin"] = (int)clamped })));
    }

    public void AdjustClimateTarget(double deltaSign)
    {
        if (IsUnavailable) return;
        double? baseTemp = TargetTemperature;
        if (!baseTemp.HasValue) return;
        double step = ClimateStep;
        double next = Math.Clamp(Math.Round((baseTemp.Value + deltaSign * step) * 10.0) / 10.0, ClimateMinTemp, ClimateMaxTemp);
        _pendingTargetTemp = next;
        OnPropertyChanged(nameof(TargetTemperature));
        OnPropertyChanged(nameof(TargetTempText));

        _ = _callService(new ServiceCall(
            "climate",
            "set_temperature",
            EntityId,
            new Dictionary<string, object?> { ["temperature"] = next }));
    }

    public void SetClimateTargetTemperature(double target)
    {
        if (IsUnavailable) return;
        double step = ClimateStep > 0 ? ClimateStep : 0.5;
        double snapped = ClimateMinTemp + Math.Round((target - ClimateMinTemp) / step) * step;
        double next = Math.Clamp(Math.Round(snapped * 10.0) / 10.0, ClimateMinTemp, ClimateMaxTemp);
        _pendingTargetTemp = next;
        OnPropertyChanged(nameof(TargetTemperature));
        OnPropertyChanged(nameof(TargetTempText));

        _debouncer.Debounce($"{EntityId}:climate_temp", 120, () =>
            _callService(new ServiceCall(
                "climate",
                "set_temperature",
                EntityId,
                new Dictionary<string, object?> { ["temperature"] = next })));
    }

    public void SetHvacMode(string mode)
    {
        if (IsUnavailable) return;
        _ = _callService(new ServiceCall(
            "climate",
            "set_hvac_mode",
            EntityId,
            new Dictionary<string, object?> { ["hvac_mode"] = mode }));
    }

    public void SetFanMode(string fanMode)
    {
        if (IsUnavailable) return;
        _ = _callService(new ServiceCall(
            "climate",
            "set_fan_mode",
            EntityId,
            new Dictionary<string, object?> { ["fan_mode"] = fanMode }));
    }

    public void ScrubCoverPosition(double position)
    {
        if (IsUnavailable) return;
        double clamped = Math.Clamp(Math.Round(position), 0, 100);
        _pendingCoverPos = clamped;
        OnPropertyChanged(nameof(CoverPosition));
        OnPropertyChanged(nameof(StatusText));

        _debouncer.Debounce($"{EntityId}:cover", 120, () =>
            _callService(new ServiceCall(
                "cover",
                "set_cover_position",
                EntityId,
                new Dictionary<string, object?> { ["position"] = (int)clamped })));
    }

    public void CallCoverCommand(string service)
    {
        if (IsUnavailable) return;
        _ = _callService(new ServiceCall("cover", service, EntityId));
    }

    public void ScrubFanPercentage(double percentage)
    {
        if (IsUnavailable) return;
        double clamped = Math.Clamp(Math.Round(percentage), 0, 100);
        _pendingFanPct = clamped;
        OnPropertyChanged(nameof(FanPercentage));
        OnPropertyChanged(nameof(StatusText));

        _debouncer.Debounce($"{EntityId}:fan", 120, () =>
            _callService(new ServiceCall(
                "fan",
                "set_percentage",
                EntityId,
                new Dictionary<string, object?> { ["percentage"] = (int)clamped })));
    }

    public void SetFanPresetMode(string mode)
    {
        if (IsUnavailable) return;
        _ = _callService(new ServiceCall(
            "fan",
            "set_preset_mode",
            EntityId,
            new Dictionary<string, object?> { ["preset_mode"] = mode }));
    }

    private void TriggerFlashFeedback()
    {
        _triggerFlashCts?.Cancel();
        _triggerFlashCts?.Dispose();
        var cts = new CancellationTokenSource();
        _triggerFlashCts = cts;
        JustTriggered = true;
        OnPropertyChanged(nameof(StatusText));

        _ = ClearAfterDelayAsync(cts.Token, () =>
        {
            JustTriggered = false;
            OnPropertyChanged(nameof(StatusText));
        }, 1200);
    }

    private static async Task ClearAfterDelayAsync(CancellationToken ct, Action onElapsed, int delayMs = 900)
    {
        try
        {
            await Task.Delay(delayMs, ct);
            if (!ct.IsCancellationRequested) onElapsed();
        }
        catch (OperationCanceledException) { }
    }
}
