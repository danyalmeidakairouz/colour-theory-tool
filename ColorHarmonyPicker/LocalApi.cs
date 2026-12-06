using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ColorHarmonyPicker;

/// <summary>
/// Tiny localhost HTTP API so tools (the Colour Theory MCP server) can read and drive the app.
///   GET  /health  → liveness
///   GET  /state   → current colour, light, harmony palette and shading ramp
///   POST /update  → { color?, light?, harmony?, tab?, editing?, format? }, returns the new state
/// Only "localhost" Host headers are accepted (http.sys rejects others, which blocks DNS rebinding), requests must
/// carry the X-Colour-Theory header, and requests with an Origin header (browsers) are refused.
/// </summary>
public sealed class LocalApi : IDisposable
{
    private const int MaxBodyBytes = 64 * 1024;

    private readonly HttpListener _listener = new();
    private readonly MainWindow _window;

    public LocalApi(MainWindow window) => _window = window;

    public int Port { get; } = ApiModel.Port;

    /// <summary>Starts listening; returns false if the port is taken (e.g. a second instance).</summary>
    public bool TryStart()
    {
        _listener.Prefixes.Add($"http://localhost:{Port}/");
        try
        {
            _listener.Start();
        }
        catch (HttpListenerException)
        {
            return false;
        }
        _ = Task.Run(AcceptLoop);
        return true;
    }

    private async Task AcceptLoop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return; // listener stopped
            }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        var request = ctx.Request;
        try
        {
            // http.sys already rejects foreign Host headers for a "localhost" prefix; checked again as defence in
            // depth against DNS rebinding (a rebound page is same-origin and sends no Origin on GET).
            string host = request.Url?.Host ?? "";
            if (host is not ("localhost" or "127.0.0.1" or "[::1]" or "::1"))
            {
                await WriteAsync(ctx, 403, new { error = "Only localhost requests are accepted." });
                return;
            }
            if (!string.IsNullOrEmpty(request.Headers["Origin"]) || request.Headers[ApiModel.ClientHeader] != "1")
            {
                await WriteAsync(ctx, 403, new { error = $"Requests must come from a local tool and send '{ApiModel.ClientHeader}: 1'." });
                return;
            }

            string path = request.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";
            switch (request.HttpMethod, path)
            {
                case ("GET", "/health"):
                    await WriteAsync(ctx, 200, new { app = "Colour Theory", ok = true });
                    break;

                case ("GET", "/state"):
                    await WriteAsync(ctx, 200, await _window.Dispatcher.InvokeAsync(_window.GetApiState));
                    break;

                case ("POST", "/update"):
                    var update = await ReadUpdateAsync(request);
                    if (update == null)
                    {
                        await WriteAsync(ctx, 400, new { error = "Body must be a JSON object like {\"color\": \"#1A8C9E\"}." });
                        break;
                    }
                    var (error, state) = await _window.Dispatcher.InvokeAsync(() => _window.ApplyApiUpdate(update));
                    await WriteAsync(ctx, error == null ? 200 : 400, error == null && state != null ? state : new { error });
                    break;

                default:
                    await WriteAsync(ctx, 404, new { error = "Unknown endpoint. Use GET /state, GET /health or POST /update." });
                    break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            try { await WriteAsync(ctx, 500, new { error = ex.Message }); } catch { /* client went away */ }
        }
    }

    private static async Task<ApiModel.AppUpdate?> ReadUpdateAsync(HttpListenerRequest request)
    {
        if (request.ContentLength64 > MaxBodyBytes) return null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)); // don't let a stalled client hang a request
        using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
        var buffer = new char[MaxBodyBytes + 1];
        int read;
        try
        {
            read = await reader.ReadBlockAsync(buffer.AsMemory(), timeout.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        if (read > MaxBodyBytes) return null;
        try
        {
            return JsonSerializer.Deserialize<ApiModel.AppUpdate>(new string(buffer, 0, read), ApiModel.Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task WriteAsync(HttpListenerContext ctx, int status, object body)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(body, ApiModel.Json);
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }

    public void Dispose()
    {
        try { _listener.Close(); } catch (ObjectDisposedException) { }
    }
}
