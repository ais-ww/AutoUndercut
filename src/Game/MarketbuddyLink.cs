using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;

namespace AutoUndercut.Game;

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
        }
    }
}
