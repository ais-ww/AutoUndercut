using System.Collections.Generic;
using Dalamud.Configuration;
using Dalamud.Plugin;
using AutoUndercut.Core;

namespace AutoUndercut;

public sealed class Configuration : IPluginConfiguration
{
    private IDalamudPluginInterface? pluginInterface;

    public int Version { get; set; } = 1;
    public UndercutSettings Settings { get; set; } = new();
    public HashSet<ulong> OwnRetainers { get; set; } = [];

    /// <summary>Last seen retainer names, so Settings can list them away from a bell.</summary>
    public List<string> KnownRetainers { get; set; } = [];

    public static Configuration Load(IDalamudPluginInterface pluginInterface)
    {
        var configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        configuration.pluginInterface = pluginInterface;
        configuration.Settings.Clamp();
        return configuration;
    }

    public void Save() => pluginInterface?.SavePluginConfig(this);
}
