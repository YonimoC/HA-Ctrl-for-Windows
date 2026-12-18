using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;

namespace HaCtrl.Core.HomeAssistant;

public sealed class HaWebSocketClient : IDisposable
{
    private readonly object _lifecycleLock = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly INetworkEnvironmentProvider? _networkProvider;

    private readonly Dictionary<string, EntityState> _states = new(StringComparer.Ordinal);
    private Dictionary<string, EntityMeta> _meta = new(StringComparer.Ordinal);
    private IReadOnlyList<AreaRecord> _areas = Array.Empty<AreaRecord>();
    private IReadOnlyList<string>? _overview;

    private ServerConnectionConfig _config = new();
    private string _token = string.Empty;
    private int _nextId;
    private int _attempt;
    private volatile bool _stopped = true;
    private volatile bool _disposed;
    private long _lastMessageAt;
    private long _connectionGeneration;

    private ConnectionRoute _activeRoute = ConnectionRoute.None;
    private string? _activeUrl;
    private string? _internalFailedFingerprint;
    private string? _currentAttemptFingerprint;
    private bool _internalFailedInCurrentAttempt;
    private int _authenticatedCurrentSocket;

    private ClientWebSocket? _ws;
    private CancellationTokenSource? _connectionCts;
    private CancellationTokenSource? _reconnectCts;
    private Timer? _heartbeatTimer;

    public event Action<HaReadyPayload>? Ready;
    public event Action<StateUpdatePayload>? StatesChanged;
    public event Action<StatusPayload>? StatusChanged;

    public ConnectionStatus CurrentStatus { get; private set; } = ConnectionStatus.Disconnected;
    public string? LastError { get; private set; }
    public ConnectionRoute ActiveRoute { get; private set; } = ConnectionRoute.None;
    public string? ActiveUrl { get; private set; }

    public HaWebSocketClient(INetworkEnvironmentProvider? networkProvider = null)
    {
        _networkProvider = networkProvider;
        if (_networkProvider is not null)
        {
            _networkProvider.NetworkChanged += OnNetworkChanged;
        }
    }

    public bool IsConnected
    {
        get
        {
            var ws = _ws;
            return ws is not null && ws.State == WebSocketState.Open;
        }
    }

    public IReadOnlyList<AreaRecord> GetAreas() => _areas;

    public IReadOnlyList<EntityState> GetEntities()
    {
        lock (_lifecycleLock)
        {
            return [.. _states.Values];
        }
    }

    public IReadOnlyDictionary<string, EntityMeta> GetMeta() => _meta;

    public IReadOnlyList<string>? GetOverview() => _overview;

    public void Configure(ServerConnectionConfig config, string token)
    {
        lock (_lifecycleLock)
        {
            _config = new ServerConnectionConfig(
                (config.InternalUrl ?? string.Empty).Trim(),
                (config.ExternalUrl ?? string.Empty).Trim(),
                (config.InternalWifiSsid ?? string.Empty).Trim());
            _token = token ?? string.Empty;
            _internalFailedFingerprint = null;
        }
    }

    public void Start()
    {
        if (_disposed) return;
        _stopped = false;
        _attempt = 0;
        BeginOpenOnBackground();
    }

    public void Stop()
    {
        _stopped = true;
        CancelReconnect();
        StopHeartbeat();
        Teardown();
        _activeRoute = ConnectionRoute.None;
        _activeUrl = null;
        EmitStatus(ConnectionStatus.Disconnected, null, ConnectionRoute.None, null);
    }

    public void ForceReconnect(bool resetFailedCache = true)
    {
        if (_disposed) return;
        if (resetFailedCache)
            _internalFailedFingerprint = null;

        if (_stopped)
        {
            Start();
            return;
        }
        CancelReconnect();
        _attempt = 0;
        BeginOpenOnBackground();
    }

    private void BeginOpenOnBackground()
    {
        if (_disposed || _stopped) return;
        Teardown();
        long gen = Interlocked.Increment(ref _connectionGeneration);
        _ = Task.Run(() => OpenAsync(gen));
    }

    public void Restart()
    {
        Stop();
        lock (_lifecycleLock)
        {
            _internalFailedFingerprint = null;
            _states.Clear();
            _meta = new Dictionary<string, EntityMeta>(StringComparer.Ordinal);
            _areas = Array.Empty<AreaRecord>();
            _overview = null;
        }
        Start();
    }

