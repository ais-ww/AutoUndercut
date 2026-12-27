using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using AutoUndercut.Core;
using AutoUndercut.Game;
using AutoUndercut.Windows;

namespace AutoUndercut;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/autoundercut";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Configuration configuration;
    private readonly MarketGame game;
    private readonly WindowSystem windows = new("AutoUndercut");
    private readonly SettingsWindow settingsWindow;
    private readonly Overlay overlay;
    private UndercutRun? run;
    private RunScope runScope;
    private readonly AutoRunTimer autoRun = new();

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IFramework framework,
        IChatGui chat,
        IGameGui gui,
        IDataManager data,
        IMarketBoard marketBoard,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        this.chat = chat;
        this.log = log;

        configuration = Configuration.Load(pluginInterface);
        game = new MarketGame(gui, data, marketBoard, configuration, new AutoRetainerLink(pluginInterface), new MarketbuddyLink(pluginInterface));
        settingsWindow = new SettingsWindow(configuration, game.RetainerNames);
        windows.AddWindow(settingsWindow);

        commands.AddHandler(Command, new CommandInfo((_, _) => settingsWindow.Toggle())
        {
            HelpMessage = "Opens the Auto Undercut settings.",
        });

        overlay = new Overlay(gui, () => run is { Finished: false }, Start, Stop, settingsWindow.Toggle,
            () => autoRun.RemainingMs(configuration.Settings, Environment.TickCount64), autoRun.Cancel);

        framework.Update += OnUpdate;
        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenConfigUi += settingsWindow.Toggle;
        pluginInterface.UiBuilder.OpenMainUi += settingsWindow.Toggle;
    }

    public void Dispose()
    {
        // Ends a run in progress, which also releases AutoRetainer.
        run?.Stop();
        framework.Update -= OnUpdate;
        pluginInterface.UiBuilder.Draw -= Draw;
        pluginInterface.UiBuilder.OpenConfigUi -= settingsWindow.Toggle;
        pluginInterface.UiBuilder.OpenMainUi -= settingsWindow.Toggle;
        commands.RemoveHandler(Command);
        windows.RemoveAllWindows();
        game.Dispose();
    }

    private void Start(RunScope scope)
    {
        if (run is { Finished: false })
            return;

        runScope = scope;
        run = new UndercutRun(game, configuration.Settings, scope, () => Environment.TickCount64, Detail, Announce);
    }

    // Stop means stop: no automatic run follows either.
    private void Stop()
    {
        run?.Stop();
        autoRun.Cancel();
    }

    private void OnUpdate(IFramework _)
    {
        var settings = configuration.Settings;
        var running = run is { Finished: false };
        var listOpen = settings.AutoRun && game.RetainerListReady;
        var otherBusy = settings.AutoRun && game.OtherAutomationBusy;
        if (autoRun.Tick(settings, running, listOpen, otherBusy, Environment.TickCount64))
        {
            Detail("Starting automatically.");
            Start(RunScope.AllRetainers);
        }

        if (run is not { Finished: false } active)
            return;

        active.Tick();
        if (active.Completed && runScope == RunScope.AllRetainers)
            autoRun.RunCompleted(Environment.TickCount64);
    }

    // Item by item: always in the plugin log (/xllog), in chat only when asked for.
    private void Detail(string message)
    {
        log.Information($"[Auto Undercut] {message}");
        if (configuration.Settings.LogToChat)
            chat.Print($"[Auto Undercut] {message}");
    }

    private void Announce(string message)
    {
        log.Information($"[Auto Undercut] {message}");
        chat.Print($"[Auto Undercut] {message}");
    }

    private void Draw()
    {
        windows.Draw();
        overlay.Draw();
    }
}
