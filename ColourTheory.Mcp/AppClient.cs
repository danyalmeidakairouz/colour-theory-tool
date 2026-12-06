using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ColorHarmonyPicker;
using ModelContextProtocol;

namespace ColourTheory.Mcp;

/// <summary>Talks to the running Colour Theory app over its localhost API.</summary>
internal static class AppClient
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri($"http://localhost:{ApiModel.Port}/"),
            Timeout = TimeSpan.FromSeconds(5),
        };
        client.DefaultRequestHeaders.Add(ApiModel.ClientHeader, "1");
        return client;
    }

    private enum AppStatus { Running, NotRunning, Busy, PortTakenByOther }

    private static async Task<AppStatus> ProbeAsync(CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync("health", ct);
            if (!response.IsSuccessStatusCode) return AppStatus.PortTakenByOther;
            string body = await response.Content.ReadAsStringAsync(ct);
            try
            {
                using var doc = JsonDocument.Parse(body);
                return doc.RootElement.TryGetProperty("app", out var app) && app.GetString() == "Colour Theory"
                    ? AppStatus.Running
                    : AppStatus.PortTakenByOther;
            }
            catch (JsonException)
            {
                return AppStatus.PortTakenByOther;
            }
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return AppStatus.Busy; // something accepted the connection but didn't answer in time
        }
        catch (HttpRequestException)
        {
            return AppStatus.NotRunning; // connection refused
        }
    }

    public static Task<string> GetStateAsync(CancellationToken ct) => SendAsync(HttpMethod.Get, "state", null, ct);

    public static Task<string> UpdateAsync(ApiModel.AppUpdate update, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "update", JsonSerializer.Serialize(update, ApiModel.Json), ct);

    private static async Task<string> SendAsync(HttpMethod method, string path, string? json, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new McpException(
                "The Colour Theory app didn't answer within 5 seconds (it may be busy). An update may still be applied; " +
                "call app_get_state to check before retrying.");
        }
        catch (HttpRequestException)
        {
            throw new McpException(
                $"The Colour Theory app isn't reachable on localhost:{ApiModel.Port}. Call app_open to start it.");
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode) return body;
            string message = body;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out var e)) message = e.GetString() ?? body;
            }
            catch (JsonException) { }
            throw new McpException($"Colour Theory app rejected the request: {message}");
        }
    }

    /// <summary>Starts the app if it isn't running and waits for its API to come up.</summary>
    public static async Task<string> OpenAsync(CancellationToken ct)
    {
        switch (await ProbeAsync(ct))
        {
            case AppStatus.Running:
                return "Colour Theory is already running.";
            case AppStatus.Busy:
                throw new McpException("Colour Theory seems to be running but isn't responding; not starting a second copy.");
            case AppStatus.PortTakenByOther:
                throw new McpException(
                    $"Another program is using port {ApiModel.Port}. Close it, or set COLOUR_THEORY_PORT for both the app and this MCP server.");
        }

        string exe = FindExe();
        using (var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) }))
        {
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(250, ct);
                if (await ProbeAsync(ct) == AppStatus.Running) return $"Started Colour Theory ({exe}).";
                if (process is { HasExited: true })
                    throw new McpException($"Colour Theory exited right after starting (exit code {process.ExitCode}).");
            }
        }
        throw new McpException("Colour Theory was started but its local API didn't respond within 10 seconds.");
    }

    private static string FindExe()
    {
        string? configured = Environment.GetEnvironmentVariable("COLOUR_THEORY_EXE");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return File.Exists(configured)
                ? configured
                : throw new McpException($"COLOUR_THEORY_EXE points to '{configured}', which doesn't exist. Rebuild the app or fix the path.");
        }

        // Shared/published layout: both exes in the same folder.
        string sibling = Path.Combine(AppContext.BaseDirectory, "ColourTheory.exe");
        if (File.Exists(sibling)) return sibling;

        // Default layout: <repo>/ColourTheory.Mcp/bin/<cfg>/<tfm>/ next to <repo>/ColorHarmonyPicker/bin/<cfg>/<tfm>/
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int up = 0; up < 6 && dir != null; up++, dir = dir.Parent)
        {
            var appBin = Path.Combine(dir.FullName, "ColorHarmonyPicker", "bin");
            if (!Directory.Exists(appBin)) continue;
            string? newest = Directory.EnumerateFiles(appBin, "ColourTheory.exe", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc) // most recent build, Debug or Release
                .FirstOrDefault();
            if (newest != null) return newest;
        }
        throw new McpException(
            "Couldn't find ColourTheory.exe. Set the COLOUR_THEORY_EXE environment variable for this MCP server to its full path.");
    }
}
