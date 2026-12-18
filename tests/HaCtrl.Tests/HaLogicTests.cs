using System.Text.Json;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;
using HaCtrl.ViewModels;
using Xunit;

namespace HaCtrl.Tests;

public sealed class HaLogicTests
{
    private static EntityState MakeState(
        string id,
        string state,
        Dictionary<string, object?>? attrs = null)
    {
        var dict = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (attrs is not null)
        {
            foreach (var kv in attrs)
            {
                dict[kv.Key] = JsonSerializer.SerializeToElement(kv.Value);
            }
        }
        return new EntityState { EntityId = id, State = state, Attributes = dict };
    }

    [Theory]
    [InlineData("homeassistant.local:8123", "ws://homeassistant.local:8123/api/websocket")]
    [InlineData("http://192.168.1.10:8123/", "ws://192.168.1.10:8123/api/websocket")]
    [InlineData("https://ha.example.com/lovelace?foo=1", "wss://ha.example.com/api/websocket")]
    public void ToWebSocketUri_ConvertsCleanly(string input, string expected)
    {
        Assert.Equal(expected, HaUrlHelper.ToWebSocketUri(input).ToString());
    }

    [Fact]
    public void TokenPageUrl_BuildsProfileSecurityUrl()
    {
        Assert.Equal("https://ha.example.com:8443/profile/security", HaUrlHelper.TokenPageUrl("https://ha.example.com:8443/overview"));
        Assert.Equal("http://homeassistant.local:8123/profile/security", HaUrlHelper.TokenPageUrl("homeassistant.local:8123"));
        Assert.Null(HaUrlHelper.TokenPageUrl("   "));
    }

    [Fact]
    public void OverviewExtractor_CollectsNestedEntitiesInOrderWithoutDuplicates()
    {
        const string json = """
        {
          "views": [
            {
              "sections": [
                {
                  "cards": [
                    { "type": "tile", "entity": "light.living_room" },
                    { "type": "entities", "entities": [ { "entity": "switch.tv" }, { "entity": "light.living_room" } ] },
                    { "type": "grid", "card": { "entity": "climate.ac" } }
                  ]
                }
              ],
              "badges": [ { "entity": "sensor.temp" } ]
            }
          ]
        }
        """;
        using var doc = JsonDocument.Parse(json);
        var ids = OverviewExtractor.CollectEntities(doc.RootElement);
        Assert.Equal(["light.living_room", "switch.tv", "climate.ac", "sensor.temp"], ids);
    }

    [Fact]
    public void BuildMeta_ResolvesDeviceAreaAndSkipsDisabledOrConfig()
    {
        var states = new List<EntityState>
        {
            MakeState("light.ceiling", "on", new() { ["friendly_name"] = "吸顶灯" }),
            MakeState("switch.disabled", "off"),
            MakeState("switch.cfg", "off"),
            MakeState("sensor.orphan", "25", new() { ["unit_of_measurement"] = "°C" })
        };
        var devices = new List<RawDeviceRecord>
        {
            new("dev1", "living")
        };
        var registry = new List<RawEntityRegistryEntry>
        {
            new("light.ceiling", null, "dev1", null, "Ceiling", null, null, null),
            new("switch.disabled", "living", null, null, "Disabled", "user", null, null),
            new("switch.cfg", "living", null, null, "Cfg", null, null, "config")
        };

        var meta = EntityGroupingService.BuildMeta(states, registry, devices);

        Assert.True(meta.ContainsKey("light.ceiling"));
        Assert.Equal("living", meta["light.ceiling"].AreaId);
        Assert.Equal("吸顶灯", meta["light.ceiling"].Name);
        Assert.False(meta.ContainsKey("switch.disabled"));
        Assert.False(meta.ContainsKey("switch.cfg"));
        Assert.True(meta.ContainsKey("sensor.orphan"));
        Assert.Null(meta["sensor.orphan"].AreaId);
    }

