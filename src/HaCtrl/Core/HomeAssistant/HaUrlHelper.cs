namespace HaCtrl.Core.HomeAssistant;

public static class HaUrlHelper
{
    public static Uri ToWebSocketUri(string rawUrl)
    {
        string input = (rawUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(input))
            throw new ArgumentException("服务器地址不能为空", nameof(rawUrl));

        if (!input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !input.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !input.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) &&
            !input.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
        {
            input = $"http://{input}";
        }

        var uri = new Uri(input, UriKind.Absolute);
        string scheme = uri.Scheme.ToLowerInvariant() switch
        {
            "https" or "wss" => "wss",
            "http" or "ws" => "ws",
            _ => throw new UriFormatException($"不支持的协议: {uri.Scheme}")
        };

        var builder = new UriBuilder(uri)
        {
            Scheme = scheme,
            Path = "/api/websocket",
            Query = string.Empty,
            Fragment = string.Empty
        };

        // UriBuilder preserves default port if Port wasn't explicit; normalize default ports cleanly.
        if ((scheme == "ws" && uri.IsDefaultPort) || (scheme == "wss" && uri.IsDefaultPort))
        {
            builder.Port = -1;
        }

        return builder.Uri;
    }

    public static string? TokenPageUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        string input = rawUrl.Trim();
        if (!input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !input.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            input = $"http://{input}";
        }

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("http" or "https"))
            return null;

        return $"{uri.GetLeftPart(UriPartial.Authority)}/profile/security";
    }
}
