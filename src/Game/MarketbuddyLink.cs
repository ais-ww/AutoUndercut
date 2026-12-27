using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;

namespace AutoUndercut.Game;

/// <summary>
/// Marketbuddy opens searches and fills in prices by itself, on the same windows. It offers a
/// lock for other plugins. Harmless when Marketbuddy is not installed.
/// </summary>
internal sealed class MarketbuddyLink(IDalamudPluginInterface pluginInterface)
{
    private const string Owner = "AutoUndercut";

    public void Pause(bool pause)
    {
        try
        {
            pluginInterface.GetIpcSubscriber<string, bool>(pause ? "Marketbuddy.Lock" : "Marketbuddy.Unlock")
                .InvokeFunc(Owner);
        }
        catch (IpcError)
        {
            // Not installed or not loaded: nothing to pause.
        }
    }
}
