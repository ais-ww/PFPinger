using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace PFPinger;

internal sealed class DiscordNotifier : IDisposable
{
    private const string ServerId = "1586604232830877768";

    private const string Unreachable = "Could not reach Discord. Check your connection and try again.";

    private readonly HttpClient http = new() { BaseAddress = new Uri("https://discord.com/api/v10/"), Timeout = TimeSpan.FromSeconds(15) };

    private Dictionary<string, string>? emoji;

    public DiscordNotifier()
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", Token.Read());
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "DiscordBot (https://example.com, 0.1)");
    }

    public async Task<(string? Id, string? Error)> FindUser(string username)
    {
        try
        {
            using var response = await http.GetAsync($"guilds/{ServerId}/members/search?limit=1000&query={Uri.EscapeDataString(username)}");
            if (!response.IsSuccessStatusCode)
                return (null, await Explain(response));

            using var members = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            foreach (var member in members.RootElement.EnumerateArray())
            {
                var user = member.GetProperty("user");
                if (string.Equals(user.GetProperty("username").GetString(), username, StringComparison.OrdinalIgnoreCase))
                    return (user.GetProperty("id").GetString(), null);
            }

            return (null, "That username is not in the server. Join it first, and use your username, not your display name.");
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
            using var opened = await http.PostAsJsonAsync("users/@me/channels", new { recipient_id = userId });
            if (!opened.IsSuccessStatusCode)
                return await Explain(opened);

            using var channel = JsonDocument.Parse(await opened.Content.ReadAsStringAsync());
            var id = channel.RootElement.GetProperty("id").GetString();
            using var sent = await http.PostAsJsonAsync($"channels/{id}/messages",
                new { content = text, allowed_mentions = new { parse = Array.Empty<string>() } });
            return sent.IsSuccessStatusCode ? null : await Explain(sent);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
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
            using var app = JsonDocument.Parse(await http.GetStringAsync("applications/@me"));
            var appId = app.RootElement.GetProperty("id").GetString();
            using var list = JsonDocument.Parse(await http.GetStringAsync($"applications/{appId}/emojis"));
            return emoji = list.RootElement.GetProperty("items").EnumerateArray().ToDictionary(
                e => e.GetProperty("name").GetString()!,
                e => $"<:{e.GetProperty("name").GetString()}:{e.GetProperty("id").GetString()}>");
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
        if (body.Contains("50007"))
            return "The bot cannot DM you. Join the server and allow direct messages from its members.";
        return $"Discord refused the request (HTTP {(int)response.StatusCode}).";
    }
}
