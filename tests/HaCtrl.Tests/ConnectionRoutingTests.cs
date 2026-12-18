using HaCtrl.Core.HomeAssistant;
using HaCtrl.Core.Models;
using HaCtrl.Platform;
using Xunit;

namespace HaCtrl.Tests;

public sealed class ConnectionRoutingTests
{
    private const string Internal = "http://192.168.5.10:8123";
    private const string External = "https://ha.example.com:8443";

    [Theory]
    [InlineData("http://192.168.1.10:8123", true)]
    [InlineData("10.0.0.5:8123", true)]
    [InlineData("172.16.8.9:8123", true)]
    [InlineData("172.31.255.1:8123", true)]
    [InlineData("100.64.12.3:8123", true)]
    [InlineData("127.0.0.1:8123", true)]
    [InlineData("http://localhost:8123", true)]
    [InlineData("homeassistant.local:8123", true)]
    [InlineData("ha.lan:8123", true)]
    [InlineData("ha:8123", true)]
    [InlineData("http://[::1]:8123", true)]
    [InlineData("http://[fd00::10]:8123", true)]
    [InlineData("http://[fe80::1]:8123", true)]
    [InlineData("172.32.0.1:8123", false)]
    [InlineData("https://ha.example.com", false)]
    [InlineData("https://my-ha.duckdns.org:8123", false)]
    [InlineData("http://8.8.8.8:8123", false)]
    [InlineData("", false)]
    public void IsLikelyInternalUrl_ClassifiesAddressesAccurately(string url, bool expected)
    {
        Assert.Equal(expected, HaUrlHelper.IsLikelyInternalUrl(url));
    }

    [Fact]
    public void TryValidateUrlAndFormatDisplayHost_WorkCleanly()
    {
        Assert.True(HaUrlHelper.TryValidateUrl("https://ha.example.com:8443/overview", out var uri, out var err));
        Assert.NotNull(uri);
        Assert.Null(err);
        Assert.Equal("wss://ha.example.com:8443/api/websocket", uri!.ToString());

        Assert.False(HaUrlHelper.TryValidateUrl("   ", out _, out var emptyErr));
        Assert.False(string.IsNullOrWhiteSpace(emptyErr));

        Assert.Equal("ha.example.com", HaUrlHelper.FormatDisplayHost("https://ha.example.com/lovelace"));
        Assert.Equal("192.168.5.10:8123", HaUrlHelper.FormatDisplayHost("http://192.168.5.10:8123"));
        Assert.Null(HaUrlHelper.FormatDisplayHost("   "));
    }

    [Fact]
    public void ParseWifiSsids_SplitsDeduplicatesAndPreservesUnicode()
    {
        var ssids = ConnectionRouteResolver.ParseWifiSsids(" Home_5G，Home_2.4G ; 客厅WiFi; home_5g \n ");
        Assert.Equal(["Home_5G", "Home_2.4G", "客厅WiFi"], ssids);
    }

    [Fact]
    public void Resolve_EmptyConfig_ReturnsNone()
    {
        var plan = ConnectionRouteResolver.Resolve(new ServerConnectionConfig(), WifiProbeResult.NotConnected);
        Assert.Equal(RouteDecisionKind.None, plan.Decision);
        Assert.Equal(ConnectionRoute.None, plan.PrimaryRoute);
        Assert.Empty(plan.Candidates);
    }

    [Fact]
    public void Resolve_SingleInternalOnly_UsesInternalRegardlessOfWifiMismatch()
    {
        var cfg = new ServerConnectionConfig(Internal, "", "Home_5G");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.Connected("Starbucks"));