    [Fact]
    public void BuildGroups_AppliesOverviewOverridesAndOrdering()
    {
        var areas = new List<AreaRecord>
        {
            new("living", "客厅"),
            new("bedroom", "卧室")
        };
        var meta = new Dictionary<string, EntityMeta>
        {
            ["light.a"] = new("light.a", "主灯", "living", "light"),
            ["switch.b"] = new("switch.b", "插座", "living", "switch"),
            ["climate.c"] = new("climate.c", "空调", "bedroom", "climate"),
            ["sensor.no_unit"] = new("sensor.no_unit", "状态文本", "living", "sensor"),
            ["sensor.temp"] = new("sensor.temp", "温度", "living", "sensor"),
            ["light.unassigned"] = new("light.unassigned", "玄关灯", null, "light")
        };
        var entities = new Dictionary<string, EntityState>
        {
            ["light.a"] = MakeState("light.a", "on"),
            ["switch.b"] = MakeState("switch.b", "off"),
            ["climate.c"] = MakeState("climate.c", "cool"),
            ["sensor.no_unit"] = MakeState("sensor.no_unit", "ok"),
            ["sensor.temp"] = MakeState("sensor.temp", "24.5", new() { ["unit_of_measurement"] = "°C" }),
            ["light.unassigned"] = MakeState("light.unassigned", "off")
        };
        var dashboard = new DashboardConfig
        {
            Hidden = ["switch.b"],
            Order = new() { ["bedroom"] = ["climate.c"] },
            Names = new() { ["light.a"] = "客厅主灯" },
            Areas = new() { ["light.unassigned"] = "living" }
        };

        var groups = EntityGroupingService.BuildGroups(meta, entities, areas, dashboard, overviewIds: null);

        Assert.Equal(2, groups.Count);
        var living = groups[0];
        Assert.Equal("living", living.Key);
        Assert.DoesNotContain(living.Items, x => x.Meta.EntityId == "switch.b");
        Assert.DoesNotContain(living.Items, x => x.Meta.EntityId == "sensor.no_unit");
        Assert.Contains(living.Items, x => x.Meta.EntityId == "light.a" && x.Meta.Name == "客厅主灯");
        Assert.Contains(living.Items, x => x.Meta.EntityId == "light.unassigned" && x.Meta.AreaId == "living");
        Assert.Equal("24.5 °C", EntityGroupingService.FormatSensorValue(entities["sensor.temp"]));
    }

    [Fact]
    public void FormatSensorValue_FormatsBinarySensor()
    {
        Assert.Equal("检测到", EntityGroupingService.FormatSensorValue(MakeState("binary_sensor.door", "on")));
        Assert.Equal("未检测", EntityGroupingService.FormatSensorValue(MakeState("binary_sensor.door", "off")));
    }

    [Fact]
    public void FormatSensorValue_FormatsUnavailableAndUnknownBeforeUnit()
    {
        Assert.Equal("不可用", EntityGroupingService.FormatSensorValue(MakeState("sensor.temp", "unavailable", new() { ["unit_of_measurement"] = "°C" })));
        Assert.Equal("未知", EntityGroupingService.FormatSensorValue(MakeState("sensor.temp", "unknown", new() { ["unit_of_measurement"] = "°C" })));
        Assert.Equal("不可用", EntityGroupingService.FormatSensorValue(MakeState("binary_sensor.door", "unavailable")));
        Assert.Equal("未知", EntityGroupingService.FormatSensorValue(MakeState("binary_sensor.door", "unknown")));
    }

