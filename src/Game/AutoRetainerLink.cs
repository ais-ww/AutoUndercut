using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace AutoUndercut.Game;

/// <summary>
/// AutoRetainer works on the same windows, so the two take turns. Every call is harmless
/// when AutoRetainer is not installed.
/// </summary>
internal sealed class AutoRetainerLink(IDalamudPluginInterface pluginInterface)
{
    private readonly ICallGateSubscriber<bool> isBusy =
        pluginInterface.GetIpcSubscriber<bool>("AutoRetainer.PluginState.IsBusy");

    private readonly ICallGateSubscriber<bool> hasRetainersReady =
        pluginInterface.GetIpcSubscriber<bool>("AutoRetainer.PluginState.AreAnyRetainersAvailableForCurrentChara");

    private readonly ICallGateSubscriber<bool> getSuppressed =
        pluginInterface.GetIpcSubscriber<bool>("AutoRetainer.GetSuppressed");

    private readonly ICallGateSubscriber<bool, object> setSuppressed =
        pluginInterface.GetIpcSubscriber<bool, object>("AutoRetainer.SetSuppressed");

    private bool holding;
    private bool wasSuppressed;

    public bool Busy => Ask(isBusy);
    public bool HasWork => Ask(hasRetainersReady);

    /// <summary>Stops AutoRetainer from starting anything, or puts it back as it was.</summary>
    public void Hold(bool hold)
    {
        if (hold == holding)
            return;

        try
        {
            if (hold)
            {
                wasSuppressed = getSuppressed.InvokeFunc();
                setSuppressed.InvokeAction(true);
            }
            else
            {
                setSuppressed.InvokeAction(wasSuppressed);
            }

            holding = hold;
        }
        catch (IpcError)
        {
            // Not installed or not loaded: nothing to hold.
            holding = false;
        }
    }

    private static bool Ask(ICallGateSubscriber<bool> question)
    {
        try
        {
            return question.InvokeFunc();
        }
        catch (IpcError)
        {
            return false;
        }
    }
}
