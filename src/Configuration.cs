using System.Linq;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PFPinger;

public sealed class Configuration : IPluginConfiguration
{
    private IDalamudPluginInterface? pluginInterface;

    public int Version { get; set; } = 1;
    public string DiscordUsername { get; set; } = "";

    public string DiscordUserId { get; set; } = "";

    public bool SetupDone { get; set; }
    public bool NotifyMembers { get; set; } = true;
    public bool AlwaysOn { get; set; }

    public bool HasRecipient => DiscordUserId.Length > 0;

    public bool HasValidUsername => DiscordUsername.Length is >= 2 and <= 32
        && DiscordUsername.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.');

    public static Configuration Load(IDalamudPluginInterface pluginInterface)
    {
        var configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        configuration.pluginInterface = pluginInterface;
        return configuration;
    }

    public void Save() => pluginInterface?.SavePluginConfig(this);
}
