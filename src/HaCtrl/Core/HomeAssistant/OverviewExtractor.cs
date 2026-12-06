using System.Text.Json;

namespace HaCtrl.Core.HomeAssistant;

public static class OverviewExtractor
{
    private static readonly string[] ContainerKeys =
    [
        "entities",
        "cards",
        "sections",
        "views",
        "badges",
        "card",
        "content",
        "rows"
    ];

    public static IReadOnlyList<string> CollectEntities(JsonElement node)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<string>();
        Collect(node, seen, ordered);
        return ordered;
    }

    private static void Collect(JsonElement node, HashSet<string> seen, List<string> ordered)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in node.EnumerateArray())
                    Collect(item, seen, ordered);
                break;

            case JsonValueKind.Object:
                if (node.TryGetProperty("entity", out var entityProp) &&
                    entityProp.ValueKind == JsonValueKind.String)
                {
                    var id = entityProp.GetString();
                    if (!string.IsNullOrEmpty(id) && seen.Add(id))
                        ordered.Add(id);
                }

                foreach (var key in ContainerKeys)
                {
                    if (node.TryGetProperty(key, out var child))
                        Collect(child, seen, ordered);
                }
                break;
        }
    }
}