    [Theory]
    [InlineData("switch.plug", "switch")]
    [InlineData("light.desk", "light")]
    [InlineData("climate.ac", "climate")]
    [InlineData("cover.curtain", "cover")]
    [InlineData("fan.purifier", "fan")]
    [InlineData("sensor.temp", "sensor")]
    [InlineData("binary_sensor.door", "binary_sensor")]
    public void EntityItemViewModel_UnavailableBlocksActionsAndShowsStatus(string entityId, string domain)
    {
        var calls = new List<ServiceCall>();
        using var debouncer = new DebounceDispatcher();
        var vm = new EntityItemViewModel(
            new EntityMeta(entityId, "测试设备", "living", domain),
            MakeState(entityId, "unavailable", new()
            {
                ["brightness"] = 180,
                ["current_position"] = 50,
                ["percentage"] = 60,
                ["temperature"] = 24,
                ["unit_of_measurement"] = "°C"
            }),
            call =>
            {
                calls.Add(call);
                return Task.FromResult(ServiceResult.Success);
            },
            debouncer);

        Assert.True(vm.IsUnavailable);
        Assert.False(vm.IsOn);
        Assert.False(vm.CanQuickToggle);
        Assert.Equal("不可用", vm.StatusText);

        vm.ActivateQuickAction();
        vm.ScrubLightBrightness(50);
        vm.ScrubLightKelvin(4000);
        vm.AdjustClimateTarget(1);
        vm.SetClimateTargetTemperature(26);
        vm.SetHvacMode("cool");
        vm.SetFanMode("auto");
        vm.ScrubCoverPosition(30);
        vm.CallCoverCommand("open_cover");
        vm.ScrubFanPercentage(40);
        vm.SetFanPresetMode("auto");

        Assert.Empty(calls);
    }

    [Fact]
    public void EntityItemViewModel_SceneUnknownStaysTriggerableWhileSwitchUnknownIsUnavailable()
    {
        var calls = new List<ServiceCall>();
        using var debouncer = new DebounceDispatcher();
        Func<ServiceCall, Task<ServiceResult>> callSvc = call =>
        {
            calls.Add(call);
            return Task.FromResult(ServiceResult.Success);
        };

        var unknownSwitch = new EntityItemViewModel(
            new EntityMeta("switch.test", "插座", "living", "switch"),
            MakeState("switch.test", "unknown"),
            callSvc,
            debouncer);

        Assert.True(unknownSwitch.IsUnavailable);
        Assert.True(unknownSwitch.IsUnknown);
        Assert.Equal("未知", unknownSwitch.StatusText);
        Assert.False(unknownSwitch.CanQuickToggle);
        unknownSwitch.ActivateQuickAction();
        Assert.Empty(calls);

        var unknownScene = new EntityItemViewModel(
            new EntityMeta("scene.movie", "观影模式", "living", "scene"),
            MakeState("scene.movie", "unknown"),
            callSvc,
            debouncer);

        Assert.False(unknownScene.IsUnavailable);
        Assert.Equal("场景", unknownScene.StatusText);
        Assert.True(unknownScene.CanQuickToggle);
        unknownScene.ActivateQuickAction();
        Assert.Single(calls);
        Assert.Equal("scene", calls[0].Domain);
        Assert.Equal("turn_on", calls[0].Service);

        var unavailableScene = new EntityItemViewModel(
            new EntityMeta("scene.offline", "离线场景", "living", "scene"),
            MakeState("scene.offline", "unavailable"),
            callSvc,
            debouncer);

        Assert.True(unavailableScene.IsUnavailable);
        Assert.Equal("不可用", unavailableScene.StatusText);
        unavailableScene.ActivateQuickAction();
        Assert.Single(calls);
    }