    public void ReevaluateRoute(bool forceReconnectIfDisconnected = true)
    {
        ServerConnectionConfig cfg;
        string token;
        lock (_lifecycleLock)
        {
            cfg = _config;
            token = _token;
        }

        if (_disposed || _stopped || !cfg.HasAnyUrl || string.IsNullOrWhiteSpace(token))
            return;

        var wifi = _networkProvider?.ProbeWifi() ?? WifiProbeResult.Unavailable;
        var plan = ConnectionRouteResolver.Resolve(cfg, wifi);
        string fingerprint = _networkProvider?.GetNetworkFingerprint(wifi) ?? "default";

        if (_disposed || _stopped)
            return;

        if (!IsConnected)
        {
            if (forceReconnectIfDisconnected && CurrentStatus != ConnectionStatus.Connecting)
                ForceReconnect(resetFailedCache: true);
            return;
        }

        if (_activeRoute == ConnectionRoute.Internal && !plan.AllowsRoute(ConnectionRoute.Internal))
        {
            ForceReconnect(resetFailedCache: true);
        }
        else if (_activeRoute == ConnectionRoute.External &&
                 plan.PrimaryRoute == ConnectionRoute.Internal &&
                 !string.Equals(_internalFailedFingerprint, fingerprint, StringComparison.Ordinal))
        {
            ForceReconnect(resetFailedCache: true);
        }
    }

    private void OnNetworkChanged() => ReevaluateRoute(forceReconnectIfDisconnected: true);

    public async Task<ServiceResult> CallServiceAsync(ServiceCall call)
    {
        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["type"] = "call_service",
                ["domain"] = call.Domain,
                ["service"] = call.Service
            };
            if (call.Data is { Count: > 0 })
                payload["service_data"] = call.Data;
            if (!string.IsNullOrEmpty(call.EntityId))
                payload["target"] = new Dictionary<string, string> { ["entity_id"] = call.EntityId };

