using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CodexModelManager.Backend
{
    /// <summary>Gateway settings persisted next to the provider mapping.</summary>
    internal sealed class GatewaySettings
    {
        public const int MinTimeoutSeconds = 10;
        public const int MaxTimeoutSeconds = 600;
        public const int DefaultTimeoutSeconds = 180;

        public bool Enabled { get; set; }
        public int Port { get; set; } = 8790;
        public bool AutoStart { get; set; }
        public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;
    }

    /// <summary>Snapshot of the gateway for the UI.</summary>
    public sealed class GatewayState
    {
        public bool Enabled { get; set; }
        public int Port { get; set; } = 8790;
        public bool Running { get; set; }
        public bool AutoStart { get; set; }
        public int TimeoutSeconds { get; set; } = GatewaySettings.DefaultTimeoutSeconds;
        public string BaseUrl { get; set; } = "";
        public string Error { get; set; }
    }

    internal sealed class GatewayTarget
    {
        public string ProviderId { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        public string Token { get; set; }
    }

    internal sealed class GatewayModelInfo
    {
        public string Slug { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string ProviderId { get; set; } = "";
    }

    /// <summary>
    /// Minimal OpenAI-compatible router: one endpoint that dispatches each request to the
    /// provider that owns the requested model, so Codex can switch vendors inside a conversation.
    /// </summary>
    internal sealed class GatewayServer : IDisposable
    {
        private const string GatewayHeader = "X-Codex-Gateway";

        private readonly Func<string, GatewayTarget> _resolve;
        private readonly Func<IList<GatewayModelInfo>> _models;
        private readonly Action<string> _log;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> _gates =
            new System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.Ordinal);

        private const int GateTimeoutSeconds = 45;
        private const int MaxQueueRetrySeconds = 8;

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        public GatewayServer(
            Func<string, GatewayTarget> resolve,
            Func<IList<GatewayModelInfo>> models,
            Action<string> log)
        {
            _resolve = resolve;
            _models = models;
            _log = log ?? (_ => { });
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 64;
            ServicePointManager.Expect100Continue = false;
        }

        public int Port { get; private set; }

        public int TimeoutSeconds { get; set; } = GatewaySettings.DefaultTimeoutSeconds;

        public string Error { get; private set; }

        public bool Running
        {
            get { return _running; }
        }

        public bool Start(int port)
        {
            Stop();
            Error = null;
            Port = port;
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                _listener = listener;
                _running = true;
                _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "codex-gateway" };
                _acceptThread.Start();
                _log("gateway started on 127.0.0.1:" + port);
                return true;
            }
            catch (SocketException exception)
            {
                _running = false;
                var inUse = exception.SocketErrorCode == SocketError.AddressAlreadyInUse;
                Error = inUse
                    ? "端口 " + port + " 已被占用"
                    : "无法监听端口 " + port + "：" + exception.Message;
                return false;
            }
            catch (Exception exception)
            {
                _running = false;
                Error = "无法启动网关：" + exception.Message;
                return false;
            }
        }

        public void Stop()
        {
            _running = false;
            var listener = _listener;
            _listener = null;
            if (listener != null)
            {
                try
                {
                    listener.Stop();
                }
                catch
                {
                    // Listener shutdown is best-effort.
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (!_running) return;
                    continue;
                }
                var captured = client;
                ThreadPool.QueueUserWorkItem(_ => HandleClient(captured));
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.NoDelay = true;
                using (client)
                using (var stream = client.GetStream())
                {
                    stream.ReadTimeout = 600000;
                    stream.WriteTimeout = 600000;
                    var reader = new RequestReader(stream);
                    var requestLine = reader.ReadLine();
                    if (string.IsNullOrEmpty(requestLine)) return;
                    var parts = requestLine.Split(' ');
                    if (parts.Length < 2) return;
                    var method = parts[0].ToUpperInvariant();
                    var path = parts[1];
                    var query = "";
                    var mark = path.IndexOf('?');
                    if (mark >= 0)
                    {
                        query = path.Substring(mark);
                        path = path.Substring(0, mark);
                    }
                    var headers = reader.ReadHeaders();
                    if (headers.ContainsKey("expect") && headers["expect"].IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Write(stream, "HTTP/1.1 100 Continue\r\n\r\n");
                    }
                    var body = reader.ReadBody(headers);
                    Route(stream, method, path, query, headers, body);
                }
            }
            catch (Exception exception)
            {
                _log("client error: " + exception.Message);
            }
        }

        private void Route(NetworkStream stream, string method, string path, string query, IDictionary<string, string> headers, byte[] body)
        {
            var route = (path ?? "").TrimEnd('/');
            if (route.Length == 0) route = "/";

            if (method == "OPTIONS")
            {
                WriteJson(stream, 204, new JObject());
                return;
            }
            if (method == "GET" && (route == "/" || route == "/v1" || route == "/health"))
            {
                WriteJson(stream, 200, new JObject
                {
                    ["service"] = "Codex 模型管理 · 统一网关",
                    ["version"] = "1.0",
                    ["base_url"] = BaseUrl(),
                    ["endpoints"] = new JArray("/v1/models", "/v1/responses"),
                });
                return;
            }
            if (method == "GET" && (route == "/v1/models" || route == "/models"))
            {
                var list = new JArray();
                foreach (var model in _models())
                {
                    list.Add(new JObject
                    {
                        ["id"] = model.Slug,
                        ["object"] = "model",
                        ["owned_by"] = model.ProviderId,
                        ["display_name"] = model.DisplayName,
                    });
                }
                WriteJson(stream, 200, new JObject { ["object"] = "list", ["data"] = list });
                return;
            }
            if (method == "POST" && (route == "/v1/responses" || route == "/responses"))
            {
                Forward(stream, headers, body);
                return;
            }
            WriteError(stream, 404, "not found: " + path + query);
        }

        private void Forward(NetworkStream stream, IDictionary<string, string> headers, byte[] body)
        {
            string model;
            try
            {
                var parsed = JObject.Parse(Encoding.UTF8.GetString(body ?? new byte[0]));
                model = parsed["model"] == null ? "" : parsed["model"].ToString().Trim();
            }
            catch (Exception exception)
            {
                WriteError(stream, 400, "invalid request body: " + exception.Message);
                return;
            }
            if (model.Length == 0)
            {
                WriteError(stream, 400, "model is required");
                return;
            }

            var target = _resolve(model);
            if (target == null || string.IsNullOrEmpty(target.BaseUrl))
            {
                WriteError(stream, 404, "unknown model: " + model);
                return;
            }

            // Trial plans often allow a single in-flight generation per account, so requests to the
            // same provider are queued here instead of being rejected upstream.
            var gate = _gates.GetOrAdd(target.ProviderId, _ => new SemaphoreSlim(1, 1));
            if (!gate.Wait(TimeSpan.FromSeconds(GateTimeoutSeconds)))
            {
                WriteError(stream, 429, "网关排队超时：服务商 " + target.ProviderId + " 仍有请求在执行");
                return;
            }
            try
            {
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var retry = ForwardOnce(stream, headers, body, model, target);
                    if (retry <= 0) return;
                    _log("queue: model=" + model + " retry in " + retry + "s");
                    Thread.Sleep(TimeSpan.FromSeconds(retry));
                }
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>Sends one attempt upstream. Returns 0 when the response was handled,
        /// or the number of seconds to wait before a queue retry.</summary>
        private int ForwardOnce(NetworkStream stream, IDictionary<string, string> headers, byte[] body, string model, GatewayTarget target)
        {
            var url = target.BaseUrl.TrimEnd('/') + "/responses";
            HttpWebRequest request;
            try
            {
                request = (HttpWebRequest)WebRequest.Create(url);
            }
            catch (Exception exception)
            {
                WriteError(stream, 502, "bad upstream url: " + exception.Message);
                return 0;
            }
            request.Method = "POST";
            request.ContentType = Header(headers, "content-type") ?? "application/json";
            request.Accept = Header(headers, "accept") ?? "text/event-stream";
            request.AllowReadStreamBuffering = false;
            var timeoutSeconds = TimeoutSeconds >= GatewaySettings.MinTimeoutSeconds && TimeoutSeconds <= GatewaySettings.MaxTimeoutSeconds
                ? TimeoutSeconds
                : GatewaySettings.DefaultTimeoutSeconds;
            var timeoutMs = timeoutSeconds * 1000;
            request.Timeout = timeoutMs;
            // A silent upstream must not hold the provider gate forever.
            request.ReadWriteTimeout = timeoutMs;
            request.KeepAlive = false;
            ForwardClientHeaders(request, headers);
            if (!string.IsNullOrEmpty(target.Token))
            {
                request.Headers["Authorization"] = "Bearer " + target.Token;
            }

            try
            {
                request.ContentLength = body.Length;
                using (var upstreamRequest = request.GetRequestStream())
                {
                    upstreamRequest.Write(body, 0, body.Length);
                }
            }
            catch (Exception exception)
            {
                WriteError(stream, 502, "upstream request failed: " + exception.Message);
                return 0;
            }

            HttpWebResponse response = null;
            try
            {
                response = (HttpWebResponse)request.GetResponse();
            }
            catch (WebException exception)
            {
                response = exception.Response as HttpWebResponse;
                if (response == null)
                {
                    WriteError(stream, 502, "upstream unreachable: " + exception.Message);
                    return 0;
                }
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                var payload = response.GetResponseStream();
                if (status < 200 || status >= 300)
                {
                    var text = ReadAll(payload, 65536);
                    var retry = QueueRetrySeconds(Encoding.UTF8.GetString(text));
                    if (retry > 0) return retry;
                    _log("upstream " + status + " model=" + model + " provider=" + target.ProviderId);
                    WriteUpstreamError(stream, status, response.StatusDescription, response.ContentType, text);
                    return 0;
                }

                var headerBuilder = new StringBuilder();
                headerBuilder.Append("HTTP/1.1 ").Append(status).Append(' ').Append(response.StatusDescription).Append("\r\n");
                headerBuilder.Append("Content-Type: ").Append(response.ContentType ?? "text/event-stream; charset=utf-8").Append("\r\n");
                headerBuilder.Append("Cache-Control: no-cache\r\n");
                headerBuilder.Append("Transfer-Encoding: chunked\r\n");
                headerBuilder.Append(GatewayHeader).Append(": 1\r\n");
                headerBuilder.Append("Access-Control-Allow-Origin: *\r\n");
                headerBuilder.Append("Connection: close\r\n\r\n");
                var headerBytes = Encoding.ASCII.GetBytes(headerBuilder.ToString());
                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Flush();

                var buffer = new byte[16384];
                var started = DateTime.UtcNow;
                try
                {
                    while (true)
                    {
                        var read = payload.Read(buffer, 0, buffer.Length);
                        if (read <= 0) break;
                        var size = Encoding.ASCII.GetBytes(read.ToString("x", CultureInfo.InvariantCulture) + "\r\n");
                        stream.Write(size, 0, size.Length);
                        stream.Write(buffer, 0, read);
                        stream.Write(new byte[] { 13, 10 }, 0, 2);
                        stream.Flush();
                    }
                }
                catch (Exception exception)
                {
                    _log("stream interrupted model=" + model + " after " +
                         (int)(DateTime.UtcNow - started).TotalSeconds + "s: " + exception.Message);
                    WriteUpstreamFailure(stream, model, exception);
                }
                var end = Encoding.ASCII.GetBytes("0\r\n\r\n");
                stream.Write(end, 0, end.Length);
                stream.Flush();
            }
            return 0;
        }

        private static readonly HashSet<string> SkippedRequestHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Host", "Connection", "Keep-Alive", "Proxy-Connection", "Transfer-Encoding",
            "Content-Length", "Content-Type", "Content-Encoding", "Accept", "Accept-Encoding",
            "Expect", "Upgrade", "TE", "Trailer", "Proxy-Authenticate", "Proxy-Authorization",
            "Authorization", "Cookie", "Set-Cookie", "User-Agent", "Referer",
        };

        /// <summary>
        /// Passes Codex's own identifying headers through unchanged so upstream providers
        /// still see the official client instead of this gateway.
        /// </summary>
        private static void ForwardClientHeaders(HttpWebRequest request, IDictionary<string, string> headers)
        {
            var userAgent = Header(headers, "user-agent");
            request.UserAgent = string.IsNullOrEmpty(userAgent) ? "codex_cli_rs" : userAgent;
            var hasOriginator = false;
            foreach (var pair in headers)
            {
                if (SkippedRequestHeaders.Contains(pair.Key)) continue;
                if (string.IsNullOrEmpty(pair.Value)) continue;
                if (string.Equals(pair.Key, "originator", StringComparison.OrdinalIgnoreCase)) hasOriginator = true;
                try
                {
                    request.Headers[pair.Key] = pair.Value;
                }
                catch (ArgumentException)
                {
                    // Some headers are restricted by HttpWebRequest; keep forwarding the rest.
                }
            }
            if (!hasOriginator)
            {
                try
                {
                    request.Headers["originator"] = "codex_cli_rs";
                }
                catch (ArgumentException)
                {
                    // Best-effort fallback only.
                }
            }
        }

        /// <summary>Seconds to wait when the upstream reported a queue, otherwise 0.
        /// A long queue is reported to the client right away instead of hiding it behind a silent wait.</summary>
        private static int QueueRetrySeconds(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("RESOURCE_LIMIT", StringComparison.Ordinal) < 0) return 0;
            var match = System.Text.RegularExpressions.Regex.Match(text, "retryAfterSeconds\\\\?\"?:\\s*(\\d+)");
            if (!match.Success) return 0;
            int parsed;
            if (!int.TryParse(match.Groups[1].Value, out parsed)) return 0;
            return parsed > 0 && parsed <= MaxQueueRetrySeconds ? parsed : 0;
        }

        private void WriteUpstreamError(NetworkStream stream, int status, string reason, string contentType, byte[] text)
        {
            var builder = new StringBuilder();
            builder.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
            builder.Append("Content-Type: ").Append(contentType ?? "application/json").Append("\r\n");
            builder.Append("Content-Length: ").Append(text.Length).Append("\r\n");
            builder.Append(GatewayHeader).Append(": 1\r\n");
            builder.Append("Access-Control-Allow-Origin: *\r\n");
            builder.Append("Connection: close\r\n\r\n");
            var head = Encoding.ASCII.GetBytes(builder.ToString());
            stream.Write(head, 0, head.Length);
            stream.Write(text, 0, text.Length);
            stream.Flush();
        }

        /// <summary>Reports a stalled or broken upstream inside an already-open SSE stream.</summary>
        private void WriteUpstreamFailure(NetworkStream stream, string model, Exception exception)
        {
            try
            {
                var payload = new JObject
                {
                    ["type"] = "response.failed",
                    ["response"] = new JObject
                    {
                        ["status"] = "failed",
                        ["model"] = model,
                        ["error"] = new JObject
                        {
                            ["code"] = "upstream_stalled",
                            ["message"] = "上游长时间没有输出，已中断：" + exception.Message,
                        },
                    },
                };
                var text = Encoding.UTF8.GetBytes(
                    "event: response.failed\ndata: " + payload.ToString(Formatting.None) + "\n\n");
                var size = Encoding.ASCII.GetBytes(text.Length.ToString("x", CultureInfo.InvariantCulture) + "\r\n");
                stream.Write(size, 0, size.Length);
                stream.Write(text, 0, text.Length);
                stream.Write(new byte[] { 13, 10 }, 0, 2);
                stream.Flush();
            }
            catch
            {
                // The client may already be gone.
            }
        }

        private string BaseUrl()
        {
            return "http://127.0.0.1:" + Port + "/v1";
        }

        private static string Header(IDictionary<string, string> headers, string name)
        {
            string value;
            return headers.TryGetValue(name, out value) ? value : null;
        }

        private static byte[] ReadAll(Stream stream, int limit)
        {
            using (var memory = new MemoryStream())
            {
                var buffer = new byte[8192];
                int read;
                while (memory.Length < limit && (read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    memory.Write(buffer, 0, read);
                }
                return memory.ToArray();
            }
        }

        private static void Write(NetworkStream stream, string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static void WriteJson(NetworkStream stream, int status, JObject payload)
        {
            var body = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            var builder = new StringBuilder();
            builder.Append("HTTP/1.1 ").Append(status).Append(status == 204 ? " No Content" : " OK").Append("\r\n");
            builder.Append("Content-Type: application/json; charset=utf-8\r\n");
            builder.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            builder.Append(GatewayHeader).Append(": 1\r\n");
            builder.Append("Access-Control-Allow-Origin: *\r\n");
            builder.Append("Connection: close\r\n\r\n");
            var head = Encoding.ASCII.GetBytes(builder.ToString());
            stream.Write(head, 0, head.Length);
            if (status != 204) stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static void WriteError(NetworkStream stream, int status, string message)
        {
            var payload = new JObject
            {
                ["error"] = new JObject
                {
                    ["message"] = message,
                    ["type"] = "gateway_error",
                    ["code"] = status,
                },
            };
            WriteJson(stream, status, payload);
        }

        /// <summary>Small buffered HTTP request reader.</summary>
        private sealed class RequestReader
        {
            private readonly Stream _stream;
            private readonly byte[] _buffer = new byte[8192];
            private int _offset;
            private int _length;

            public RequestReader(Stream stream)
            {
                _stream = stream;
            }

            public string ReadLine()
            {
                var bytes = new List<byte>();
                while (true)
                {
                    var value = ReadByte();
                    if (value < 0) return bytes.Count > 0 ? Encoding.ASCII.GetString(bytes.ToArray()) : null;
                    if (value == 10)
                    {
                        if (bytes.Count > 0 && bytes[bytes.Count - 1] == 13) bytes.RemoveAt(bytes.Count - 1);
                        return Encoding.ASCII.GetString(bytes.ToArray());
                    }
                    bytes.Add((byte)value);
                    if (bytes.Count > 16384) throw new IOException("header line too long");
                }
            }

            public IDictionary<string, string> ReadHeaders()
            {
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                while (true)
                {
                    var line = ReadLine();
                    if (string.IsNullOrEmpty(line)) return headers;
                    var colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
                }
            }

            public byte[] ReadBody(IDictionary<string, string> headers)
            {
                string transfer;
                if (headers.TryGetValue("Transfer-Encoding", out transfer)
                    && transfer.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadChunked();
                }
                string lengthText;
                if (!headers.TryGetValue("Content-Length", out lengthText)) return new byte[0];
                int length;
                if (!int.TryParse(lengthText, out length) || length <= 0) return new byte[0];
                return ReadExactly(length);
            }

            private byte[] ReadChunked()
            {
                using (var memory = new MemoryStream())
                {
                    while (true)
                    {
                        var line = ReadLine();
                        if (string.IsNullOrEmpty(line)) break;
                        var semicolon = line.IndexOf(';');
                        if (semicolon >= 0) line = line.Substring(0, semicolon);
                        int size;
                        if (!int.TryParse(line.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size)) break;
                        if (size == 0)
                        {
                            ReadLine();
                            break;
                        }
                        memory.Write(ReadExactly(size), 0, size);
                        ReadLine();
                    }
                    return memory.ToArray();
                }
            }

            private byte[] ReadExactly(int count)
            {
                var result = new byte[count];
                var written = 0;
                while (written < count)
                {
                    if (_offset >= _length && !Fill()) throw new IOException("unexpected end of request body");
                    var available = Math.Min(_length - _offset, count - written);
                    Buffer.BlockCopy(_buffer, _offset, result, written, available);
                    _offset += available;
                    written += available;
                }
                return result;
            }

            private int ReadByte()
            {
                if (_offset >= _length && !Fill()) return -1;
                return _buffer[_offset++];
            }

            private bool Fill()
            {
                _length = _stream.Read(_buffer, 0, _buffer.Length);
                _offset = 0;
                return _length > 0;
            }
        }
    }

    /// <summary>HKCU Run entry used by "--gateway-only".</summary>
    internal static class GatewayAutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "CodexModelManagerGateway";

        public static void Apply(bool enabled)
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) return;
                if (enabled)
                {
                    var exe = System.Reflection.Assembly.GetEntryAssembly() != null
                        ? System.Reflection.Assembly.GetEntryAssembly().Location
                        : System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                    key.SetValue(ValueName, "\"" + exe + "\" --gateway-only");
                }
                else if (key.GetValue(ValueName) != null)
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}