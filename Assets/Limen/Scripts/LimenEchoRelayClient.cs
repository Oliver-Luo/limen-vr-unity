using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Limen
{
    public enum LimenEndpointSource
    {
        None = 0,
        RemoteConfig = 1,
        LanBeacon = 2,
        ExplicitOverride = 3
    }

    public struct LimenConfigProbeOutcome
    {
        public string Url;
        public long HttpStatus;
        public bool TimedOut;
        public bool TransportError;
        public string Body;
    }

    [Serializable]
    public class LimenRelayRemoteConfig
    {
        public int version = 1;
        public bool enabled = false;
        public string wsUrl = "";
        public string apiBase = "";
        public string webUrl = "";
        public int maxFireflies = 48;
        public bool uploadEnabled = false;
    }

    [Serializable]
    public class LimenLanBeaconPayload
    {
        public int limen;
        public string ws;
        public string api;
    }

    [Serializable]
    public class LimenRemoteEchoDto
    {
        public string id;
        public long createdAt;
        public int hue;
        public string source;
        public float durationSec;
        public string framesB64;
    }

    [Serializable]
    public class LimenRemoteEchoListResponse
    {
        public LimenRemoteEchoDto[] echoes;
    }

    [Serializable]
    public class LimenEchoUploadPayload
    {
        public int hue;
        public float durationSec;
        public string framesB64;
    }

    public sealed class LimenDecodedEchoRecord
    {
        public string Id;
        public string Source; // "baked" | "self" | "visitor"
        public byte Hue;
        public float DurationSec;
        public LimenGiantPose[] Frames;
    }

    /// <summary>
    /// Fail-open WebSocket + HTTP + LAN UDP discovery bridge for LIMEN Echo Protocol v1.
    /// Supports ordered multi-origin relay.json failover (1.8s strict per-origin timeout),
    /// LAN UDP 19181 highest-priority auto-discovery for Demo Day, zero extra Android permissions
    /// (INTERNET only), zero main-thread blocking, and lock-free double-buffered 48-firefly snapshots.
    /// </summary>
    public class LimenEchoRelayClient : MonoBehaviour
    {
        private sealed class VrSnapshotBuffer
        {
            public LimenSnapForVrHeader Header;
            public int Count;
            public long Sequence;
            public readonly LimenFireflyState[] Fireflies = new LimenFireflyState[LimenEchoProtocol.MaxFirefliesForVr];
        }

        [Header("Runtime Controls")]
        public bool networkEnabled = true;
        public string relayConfigUrl = LimenEchoProtocol.DefaultRelayConfigUrl;
        public string[] relayConfigUrls =
        {
            "https://limen.lyc.zone/relay.json",
            "https://limen-vr.pages.dev/relay.json",
            "https://oliver-luo.github.io/limen-vr/relay.json"
        };
        public string wsOverrideUrl = "";
        public string apiOverrideBase = "";

        public bool IsConnected => _isConnected;
        public bool UploadEnabled => _uploadEnabled;
        public string ActiveWsUrl => _activeWsUrl;
        public string ActiveApiBase => _activeApiBase;
        public string ActiveConfigSourceUrl => _activeConfigSourceUrl;
        public LimenEndpointSource ActiveEndpointSource => _endpointSource;
        public bool HasFreshSnapshot => _snapBuffers[_activeReadIdx].Sequence > 0;

        public event Action<List<LimenDecodedEchoRecord>> OnRemoteEchoesFetched;

        private readonly VrSnapshotBuffer[] _snapBuffers = { new VrSnapshotBuffer(), new VrSnapshotBuffer() };
        private volatile int _activeReadIdx;
        private long _snapSeqCounter;

        // Main-thread -> WS-thread lock-free VR pose publication slot (double-buffered)
        private readonly LimenVrPosePacket[] _vrPoseOut = new LimenVrPosePacket[2];
        private volatile int _vrPoseReadIdx;
        private volatile bool _hasVrPoseToSend;

        private volatile bool _isConnected;
        private volatile bool _uploadEnabled;
        private volatile bool _pendingFetchEchoes;
        private string _activeWsUrl = "";
        private string _activeApiBase = "";
        private string _activeConfigSourceUrl = "";
        private string _vrAuthToken = "";
        private volatile LimenEndpointSource _endpointSource = LimenEndpointSource.None;
        private int _endpointGeneration;

        private CancellationTokenSource _cts;
        private CancellationTokenSource _activeSessionCts;
        private Task _wsTask;
        private Task _lanTask;
        private Coroutine _configCoroutine;
        private Coroutine _fetchEchoesCoroutine;
        private Coroutine _uploadEchoCoroutine;
        private bool _fetchedEchoesOnce;
        private bool _uploadingEcho;
        private readonly object _endpointLock = new object();
        private volatile bool _endpointChanged;

        public void StartBridge(bool enabled, string overrideWs = null, string overrideApi = null)
        {
            StopBridge();
            networkEnabled = enabled;
            if (!string.IsNullOrEmpty(overrideWs)) wsOverrideUrl = overrideWs;
            if (!string.IsNullOrEmpty(overrideApi)) apiOverrideBase = overrideApi;

            if (!networkEnabled || !Application.isPlaying) return;

            _cts = new CancellationTokenSource();
            _lanTask = Task.Run(() => LanDiscoveryLoopAsync(_cts.Token));

            string envOverride = ReadOverrideWsFromPrefsOrArgs();
            if (string.IsNullOrEmpty(wsOverrideUrl) && !string.IsNullOrEmpty(envOverride))
            {
                wsOverrideUrl = envOverride;
            }

            if (!string.IsNullOrEmpty(wsOverrideUrl) && IsValidWebSocketUrl(wsOverrideUrl))
            {
                string derivedApi = IsValidHttpBaseUrl(apiOverrideBase)
                    ? apiOverrideBase.Trim()
                    : DeriveHttpBaseFromWs(wsOverrideUrl);
                SetEndpoint(wsOverrideUrl.Trim(), derivedApi, uploadAllowed: true, LimenEndpointSource.ExplicitOverride, "override");
                StartWsWorkerIfNeeded();
            }
            else
            {
                _configCoroutine = StartCoroutine(FetchRemoteConfigRoutine(_cts.Token));
            }
        }

        public void StopBridge()
        {
            if (_configCoroutine != null)
            {
                StopCoroutine(_configCoroutine);
                _configCoroutine = null;
            }
            if (_fetchEchoesCoroutine != null)
            {
                StopCoroutine(_fetchEchoesCoroutine);
                _fetchEchoesCoroutine = null;
            }
            if (_uploadEchoCoroutine != null)
            {
                StopCoroutine(_uploadEchoCoroutine);
                _uploadEchoCoroutine = null;
            }

            _isConnected = false;
            _uploadEnabled = false;
            _pendingFetchEchoes = false;
            _fetchedEchoesOnce = false;
            _uploadingEcho = false;
            _endpointChanged = false;
            ResetSnapshotBuffers();

            CancellationTokenSource sessionCtsToCancel = null;
            lock (_endpointLock)
            {
                _activeWsUrl = "";
                _activeApiBase = "";
                _activeConfigSourceUrl = "";
                _endpointSource = LimenEndpointSource.None;
                _endpointGeneration++;
                sessionCtsToCancel = _activeSessionCts;
                _activeSessionCts = null;
            }

            if (sessionCtsToCancel != null)
            {
                try { sessionCtsToCancel.Cancel(); } catch { }
            }

            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }

            _wsTask = null;
            _lanTask = null;
        }

        private void OnDestroy()
        {
            StopBridge();
        }

        private void Update()
        {
            if (!networkEnabled) return;

            if (_endpointChanged)
            {
                _endpointChanged = false;
                StartWsWorkerIfNeeded();
            }

            if (_pendingFetchEchoes && !_fetchedEchoesOnce && !string.IsNullOrEmpty(_activeApiBase))
            {
                _pendingFetchEchoes = false;
                _fetchedEchoesOnce = true;
                _fetchEchoesCoroutine = StartCoroutine(FetchRemoteEchoesRoutine(_activeApiBase));
            }
        }

        /// <summary>Zero-GC main-thread publication of current VR Giant pose for 20 Hz uplink.</summary>
        public void PublishVrPose(in LimenVrPosePacket pkt)
        {
            int writeIdx = 1 - _vrPoseReadIdx;
            _vrPoseOut[writeIdx] = pkt;
            _vrPoseReadIdx = writeIdx;
            _hasVrPoseToSend = true;
        }

        /// <summary>Zero-GC lock-free read of latest 0x11 SNAP_FOR_VR snapshot on main thread.</summary>
        public int ReadLatestSnapshot(out LimenSnapForVrHeader header, LimenFireflyState[] dstFireflies)
        {
            VrSnapshotBuffer buf = _snapBuffers[_activeReadIdx];
            header = buf.Header;
            int count = buf.Count;
            if (dstFireflies != null)
            {
                int n = count < dstFireflies.Length ? count : dstFireflies.Length;
                for (int i = 0; i < n; i++)
                {
                    dstFireflies[i] = buf.Fireflies[i];
                }
                return n;
            }
            return count;
        }

        /// <summary>Uploads anonymous quantized Attic trajectory ONLY after explicit user opt-in.</summary>
        public void TryUploadSelfEcho(byte hue, float durationSec, byte[] rawGiantPoseFrames)
        {
            if (!networkEnabled || !_uploadEnabled || _uploadingEcho) return;
            if (!IsValidHttpBaseUrl(_activeApiBase) || rawGiantPoseFrames == null || rawGiantPoseFrames.Length < LimenEchoProtocol.GiantPoseBytes) return;
            if (rawGiantPoseFrames.Length > LimenEchoProtocol.MaxEchoFrames * LimenEchoProtocol.GiantPoseBytes) return;

            _uploadEchoCoroutine = StartCoroutine(UploadSelfEchoRoutine(_activeApiBase, hue, durationSec, rawGiantPoseFrames));
        }

        private void ResetSnapshotBuffers()
        {
            _snapBuffers[0].Sequence = 0;
            _snapBuffers[0].Count = 0;
            _snapBuffers[1].Sequence = 0;
            _snapBuffers[1].Count = 0;
        }

        private bool SetEndpoint(string wsUrl, string apiBase, bool uploadAllowed, LimenEndpointSource source, string configSourceUrl)
        {
            if (!IsValidWebSocketUrl(wsUrl)) return false;

            string trimmedWs = wsUrl.Trim();
            string resolvedApi = IsValidHttpBaseUrl(apiBase) ? apiBase.Trim() : DeriveHttpBaseFromWs(trimmedWs);
            CancellationTokenSource sessionToInterrupt = null;

            lock (_endpointLock)
            {
                // Enforce strict source priority: ExplicitOverride > LanBeacon > RemoteConfig
                if (source < _endpointSource) return false;

                bool changed = !string.Equals(_activeWsUrl, trimmedWs, StringComparison.Ordinal) ||
                               !string.Equals(_activeApiBase, resolvedApi, StringComparison.Ordinal) ||
                               source != _endpointSource;

                _activeWsUrl = trimmedWs;
                _activeApiBase = resolvedApi;
                _activeConfigSourceUrl = configSourceUrl ?? "";
                _uploadEnabled = uploadAllowed;
                _endpointSource = source;

                if (changed)
                {
                    _endpointGeneration++;
                    _endpointChanged = true;
                    _fetchedEchoesOnce = false;
                    sessionToInterrupt = _activeSessionCts;
                }
            }

            if (sessionToInterrupt != null)
            {
                try { sessionToInterrupt.Cancel(); } catch { }
            }

            return true;
        }

        private void StartWsWorkerIfNeeded()
        {
            if (_cts == null || _cts.IsCancellationRequested) return;
            if (_wsTask != null && !_wsTask.IsCompleted) return;
            _wsTask = Task.Run(() => WebSocketLoopAsync(_cts.Token));
        }

        // =========================================================================
        // PURE DETERMINISTIC MULTI-ORIGIN CONFIG VALIDATION & FAILOVER HELPERS
        // =========================================================================
        public static bool IsValidWebSocketUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string trimmed = url.Trim();
            if (trimmed.IndexOf("example.invalid", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri)) return false;
            bool validScheme = string.Equals(uri.Scheme, "ws", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(uri.Scheme, "wss", StringComparison.OrdinalIgnoreCase);
            return validScheme && !string.IsNullOrEmpty(uri.Host);
        }

        public static bool IsValidHttpBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string trimmed = url.Trim();
            if (trimmed.IndexOf("example.invalid", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri)) return false;
            bool validScheme = string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase);
            return validScheme && !string.IsNullOrEmpty(uri.Host);
        }

        public static string[] BuildOrderedConfigUrls(string customPrimaryUrl, string[] configuredUrls)
        {
            var ordered = new List<string>(4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddUnique(string candidate)
            {
                if (string.IsNullOrWhiteSpace(candidate)) return;
                string trimmed = candidate.Trim();
                if (!IsValidHttpBaseUrl(trimmed)) return;
                if (seen.Add(trimmed)) ordered.Add(trimmed);
            }

            // Prepend customPrimaryUrl ONLY when it is a genuinely custom URL outside the canonical default list,
            // so legacy serialized scenes carrying the old github.io single URL preserve the new canonical order:
            // limen.lyc.zone -> limen-vr.pages.dev -> oliver-luo.github.io
            if (!string.IsNullOrWhiteSpace(customPrimaryUrl))
            {
                string trimmedCustom = customPrimaryUrl.Trim();
                bool isCanonicalDefault = false;
                for (int i = 0; i < LimenEchoProtocol.DefaultRelayConfigUrls.Length; i++)
                {
                    if (string.Equals(trimmedCustom, LimenEchoProtocol.DefaultRelayConfigUrls[i], StringComparison.OrdinalIgnoreCase))
                    {
                        isCanonicalDefault = true;
                        break;
                    }
                }
                if (!isCanonicalDefault)
                {
                    AddUnique(trimmedCustom);
                }
            }

            if (configuredUrls != null)
            {
                for (int i = 0; i < configuredUrls.Length; i++)
                {
                    AddUnique(configuredUrls[i]);
                }
            }

            for (int i = 0; i < LimenEchoProtocol.DefaultRelayConfigUrls.Length; i++)
            {
                AddUnique(LimenEchoProtocol.DefaultRelayConfigUrls[i]);
            }

            return ordered.ToArray();
        }

        public static bool TryValidateRemoteConfigJson(string json, out LimenRelayRemoteConfig config, out string rejectReason)
        {
            config = null;
            rejectReason = "";
            if (string.IsNullOrWhiteSpace(json))
            {
                rejectReason = "empty_body";
                return false;
            }

            string trimmed = json.Trim();
            if (!trimmed.StartsWith("{", StringComparison.Ordinal) || !trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                rejectReason = "malformed_json";
                return false;
            }

            try
            {
                var parsed = JsonUtility.FromJson<LimenRelayRemoteConfig>(trimmed);
                if (parsed == null)
                {
                    rejectReason = "null_config";
                    return false;
                }
                if (!parsed.enabled)
                {
                    rejectReason = "remote_disabled";
                    return false;
                }
                if (!IsValidWebSocketUrl(parsed.wsUrl))
                {
                    rejectReason = "invalid_ws_url";
                    return false;
                }

                parsed.wsUrl = parsed.wsUrl.Trim();
                parsed.apiBase = IsValidHttpBaseUrl(parsed.apiBase)
                    ? parsed.apiBase.Trim()
                    : DeriveHttpBaseFromWs(parsed.wsUrl);
                parsed.maxFireflies = Mathf.Clamp(parsed.maxFireflies <= 0 ? LimenEchoProtocol.MaxFirefliesForVr : parsed.maxFireflies, 0, LimenEchoProtocol.MaxFirefliesForVr);

                config = parsed;
                return true;
            }
            catch
            {
                rejectReason = "json_parse_exception";
                return false;
            }
        }

        public static bool TrySelectConfigFromProbes(
            IList<LimenConfigProbeOutcome> probes,
            out string selectedUrl,
            out LimenRelayRemoteConfig selectedConfig,
            out int attemptsUsed)
        {
            selectedUrl = "";
            selectedConfig = null;
            attemptsUsed = 0;
            if (probes == null) return false;

            for (int i = 0; i < probes.Count; i++)
            {
                attemptsUsed++;
                LimenConfigProbeOutcome p = probes[i];
                if (p.TimedOut || p.TransportError || p.HttpStatus != 200) continue;
                if (TryValidateRemoteConfigJson(p.Body, out LimenRelayRemoteConfig cfg, out _))
                {
                    selectedUrl = p.Url ?? "";
                    selectedConfig = cfg;
                    return true;
                }
            }
            return false;
        }

        // =========================================================================
        // NON-BLOCKING MULTI-ORIGIN CONFIG DISCOVERY (1.8s STRICT PER-ORIGIN TIMEOUT)
        // =========================================================================
        private IEnumerator FetchRemoteConfigRoutine(CancellationToken ct)
        {
            string[] urls = BuildOrderedConfigUrls(relayConfigUrl, relayConfigUrls);
            float timeoutSec = LimenEchoProtocol.RelayConfigTimeoutSec; // 1.8s strict non-blocking budget
            int attempted = 0;
            string lastReason = "no_urls";

            for (int i = 0; i < urls.Length; i++)
            {
                if (ct.IsCancellationRequested) yield break;

                // If LAN beacon or explicit override already claimed endpoint, stop cloud discovery immediately
                if (_endpointSource >= LimenEndpointSource.LanBeacon)
                {
                    yield break;
                }

                string url = urls[i];
                attempted++;
                bool timedOut = false;

                using (UnityWebRequest req = UnityWebRequest.Get(url))
                {
                    req.timeout = 2; // OS-level backstop; wall-clock aborted strictly at 1.8s below
                    UnityWebRequestAsyncOperation op = req.SendWebRequest();
                    float deadline = Time.realtimeSinceStartup + timeoutSec;

                    while (!op.isDone)
                    {
                        if (ct.IsCancellationRequested || _endpointSource >= LimenEndpointSource.LanBeacon)
                        {
                            try { req.Abort(); } catch { }
                            yield break;
                        }
                        if (Time.realtimeSinceStartup >= deadline)
                        {
                            timedOut = true;
                            try { req.Abort(); } catch { }
                            break;
                        }
                        yield return null;
                    }

                    if (ct.IsCancellationRequested || _endpointSource >= LimenEndpointSource.LanBeacon)
                    {
                        yield break;
                    }

                    if (timedOut)
                    {
                        lastReason = "timeout_1.8s";
                        continue;
                    }

                    if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200)
                    {
                        lastReason = $"http_{req.responseCode}";
                        continue;
                    }

                    string json = req.downloadHandler != null ? req.downloadHandler.text : "";
                    if (TryValidateRemoteConfigJson(json, out LimenRelayRemoteConfig cfg, out string rejectReason))
                    {
                        if (SetEndpoint(cfg.wsUrl, cfg.apiBase, cfg.uploadEnabled, LimenEndpointSource.RemoteConfig, url))
                        {
                            LimenProbeAndFakeRig.Emit("ECHO_RELAY_CONFIG_SELECTED", $"\"idx\":{i},\"url\":\"{EscapeJson(url)}\"");
                            StartWsWorkerIfNeeded();
                        }
                        yield break;
                    }

                    // Silently continue to next failover URL (e.g., primary returned enabled:false while ICP pending)
                    lastReason = rejectReason;
                }
            }

            if (_endpointSource == LimenEndpointSource.None)
            {
                LimenProbeAndFakeRig.Emit("ECHO_RELAY_OFFLINE", $"\"reason\":\"all_origins_exhausted\",\"attempts\":{attempted},\"last\":\"{EscapeJson(lastReason)}\"");
            }
        }

        // =========================================================================
        // LAN UDP 19181 AUTO-DISCOVERY (ZERO ORPHANED RECEIVE TASKS)
        // =========================================================================
        private async Task LanDiscoveryLoopAsync(CancellationToken ct)
        {
            UdpClient udp = null;
            Task<UdpReceiveResult> pendingRecv = null;
            try
            {
                udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, LimenEchoProtocol.LanDiscoveryUdpPort));

                while (!ct.IsCancellationRequested)
                {
                    if (pendingRecv == null)
                    {
                        pendingRecv = udp.ReceiveAsync();
                    }

                    Task delayTask = Task.Delay(1500, ct);
                    Task done = await Task.WhenAny(pendingRecv, delayTask).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) break;
                    if (done != pendingRecv) continue;

                    UdpReceiveResult res;
                    try
                    {
                        res = await pendingRecv.ConfigureAwait(false);
                    }
                    finally
                    {
                        pendingRecv = null;
                    }

                    if (res.Buffer == null || res.Buffer.Length == 0 || res.Buffer.Length > 512) continue;

                    string text = Encoding.UTF8.GetString(res.Buffer);
                    if (!text.Contains("\"limen\"")) continue;

                    try
                    {
                        var beacon = JsonUtility.FromJson<LimenLanBeaconPayload>(text);
                        if (beacon != null && beacon.limen == 1 && IsValidWebSocketUrl(beacon.ws))
                        {
                            string api = IsValidHttpBaseUrl(beacon.api) ? beacon.api.Trim() : DeriveHttpBaseFromWs(beacon.ws);
                            SetEndpoint(beacon.ws.Trim(), api, uploadAllowed: true, LimenEndpointSource.LanBeacon, "lan_udp_19181");
                        }
                    }
                    catch
                    {
                        // Ignore malformed UDP beacons
                    }
                }
            }
            catch
            {
                // Fail-open cleanly if UDP port busy or unavailable
            }
            finally
            {
                if (udp != null)
                {
                    try { udp.Close(); } catch { }
                    try { udp.Dispose(); } catch { }
                }
                if (pendingRecv != null)
                {
                    // Observe any socket-abort exception cleanly so TaskScheduler never sees unobserved faults
                    _ = pendingRecv.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                }
            }
        }

        // =========================================================================
        // RESILIENT WEBSOCKET WORKER (ZERO LEAKED TASKS/SOCKETS ON DROP/SWITCH)
        // =========================================================================
        private async Task WebSocketLoopAsync(CancellationToken ct)
        {
            byte[] sendBuf = new byte[LimenEchoProtocol.VrPosePacketBytes];
            byte[] recvBuf = new byte[512];
            int backoffMs = 2000;
            int lastGen = -1;

            while (!ct.IsCancellationRequested)
            {
                string wsBase;
                int curGen;
                lock (_endpointLock)
                {
                    wsBase = _activeWsUrl;
                    curGen = _endpointGeneration;
                }

                if (curGen != lastGen)
                {
                    lastGen = curGen;
                    backoffMs = 2000;
                }

                if (!IsValidWebSocketUrl(wsBase))
                {
                    try { await Task.Delay(1500, ct).ConfigureAwait(false); } catch { break; }
                    continue;
                }

                string sep = wsBase.Contains("?") ? "&" : "?";
                string fullUrl = $"{wsBase}{sep}role=vr&room=default";
                if (!string.IsNullOrEmpty(_vrAuthToken))
                {
                    fullUrl += "&token=" + Uri.EscapeDataString(_vrAuthToken);
                }

                using (var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                using (var ws = new ClientWebSocket())
                {
                    lock (_endpointLock)
                    {
                        if (_endpointGeneration != curGen)
                        {
                            // Endpoint already switched before we even connected; restart loop immediately
                            continue;
                        }
                        _activeSessionCts = sessionCts;
                    }

                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                    Task recvLoop = null;
                    Task sendLoop = null;
                    try
                    {
                        using (var connCts = CancellationTokenSource.CreateLinkedTokenSource(sessionCts.Token))
                        {
                            connCts.CancelAfter(2500);
                            await ws.ConnectAsync(new Uri(fullUrl), connCts.Token).ConfigureAwait(false);
                        }

                        _isConnected = true;
                        _pendingFetchEchoes = true;
                        backoffMs = 2000;

                        recvLoop = ReceiveLoopAsync(ws, recvBuf, sessionCts.Token);
                        sendLoop = SendLoopAsync(ws, sendBuf, sessionCts.Token);

                        await Task.WhenAny(recvLoop, sendLoop).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Silent fail-open; exponential backoff reconnect below
                    }
                    finally
                    {
                        _isConnected = false;
                        ResetSnapshotBuffers();

                        lock (_endpointLock)
                        {
                            if (ReferenceEquals(_activeSessionCts, sessionCts))
                            {
                                _activeSessionCts = null;
                            }
                        }

                        try { sessionCts.Cancel(); } catch { }

                        if (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived)
                        {
                            try
                            {
                                using (var closeCts = new CancellationTokenSource(350))
                                {
                                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closeCts.Token).ConfigureAwait(false);
                                }
                            }
                            catch
                            {
                                try { ws.Abort(); } catch { }
                            }
                        }
                        else
                        {
                            try { ws.Abort(); } catch { }
                        }

                        // Drain both session tasks cleanly before disposing ClientWebSocket
                        if (recvLoop != null && sendLoop != null)
                        {
                            try
                            {
                                Task both = Task.WhenAll(recvLoop, sendLoop);
                                await Task.WhenAny(both, Task.Delay(500)).ConfigureAwait(false);
                                _ = both.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                            }
                            catch { }
                        }
                    }
                }

                if (ct.IsCancellationRequested) break;

                // If endpoint changed (e.g. LAN beacon arrived!), reconnect immediately without backoff sleep
                int nowGen;
                lock (_endpointLock) { nowGen = _endpointGeneration; }
                if (nowGen != curGen) continue;

                try { await Task.Delay(backoffMs, ct).ConfigureAwait(false); } catch { break; }
                backoffMs = Math.Min(backoffMs * 2, 30000);
            }
        }

        private async Task SendLoopAsync(ClientWebSocket ws, byte[] sendBuf, CancellationToken ct)
        {
            var seg = new ArraySegment<byte>(sendBuf, 0, LimenEchoProtocol.VrPosePacketBytes);
            while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                if (_hasVrPoseToSend)
                {
                    LimenVrPosePacket pkt = _vrPoseOut[_vrPoseReadIdx];
                    int written = LimenEchoProtocol.EncodeVrPose(sendBuf, 0, in pkt);
                    if (written == LimenEchoProtocol.VrPosePacketBytes)
                    {
                        await ws.SendAsync(seg, WebSocketMessageType.Binary, true, ct).ConfigureAwait(false);
                    }
                }
                await Task.Delay(50, ct).ConfigureAwait(false); // 20 Hz uplink
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket ws, byte[] recvBuf, CancellationToken ct)
        {
            var seg = new ArraySegment<byte>(recvBuf);
            while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                int total = 0;
                WebSocketReceiveResult res;
                do
                {
                    int remaining = recvBuf.Length - total;
                    if (remaining <= 0)
                    {
                        // Drain oversized frame safely without allocating
                        res = await ws.ReceiveAsync(seg, ct).ConfigureAwait(false);
                        if (res.MessageType == WebSocketMessageType.Close) return;
                        total = -1;
                        continue;
                    }
                    res = await ws.ReceiveAsync(new ArraySegment<byte>(recvBuf, total, remaining), ct).ConfigureAwait(false);
                    if (res.MessageType == WebSocketMessageType.Close) return;
                    if (total >= 0) total += res.Count;
                }
                while (!res.EndOfMessage);

                if (res.MessageType == WebSocketMessageType.Binary && total >= LimenEchoProtocol.SnapForVrHeaderBytes)
                {
                    int writeIdx = 1 - _activeReadIdx;
                    VrSnapshotBuffer dst = _snapBuffers[writeIdx];
                    if (LimenEchoProtocol.TryDecodeSnapForVr(recvBuf, 0, total, out LimenSnapForVrHeader hdr, dst.Fireflies, out int cnt))
                    {
                        dst.Header = hdr;
                        dst.Count = cnt;
                        dst.Sequence = ++_snapSeqCounter;
                        _activeReadIdx = writeIdx; // Atomic publish to main thread
                    }
                }
            }
        }

        private IEnumerator FetchRemoteEchoesRoutine(string apiBase)
        {
            if (!IsValidHttpBaseUrl(apiBase)) yield break;
            string url = apiBase.TrimEnd('/') + "/api/echoes?limit=12";
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 2; // Strict 2.0s fail-open timeout
                UnityWebRequestAsyncOperation op = req.SendWebRequest();
                float deadline = Time.realtimeSinceStartup + 2.0f;
                while (!op.isDone)
                {
                    if (_cts == null || _cts.IsCancellationRequested)
                    {
                        try { req.Abort(); } catch { }
                        yield break;
                    }
                    if (Time.realtimeSinceStartup >= deadline)
                    {
                        try { req.Abort(); } catch { }
                        yield break;
                    }
                    yield return null;
                }

                if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200) yield break;
                string json = req.downloadHandler != null ? req.downloadHandler.text : "";
                if (string.IsNullOrEmpty(json)) yield break;

                LimenRemoteEchoListResponse list;
                try
                {
                    list = JsonUtility.FromJson<LimenRemoteEchoListResponse>(json);
                }
                catch
                {
                    yield break;
                }

                if (list == null || list.echoes == null) yield break;
                var decoded = new List<LimenDecodedEchoRecord>(12);

                for (int i = 0; i < list.echoes.Length && decoded.Count < 12; i++)
                {
                    LimenRemoteEchoDto dto = list.echoes[i];
                    if (dto == null || string.IsNullOrEmpty(dto.framesB64) || dto.framesB64.Length > 32768) continue;
                    try
                    {
                        byte[] raw = Convert.FromBase64String(dto.framesB64);
                        if (raw.Length < LimenEchoProtocol.GiantPoseBytes || raw.Length % LimenEchoProtocol.GiantPoseBytes != 0) continue;

                        int frameCount = Mathf.Min(raw.Length / LimenEchoProtocol.GiantPoseBytes, LimenEchoProtocol.MaxEchoFrames);
                        var frames = new LimenGiantPose[frameCount];
                        for (int f = 0; f < frameCount; f++)
                        {
                            LimenGiantPose gp = LimenEchoProtocol.ReadGiantPose(raw, f * LimenEchoProtocol.GiantPoseBytes);
                            gp.Head.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.Head.Position);
                            gp.LeftHand.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.LeftHand.Position);
                            gp.RightHand.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.RightHand.Position);
                            frames[f] = gp;
                        }

                        float dur = (float.IsNaN(dto.durationSec) || float.IsInfinity(dto.durationSec))
                            ? frameCount * 0.1f
                            : dto.durationSec;

                        decoded.Add(new LimenDecodedEchoRecord
                        {
                            Id = string.IsNullOrEmpty(dto.id) ? $"remote_{i}" : dto.id,
                            Source = string.IsNullOrEmpty(dto.source) ? "visitor" : dto.source,
                            Hue = (byte)Mathf.Clamp(dto.hue, 0, 255),
                            DurationSec = Mathf.Clamp(dur, 2f, 60f),
                            Frames = frames
                        });
                    }
                    catch
                    {
                        // Skip single corrupt record without discarding valid sibling echoes
                    }
                }

                if (decoded.Count > 0)
                {
                    OnRemoteEchoesFetched?.Invoke(decoded);
                    LimenProbeAndFakeRig.Emit("ECHO_REMOTE_FETCHED", $"\"count\":{decoded.Count}");
                }
            }
        }

        private IEnumerator UploadSelfEchoRoutine(string apiBase, byte hue, float durationSec, byte[] rawBytes)
        {
            _uploadingEcho = true;
            try
            {
                string url = apiBase.TrimEnd('/') + "/api/echoes";
                float safeDur = (float.IsNaN(durationSec) || float.IsInfinity(durationSec)) ? 6.0f : Mathf.Clamp(durationSec, 2f, 60f);
                var payload = new LimenEchoUploadPayload
                {
                    hue = hue,
                    durationSec = safeDur,
                    framesB64 = Convert.ToBase64String(rawBytes)
                };
                byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

                using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
                {
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 3;
                    yield return req.SendWebRequest();

                    if (req.result == UnityWebRequest.Result.Success && (req.responseCode == 200 || req.responseCode == 201))
                    {
                        LimenProbeAndFakeRig.Emit("ECHO_SELF_UPLOADED", $"\"frames\":{rawBytes.Length / LimenEchoProtocol.GiantPoseBytes}");
                    }
                }
            }
            finally
            {
                _uploadingEcho = false;
                _uploadEchoCoroutine = null;
            }
        }

        public static string DeriveHttpBaseFromWs(string wsUrl)
        {
            if (string.IsNullOrEmpty(wsUrl)) return "";
            try
            {
                var uri = new Uri(wsUrl.Trim());
                string scheme = string.Equals(uri.Scheme, "wss", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
                return uri.IsDefaultPort ? $"{scheme}://{uri.Host}" : $"{scheme}://{uri.Host}:{uri.Port}";
            }
            catch
            {
                return "";
            }
        }

        private static string ReadOverrideWsFromPrefsOrArgs()
        {
            string pref = PlayerPrefs.GetString("limen_relay_ws_override", "");
            if (!string.IsNullOrEmpty(pref)) return pref;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-limen_relay_ws", StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return "";
        }

        private static string EscapeJson(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
