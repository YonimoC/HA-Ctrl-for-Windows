using System.Globalization;
using HaCtrl.Core.Models;

namespace HaCtrl.Core.Services;

public sealed record RawDeviceRecord(string Id, string? AreaId);

public sealed record RawEntityRegistryEntry(
    string EntityId,
    string? AreaId,
    string? DeviceId,
    string? Name,
    string? OriginalName,
    string? DisabledBy,
    string? HiddenBy,
    string? EntityCategory);

public sealed record EntityItem(EntityMeta Meta, EntityState State);

public sealed record GroupedArea(string Key, string Name, IReadOnlyList<EntityItem> Items);

public static class EntityGroupingService
{
    public const string UnassignedKey = "__unassigned__";

    public static StringComparer ZhCnComparer { get; } =
        CultureInfo.GetCultureInfo("zh-CN").CompareInfo.GetStringComparer(CompareOptions.None);

    private static string? NonEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;

    public static Dictionary<string, EntityMeta> BuildMeta(
        IReadOnlyList<EntityState> states,
        IReadOnlyList<RawEntityRegistryEntry> registry,
        IReadOnlyList<RawDeviceRecord> devices)
    {
        var deviceArea = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var device in devices)
            deviceArea[device.Id] = device.AreaId;

        var stateById = new Dictionary<string, EntityState>(states.Count, StringComparer.Ordinal);
        foreach (var s in states)
            stateById[s.EntityId] = s;

