using System;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;

namespace PFPinger.Windows;

internal sealed class MainWindow : Window, IDisposable
{
    private const string InviteUrl = "https://discord.gg/xPc3Db4GwF";

    private const float Width = 380;

    private static readonly Vector4 Gold = new(0.87f, 0.74f, 0.48f, 1f);
    private static readonly Vector4 Success = new(0.55f, 0.80f, 0.55f, 1f);
    private static readonly Vector4 Failure = new(0.90f, 0.55f, 0.50f, 1f);

    private readonly Configuration configuration;
    private readonly Func<Task<string?>> sendTest;
    private readonly Func<bool> isActive;
    private readonly Action toggle;
    private readonly IFontHandle titleFont;
    private Task<string?>? test;

    public MainWindow(Configuration configuration, Func<Task<string?>> sendTest, Func<bool> isActive, Action toggle, IFontAtlas fonts)
        : base("PFPinger", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.configuration = configuration;
        this.sendTest = sendTest;
        this.isActive = isActive;
        this.toggle = toggle;
        titleFont = fonts.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis18));
    }

    private bool TestPassed => test is { IsCompletedSuccessfully: true, Result: null };

    public void Dispose() => titleFont.Dispose();

    public override void Draw()
    {
        ImGui.Dummy(new Vector2(Width * ImGuiHelpers.GlobalScale, 0));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (Width * ImGuiHelpers.GlobalScale));

        Title();

        if (configuration.SetupDone)
            DrawSettings();
        else
            DrawSetup();

        ImGui.PopTextWrapPos();
    }

    private void DrawSetup()
    {
        Step("1. Join the Discord server", false);
        HelpMark("A shared server is required for the plugin to send you direct messages.\n"
            + "Privacy: the server is empty and members can't see the member list.");
        if (ImGui.Button("Join the Discord server"))
            Util.OpenLink(InviteUrl);
        Muted("Enable direct messages from server members in your Discord settings, otherwise the plugin cannot message you.");

        Gap();
        Step("2. Enter your Discord username", configuration.HasValidUsername);
        Muted("Your username, not your display name.");
        DrawUsername();

        Gap();
        Step("3. Send a test message", TestPassed);
        DrawTest();

        Gap();
        ImGui.Separator();
        ImGui.Spacing();
        Muted("Messages are off until you type /pfp.\nThey turn off again when you enter duty or party ends.");
        using var disabled = ImRaii.Disabled(!configuration.HasRecipient);
        if (ImGui.Button("Done", new Vector2(Width * ImGuiHelpers.GlobalScale, 0)))
        {
            configuration.SetupDone = true;
            configuration.Save();
        }
    }

    private void DrawSettings()
    {
        var on = isActive();
        if (on)
            Colored(Success, "On: messages are being sent.");
        else
            Muted("Off: nothing is sent.");
        if (ImGui.Button(on ? "Turn off" : "Turn on"))
            toggle();

        var always = configuration.AlwaysOn;
        if (ImGui.Checkbox("Keep it always on", ref always))
        {
            configuration.AlwaysOn = always;
            configuration.Save();
            if (always && !isActive())
                toggle();
        }

        Muted("Stays on after each duty and when you restart the game.");

        Gap();
        Section("Notifications");

        var members = configuration.NotifyMembers;
        if (ImGui.Checkbox("Someone joins or leaves", ref members))
        {
            configuration.NotifyMembers = members;
            configuration.Save();
        }

        Gap();
        Section("Discord");
        Muted("Username");
        DrawUsername();
        DrawTest();

        Gap();
        if (ImGui.SmallButton("Setup guide"))
        {
            configuration.SetupDone = false;
            configuration.Save();
        }
    }

    private void DrawUsername()
    {
        var username = configuration.DiscordUsername;
        ImGui.SetNextItemWidth(Width * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##username", "username", ref username, 40))
        {
            username = username.Trim().TrimStart('@').ToLowerInvariant();
            if (username != configuration.DiscordUsername)
            {
                configuration.DiscordUsername = username;
                configuration.DiscordUserId = "";
                configuration.Save();
                test = null;
            }
        }

        if (configuration.DiscordUsername.Length > 0 && !configuration.HasValidUsername)
            Colored(Failure, "Usernames are 2 to 32 letters, digits, dots or underscores.");
        else if (configuration.HasValidUsername && !configuration.HasRecipient && test is null)
            Muted("Send a test message to connect this username.");
    }

    private void DrawTest()
    {
        var ready = configuration.HasRecipient || configuration.HasValidUsername;
        using (ImRaii.Disabled(!ready || test is { IsCompleted: false }))
        {
            if (ImGui.Button("Send a test message"))
                test = sendTest();
        }

        if (test is null)
            return;

        if (!test.IsCompleted)
            Muted("Sending...");
        else if (test.IsFaulted)
            Colored(Failure, "Something went wrong, see /xllog.");
        else if (test.Result is { } error)
            Colored(Failure, error);
        else
            Colored(Success, "Sent. Check your Discord DMs.");
    }

    private void Title()
    {
        using (titleFont.Push())
        using (ImRaii.PushColor(ImGuiCol.Text, Gold))
            ImGui.TextUnformatted("PFPinger");
        Muted(configuration.SetupDone ? "Sends you Discord notifications about your Party Finder group while you are away." : "Set up PFPinger to send you notifications on Discord.");
        ImGui.Separator();
        Gap();
    }

    private static void Section(string text)
    {
        using var color = ImRaii.PushColor(ImGuiCol.Text, Gold);
        ImGui.TextUnformatted(text);
    }

    private static void Step(string text, bool done)
    {
        ImGui.TextUnformatted(text);
        if (!done)
            return;

        ImGui.SameLine();
        using var color = ImRaii.PushColor(ImGuiCol.Text, Success);
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        ImGui.TextUnformatted(FontAwesomeIcon.Check.ToIconString());
    }

    private static void HelpMark(string text)
    {
        ImGui.SameLine();
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.TextDisabled(FontAwesomeIcon.QuestionCircle.ToIconString());

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }

    private static void Gap() =>ImGui.Dummy(new Vector2(0, 8 * ImGuiHelpers.GlobalScale));

    private static void Muted(string text)
    {
        using var color = ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.TextWrapped(text);
    }

    private static void Colored(Vector4 color, string text)
    {
        using var textColor = ImRaii.PushColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
    }
}
