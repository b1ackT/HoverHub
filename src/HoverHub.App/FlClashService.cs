using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class FlClashService : IDisposable
{
    private readonly HttpClient http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    private readonly string configFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "com.follow", "clash", "config.yaml");
    internal string Endpoint { get; private set; } = "";
    private string secret = "";
    private string mode = "rule";

    private bool ReadConnection()
    {
        Endpoint = ""; secret = ""; mode = "rule";
        if (!File.Exists(configFile)) return false;
        foreach (string line in File.ReadLines(configFile))
        {
            string? Value(string key)
            {
                if (!line.StartsWith(key + ":", StringComparison.Ordinal)) return null;
                string value = line[(key.Length + 1)..].Trim();
                if (value.StartsWith('"')) { try { return JsonSerializer.Deserialize<string>(value) ?? ""; } catch (JsonException) { return ""; } }
                return value.Trim('\'');
            }
            if (Value("external-controller") is { } controller) Endpoint = controller;
            if (Value("secret") is { } token) secret = token;
            if (Value("mode") is { } selectedMode) mode = selectedMode;
        }
        if (Endpoint.Length == 0) return false;
        if (!Endpoint.Contains("://", StringComparison.Ordinal)) Endpoint = "http://" + Endpoint;
        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !uri.IsLoopback || uri.UserInfo.Length != 0) { Endpoint = ""; return false; }
        return true;
    }
    private async Task<JsonDocument?> GetAsync(string path, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint.TrimEnd('/') + path);
        if (secret.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await http.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
    }
    internal async Task<ClashHudState> ReadAsync(string group, CancellationToken token)
    {
        try
        {
            if (!ReadConnection()) return new("controller_disabled");
            using var json = await GetAsync("/proxies", token);
            return json == null ? new("unauthorized") : ClashHud.Parse(json.RootElement, group, mode);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new("timeout"); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or UnauthorizedAccessException) { return new("unavailable"); }
    }
    internal async Task<int?> TestDelayAsync(string node, CancellationToken token)
    {
        if (!ReadConnection()) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(7));
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint.TrimEnd('/') + "/proxies/" + Uri.EscapeDataString(node) + "/delay?timeout=5000&url=" + Uri.EscapeDataString("https://www.gstatic.com/generate_204"));
        if (secret.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(7) };
        using var response = await client.SendAsync(request, timeout.Token); response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token));
        return json.RootElement.TryGetProperty("delay", out var delay) && delay.TryGetInt32(out int value) ? value : null;
    }
    public void Dispose() => http.Dispose();
}