    [Fact]
    public async Task EntityItemViewModel_ClimateQuickToggleAndFanPresetWorkAsync()
    {
        var calls = new List<ServiceCall>();
        using var debouncer = new DebounceDispatcher();
        Func<ServiceCall, Task<ServiceResult>> callSvc = call =>
        {
            calls.Add(call);
            return Task.FromResult(ServiceResult.Success);
        };

        var climate = new EntityItemViewModel(
            new EntityMeta("climate.ac", "客厅空调", "living", "climate"),
            MakeState("climate.ac", "cool", new()
            {
                ["min_temp"] = 16,
                ["max_temp"] = 30,
                ["target_temp_step"] = 0.5,
                ["temperature"] = 25
            }),
            callSvc,
            debouncer);

        climate.ActivateQuickAction();
        Assert.Single(calls);
        Assert.Equal("climate", calls[0].Domain);
        Assert.Equal("turn_off", calls[0].Service);

        climate.UpdateState(MakeState("climate.ac", "off", new()
        {
            ["min_temp"] = 16,
            ["max_temp"] = 30,
            ["target_temp_step"] = 0.5,
            ["temperature"] = 25
        }));
        climate.ActivateQuickAction();
        Assert.Equal(2, calls.Count);
        Assert.Equal("turn_on", calls[1].Service);

        climate.UpdateState(MakeState("climate.ac", "cool", new()
        {
            ["min_temp"] = 16,
            ["max_temp"] = 30,
            ["target_temp_step"] = 0.5,
            ["temperature"] = 25
        }));
        climate.SetClimateTargetTemperature(23.4);
        Assert.Equal(23.5, climate.TargetTemperature);
        await Task.Delay(220);
        Assert.Equal(3, calls.Count);
        Assert.Equal("set_temperature", calls[2].Service);
        Assert.Equal(23.5, calls[2].Data!["temperature"]);

        var fan = new EntityItemViewModel(
            new EntityMeta("fan.purifier", "空气净化器", "living", "fan"),
            MakeState("fan.purifier", "on", new()
            {
                ["percentage"] = 50,
                ["preset_modes"] = new[] { "auto", "silent", "favorite" },
                ["preset_mode"] = "auto"
            }),
            callSvc,
            debouncer);

        Assert.Equal("静音", HvacLabels.TranslatePresetMode("Silent"));
        fan.SetFanPresetMode("silent");
        Assert.Equal(4, calls.Count);
        Assert.Equal("fan", calls[3].Domain);
        Assert.Equal("set_preset_mode", calls[3].Service);
        Assert.Equal("silent", calls[3].Data!["preset_mode"]);
    }

    [Fact]
    public void EntityItemViewModel_UpdateMetaAndUpdateStateMinimizePropertyChangedNoise()
    {
        using var debouncer = new DebounceDispatcher();
        var meta = new EntityMeta("light.desk", "桌灯", "living", "light");
        var vm = new EntityItemViewModel(
            meta,
            MakeState("light.desk", "off"),
            _ => Task.FromResult(ServiceResult.Success),
            debouncer);

        var events = new List<string?>();
        vm.PropertyChanged += (_, e) => events.Add(e.PropertyName);

        vm.UpdateMeta(new EntityMeta("light.desk", "桌灯", "living", "light"));
        Assert.Empty(events);

        vm.UpdateMeta(new EntityMeta("light.desk", "书桌灯", "living", "light"));
        Assert.Equal(["Name"], events);

        events.Clear();
        vm.UpdateState(MakeState("light.desk", "on", new() { ["brightness"] = 128 }));
        Assert.Single(events);
        Assert.Equal(string.Empty, events[0]);
    }

    [Fact]
    public void DomainsAndBuildMeta_FilterUnsupportedDomains()
    {
        Assert.False(Domains.IsSupportedDomain(Domains.DomainOf("person.alice")));
        Assert.False(Domains.IsSupportedDomain(Domains.DomainOf("device_tracker.phone")));
        Assert.False(Domains.IsSupportedDomain(Domains.DomainOf("event.button")));
        Assert.True(Domains.IsSupportedDomain(Domains.DomainOf("light.living")));

        var states = new List<EntityState>
        {
            MakeState("person.alice", "home"),
            MakeState("device_tracker.phone", "home"),
            MakeState("event.button", "2026-12-08T12:00:00Z"),
            MakeState("light.living", "on")
        };

        var meta = EntityGroupingService.BuildMeta(states, Array.Empty<RawEntityRegistryEntry>(), Array.Empty<RawDeviceRecord>());
        Assert.Single(meta);
        Assert.True(meta.ContainsKey("light.living"));
    }
}
