using HaCtrl.Core.Models;

namespace HaCtrl.Core.HomeAssistant;

public enum WifiProbeKind
{
    Connected,
    NotConnected,
    AccessDenied,
    Unavailable
}

public sealed record WifiProbeResult(WifiProbeKind Kind, IReadOnlyList<string> ConnectedSsids)
{
    public string? PrimarySsid => ConnectedSsids.Count > 0 ? ConnectedSsids[0] : null;

    public static WifiProbeResult NotConnected { get; } = new(WifiProbeKind.NotConnected, Array.Empty<string>());
    public static WifiProbeResult AccessDenied { get; } = new(WifiProbeKind.AccessDenied, Array.Empty<string>());
    public static WifiProbeResult Unavailable { get; } = new(WifiProbeKind.Unavailable, Array.Empty<string>());

    public static WifiProbeResult Connected(params string[] ssids) =>
        Connected((IReadOnlyList<string>)ssids);

    public static WifiProbeResult Connected(IReadOnlyList<string> ssids)
    {
        if (ssids is null || ssids.Count == 0)
            return NotConnected;

        var list = new List<string>(ssids.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in ssids)
        {
            string s = (raw ?? string.Empty).TrimEnd('\0');
            if (!string.IsNullOrWhiteSpace(s) && seen.Add(s))
                list.Add(s);
        }

        return list.Count > 0
            ? new WifiProbeResult(WifiProbeKind.Connected, list)
            : NotConnected;
    }
}

public interface INetworkEnvironmentProvider
{
    WifiProbeResult ProbeWifi();
    string GetNetworkFingerprint(WifiProbeResult? wifiProbe = null);
    event Action? NetworkChanged;
}

public sealed record RouteCandidate(
    ConnectionRoute Route,
    string Url,
    Uri WebSocketUri,
    TimeSpan ConnectTimeout);

public enum RouteDecisionKind
{
    None,
    SingleInternalOnly,
    SingleExternalOnly,
    AutoPreferInternal,
    WifiMatchedInternal,
    WifiMismatchExternalOnly,
    WifiNotConnectedAutoFallback,
    WifiUnavailableAutoFallback
}

public sealed record RoutePlan(
    IReadOnlyList<RouteCandidate> Candidates,
    RouteDecisionKind Decision,
    WifiProbeResult Wifi,
    string? MatchedSsid = null)
{
    public ConnectionRoute PrimaryRoute => Candidates.Count > 0 ? Candidates[0].Route : ConnectionRoute.None;
    public bool AllowsRoute(ConnectionRoute route) => Candidates.Any(c => c.Route == route);
}

public static class ConnectionRouteResolver
{
    public static readonly TimeSpan InternalFastTimeout = TimeSpan.FromMilliseconds(3000);
    public static readonly TimeSpan InternalMatchedTimeout = TimeSpan.FromMilliseconds(4500);
    public static readonly TimeSpan StandardTimeout = TimeSpan.FromSeconds(10);

    private static readonly char[] SsidSeparators = [',', '，', ';', '；', '\r', '\n'];

    public static IReadOnlyList<string> ParseWifiSsids(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<string>();

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in raw.Split(SsidSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = part.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                result.Add(trimmed);
        }
        return result;
    }

    public static RoutePlan Resolve(ServerConnectionConfig config, WifiProbeResult wifi)
    {
        string internalRaw = (config.InternalUrl ?? string.Empty).Trim();
        string externalRaw = (config.ExternalUrl ?? string.Empty).Trim();

        Uri? validInternalUri = null;
        bool hasInternal = !string.IsNullOrEmpty(internalRaw) &&
                           HaUrlHelper.TryValidateUrl(internalRaw, out validInternalUri, out _);

        Uri? validExternalUri = null;
        bool hasExternal = !string.IsNullOrEmpty(externalRaw) &&
                           HaUrlHelper.TryValidateUrl(externalRaw, out validExternalUri, out _);

        if (!hasInternal && !hasExternal)
        {
            return new RoutePlan(Array.Empty<RouteCandidate>(), RouteDecisionKind.None, wifi);
        }

        if (hasInternal && hasExternal &&
            string.Equals(validInternalUri!.AbsoluteUri, validExternalUri!.AbsoluteUri, StringComparison.OrdinalIgnoreCase))
        {
            return new RoutePlan(
                [new RouteCandidate(ConnectionRoute.Internal, internalRaw, validInternalUri, StandardTimeout)],
                RouteDecisionKind.SingleInternalOnly,
                wifi);
        }

        if (hasInternal && !hasExternal)
        {
            return new RoutePlan(
                [new RouteCandidate(ConnectionRoute.Internal, internalRaw, validInternalUri!, StandardTimeout)],
                RouteDecisionKind.SingleInternalOnly,
                wifi);
        }

        if (!hasInternal && hasExternal)
        {
            return new RoutePlan(
                [new RouteCandidate(ConnectionRoute.External, externalRaw, validExternalUri!, StandardTimeout)],
                RouteDecisionKind.SingleExternalOnly,
                wifi);
        }

        var targetSsids = ParseWifiSsids(config.InternalWifiSsid);
        if (targetSsids.Count == 0)
        {
            return new RoutePlan(
                [
                    new RouteCandidate(ConnectionRoute.Internal, internalRaw, validInternalUri!, InternalFastTimeout),
                    new RouteCandidate(ConnectionRoute.External, externalRaw, validExternalUri!, StandardTimeout)
                ],
                RouteDecisionKind.AutoPreferInternal,
                wifi);
        }

        if (wifi.Kind == WifiProbeKind.Connected)
        {
            string? matchedSsid = FindMatchedSsid(wifi.ConnectedSsids, targetSsids);
            if (!string.IsNullOrEmpty(matchedSsid))
            {
                return new RoutePlan(
                    [
                        new RouteCandidate(ConnectionRoute.Internal, internalRaw, validInternalUri!, InternalMatchedTimeout),
                        new RouteCandidate(ConnectionRoute.External, externalRaw, validExternalUri!, StandardTimeout)
                    ],
                    RouteDecisionKind.WifiMatchedInternal,
                    wifi,
                    matchedSsid);
            }

            return new RoutePlan(
                [new RouteCandidate(ConnectionRoute.External, externalRaw, validExternalUri!, StandardTimeout)],
                RouteDecisionKind.WifiMismatchExternalOnly,
                wifi);
        }

        var fallbackDecision = wifi.Kind == WifiProbeKind.NotConnected
            ? RouteDecisionKind.WifiNotConnectedAutoFallback
            : RouteDecisionKind.WifiUnavailableAutoFallback;

        return new RoutePlan(
            [
                new RouteCandidate(ConnectionRoute.Internal, internalRaw, validInternalUri!, InternalFastTimeout),
                new RouteCandidate(ConnectionRoute.External, externalRaw, validExternalUri!, StandardTimeout)
            ],
            fallbackDecision,
            wifi);
    }

    private static string? FindMatchedSsid(IReadOnlyList<string> connectedSsids, IReadOnlyList<string> targetSsids)
    {
        foreach (string connected in connectedSsids)
        {
            foreach (string target in targetSsids)
            {
                if (string.Equals(connected.Trim(), target, StringComparison.OrdinalIgnoreCase))
                    return connected;
            }
        }
        return null;
    }
}
