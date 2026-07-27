using Prism.Events;
using Prism.Regions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    public class RemoteControlConfig
    {
        public bool Enabled { get; set; } = true;
        public int Port { get; set; } = 5090;
        public int PushIntervalMs { get; set; } = 1000;
    }

    public interface IRemoteControlService
    {
        bool IsRunning { get; }
        string LocalUrl { get; }
        string LastError { get; }
        bool IsLikelyHotspot();
        void Start();
        void Stop();
    }

    public class RemoteStatus
    {
        public bool IsMotorConnected { get; set; }
        public bool IsMotorRunning { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
        public double MinFrequency { get; set; }
        public double MaxFrequency { get; set; }
        public double MinIntensity { get; set; }
        public double MaxIntensity { get; set; }
        public bool IsDataAcquisitionRunning { get; set; }
        public bool IsRecording { get; set; }
        public double Ch1Value { get; set; }
        public double Ch2Value { get; set; }
        public double Ch3Value { get; set; }
        public double Ch4Value { get; set; }
        public bool CanControl { get; set; }
        public string ActiveView { get; set; }
        public string CurrentPresetName { get; set; }
        public long Timestamp { get; set; }
    }

    public class RemoteControlService : IRemoteControlService, IDisposable
    {
        private readonly IMotorControlService _motorService;
        private readonly IDataAcquisitionService _dataService;
        private readonly IPresetService _presetService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IRegionManager _regionManager;
        private readonly ILogService _logger;
        private readonly RemoteControlConfig _config;

        private TcpListener _tcpListener;
        private CancellationTokenSource _cts;
        private readonly ConcurrentDictionary<string, WebSocket> _webSockets = new();
        private string _localUrl;
        private string _boundIp;
        private bool _disposed;
        private string _lastError;
        private double _latestCh1, _latestCh2, _latestCh3, _latestCh4;
        private string _latestPresetName = "";

        public bool IsRunning { get; private set; }
        public string LocalUrl => _localUrl;
        public string LastError => _lastError;

        public RemoteControlService(
            IMotorControlService motorService,
            IDataAcquisitionService dataService,
            IPresetService presetService,
            IEventAggregator eventAggregator, IRegionManager regionManager,
            ILogService logger)
        {
            _motorService = motorService;
            _dataService = dataService;
            _presetService = presetService;
            _eventAggregator = eventAggregator;
            _regionManager = regionManager;
            _logger = logger;
            _config = LoadConfig();
            if (_dataService != null)
                _dataService.DataReceived += (s, e) => { _latestCh1 = e.Ch1Value; _latestCh2 = e.Ch2Value; _latestCh3 = e.Ch3Value; _latestCh4 = e.Ch4Value; };
        }

        public void Start()
        {
            if (!_config.Enabled) return;
            if (IsRunning) return;

            try { _cts?.Cancel(); _cts?.Dispose(); } catch { }
            _cts = new CancellationTokenSource();

            var ip = DetectLanIp();
            if (string.IsNullOrEmpty(ip))
            {
                _lastError = "No LAN IP detected. Connect PC to phone hotspot first.";
                return;
            }

            _boundIp = ip;
            StartTcpListener(ip);
            StartNetworkMonitor();
            if (IsRunning) { _logger?.Info("RemoteControlService started: " + _localUrl); RuntimeLogger.Ok("远程服务启动: " + _localUrl); }
        }

        public void Stop()
        {
            StopInternal();
        }

        private void StartTcpListener(string ip)
        {
            _lastError = null;
            var diag = new StringBuilder();
            diag.AppendLine("=== TcpListener Start ===");
            diag.AppendLine("IP: " + ip + " Port: " + _config.Port);
            try
            {
                _tcpListener?.Stop();
                _tcpListener = new TcpListener(IPAddress.Parse(ip), _config.Port);
                _tcpListener.Start();
                _localUrl = "http://" + ip + ":" + _config.Port;
                IsRunning = true;
                _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
                _ = Task.Run(() => WebSocketPushLoopAsync(_cts.Token));
            }
            catch (Exception ex)
            {
                diag.AppendLine("FAIL: " + ex.GetType().Name + " - " + ex.Message);
                _lastError = diag.ToString();
                IsRunning = false;
            }
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ram2000_remote_startup.log"), diag.ToString()); } catch { }
        }

        private void StopInternal()
        {
            try
            {
                _lastError = null;
                IsRunning = false;
                _cts?.Cancel();
                foreach (var kvp in _webSockets)
                {
                    try { kvp.Value.Abort(); } catch { }
                    try { kvp.Value.Dispose(); } catch { }
                }
                _webSockets.Clear();
                try { _tcpListener?.Stop(); } catch { }
                _tcpListener = null;
            }
            catch (Exception ex) { _logger?.Error("Stop error: " + ex.Message); }
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _tcpListener != null)
            {
                try
                {
                    var client = await _tcpListener.AcceptTcpClientAsync().WaitAsync(ct);
                    _ = Task.Run(() => HandleClientAsync(client, ct), ct);
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception ex) { if (!ct.IsCancellationRequested) _logger?.Error("Accept: " + ex.Message); }
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    client.ReceiveTimeout = 5000; client.SendTimeout = 5000;
                    var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true);
                    var requestLine = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(requestLine)) return;
                    var parts = requestLine.Split(' ');
                    if (parts.Length < 2) return;
                    var method = parts[0];
                    var path = parts[1].ToLowerInvariant();

                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string headerLine;
                    while (!string.IsNullOrEmpty(headerLine = await reader.ReadLineAsync()))
                    {
                        var colon = headerLine.IndexOf(':');
                        if (colon > 0) headers[headerLine.Substring(0, colon).Trim()] = headerLine.Substring(colon + 1).Trim();
                    }

                    if (path == "/ws" && headers.ContainsKey("Upgrade") &&
                        headers["Upgrade"].Equals("websocket", StringComparison.OrdinalIgnoreCase))
                    {
                        await HandleWebSocketUpgrade(stream, headers, ct);
                        return;
                    }

                    string body = null;
                    if (headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var len) && len > 0)
                    {
                        var bodyChars = new char[len];
                        await reader.ReadAsync(bodyChars, 0, len);
                        body = new string(bodyChars);
                    }

                    if (path == "/" || path == "/index.html")
                        await SendResponse(stream, 200, "OK", "text/html; charset=utf-8", EmbeddedHtml());
                    else if (path == "/api/status")
                        await SendJson(stream, 200, BuildStatus());
                    else if (path == "/api/motor/start" && method == "POST")
                        await HandleMotorStart(stream);
                    else if (path == "/api/motor/stop" && method == "POST")
                        await HandleMotorStop(stream);
                    else if (path == "/api/motor/set" && method == "POST")
                        await HandleMotorSet(stream, body);
                    else if (path == "/api/emergency-stop" && method == "POST")
                        await HandleEmergencyStop(stream);
                    else if (path == "/api/presets")
                        await HandlePresets(stream);
                    else
                        await SendJson(stream, 404, new { error = "Not Found" });
                }
            }
            catch (Exception ex) { if (!ct.IsCancellationRequested) _logger?.Info("Client: " + ex.Message); }
        }

        private static async Task SendResponse(NetworkStream stream, int code, string status, string contentType, string body)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            var header = "HTTP/1.1 " + code + " " + status + "\r\n" +
                         "Content-Type: " + contentType + "\r\n" +
                         "Content-Length: " + bytes.Length + "\r\n" +
                         "Connection: close\r\n" +
                         "Access-Control-Allow-Origin: *\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(header);
            await stream.WriteAsync(hb, 0, hb.Length);
            await stream.WriteAsync(bytes, 0, bytes.Length);
            await stream.FlushAsync();
        }

        private static async Task SendJson(NetworkStream stream, int code, object data)
        {
            await SendResponse(stream, code, "OK", "application/json; charset=utf-8", JsonSerializer.Serialize(data));
        }

        private async Task HandleWebSocketUpgrade(NetworkStream stream, Dictionary<string, string> headers, CancellationToken ct)
        {
            if (!headers.TryGetValue("Sec-WebSocket-Key", out var wsKey))
            {
                await SendResponse(stream, 400, "Bad Request", "text/plain", "Missing key");
                return;
            }
            var magic = wsKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
            var hash = SHA1.Create().ComputeHash(Encoding.ASCII.GetBytes(magic));
            var acceptKey = Convert.ToBase64String(hash);
            var resp = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + acceptKey + "\r\n\r\n";
            var rb = Encoding.ASCII.GetBytes(resp);
            await stream.WriteAsync(rb, 0, rb.Length);
            await stream.FlushAsync();

            var ws = WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(30));
            var id = Guid.NewGuid().ToString("N");
            _webSockets.TryAdd(id, ws);
            try
            {
                var status = BuildStatus();
                var json = JsonSerializer.Serialize(status);
                var buf = Encoding.UTF8.GetBytes(json);
                await ws.SendAsync(new ArraySegment<byte>(buf), WebSocketMessageType.Text, true, ct);
                var recv = new byte[1024];
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    try
                    {
                        var result = await ws.ReceiveAsync(new ArraySegment<byte>(recv), ct);
                        if (result.MessageType == WebSocketMessageType.Close)
                        { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); break; }
                    }
                    catch (WebSocketException) { break; }
                    catch (OperationCanceledException) { break; }
                }
            }
            catch { }
            finally { _webSockets.TryRemove(id, out _); try { ws.Dispose(); } catch { } }
        }

        private string _activeViewDebug = "";

        private RemoteStatus BuildStatus()
        {
            var m = _motorService; var d = _dataService;
            var canControl = false;
            var activeViewName = "";
            try
            {
                var region = _regionManager?.Regions["ContentRegion"];
                var views = region?.ActiveViews?.ToList() ?? new List<object>();
                var names = views.Select(v => v.GetType().Name).ToList();
                activeViewName = string.Join(", ", names);
                // SplitMiddleView = user is on an operation page
                foreach (var v in views)
                {
                    if (v.GetType().Name == "SplitMiddleView")
                        canControl = true;
                }
                _activeViewDebug = activeViewName;
            }
            catch (Exception ex) { _activeViewDebug = "ERR: " + ex.Message; }
            return new RemoteStatus
            {
                IsMotorConnected = m.IsConnected, IsMotorRunning = m.IsRunning,
                Frequency = m.CurrentFrequency, Intensity = m.CurrentIntensity,
                MinFrequency = m.MinFrequency, MaxFrequency = m.MaxFrequency,
                MinIntensity = m.MinIntensity, MaxIntensity = m.MaxIntensity,
                IsDataAcquisitionRunning = d?.IsConnected ?? false,
                IsRecording = d?.IsRecording ?? false,
                Ch1Value = _latestCh1, Ch2Value = _latestCh2, Ch3Value = _latestCh3, Ch4Value = _latestCh4,
                CanControl = canControl,
                ActiveView = _activeViewDebug,
                CurrentPresetName = "--",
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }

        private async Task HandleMotorStart(NetworkStream s)
        { try { if (!BuildStatus().CanControl) { await SendJson(s, 403, new { ok = false, error = "Please open Auto Control or Preset page on the local PC first." }); return; } if (!_motorService.IsConnected) _motorService.Connect(); await SendJson(s, 200, new { ok = _motorService.Start() }); } catch (Exception ex) { await SendJson(s, 500, new { ok = false, error = ex.Message }); } }

        private async Task HandleMotorStop(NetworkStream s)
        { try { if (!BuildStatus().CanControl) { await SendJson(s, 403, new { ok = false, error = "Permission denied" }); return; } _motorService.Stop(); await SendJson(s, 200, new { ok = true }); } catch (Exception ex) { await SendJson(s, 500, new { ok = false, error = ex.Message }); } }

        private async Task HandleMotorSet(NetworkStream s, string body)
        {
            try
            {
                if (!BuildStatus().CanControl) { await SendJson(s, 403, new { ok = false, error = "Permission denied" }); return; }
                var json = JsonDocument.Parse(body ?? "{}").RootElement;
                double? freq = null, intensity = null;
                if (json.TryGetProperty("frequency", out var f) && f.ValueKind == JsonValueKind.Number) freq = f.GetDouble();
                if (json.TryGetProperty("intensity", out var i) && i.ValueKind == JsonValueKind.Number) intensity = i.GetDouble();
                if (freq.HasValue) { if (!_motorService.ValidateFrequency(freq.Value, out var fe)) { await SendJson(s, 400, new { ok = false, error = fe }); return; } _motorService.CurrentFrequency = freq.Value; }
                if (intensity.HasValue) { if (!_motorService.ValidateIntensity(intensity.Value, out var ie)) { await SendJson(s, 400, new { ok = false, error = ie }); return; } _motorService.CurrentIntensity = intensity.Value; }
                if (_motorService.IsRunning) _motorService.UpdateHardware();
                await SendJson(s, 200, new { ok = true });
            }
            catch (Exception ex) { await SendJson(s, 500, new { ok = false, error = ex.Message }); }
        }

        private async Task HandleEmergencyStop(NetworkStream s)
        { try { if (!BuildStatus().CanControl) { await SendJson(s, 403, new { ok = false, error = "Permission denied" }); return; } _eventAggregator.GetEvent<Events.MotorEmergencyStopEvent>().Publish(); await SendJson(s, 200, new { ok = true }); } catch (Exception ex) { await SendJson(s, 500, new { ok = false, error = ex.Message }); } }

        private async Task HandlePresets(NetworkStream s)
        { try { var p = await _presetService.GetPresetFilesAsync(); await SendJson(s, 200, p?.Select(x => x.Name).ToList() ?? new List<string>()); } catch (Exception ex) { await SendJson(s, 500, new { error = ex.Message }); } }

        private async Task WebSocketPushLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(_config.PushIntervalMs, ct); } catch (OperationCanceledException) { break; }
                if (_webSockets.IsEmpty) continue;
                var status = BuildStatus();
                var json = JsonSerializer.Serialize(status);
                var buf = Encoding.UTF8.GetBytes(json);
                var seg = new ArraySegment<byte>(buf);
                var dead = new List<string>();
                foreach (var kvp in _webSockets)
                {
                    try { if (kvp.Value.State == WebSocketState.Open) await kvp.Value.SendAsync(seg, WebSocketMessageType.Text, true, ct); else dead.Add(kvp.Key); }
                    catch { dead.Add(kvp.Key); }
                }
                foreach (var d in dead) _webSockets.TryRemove(d, out _);
            }
        }

        private string DetectLanIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (IsVirtualAdapter(ni)) continue;
                    foreach (var gw in ni.GetIPProperties().GatewayAddresses)
                    {
                        if (gw.Address.ToString() == "0.0.0.0") continue;
                        foreach (var ip in ni.GetIPProperties().UnicastAddresses)
                            if (ip.Address.AddressFamily == AddressFamily.InterNetwork) return ip.Address.ToString();
                    }
                }
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (IsVirtualAdapter(ni)) continue;
                    foreach (var ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var a = ip.Address.ToString();
                        if (a.StartsWith("192.168.") || a.StartsWith("172.") || a.StartsWith("10.")) return a;
                    }
                }
            }
            catch { }
            return null;
        }

        private static bool IsVirtualAdapter(NetworkInterface ni)
        {
            var d = ni.Description.ToLowerInvariant(); var n = ni.Name.ToLowerInvariant();
            return d.Contains("virtual") || d.Contains("hyper-v") || d.Contains("vmware") || d.Contains("virtualbox") || d.Contains("vpn") || d.Contains("tunnel") || d.Contains("loopback") || n.Contains("teredo") || n.Contains("isatap");
        }

        public bool IsLikelyHotspot()
        {
            return IsLikelyHotspotImpl(_boundIp ?? DetectLanIp());
        }

        private bool IsLikelyHotspotImpl(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            // Common mobile hotspot ranges
            if (ip.StartsWith("192.168.43.")) return true;   // Android default
            if (ip.StartsWith("172.20.10.")) return true;     // iPhone default
            // Check gateway for more patterns
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.ToString() == ip)
                        {
                            foreach (var gw in ni.GetIPProperties().GatewayAddresses)
                            {
                                var g = gw.Address.ToString();
                                if (g.StartsWith("192.168.43.") || g.StartsWith("172.20.10."))
                                    return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private void StartNetworkMonitor() { NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged; }
        private DateTime _lastNetChange = DateTime.MinValue;
        private readonly object _netLock = new object();

        private async void OnNetworkAddressChanged(object sender, EventArgs e)
        {
            lock (_netLock) { if ((DateTime.UtcNow - _lastNetChange).TotalSeconds < 3) return; _lastNetChange = DateTime.UtcNow; }
            await Task.Delay(2000);
            try
            {
                var newIp = DetectLanIp();
                if (newIp != null && newIp != _boundIp)
                {
                    StopInternal();
                    // Only auto-switch if the new IP is also a hotspot
                    if (IsLikelyHotspotImpl(newIp))
                    {
                        await Task.Delay(500);
                        _boundIp = newIp;
                        StartTcpListener(newIp);
                    }
                    else
                    {
                        _lastError = "Hotspot lost. Service stopped. Reconnect hotspot and click Start.";
                    }
                }
                else if (newIp == null && IsRunning)
                {
                    _lastError = "Hotspot lost. Service stopped.";
                    StopInternal();
                }
            }
            catch { }
        }

        private RemoteControlConfig LoadConfig()
        {
            var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "RemoteControl.json");
            try
            {
                if (!Directory.Exists(Path.GetDirectoryName(p))) Directory.CreateDirectory(Path.GetDirectoryName(p));
                if (File.Exists(p)) return JsonSerializer.Deserialize<RemoteControlConfig>(File.ReadAllText(p)) ?? new RemoteControlConfig();
                var c = new RemoteControlConfig();
                File.WriteAllText(p, JsonSerializer.Serialize(c, new JsonSerializerOptions { WriteIndented = true }));
                return c;
            }
            catch { return new RemoteControlConfig(); }
        }

        private static string EmbeddedHtml()
        {
            return @"
<!DOCTYPE html>
<html lang=""zh-CN"">
<head>
<meta charset=""UTF-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1,user-scalable=no,viewport-fit=cover"">
<title>RAM2000</title>
<style>
*,*::before,*::after{margin:0;padding:0;box-sizing:border-box}
body{
font-family:-apple-system,""SF Pro Text"",""SF Pro Display"",system-ui,sans-serif;
background:#000;color:#f5f5f7;min-height:100vh;min-height:100dvh;
-webkit-font-smoothing:antialiased;
display:flex;flex-direction:column;align-items:center;padding:16px 14px 32px
}
.page{width:100%;max-width:400px}

.header{text-align:center;padding:18px 0 12px}
.header .brand{font-size:10px;font-weight:600;letter-spacing:0.2em;text-transform:uppercase;color:#86868b}

.conn-row{display:flex;align-items:center;justify-content:center;gap:18px;margin-bottom:16px}
.conn{display:flex;align-items:center;gap:5px}
.conn-dot{width:6px;height:6px;border-radius:50%;background:#555;transition:background .3s}
.conn-dot.on{background:#34c759}
.conn-dot.warn{background:#ff9f0a}
.conn-text{font-size:11px;color:#86868b}
.status-dot{width:6px;height:6px;border-radius:50%;background:#555;display:inline-block}
.status-dot.on{background:#34c759}
.status-item{display:flex;align-items:center;gap:4px;font-size:11px;color:#86868b}

.tile{background:#1d1d1f;border-radius:16px;padding:16px;margin-bottom:12px}
.tile-label{font-size:11px;font-weight:600;text-transform:uppercase;letter-spacing:0.1em;color:#86868b;margin-bottom:12px}

.val-row{display:flex;align-items:center;justify-content:space-between;margin-bottom:10px}
.val-label{font-size:14px;font-weight:400;color:#a1a1a6}
.val-num{font-size:28px;font-weight:600;color:#f5f5f7;min-width:65px;text-align:right}
.val-unit{font-size:12px;color:#86868b;margin-left:2px}

.ch-grid{display:grid;grid-template-columns:1fr 1fr;gap:8px}
.ch-card{background:#272729;border-radius:12px;padding:16px 10px;text-align:center}
.ch-val{font-size:26px;font-weight:600;color:#f5f5f7}
.ch-label{font-size:10px;font-weight:500;color:#86868b;margin-top:4px;text-transform:uppercase;letter-spacing:0.1em}

.preset-row{display:flex;align-items:center;justify-content:space-between;padding-top:4px;border-top:1px solid #272729;margin-top:4px}
.preset-label{font-size:12px;color:#86868b}
.preset-name{font-size:13px;color:#f5f5f7;font-weight:500}

.btn-row{display:flex;gap:8px;margin-top:12px}
.btn{flex:1;min-height:48px;border:none;border-radius:9999px;font-size:15px;font-weight:500;cursor:pointer;color:#fff;text-align:center;-webkit-tap-highlight-color:transparent}
.btn:active{opacity:.85}
.btn:disabled{opacity:.35;cursor:not-allowed}
.btn-stop{background:#ff3b30;font-size:15px;font-weight:600}

.lock-notice{background:#1d1d1f;border-radius:12px;padding:24px 16px;text-align:center;margin-top:8px}
.lock-icon{font-size:32px;margin-bottom:8px}
.lock-text{font-size:13px;color:#86868b;line-height:1.5}

.footer{text-align:center;padding:14px 0 4px;font-size:10px;color:#444}
</style>
</head>
<body>
<div class=""page"">

<div class=""header""><div class=""brand"">RAM2000</div></div>

<div class=""conn-row"">
<div class=""conn""><div class=""conn-dot"" id=""connDot""></div><span class=""conn-text"" id=""connText"">connecting</span></div>
<div class=""status-item""><span class=""status-dot"" id=""dotMotor""></span>Motor</div>
<div class=""status-item""><span class=""status-dot"" id=""dotDaq""></span>DAQ</div>
</div>

<div class=""tile"">
<div class=""tile-label"">Realtime</div>
<div class=""val-row""><span class=""val-label"">Frequency</span><span><span class=""val-num"" id=""freqVal"">--</span><span class=""val-unit"">Hz</span></span></div>
<div class=""val-row""><span class=""val-label"">Intensity</span><span><span class=""val-num"" id=""intVal"">--</span></span></div>
<div class=""preset-row""><span class=""preset-label"">Preset</span><span class=""preset-name"" id=""presetName"">--</span></div>
</div>

<div class=""tile"">
<div class=""tile-label"">Sensors</div>
<canvas id=""waveCanvas"" width=""360"" height=""140"" style=""width:100%;height:auto;border-radius:10px;background:#000;display:block;margin-bottom:10px""></canvas>
<div class=""ch-grid"">
<div class=""ch-card""><div class=""ch-val"" id=""ch1"">--</div><div class=""ch-label"">CH1 Accel</div></div>
<div class=""ch-card""><div class=""ch-val"" id=""ch4"">--</div><div class=""ch-label"">CH4 Temp</div></div>
</div>
</div>

<!-- Lock notice when on index page -->
<div id=""lockNotice"" class=""lock-notice"">
<div class=""lock-icon"">🔒</div>
<div class=""lock-text"">Enter any operation page<br>on the local PC to unlock Stop.</div>
</div>

<!-- Stop button - shown when authorized -->
<div class=""btn-row"" id=""stopRow"" style=""display:none"">
<button class=""btn btn-stop"" id=""btnStop"">Stop</button>
</div>

<div class=""footer"">RAM2000 Remote</div>
</div>

<script>
var ws,rt,bo=1000,canControl=false;

function cn(){
if(ws&&ws.readyState===WebSocket.OPEN)return;
var p=location.protocol==='https:'?'wss:':'ws:';
ws=new WebSocket(p+'//'+location.host+'/ws');
ws.onopen=function(){bo=1000;g('connText').textContent='Connected';g('connDot').classList.add('on');};
ws.onmessage=function(e){try{up(JSON.parse(e.data));}catch(ex){}};
ws.onclose=function(){g('connText').textContent='Disconnected';g('connDot').classList.remove('on');rc();};
ws.onerror=function(){ws.close();};
}
function rc(){clearTimeout(rt);rt=setTimeout(function(){bo=Math.min(bo*1.5,15000);cn();},bo);}
function g(id){return document.getElementById(id);}

function up(s){
g('freqVal').textContent=s.Frequency.toFixed(1);
g('intVal').textContent=s.Intensity.toFixed(1);
g('ch1').textContent=s.Ch1Value.toFixed(2);
g('ch4').textContent=s.Ch4Value.toFixed(2);
g('presetName').textContent=s.CurrentPresetName||'--';

var dm=g('dotMotor');
if(s.IsMotorRunning)dm.className='status-dot on';
else if(s.IsMotorConnected)dm.className='status-dot warn';
else dm.className='status-dot';
g('dotDaq').className=s.IsDataAcquisitionRunning?'status-dot on':'status-dot';

if(s.CanControl!==canControl){
canControl=s.CanControl;
g('lockNotice').style.display=canControl?'none':'block';
g('stopRow').style.display=canControl?'flex':'none';
}
}

function api(m,p){return fetch(p,{method:m}).then(function(r){return r.json();}).catch(function(){return{ok:false}});}
g('btnStop').onclick=function(){api('POST','/api/motor/stop');};

// --- Waveform (last 15s of CH1 Accel) ---
var wfBuf=[],wfMax=15;
var wfCanvas=g('waveCanvas'),wfCtx=wfCanvas.getContext('2d');
// HiDPI
var dpr=window.devicePixelRatio||1;
wfCanvas.width=360*dpr;wfCanvas.height=140*dpr;
wfCanvas.style.width='100%';wfCanvas.style.height='auto';
wfCtx.scale(dpr,dpr);

function drawWave(){
var W=360,H=140,ctx=wfCtx;
ctx.save();ctx.setTransform(dpr,0,0,dpr,0,0);
ctx.clearRect(0,0,W,H);

// Grid lines
ctx.strokeStyle='#222';ctx.lineWidth=0.5;
for(var i=0;i<=4;i++){var gy=20+(H-30)*i/4;ctx.beginPath();ctx.moveTo(30,gy);ctx.lineTo(W-10,gy);ctx.stroke();}

if(wfBuf.length<2){ctx.restore();return;}

// Y range
var min=wfBuf[0].v,max=wfBuf[0].v;
for(var i=1;i<wfBuf.length;i++){if(wfBuf[i].v<min)min=wfBuf[i].v;if(wfBuf[i].v>max)max=wfBuf[i].v;}
if(max-min<0.3){var mid=(max+min)/2;min=mid-1;max=mid+1;}
var pad=(max-min)*0.2;min-=pad;max+=pad;if(min<0)min=0;

var pw=W-40,ph=H-40,ox=30,oy=H-20,now=Date.now()/1000;

// Y labels
ctx.fillStyle='#666';ctx.font='9px -apple-system,sans-serif';ctx.textAlign='right';
ctx.fillText(max.toFixed(1),27,22);ctx.fillText(((max+min)/2).toFixed(1),27,H/2+3);ctx.fillText(min.toFixed(1),27,H-10);

// X time markers
ctx.fillStyle='#444';ctx.textAlign='center';ctx.font='8px -apple-system,sans-serif';
ctx.fillText('-15s',ox,oy+12);ctx.fillText('-10s',ox+pw/3,oy+12);ctx.fillText('-5s',ox+pw*2/3,oy+12);ctx.fillText('now',ox+pw,oy+12);

// Waveform line
ctx.strokeStyle='#2997ff';ctx.lineWidth=1.8;ctx.beginPath();
for(var i=0;i<wfBuf.length;i++){
var x=ox+(wfBuf[i].t-(now-wfMax))*pw/wfMax;
var y=oy-(wfBuf[i].v-min)/(max-min)*ph;
if(x>=ox){if(i===0||wfBuf[i-1].t<now-wfMax)ctx.moveTo(x,y);else ctx.lineTo(x,y);}
}
ctx.stroke();

// Latest dot
var lx=ox+(wfBuf[wfBuf.length-1].t-(now-wfMax))*pw/wfMax;
var ly=oy-(wfBuf[wfBuf.length-1].v-min)/(max-min)*ph;
ctx.fillStyle='#2997ff';ctx.beginPath();ctx.arc(lx,ly,3.5,0,Math.PI*2);ctx.fill();

// Hover value label
ctx.fillStyle='#f5f5f7';ctx.font='bold 11px -apple-system,sans-serif';ctx.textAlign='left';
ctx.fillText(wfBuf[wfBuf.length-1].v.toFixed(2)+'g',lx+8,ly-4);

ctx.restore();
}

// Hook into existing up() after it's defined
setTimeout(function(){
var _upOrig=up;
up=function(s){
_upOrig(s);
wfBuf.push({t:Date.now()/1000,v:s.Ch1Value});
var cutoff=Date.now()/1000-wfMax;
while(wfBuf.length>0&&wfBuf[0].t<cutoff)wfBuf.shift();
if(wfBuf.length>0)drawWave();
};
},100);


cn();
</script>
</body>
</html>
`";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            Stop();
            _cts?.Dispose();
        }
    }
}