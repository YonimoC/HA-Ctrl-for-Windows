using System.Net;
using System.Net.Sockets;

namespace HaCtrl.Core.HomeAssistant;

public static class HaUrlHelper
{
    public static Uri ToWebSocketUri(string rawUrl)
    {
        string input = PrependDefaultScheme(rawUrl, allowWebSocketSchemes: true);
        if (string.IsNullOrEmpty(input))
            throw new ArgumentException("服务器地址不能为空", nameof(rawUrl));

        var uri = new Uri(input, UriKind.Absolute);
        if (string.IsNullOrWhiteSpace(uri.Host))
            throw new UriFormatException("服务器地址缺少主机名");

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

    public static bool TryValidateUrl(string? rawUrl, out Uri? wsUri, out string? error)
    {
        try
        {
            var parsed = ToWebSocketUri(rawUrl ?? string.Empty);
            if (string.IsNullOrWhiteSpace(parsed.Host))
            {
                wsUri = null;
                error = "服务器地址缺少主机名";
                return false;
            }

            wsUri = parsed;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            wsUri = null;
            error = ex.Message;
            return false;
        }
    }

    public static bool IsLikelyInternalUrl(string? rawUrl)
    {
        if (!TryValidateUrl(rawUrl, out var uri, out _) || uri is null)
            return false;

        string host = uri.Host.Trim('[', ']');
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        if (IPAddress.TryParse(host, out var ip))
        {
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();

            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                byte[] b = ip.GetAddressBytes();
                if (b[0] == 127 || b[0] == 10) return true;
                if (b[0] == 172 && b[1] is >= 16 and <= 31) return true;
                if (b[0] == 192 && b[1] == 168) return true;
                if (b[0] == 169 && b[1] == 254) return true;
                if (b[0] == 100 && b[1] is >= 64 and <= 127) return true;
                return false;
            }

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal)
                    return true;
                byte[] b = ip.GetAddressBytes();
                return (b[0] & 0xFE) == 0xFC;
            }

            return false;
        }

        string trimmedHost = host.TrimEnd('.');
        if (!trimmedHost.Contains('.'))
            return true;

        return trimmedHost.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
               trimmedHost.EndsWith(".lan", StringComparison.OrdinalIgnoreCase) ||
               trimmedHost.EndsWith(".home", StringComparison.OrdinalIgnoreCase) ||
               trimmedHost.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase) ||
               trimmedHost.EndsWith(".internal", StringComparison.OrdinalIgnoreCase);
    }

    public static string? FormatDisplayHost(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return null;

        if (TryValidateUrl(rawUrl, out var uri, out _) && uri is not null)
            return uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

        return rawUrl.Trim();
    }

    public static string? TokenPageUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        string input = PrependDefaultScheme(rawUrl, allowWebSocketSchemes: false);

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("http" or "https"))
            return null;

        return $"{uri.GetLeftPart(UriPartial.Authority)}/profile/security";
    }

    private static string PrependDefaultScheme(string? rawUrl, bool allowWebSocketSchemes)
    {
        string input = (rawUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        bool hasScheme = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         input.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                         (allowWebSocketSchemes &&
                          (input.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) ||
                           input.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)));

        return hasScheme ? input : $"http://{input}";
    }
}
