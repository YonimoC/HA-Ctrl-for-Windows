using System.Text.Json;

namespace HaCtrl.Core.Models;

public enum ConnectionStatus
{
    Disconnected,
    Connecting,
    Connected,
    Error
}

public enum ConnectionRoute
{
    None,
    Internal,
    External
}

public sealed record AreaRecord(string AreaId, string Name);

public sealed record EntityMeta(
    string EntityId,
    string Name,
    string? AreaId,
    string Domain,
    bool Supported = true);

public sealed class EntityState
{
    public required string EntityId { get; init; }
    public required string State { get; init; }
    public IReadOnlyDictionary<string, JsonElement> Attributes { get; init; } =
        new Dictionary<string, JsonElement>(StringComparer.Ordinal);
    public string? LastChanged { get; init; }
    public string? LastUpdated { get; init; }

    public string? GetString(string key)
    {
        if (!Attributes.TryGetValue(key, out var el)) return null;
        return el.ValueKind == JsonValueKind.String ? el.GetString() : null;
    }

    public double? GetDouble(string key)
    {
        if (!Attributes.TryGetValue(key, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double num) && double.IsFinite(num))
            return num;
        return null;
    }

    public IReadOnlyList<string> GetStringArray(string key)
    {
        if (!Attributes.TryGetValue(key, out var el) || el.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var result = new List<string>();
        foreach (var item in el.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var s = item.GetString();
                if (s is not null) result.Add(s);
            }
        }
        return result;
    }
}

public sealed record ServiceCall(
    string Domain,
    string Service,
    string? EntityId = null,
    IReadOnlyDictionary<string, object?>? Data = null);

public sealed record ServiceResult(bool Ok, string? Error = null)
{
    public static ServiceResult Success { get; } = new(true);
    public static ServiceResult Fail(string error) => new(false, error);
}

public sealed record HaReadyPayload(
    IReadOnlyList<AreaRecord> Areas,
    IReadOnlyList<EntityState> Entities,
    IReadOnlyDictionary<string, EntityMeta> Meta,
    IReadOnlyList<string>? Overview);

public sealed record StateUpdatePayload(
    IReadOnlyList<EntityState> Updates,
    IReadOnlyList<string> Removed);

public sealed record StatusPayload(
    ConnectionStatus Status,
    string? Error,
    ConnectionRoute ActiveRoute = ConnectionRoute.None,
    string? ActiveUrl = null);