        Assert.Equal(RouteDecisionKind.SingleInternalOnly, plan.Decision);
        Assert.Single(plan.Candidates);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.StandardTimeout, plan.Candidates[0].ConnectTimeout);
    }

    [Fact]
    public void Resolve_SingleExternalOnly_UsesExternal()
    {
        var cfg = new ServerConnectionConfig("", External, "Home_5G");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.Connected("Home_5G"));

        Assert.Equal(RouteDecisionKind.SingleExternalOnly, plan.Decision);
        Assert.Single(plan.Candidates);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.StandardTimeout, plan.Candidates[0].ConnectTimeout);
    }

    [Fact]
    public void Resolve_IdenticalNormalizedUrls_DeduplicatesToSingleInternal()
    {
        var cfg = new ServerConnectionConfig("192.168.5.10:80", "http://192.168.5.10", "");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.NotConnected);

        Assert.Equal(RouteDecisionKind.SingleInternalOnly, plan.Decision);
        Assert.Single(plan.Candidates);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
    }

    [Fact]
    public void Resolve_BothUrlsNoWifiRule_TriesInternalFastThenExternal()
    {
        var cfg = new ServerConnectionConfig(Internal, External, "");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.Connected("AnyWifi"));

        Assert.Equal(RouteDecisionKind.AutoPreferInternal, plan.Decision);
        Assert.Equal(2, plan.Candidates.Count);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.InternalFastTimeout, plan.Candidates[0].ConnectTimeout);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[1].Route);
        Assert.Equal(ConnectionRouteResolver.StandardTimeout, plan.Candidates[1].ConnectTimeout);
    }

    [Fact]
    public void Resolve_BothUrlsWifiMatched_UsesInternalDirectWithExternalFallback()
    {
        var cfg = new ServerConnectionConfig(Internal, External, "Home_5G, Home_2.4G");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.Connected("home_2.4g"));

        Assert.Equal(RouteDecisionKind.WifiMatchedInternal, plan.Decision);
        Assert.Equal("home_2.4g", plan.MatchedSsid);
        Assert.True(plan.AllowsRoute(ConnectionRoute.Internal));
        Assert.Equal(2, plan.Candidates.Count);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.InternalMatchedTimeout, plan.Candidates[0].ConnectTimeout);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[1].Route);
    }

    [Fact]
    public void Resolve_BothUrlsWifiMismatched_GoesExternalOnlyWithoutInternalAttempt()
    {
        var cfg = new ServerConnectionConfig(Internal, External, "Home_5G");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.Connected("Office_WiFi"));

        Assert.Equal(RouteDecisionKind.WifiMismatchExternalOnly, plan.Decision);
        Assert.False(plan.AllowsRoute(ConnectionRoute.Internal));
        Assert.Single(plan.Candidates);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[0].Route);
    }

    [Fact]
    public void Resolve_BothUrlsWifiNotConnected_DegradesToInternalFastThenExternal()
    {
        var cfg = new ServerConnectionConfig(Internal, External, "Home_5G");
        var plan = ConnectionRouteResolver.Resolve(cfg, WifiProbeResult.NotConnected);

        Assert.Equal(RouteDecisionKind.WifiNotConnectedAutoFallback, plan.Decision);
        Assert.Equal(2, plan.Candidates.Count);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.InternalFastTimeout, plan.Candidates[0].ConnectTimeout);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[1].Route);
    }

    [Theory]
    [InlineData(WifiProbeKind.AccessDenied)]
    [InlineData(WifiProbeKind.Unavailable)]
    public void Resolve_BothUrlsWifiUnreadable_DegradesToInternalFastThenExternal(WifiProbeKind kind)
    {
        var cfg = new ServerConnectionConfig(Internal, External, "Home_5G");
        var wifi = kind == WifiProbeKind.AccessDenied ? WifiProbeResult.AccessDenied : WifiProbeResult.Unavailable;
        var plan = ConnectionRouteResolver.Resolve(cfg, wifi);

        Assert.Equal(RouteDecisionKind.WifiUnavailableAutoFallback, plan.Decision);
        Assert.Equal(2, plan.Candidates.Count);
        Assert.Equal(ConnectionRoute.Internal, plan.Candidates[0].Route);
        Assert.Equal(ConnectionRouteResolver.InternalFastTimeout, plan.Candidates[0].ConnectTimeout);
        Assert.Equal(ConnectionRoute.External, plan.Candidates[1].Route);
    }

    [Fact]
    public void WindowsNetworkEnvironmentProvider_ProbeAndFingerprintDoNotThrow()
    {
        using var provider = new WindowsNetworkEnvironmentProvider();
        var wifi = provider.ProbeWifi();
        string fp = provider.GetNetworkFingerprint(wifi);

        Assert.False(string.IsNullOrWhiteSpace(fp));
    }
}
