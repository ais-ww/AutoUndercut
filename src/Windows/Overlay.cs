using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AutoUndercut.Core;

namespace AutoUndercut.Windows;

/// <summary>The buttons attached to the retainer windows.</summary>
internal sealed unsafe class Overlay(IGameGui gui, Func<bool> isRunning, Action<RunScope> start, Action stop, Action openSettings,
    Func<long?> autoRunIn, Action stopAutoRun)
{
    public void Draw()
    {
        // While running, the windows change all the time: keep Stop on screen.
        // The list of items for sale has a wider invisible margin above it, hence the drop.
        if (!DrawAbove("RetainerSellList", RunScope.OpenSellList, drop: 4)
            && !DrawAbove("RetainerList", RunScope.AllRetainers, drop: 0)
            && isRunning())
        {
            ImGuiHelpers.ForceNextWindowMainViewport();
            ImGuiHelpers.SetNextWindowPosRelativeMainViewport(new Vector2(20, 20));
            DrawBar(RunScope.AllRetainers);
        }
    }

    // Anchored to the window's top-right corner, mirroring AutoRetainer's bar on the left.
    private bool DrawAbove(string addonName, RunScope scope, float drop)
    {
        var addon = Visible(addonName);
        if (addon == null)
            return false;

        // The visible frame ends 3 game units inside the window's bounds.
        var right = addon->X + addon->GetScaledWidth(true) - (3 * addon->Scale);
        var bottom = Math.Max(addon->Y + (drop * addon->Scale), ImGui.GetFrameHeightWithSpacing() * 2);
        Place(new Vector2(right, bottom), new Vector2(1, 1));
        DrawBar(scope);
        return true;
    }

    private AtkUnitBase* Visible(string addonName)
    {
        var addon = (AtkUnitBase*)gui.GetAddonByName(addonName).Address;
        return addon != null && addon->IsVisible ? addon : null;
    }

    private static void Place(Vector2 point, Vector2 pivot)
    {
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGuiHelpers.SetNextWindowPosRelativeMainViewport(point, ImGuiCond.Always, pivot);
    }

    private void DrawBar(RunScope scope)
    {
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

        if (ImGui.Begin("###AutoUndercutButtons", flags))
        {
            if (isRunning())
            {
                if (ImGui.Button("Stop"))
                    stop();
            }
            else
            {
                if (ImGui.Button("Auto Undercut"))
                    start(scope);

                if (autoRunIn() is { } ms)
                {
                    var left = TimeSpan.FromMilliseconds(ms);
                    ImGui.SameLine();
                    if (ImGui.Button($"Stop timer {(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}###AutoRunTimer"))
                        stopAutoRun();
                }
            }

            ImGui.SameLine();
            // A gear, like the one on AutoRetainer's bar.
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Cog))
                openSettings();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Settings");
        }

        ImGui.End();
    }
}
