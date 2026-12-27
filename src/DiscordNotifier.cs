using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace PFPinger;

internal sealed class DiscordNotifier : IDisposable
{
    private const string Unreachable = "Could not reach the notification service. Check your connection and try again.";

    private readonly HttpClient http = new() { BaseAddress = new Uri("https://pfpinger.pfpinger-worker.workers.dev/"), Timeout = TimeSpan.FromSeconds(15) };

    private IReadOnlyDictionary<string, string>? emoji;

    public async Task<(string? Id, string? Error)> FindUser(string username)
    {
        try
        {
            using var response = await http.GetAsync($"user?name={Uri.EscapeDataString(username.ToLowerInvariant())}");
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (null, "That username is not in the server. Join it first, and use your username, not your display name.");
            if (!response.IsSuccessStatusCode)
                return (null, await Explain(response));

            using var user = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (user.RootElement.GetProperty("id").GetString(), null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (null, Unreachable);
        }
    }

    public async Task<string?> Send(string userId, string text)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("send", new { userId, text });
            return response.IsSuccessStatusCode ? null : await Explain(response);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return Unreachable;
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> Emoji()
    {
        if (emoji is not null)
            return emoji;

        try
        {
            var map = await http.GetFromJsonAsync<Dictionary<string, string>>("emoji");
            return emoji = map ?? new Dictionary<string, string>();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    public void Dispose() => http.Dispose();

    private static async Task<string> Explain(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (body.Contains("dm_closed"))
            return "The plugin cannot message you. Join the server and enable direct messages from server members.";
        if (body.Contains("not_in_server"))
            return "You are not in the server. Join it first.";
        if (body.Contains("rate_limited"))
            return "Too many messages in a short time. Try again in a minute.";
        return $"The service refused the request (HTTP {(int)response.StatusCode}).";
    }
}