            await CallAsync(payload).ConfigureAwait(false);
            return ServiceResult.Success;
        }
        catch (Exception ex)
        {
            return ServiceResult.Fail(ex.Message);
        }
    }

    private async Task OpenAsync(long gen)
    {
        if (_disposed || _stopped || gen != Volatile.Read(ref _connectionGeneration))
            return;

        ServerConnectionConfig cfg;
        string token;
        lock (_lifecycleLock)
        {
            cfg = _config;
            token = _token;
        }

        if (!cfg.HasAnyUrl || string.IsNullOrWhiteSpace(token))
        {
            if (_disposed || _stopped || gen != Volatile.Read(ref _connectionGeneration))
                return;
            _activeRoute = ConnectionRoute.None;
            _activeUrl = null;
            EmitStatus(ConnectionStatus.Disconnected, "尚未配置 Home Assistant 服务器", ConnectionRoute.None, null);
            return;
        }

        var wifi = _networkProvider?.ProbeWifi() ?? WifiProbeResult.Unavailable;
        var plan = ConnectionRouteResolver.Resolve(cfg, wifi);
        string fingerprint = _networkProvider?.GetNetworkFingerprint(wifi) ?? "default";

        if (_disposed || _stopped || gen != Volatile.Read(ref _connectionGeneration))
            return;

        _currentAttemptFingerprint = fingerprint;
        _internalFailedInCurrentAttempt = false;

        if (plan.Candidates.Count == 0)
        {
            _activeRoute = ConnectionRoute.None;
            _activeUrl = null;
            EmitStatus(ConnectionStatus.Error, "无法解析服务器地址，请检查配置", ConnectionRoute.None, null);
            return;
        }

        var attemptCts = new CancellationTokenSource();
        lock (_lifecycleLock)
        {
            if (_disposed || _stopped || gen != Volatile.Read(ref _connectionGeneration))
            {
                attemptCts.Dispose();
                return;
            }
            _connectionCts = attemptCts;
        }

        bool hadAuthenticatedSession = false;
        string? lastFailureSummary = null;

        try
        {
            for (int i = 0; i < plan.Candidates.Count; i++)
            {
                if (_stopped || attemptCts.IsCancellationRequested || gen != Volatile.Read(ref _connectionGeneration))
                    break;

                var candidate = plan.Candidates[i];
                var ws = new ClientWebSocket();

                lock (_lifecycleLock)
                {
                    if (_stopped || attemptCts.IsCancellationRequested || gen != Volatile.Read(ref _connectionGeneration))
                    {
                        ws.Dispose();
                        break;
                    }
                    _ws = ws;
                    _activeRoute = candidate.Route;
                    _activeUrl = candidate.Url;
                    Interlocked.Exchange(ref _authenticatedCurrentSocket, 0);
                }

                string? connectingHint = i > 0 ? "内网不可达，正在尝试外网…" : null;
                EmitStatus(ConnectionStatus.Connecting, connectingHint, candidate.Route, candidate.Url);

                try
                {
                    using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(attemptCts.Token);
                    connectTimeout.CancelAfter(candidate.ConnectTimeout);
                    await ws.ConnectAsync(candidate.WebSocketUri, connectTimeout.Token).ConfigureAwait(false);

                    _lastMessageAt = Environment.TickCount64;
                    await ReceiveLoopAsync(ws, attemptCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (attemptCts.IsCancellationRequested || _stopped)
                {
                    // Canceled by Stop / ForceReconnect / auth_invalid.
                }
                catch (OperationCanceledException)
                {
                    lastFailureSummary = candidate.Route == ConnectionRoute.Internal
                        ? "内网连接超时"
                        : "外网连接超时";
                    if (candidate.Route == ConnectionRoute.Internal)
                        _internalFailedInCurrentAttempt = true;
                }
                catch (Exception ex)
                {
                    lastFailureSummary = candidate.Route == ConnectionRoute.Internal
                        ? $"内网连接失败：{ex.Message}"
                        : $"外网连接失败：{ex.Message}";
                    if (candidate.Route == ConnectionRoute.Internal)
                        _internalFailedInCurrentAttempt = true;
                }
                finally
                {
                    bool isCurrent;
                    lock (_lifecycleLock)
                    {
                        isCurrent = ReferenceEquals(_ws, ws);
                        if (isCurrent)
                            _ws = null;
                    }

                    if (isCurrent)
                    {
                        StopHeartbeat();
                        RejectAllPending(new IOException("连接已断开"));
                    }

                    try { ws.Dispose(); } catch { /* ignore */ }
                }

                if (Volatile.Read(ref _authenticatedCurrentSocket) == 1)
                {
                    hadAuthenticatedSession = true;
                    break;
                }

                if (_stopped || attemptCts.IsCancellationRequested || gen != Volatile.Read(ref _connectionGeneration))
                    break;

                if (candidate.Route == ConnectionRoute.Internal)
                    _internalFailedInCurrentAttempt = true;
            }
        }
        finally
        {
            lock (_lifecycleLock)
            {
                if (ReferenceEquals(_connectionCts, attemptCts))
                    _connectionCts = null;
            }
            attemptCts.Dispose();

            if (gen == Volatile.Read(ref _connectionGeneration) && !_stopped)
            {
                _activeRoute = ConnectionRoute.None;
                _activeUrl = null;
                if (hadAuthenticatedSession)
                {
                    EmitStatus(ConnectionStatus.Disconnected, "与服务器的连接已断开，正在重试…", ConnectionRoute.None, null);
                }
                else
                {
                    EmitStatus(ConnectionStatus.Error, lastFailureSummary ?? "连接失败，正在重试…", ConnectionRoute.None, null);
                }
                ScheduleReconnect();
            }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }
                if (result.Count > 0)
                    ms.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                continue;

            string raw = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            if (ms.Capacity > 256 * 1024)
            {
                ms.SetLength(0);
                ms.Capacity = 16 * 1024;
            }
            HandleMessage(raw);
        }
    }

    private void HandleMessage(string raw)
    {
        _lastMessageAt = Environment.TickCount64;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(raw);
        }
        catch
        {
            return;
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp) || typeProp.ValueKind != JsonValueKind.String)
                return;

            string? type = typeProp.GetString();
            switch (type)
            {
                case "auth_required":
                    string token;
                    lock (_lifecycleLock) { token = _token; }
                    _ = SendRawAsync(new { type = "auth", access_token = token });
                    break;

                case "auth_invalid":
                    _stopped = true;
                    _activeRoute = ConnectionRoute.None;
                    _activeUrl = null;
                    EmitStatus(ConnectionStatus.Error, "认证失败：访问令牌无效或已过期", ConnectionRoute.None, null);
                    StopHeartbeat();
                    Teardown();
                    break;

                case "auth_ok":
                    _attempt = 0;
                    Interlocked.Exchange(ref _authenticatedCurrentSocket, 1);
                    if (_activeRoute == ConnectionRoute.Internal)
                        _internalFailedFingerprint = null;
                    else if (_activeRoute == ConnectionRoute.External && _internalFailedInCurrentAttempt)
                        _internalFailedFingerprint = _currentAttemptFingerprint;
                    StartHeartbeat();
                    _ = OnAuthenticatedAsync();
                    break;

                case "result":
                    ResolvePending(root);
                    break;

                case "event":
                    if (root.TryGetProperty("event", out var ev))
                        HandleEvent(ev);
                    break;

                case "ping":
                    if (root.TryGetProperty("id", out var idProp) && idProp.TryGetInt32(out int pingId))
                        _ = SendRawAsync(new { id = pingId, type = "pong" });
                    break;
            }
        }
    }

    private async Task OnAuthenticatedAsync()
    {
        try
        {
            var statesTask = CallAsync(new { type = "get_states" });
            var areasTask = CallAsync(new { type = "config/area_registry/list" });
            var devicesTask = CallAsync(new { type = "config/device_registry/list" });
            var registryTask = CallAsync(new { type = "config/entity_registry/list" });

            await Task.WhenAll(statesTask, areasTask, devicesTask, registryTask).ConfigureAwait(false);

            var states = ParseStates(statesTask.Result);
            var areas = ParseAreas(areasTask.Result);
            var devices = ParseDevices(devicesTask.Result);
            var registry = ParseRegistry(registryTask.Result);
            var meta = EntityGroupingService.BuildMeta(states, registry, devices);
            var overview = await LoadOverviewAsync().ConfigureAwait(false);

            await CallAsync(new { type = "subscribe_events", event_type = "state_changed" }).ConfigureAwait(false);

            lock (_lifecycleLock)
            {
                _states.Clear();
                foreach (var s in states)
                    _states[s.EntityId] = s;
                _areas = areas;
                _meta = meta;
                _overview = overview;
            }

            Ready?.Invoke(new HaReadyPayload(areas, states, meta, overview));
            EmitStatus(ConnectionStatus.Connected, null, _activeRoute, _activeUrl);
        }
        catch (Exception ex)
        {
            EmitStatus(ConnectionStatus.Error, $"读取实体失败：{ex.Message}", _activeRoute, _activeUrl);
            if (!_stopped)
                ScheduleReconnect();
        }
    }

    private async Task<IReadOnlyList<string>?> LoadOverviewAsync()
    {
        try
        {
            var config = await CallAsync(new { type = "lovelace/config" }).ConfigureAwait(false);
            var ids = OverviewExtractor.CollectEntities(config);
            return ids.Count > 0 ? ids : null;
        }
        catch
        {
            return null;
        }
    }

    private void HandleEvent(JsonElement ev)
    {
        if (!ev.TryGetProperty("event_type", out var etProp) || etProp.GetString() != "state_changed")
            return;
        if (!ev.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            return;
        if (!data.TryGetProperty("entity_id", out var idProp) || idProp.ValueKind != JsonValueKind.String)
            return;

        string? entityId = idProp.GetString();
        if (string.IsNullOrEmpty(entityId)) return;
        if (!Domains.IsSupportedDomain(Domains.DomainOf(entityId))) return;

        if (data.TryGetProperty("new_state", out var newStateEl) && newStateEl.ValueKind == JsonValueKind.Object)
        {
            var newState = ParseEntityState(newStateEl);
            if (newState is null) return;

            lock (_lifecycleLock)
            {
                _states[entityId] = newState;
                if (_meta.TryGetValue(entityId, out var existingMeta))
                {
                    string? friendly = newState.GetString("friendly_name");
                    if (!string.IsNullOrEmpty(friendly) && !string.Equals(friendly, existingMeta.Name, StringComparison.Ordinal))
                    {
                        _meta[entityId] = existingMeta with { Name = friendly };
                    }
                }
            }

            StatesChanged?.Invoke(new StateUpdatePayload([newState], Array.Empty<string>()));
        }
        else
        {
            lock (_lifecycleLock)
            {
                _states.Remove(entityId);
            }
            StatesChanged?.Invoke(new StateUpdatePayload(Array.Empty<EntityState>(), [entityId]));
        }
    }

    private Task<JsonElement> CallAsync(object payloadWithoutId)
    {
        var ws = _ws;
        if (ws is null || ws.State != WebSocketState.Open)
            return Task.FromException<JsonElement>(new InvalidOperationException("尚未连接到服务器"));

        int id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(payloadWithoutId))
                   ?? new Dictionary<string, object?>();
        dict["id"] = id;

        _ = SendWithFailureCleanupAsync(id, dict, tcs);
        return tcs.Task;
    }

    private async Task SendWithFailureCleanupAsync(
        int id,
        Dictionary<string, object?> payload,
        TaskCompletionSource<JsonElement> tcs)
    {
        try
        {
            await SendRawAsync(payload).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (_pending.TryRemove(id, out _))
                tcs.TrySetException(ex);
        }
    }

    private async Task SendRawAsync(object message)
    {
        var ws = _ws;
        if (ws is null || ws.State != WebSocketState.Open)
            throw new InvalidOperationException("尚未连接到服务器");

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message);
        await _sendLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (ws.State == WebSocketState.Open)
            {
                await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private void ResolvePending(JsonElement msg)
    {
        if (!msg.TryGetProperty("id", out var idProp) || !idProp.TryGetInt32(out int id))
            return;
        if (!_pending.TryRemove(id, out var tcs))
            return;

        bool success = msg.TryGetProperty("success", out var succProp) && succProp.ValueKind == JsonValueKind.True;
        if (success)
        {
            var result = msg.TryGetProperty("result", out var resProp) ? resProp.Clone() : default;
            tcs.TrySetResult(result);
        }
        else
        {
            string message = "调用失败";
            if (msg.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.Object)
            {
                if (errProp.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(m.GetString()))
                    message = m.GetString()!;
                else if (errProp.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(c.GetString()))
                    message = c.GetString()!;
            }
            tcs.TrySetException(new InvalidOperationException(message));
        }
    }

    private void RejectAllPending(Exception error)
    {
        foreach (var key in _pending.Keys)
        {
            if (_pending.TryRemove(key, out var tcs))
                tcs.TrySetException(error);
        }
    }

    private void StartHeartbeat()
    {
        StopHeartbeat();
        _lastMessageAt = Environment.TickCount64;
        _heartbeatTimer = new Timer(_ =>
        {
            if (!IsConnected) return;
            if (Environment.TickCount64 - _lastMessageAt > 40_000)
            {
                ForceReconnect(resetFailedCache: false);
                return;
            }
            int pingId = Interlocked.Increment(ref _nextId);
            _ = SendPingSafeAsync(pingId);
        }, null, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(12));
    }

    private async Task SendPingSafeAsync(int pingId)
    {
        try
        {
            await SendRawAsync(new { id = pingId, type = "ping" }).ConfigureAwait(false);
        }
        catch
        {
            // Ignore send races during disconnect; heartbeat/receive loop handles reconnect.
        }
    }

    private void StopHeartbeat()
    {
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
    }

    private void ScheduleReconnect()
    {
        if (_stopped) return;
        CancelReconnect();

        var cts = new CancellationTokenSource();
        _reconnectCts = cts;
        int delayMs = Math.Min(30_000, 1_000 * (int)Math.Pow(2, Math.Min(_attempt, 10))) + Random.Shared.Next(0, 500);
        _attempt++;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMs, cts.Token).ConfigureAwait(false);
                if (!cts.IsCancellationRequested && !_stopped && !_disposed)
                {
                    Teardown();
                    long gen = Interlocked.Increment(ref _connectionGeneration);
                    await OpenAsync(gen).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { /* canceled */ }
            finally
            {
                if (Interlocked.CompareExchange(ref _reconnectCts, null, cts) == cts)
                    cts.Dispose();
            }
        });
    }

    private void CancelReconnect()
    {
        var cts = Interlocked.Exchange(ref _reconnectCts, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private void Teardown()
    {
        Interlocked.Increment(ref _connectionGeneration);
        ClientWebSocket? ws;
        CancellationTokenSource? cts;
        lock (_lifecycleLock)
        {
            ws = _ws;
            _ws = null;
            cts = _connectionCts;
            _connectionCts = null;
        }

        StopHeartbeat();
        RejectAllPending(new IOException("连接已重置"));

        if (cts is not null)
        {
            try { cts.Cancel(); } catch { /* ignore */ }
        }
        if (ws is not null)
        {
            try { ws.Abort(); } catch { /* ignore */ }
        }
    }

    private void EmitStatus(
        ConnectionStatus status,
        string? error,
        ConnectionRoute activeRoute = ConnectionRoute.None,
        string? activeUrl = null)
    {
        CurrentStatus = status;
        LastError = error;
        ActiveRoute = activeRoute;
        ActiveUrl = activeUrl;
        StatusChanged?.Invoke(new StatusPayload(status, error, activeRoute, activeUrl));
    }

    private static List<EntityState> ParseStates(JsonElement element)
    {
        var list = new List<EntityState>();
        if (element.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in element.EnumerateArray())
        {
            var s = ParseEntityState(item);
            if (s is not null) list.Add(s);
        }
        return list;
    }

    private static EntityState? ParseEntityState(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        if (!el.TryGetProperty("entity_id", out var idProp) || idProp.ValueKind != JsonValueKind.String) return null;
        string? entityId = idProp.GetString();
        if (string.IsNullOrEmpty(entityId)) return null;

        string state = el.TryGetProperty("state", out var stateProp) && stateProp.ValueKind == JsonValueKind.String
            ? stateProp.GetString() ?? "unknown"
            : "unknown";

        var attrs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (el.TryGetProperty("attributes", out var attrProp) && attrProp.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in attrProp.EnumerateObject())
                attrs[prop.Name] = prop.Value.Clone();
        }

        string? lastChanged = el.TryGetProperty("last_changed", out var lc) && lc.ValueKind == JsonValueKind.String ? lc.GetString() : null;
        string? lastUpdated = el.TryGetProperty("last_updated", out var lu) && lu.ValueKind == JsonValueKind.String ? lu.GetString() : null;

        return new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = attrs,
            LastChanged = lastChanged,
            LastUpdated = lastUpdated
        };
    }

    private static List<AreaRecord> ParseAreas(JsonElement element)
    {
        var list = new List<AreaRecord>();
        if (element.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in element.EnumerateArray())
        {
            string? id = GetOptStr(item, "area_id");
            string? name = GetOptStr(item, "name");
            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name))
                list.Add(new AreaRecord(id, name));
        }
        list.Sort((a, b) => EntityGroupingService.ZhCnComparer.Compare(a.Name, b.Name));
        return list;
    }

    private static List<RawDeviceRecord> ParseDevices(JsonElement element)
    {
        var list = new List<RawDeviceRecord>();
        if (element.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in element.EnumerateArray())
        {
            string? id = GetOptStr(item, "id");
            if (!string.IsNullOrEmpty(id))
                list.Add(new RawDeviceRecord(id, GetOptStr(item, "area_id")));
        }
        return list;
    }

    private static List<RawEntityRegistryEntry> ParseRegistry(JsonElement element)
    {
        var list = new List<RawEntityRegistryEntry>();
        if (element.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in element.EnumerateArray())
        {
            string? entityId = GetOptStr(item, "entity_id");
            if (string.IsNullOrEmpty(entityId)) continue;
            list.Add(new RawEntityRegistryEntry(
                entityId,
                GetOptStr(item, "area_id"),
                GetOptStr(item, "device_id"),
                GetOptStr(item, "name"),
                GetOptStr(item, "original_name"),
                GetOptStr(item, "disabled_by"),
                GetOptStr(item, "hidden_by"),
                GetOptStr(item, "entity_category")));
        }
        return list;
    }

    private static string? GetOptStr(JsonElement obj, string propName)
    {
        if (obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(propName, out var prop) &&
            prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }
        return null;
    }

    public void Dispose()
    {
        _disposed = true;
        if (_networkProvider is not null)
            _networkProvider.NetworkChanged -= OnNetworkChanged;
        Stop();
        _sendLock.Dispose();
    }
}
