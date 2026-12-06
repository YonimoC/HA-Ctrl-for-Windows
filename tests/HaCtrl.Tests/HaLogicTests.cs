using System.Text.Json;
using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;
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
}
