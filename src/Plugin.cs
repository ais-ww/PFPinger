using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using PFPinger.Core;
using PFPinger.Game;
using PFPinger.Windows;

namespace PFPinger;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/pfpinger";
    private const string ToggleCommand = "/pfp";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IChatGui chat;
    private readonly ICondition condition;
    private readonly IPartyList partyList;
    private readonly IPlayerState player;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly IClientState clientState;
    private readonly Configuration configuration;
    private readonly DiscordNotifier discord = new();
    private readonly WindowSystem windows = new("PFPinger");
    private readonly MainWindow window;
    private PartyWatcher watcher = new();
    private bool active;
    private bool inDuty;
    private bool inAlliance;
    private AllianceWatcher allianceWatcher = new();
    private (AgentLookingForGroup.DutyCategory Category, ushort Id)? listing;
    private long nextLook;
    private long lastFull = -60_000;
    private (PartyEnd Reason, long At)? lastEnd;
    private long? endedAt;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IFramework framework,
        IChatGui chat,
        ICondition condition,
        IPartyList partyList,
        IPlayerState player,
        IDataManager data,
        IPluginLog log,
        IClientState clientState)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        this.chat = chat;
        this.condition = condition;
        this.partyList = partyList;
        this.player = player;
        this.data = data;
        this.log = log;
        this.clientState = clientState;

        configuration = Configuration.Load(pluginInterface);
        active = configuration.AlwaysOn;
        window = new MainWindow(configuration, SendTest, () => active, Toggle, pluginInterface.UiBuilder.FontAtlas);
        windows.AddWindow(window);
        window.IsOpen = !configuration.SetupDone;

        commands.AddHandler(Command, new CommandInfo((_, _) => window.Toggle())
        {
            HelpMessage = "Opens the PFPinger settings.",
        });
        commands.AddHandler(ToggleCommand, new CommandInfo((_, _) => Toggle())
        {
            HelpMessage = "Turns PFPinger's Discord messages on or off. Use it when you go AFK.",
        });
        clientState.Logout += OnLogout;

        chat.LogMessage += OnLogMessage;
        framework.Update += OnUpdate;
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += window.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += window.Toggle;
    }

    public void Dispose()
    {
        chat.LogMessage -= OnLogMessage;
        framework.Update -= OnUpdate;
        pluginInterface.UiBuilder.Draw -= windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi -= window.Toggle;
        pluginInterface.UiBuilder.OpenMainUi -= window.Toggle;
        commands.RemoveHandler(Command);
        commands.RemoveHandler(ToggleCommand);
        clientState.Logout -= OnLogout;
        windows.RemoveAllWindows();
        window.Dispose();
        discord.Dispose();
    }

    private void Toggle()
    {
        if (!active && !configuration.HasRecipient)
        {
            chat.Print("[PFPinger] Finish the setup first: type /pfpinger.");
            return;
        }

        active = !active;
        chat.Print(!active ? "[PFPinger] Off."
            : configuration.AlwaysOn ? "[PFPinger] On."
            : "[PFPinger] On. It turns off by itself when you enter the duty or the party ends.");
    }

    private void OnLogout(int type, int code) => active = configuration.AlwaysOn;

    private void TurnOff(string why)
    {
        if (!active || configuration.AlwaysOn)
            return;

        active = false;
        chat.Print($"[PFPinger] Off: {why}.");
    }

    private void OnLogMessage(ILogMessage message)
    {
        if (message.LogMessageId is 983 or 984 or 7451 or 7452)
        {
            if (inAlliance)
                AllianceFull();
            else
                PartyFull();
        }
        else if (PartyEnds.FromLogMessage(message.LogMessageId) is { } reason)
            lastEnd = (reason, Environment.TickCount64);
    }

    private void OnUpdate(IFramework _)
    {
        if (Environment.TickCount64 < nextLook)
            return;
        nextLook = Environment.TickCount64 + 1000;

        if (!player.IsLoaded)
        {
            watcher = new PartyWatcher();
            allianceWatcher = new AllianceWatcher();
            listing = null;
            return;
        }

        ReportEnd();

        if (condition[ConditionFlag.BoundByDuty])
        {
            if (!inDuty)
                TurnOff("you entered a duty");
            inDuty = true;
            watcher = new PartyWatcher();
            allianceWatcher = new AllianceWatcher();
            return;
        }

        inDuty = false;

        if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return;

        var party = PartyReader.Read(partyList);
        var recruiting = condition[ConditionFlag.UsingPartyFinder] && PartyReader.IsLeader(partyList, player.ContentId);
        var change = watcher.Update(party, player.ContentId, recruiting);
        var groups = PartyReader.ReadGroups();
        inAlliance = groups is not null;
        var allianceChange = allianceWatcher.Update(groups);

        var wasListed = listing is not null;
        if (DutyReader.Read(recruiting, party, player.ContentId) is { } seen)
            listing = seen;
        else if (party.Count <= 1)
            listing = null;

        if (!wasListed && listing is null)
            return;

        if (!active)
            return;

        if (change.Disbanded)
            endedAt = Environment.TickCount64;

        if (inAlliance)
        {
            NotifyAlliance(allianceChange);
            return;
        }

        if (configuration.NotifyMembers && change.Joined.Count + change.Left.Count > 0)
            NotifyMembers(change, Math.Max(party.Count, 1));
        if (change.BecameFull)
            PartyFull();
    }

    private void ReportEnd()
    {
        if (endedAt is not { } ended || Environment.TickCount64 - ended < 1500)
            return;

        endedAt = null;
        var reason = lastEnd is { } end && end.At > ended - 5000 ? end.Reason : PartyEnd.Disbanded;
        if (!active)
            return;

        if (reason != PartyEnd.Left)
        {
            var (icon, text) = reason == PartyEnd.Kicked
                ? ("disbanded", "You have been kicked from the party.")
                : ("disbanded", "Your party was disbanded.");
            Notify(async () => Icon(await discord.Emoji(), icon, "disband") + text);
        }

        TurnOff("the party is over");
    }

    private void PartyFull()
    {
        if (!active || Environment.TickCount64 - lastFull < 30_000)
            return;

        lastFull = Environment.TickCount64;
        var name = DutyName();
        var text = name is null ? "Your party is full!" : $"Your party for **{name}** is full!";
        Notify(async () => Icon(await discord.Emoji(), "waiting") + text);
    }

    private void NotifyAlliance(AllianceChange change)
    {
        var name = DutyName();
        var lines = change.GroupsFilled
            .Select(group => name is null ? $"Party {group} is full!" : $"Party {group} for **{name}** is full!")
            .ToList();
        if (change.Full && Environment.TickCount64 - lastFull >= 30_000)
        {
            lastFull = Environment.TickCount64;
            lines.Add(AllianceFullText(name));
        }

        if (lines.Count == 0)
            return;

        Notify(async () => Icon(await discord.Emoji(), "waiting") + string.Join("\n", lines));
    }

    private void AllianceFull()
    {
        if (!active || Environment.TickCount64 - lastFull < 30_000)
            return;

        lastFull = Environment.TickCount64;
        var text = AllianceFullText(DutyName());
        Notify(async () => Icon(await discord.Emoji(), "waiting") + text);
    }

    private static string AllianceFullText(string? name) =>
        name is null ? "Your alliance is full!" : $"Your alliance for **{name}** is full!";

    private string? DutyName()
    {
        if (listing is not { Id: > 0 } found)
            return null;

        var name = found.Category switch
        {
            AgentLookingForGroup.DutyCategory.Roulette =>
                data.GetExcelSheet<ContentRoulette>(ClientLanguage.English).GetRowOrDefault(found.Id)?.Name.ToString(),
            AgentLookingForGroup.DutyCategory.Dungeons or AgentLookingForGroup.DutyCategory.GuildQuests
                or AgentLookingForGroup.DutyCategory.Trials or AgentLookingForGroup.DutyCategory.Raids
                or AgentLookingForGroup.DutyCategory.HighEndDuty or AgentLookingForGroup.DutyCategory.PvP =>
                data.GetExcelSheet<ContentFinderCondition>(ClientLanguage.English).GetRowOrDefault(found.Id)?.Name.ToString(),
            _ => null,
        };
        return string.IsNullOrEmpty(name) ? null : name;
    }

    private string JobAbbreviation(uint id) =>
        data.GetExcelSheet<ClassJob>(ClientLanguage.English).GetRowOrDefault(id) is { } job
            ? job.Abbreviation.ToString()
            : "?";

    private string? WorldName(uint id) =>
        id > 0 && data.GetExcelSheet<World>(ClientLanguage.English).GetRowOrDefault(id) is { } world
            ? world.Name.ToString()
            : null;

    private static string Icon(IReadOnlyDictionary<string, string> emoji, params string[] names)
    {
        foreach (var name in names)
        {
            if (emoji.TryGetValue(name, out var markup))
                return markup + " ";
        }

        return "";
    }

    private void NotifyMembers(PartyChange change, int size)
    {
        var members = change.Joined.Select(m => (m.Name, World: WorldName(m.WorldId), Job: JobAbbreviation(m.JobId), Joined: true))
            .Concat(change.Left.Select(m => (m.Name, World: WorldName(m.WorldId), Job: JobAbbreviation(m.JobId), Joined: false)))
            .ToList();
        Notify(async () =>
        {
            var emoji = await discord.Emoji();
            var header = Icon(emoji, members.Any(m => m.Joined) ? "recruiting" : "disconnected");
            return header + $"({size}/{PartyWatcher.FullParty}) " + string.Join("\n", members.Select(m =>
                Icon(emoji, m.Job)
                + $"**{m.Name}**{(m.World is null ? "" : $" ({m.World})")} {(m.Joined ? "joined." : "left the party.")}"));
        });
    }

    private async Task<string?> SendTest()
    {
        var username = configuration.DiscordUsername;
        var id = configuration.DiscordUserId;
        if (id.Length == 0)
        {
            var (found, error) = await discord.FindUser(username);
            if (found is null)
                return error;

            id = found;
            await framework.RunOnFrameworkThread(() =>
            {
                if (configuration.DiscordUsername != username)
                    return;

                configuration.DiscordUserId = id;
                configuration.Save();
            });
        }

        return await discord.Send(id, "PFPinger test: notifications are working.");
    }

    private void Notify(Func<Task<string>> text)
    {
        if (!configuration.HasRecipient)
            return;

        var userId = configuration.DiscordUserId;
        _ = Task.Run(async () =>
        {
            if (await discord.Send(userId, await text()) is { } error)
                log.Warning($"[PFPinger] {error}");
        });
    }
}
