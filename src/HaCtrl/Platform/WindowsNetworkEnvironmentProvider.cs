using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using HaCtrl.Core.HomeAssistant;

namespace HaCtrl.Platform;

public sealed class WindowsNetworkEnvironmentProvider : INetworkEnvironmentProvider, IDisposable
{
    private const uint WlanClientVersion = 2;
    private const uint WlanIntfOpcodeCurrentConnection = 7;
    private const int WlanInterfaceStateConnected = 1;
    private const uint ErrorSuccess = 0;
    private const uint ErrorAccessDenied = 5;
    private const int DebounceMs = 1500;

    private readonly object _gate = new();
    private readonly Timer _debounceTimer;
    private bool _disposed;

    public event Action? NetworkChanged;

    public WindowsNetworkEnvironmentProvider()
    {
        _debounceTimer = new Timer(OnDebounceTick, null, Timeout.Infinite, Timeout.Infinite);
        NetworkChange.NetworkAddressChanged += OnSystemNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnSystemNetworkAvailabilityChanged;
    }

    public WifiProbeResult ProbeWifi()
    {
        try
        {
            uint openRes = WlanOpenHandle(WlanClientVersion, IntPtr.Zero, out _, out IntPtr clientHandle);
            if (openRes == ErrorAccessDenied)
                return WifiProbeResult.AccessDenied;
            if (openRes != ErrorSuccess || clientHandle == IntPtr.Zero)
                return WifiProbeResult.Unavailable;

            try
            {
                uint enumRes = WlanEnumInterfaces(clientHandle, IntPtr.Zero, out IntPtr listPtr);
                if (enumRes == ErrorAccessDenied)
                    return WifiProbeResult.AccessDenied;
                if (enumRes != ErrorSuccess || listPtr == IntPtr.Zero)
                    return WifiProbeResult.Unavailable;

                try
                {
                    int count = Marshal.ReadInt32(listPtr, 0);
                    if (count <= 0)
                        return WifiProbeResult.NotConnected;

                    int itemSize = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
                    IntPtr itemBase = IntPtr.Add(listPtr, 8);
                    var ssids = new List<string>();
                    bool sawAccessDenied = false;

                    for (int i = 0; i < count; i++)
                    {
                        IntPtr itemPtr = IntPtr.Add(itemBase, i * itemSize);
                        var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(itemPtr);
                        if (info.isState != WlanInterfaceStateConnected)
                            continue;

                        Guid guid = info.InterfaceGuid;
                        uint queryRes = WlanQueryInterface(
                            clientHandle,
                            ref guid,
                            WlanIntfOpcodeCurrentConnection,
                            IntPtr.Zero,
                            out _,
                            out IntPtr dataPtr,
                            out _);

                        if (queryRes == ErrorAccessDenied)
                        {
                            sawAccessDenied = true;
                            continue;
                        }

                        if (queryRes == ErrorSuccess && dataPtr != IntPtr.Zero)
                        {
                            try
                            {
                                var conn = Marshal.PtrToStructure<WLAN_CONNECTION_ATTRIBUTES>(dataPtr);
                                int len = (int)Math.Min(conn.wlanAssociationAttributes.dot11Ssid.uSSIDLength, 32u);
                                if (len > 0 && conn.wlanAssociationAttributes.dot11Ssid.ucSSID is { Length: >= 32 } rawBytes)
                                {
                                    string ssid = Encoding.UTF8.GetString(rawBytes, 0, len).TrimEnd('\0');
                                    if (!string.IsNullOrWhiteSpace(ssid))
                                        ssids.Add(ssid);
                                }
                            }
                            finally
                            {
                                WlanFreeMemory(dataPtr);
                            }
                        }
                    }

                    if (ssids.Count > 0)
                        return WifiProbeResult.Connected(ssids);
                    if (sawAccessDenied)
                        return WifiProbeResult.AccessDenied;

                    return WifiProbeResult.NotConnected;
                }
                finally
                {
                    WlanFreeMemory(listPtr);
                }
            }
            finally
            {
                WlanCloseHandle(clientHandle, IntPtr.Zero);
            }
        }
        catch (DllNotFoundException)
        {
            return WifiProbeResult.Unavailable;
        }
        catch (Exception)
        {
            return WifiProbeResult.Unavailable;
        }
    }

    public string GetNetworkFingerprint(WifiProbeResult? wifiProbe = null)
    {
        try
        {
            var wifi = wifiProbe ?? ProbeWifi();
            var wifiPart = wifi.ConnectedSsids.Count > 0
                ? string.Join(",", wifi.ConnectedSsids.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
                : string.Empty;

            var nicParts = new List<string>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                try
                {
                    var props = ni.GetIPProperties();
                    if (props.GatewayAddresses.Count == 0)
                        continue;

                    var ips = props.UnicastAddresses
                        .Select(u => u.Address.ToString())
                        .OrderBy(s => s, StringComparer.Ordinal);
                    var gws = props.GatewayAddresses
                        .Select(g => g.Address.ToString())
                        .OrderBy(s => s, StringComparer.Ordinal);

                    nicParts.Add($"{ni.Id}:{string.Join(",", ips)}->{string.Join(",", gws)}");
                }
                catch
                {
                    // Ignore transient virtual adapter read errors.
                }
            }

            nicParts.Sort(StringComparer.Ordinal);
            return $"wifi={wifi.Kind}:{wifiPart}|nics={string.Join(";", nicParts)}";
        }
        catch
        {
            return "unknown";
        }
    }

    private void OnSystemNetworkChanged(object? sender, EventArgs e) => ScheduleNotify();

    private void OnSystemNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => ScheduleNotify();

    private void ScheduleNotify()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _debounceTimer.Change(DebounceMs, Timeout.Infinite);
        }
    }

    private void OnDebounceTick(object? state)
    {
        if (_disposed) return;
        NetworkChanged?.Invoke();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _debounceTimer.Dispose();
        }
        NetworkChange.NetworkAddressChanged -= OnSystemNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnSystemNetworkAvailabilityChanged;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strInterfaceDescription;
        public int isState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DOT11_SSID
    {
        public uint uSSIDLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] ucSSID;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WLAN_ASSOCIATION_ATTRIBUTES
    {
        public DOT11_SSID dot11Ssid;
        public int dot11BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public byte[] dot11Bssid;
        public int dot11PhyType;
        public uint uDot11PhyIndex;
        public uint wlanSignalQuality;
        public uint ulRxRate;
        public uint ulTxRate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_CONNECTION_ATTRIBUTES
    {
        public int isState;
        public int wlanConnectionMode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strProfileName;
        public WLAN_ASSOCIATION_ATTRIBUTES wlanAssociationAttributes;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(
        uint dwClientVersion,
        IntPtr pReserved,
        out uint pdwNegotiatedVersion,
        out IntPtr phClientHandle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(
        IntPtr hClientHandle,
        IntPtr pReserved,
        out IntPtr ppInterfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(
        IntPtr hClientHandle,
        ref Guid pInterfaceGuid,
        uint OpCode,
        IntPtr pReserved,
        out uint pdwDataSize,
        out IntPtr ppData,
        out int pWlanOpcodeValueType);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr pMemory);
}