        var meta = new Dictionary<string, EntityMeta>(StringComparer.Ordinal);
        var inRegistry = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in registry)
        {
            inRegistry.Add(entry.EntityId);
            if (!string.IsNullOrEmpty(entry.DisabledBy)) continue;
            if (string.Equals(entry.EntityCategory, "config", StringComparison.Ordinal)) continue;

            string domain = Domains.DomainOf(entry.EntityId);
            if (!Domains.IsSupportedDomain(domain)) continue;
            if (!stateById.TryGetValue(entry.EntityId, out var state)) continue;

            string? areaId = NonEmpty(entry.AreaId);
            if (areaId is null && !string.IsNullOrEmpty(entry.DeviceId) &&
                deviceArea.TryGetValue(entry.DeviceId, out var dArea))
            {
                areaId = NonEmpty(dArea);
            }

            string name =
                NonEmpty(state.GetString("friendly_name")) ??
                NonEmpty(entry.Name) ??
                NonEmpty(entry.OriginalName) ??
                entry.EntityId;

            meta[entry.EntityId] = new EntityMeta(entry.EntityId, name, areaId, domain, Supported: true);
        }

        // Entities missing from the registry still deserve a tile.
        foreach (var state in states)
        {
            if (inRegistry.Contains(state.EntityId) || meta.ContainsKey(state.EntityId)) continue;

            string domain = Domains.DomainOf(state.EntityId);
            if (!Domains.IsSupportedDomain(domain)) continue;

            string name = NonEmpty(state.GetString("friendly_name")) ?? state.EntityId;
            meta[state.EntityId] = new EntityMeta(state.EntityId, name, null, domain, Supported: true);
        }

        return meta;
    }

    public static HashSet<string> OrderedIdsOf(DashboardConfig dashboard)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var list in dashboard.Order.Values)
        {
            foreach (var id in list)
                set.Add(id);
        }
        return set;
    }

    public static bool DefaultVisible(
        EntityMeta meta,
        EntityState? state,
        IReadOnlySet<string> ordered,
        IReadOnlySet<string>? overview)
    {
        if (!meta.Supported) return false;
        if (ordered.Contains(meta.EntityId)) return true;
        if (state is null) return false;
        if (state.State is "unavailable" or "unknown") return false;
        if (overview is not null) return overview.Contains(meta.EntityId);
        if (meta.Domain == "sensor")
            return !string.IsNullOrEmpty(state.GetString("unit_of_measurement"));

        return true;
    }

    public static HashSet<string> ComputeVisible(
        IReadOnlyDictionary<string, EntityMeta> meta,
        IReadOnlyDictionary<string, EntityState> entities,
        DashboardConfig dashboard,
        IReadOnlyList<string>? overviewIds = null)
    {
        var ordered = OrderedIdsOf(dashboard);
        var hidden = new HashSet<string>(dashboard.Hidden, StringComparer.Ordinal);
        HashSet<string>? overview = overviewIds is { Count: > 0 }
            ? new HashSet<string>(overviewIds, StringComparer.Ordinal)
            : null;

        var visible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in meta.Values)
        {
            if (hidden.Contains(item.EntityId)) continue;
            if (!entities.TryGetValue(item.EntityId, out var state)) continue;
            if (!DefaultVisible(item, state, ordered, overview)) continue;
            visible.Add(item.EntityId);
        }

        return visible;
    }

    public static IReadOnlyList<GroupedArea> BuildGroups(
        IReadOnlyDictionary<string, EntityMeta> meta,
        IReadOnlyDictionary<string, EntityState> entities,
        IReadOnlyList<AreaRecord> areas,
        DashboardConfig dashboard,
        IReadOnlyList<string>? overviewIds = null)
    {
        var visible = ComputeVisible(meta, entities, dashboard, overviewIds);
        var buckets = new Dictionary<string, List<EntityItem>>(StringComparer.Ordinal);
        var nameOverrides = dashboard.Names;
        var areaOverrides = dashboard.Areas;

        foreach (var item in meta.Values)
        {
            if (!visible.Contains(item.EntityId)) continue;
            if (!entities.TryGetValue(item.EntityId, out var state)) continue;

            string displayName = nameOverrides.TryGetValue(item.EntityId, out var customName) && !string.IsNullOrEmpty(customName)
                ? customName
                : item.Name;

            string? effectiveArea = areaOverrides.TryGetValue(item.EntityId, out var customArea) && !string.IsNullOrEmpty(customArea)
                ? customArea
                : item.AreaId;

            var localMeta = item with { Name = displayName, AreaId = effectiveArea };
            string key = string.IsNullOrEmpty(localMeta.AreaId) ? UnassignedKey : localMeta.AreaId;

            if (!buckets.TryGetValue(key, out var list))
            {
                list = [];
                buckets[key] = list;
            }
            list.Add(new EntityItem(localMeta, state));
        }

        var groups = new List<GroupedArea>();
        foreach (var area in areas)
        {
            if (!buckets.TryGetValue(area.AreaId, out var items) || items.Count == 0)
                continue;

            dashboard.Order.TryGetValue(area.AreaId, out var orderList);
            groups.Add(new GroupedArea(area.AreaId, area.Name, SortItems(items, orderList)));
        }

        if (buckets.TryGetValue(UnassignedKey, out var unassigned) && unassigned.Count > 0)
        {
            dashboard.Order.TryGetValue(UnassignedKey, out var unassignedOrder);
            groups.Add(new GroupedArea(UnassignedKey, "未分配房间", SortItems(unassigned, unassignedOrder)));
        }

        return groups;
    }

    public static IReadOnlyList<EntityItem> SortItems(IReadOnlyList<EntityItem> items, IReadOnlyList<string>? order)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        if (order is not null)
        {
            for (int i = 0; i < order.Count; i++)
                index[order[i]] = i;
        }

        var sorted = new List<EntityItem>(items);
        sorted.Sort((a, b) =>
        {
            int ai = index.TryGetValue(a.Meta.EntityId, out int aIdx) ? aIdx : int.MaxValue;
            int bi = index.TryGetValue(b.Meta.EntityId, out int bIdx) ? bIdx : int.MaxValue;
            if (ai != bi) return ai.CompareTo(bi);

            int ar = Domains.RankOf(a.Meta.Domain);
            int br = Domains.RankOf(b.Meta.Domain);
            if (ar != br) return ar.CompareTo(br);

            return ZhCnComparer.Compare(a.Meta.Name, b.Meta.Name);
        });

        return sorted;
    }

    public static string AreaLabel(string? areaId, IReadOnlyList<AreaRecord> areas)
    {
        if (string.IsNullOrEmpty(areaId) || areaId == UnassignedKey)
            return "未分配房间";

        foreach (var area in areas)
        {
            if (string.Equals(area.AreaId, areaId, StringComparison.Ordinal))
                return area.Name;
        }
        return "未分配房间";
    }

    public static string FormatSensorValue(EntityState state)
    {
        if (state.State == "unavailable") return "不可用";
        if (state.State == "unknown") return "未知";
        if (state.EntityId.StartsWith("binary_sensor.", StringComparison.Ordinal))
            return state.State == "on" ? "检测到" : "未检测";

        string? unit = state.GetString("unit_of_measurement");
        return !string.IsNullOrEmpty(unit) ? $"{state.State} {unit}" : state.State;
    }
}
