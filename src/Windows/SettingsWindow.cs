using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using AutoUndercut.Core;

namespace AutoUndercut.Windows;

internal sealed class SettingsWindow : Window
{
    private readonly Configuration configuration;
    private readonly Func<IReadOnlyList<string>> retainerNames;

    public SettingsWindow(Configuration configuration, Func<IReadOnlyList<string>> retainerNames)
        : base("Auto Undercut Settings", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.configuration = configuration;
        this.retainerNames = retainerNames;
    }

    public override void Draw()
    {
        var settings = configuration.Settings;
        var changed = false;

        // 1. Undercut mode
        Section("Undercut mode", first: true);
        if (ImGui.RadioButton("Fixed amount", settings.Mode == UndercutMode.FixedAmount))
        {
            settings.Mode = UndercutMode.FixedAmount;
            changed = true;
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Percentage", settings.Mode == UndercutMode.Percentage))
        {
            settings.Mode = UndercutMode.Percentage;
            changed = true;
        }

        ImGui.SetNextItemWidth(220);
        if (settings.Mode == UndercutMode.FixedAmount)
        {
            var amount = settings.FixedAmount;
            if (ImGui.InputInt("Gil below the cheapest", ref amount))
            {
                settings.FixedAmount = amount;
                changed = true;
            }
        }
        else
        {
            var percentage = settings.Percentage;
            if (ImGui.SliderInt("Below the cheapest", ref percentage, 1, 99, "%d%%", ImGuiSliderFlags.AlwaysClamp))
            {
                settings.Percentage = percentage;
                changed = true;
            }
        }

        // 2. Price protection: everything that leaves an item alone
        Section("Price protection");

        // Very low listings
        var protect = settings.DropProtection;
        if (ImGui.Checkbox("Skip big price drops", ref protect))
        {
            settings.DropProtection = protect;
            changed = true;
        }

        DrawDropHelp(settings.MaxDropPercent, settings.DropProtectionFrom);
        ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1), "Protects you when someone lists an item far too cheap compared to your previous listing.");

        ImGui.BeginDisabled(!settings.DropProtection);
        ImGui.SetNextItemWidth(220);
        var maxDrop = settings.MaxDropPercent;
        if (ImGui.SliderInt("Largest drop allowed", ref maxDrop, 1, 99, "%d%%", ImGuiSliderFlags.AlwaysClamp))
        {
            settings.MaxDropPercent = maxDrop;
            changed = true;
        }

        ImGui.SetNextItemWidth(220);
        var from = settings.DropProtectionFrom;
        if (ImGui.InputInt("Only for items from (gil each)", ref from))
        {
            settings.DropProtectionFrom = from;
            changed = true;
        }

        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.Spacing();

        // Very high prices
        var skip = settings.SkipExpensive;
        if (ImGui.Checkbox("Skip expensive items", ref skip))
        {
            settings.SkipExpensive = skip;
            changed = true;
        }

        ImGui.BeginDisabled(!settings.SkipExpensive);
        ImGui.SetNextItemWidth(220);
        var threshold = settings.ExpensiveThreshold;
        if (ImGui.InputInt("Leave items priced above (gil)", ref threshold))
        {
            settings.ExpensiveThreshold = threshold;
            changed = true;
        }

        ImGui.EndDisabled();

        // 3. Which retainers the button goes through
        Section("Retainers");
        ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1), "Select the retainers that Auto Undercut should go through.");
        changed |= DrawRetainers(settings);

        // 4. Starting by itself
        Section("Automatic run");
        var autoRun = settings.AutoRun;
        if (ImGui.Checkbox("Run automatically", ref autoRun))
        {
            settings.AutoRun = autoRun;
            changed = true;
        }

        ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1), "After you run it once, it starts again while the retainer list stays open.");

        ImGui.BeginDisabled(!settings.AutoRun);
        ImGui.SetNextItemWidth(220);
        var choice = settings.AutoRunChoice;
        // The slider moves between fixed times, and shows the time instead of the position.
        if (ImGui.SliderInt("Every", ref choice, 0, UndercutSettings.AutoRunChoices.Count - 1, UndercutSettings.DurationLabel(settings.AutoRunMinutes),
                ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
        {
            settings.AutoRunMinutes = UndercutSettings.AutoRunChoices[choice];
            changed = true;
        }

        ImGui.EndDisabled();

        // 5. Everything else
        Section("Other settings");
        ImGui.SetNextItemWidth(220);
        var delaySteps = settings.DelayMs / UndercutSettings.DelayStepMs;
        // The slider counts in steps, so it only stops on round values; the label shows milliseconds.
        if (ImGui.SliderInt("Delay between items", ref delaySteps,
                UndercutSettings.MinDelayMs / UndercutSettings.DelayStepMs, UndercutSettings.MaxDelayMs / UndercutSettings.DelayStepMs,
                $"{settings.DelayMs} ms", ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
        {
            settings.DelayMs = delaySteps * UndercutSettings.DelayStepMs;
            changed = true;
        }

        ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1), "If the server blocks a search, it waits this long again and retries.");

        ImGui.Spacing();
        ImGui.Spacing();
        var logToChat = settings.LogToChat;
        if (ImGui.Checkbox("Log to chat", ref logToChat))
        {
            settings.LogToChat = logToChat;
            changed = true;
        }

        ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1), "Notifies you in chat of every price change.");

        if (changed)
        {
            settings.Clamp();
            configuration.Save();
        }
    }

    private bool DrawRetainers(UndercutSettings settings)
    {
        var names = retainerNames();
        if (names.Count > 0 && !names.SequenceEqual(configuration.KnownRetainers))
        {
            configuration.KnownRetainers = [.. names];
            configuration.Save();
        }

        if (configuration.KnownRetainers.Count == 0)
        {
            ImGui.TextDisabled("Ring a summoning bell once to list your retainers here.");
            return false;
        }

        var changed = false;
        for (var i = 0; i < configuration.KnownRetainers.Count; i++)
        {
            var name = configuration.KnownRetainers[i];
            var included = !settings.ExcludedRetainers.Contains(name);
            if (i % 2 == 1)
                ImGui.SameLine(220);

            if (ImGui.Checkbox(name, ref included))
            {
                if (included)
                    settings.ExcludedRetainers.Remove(name);
                else
                    settings.ExcludedRetainers.Add(name);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>A title with a rule under it, set apart from what comes before.</summary>
    private static void Section(string title, bool first = false)
    {
        if (!first)
        {
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.48f, 1), title);
        ImGui.Separator();
        ImGui.Spacing();
    }

    /// <summary>A "(?)" after the last item: hovering it gives a worked example.</summary>
    private static void DrawDropHelp(int maxDrop, int from)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (!ImGui.IsItemHovered())
            return;

        long price = Math.Max(100_000, from);
        var lowest = price * (100 - maxDrop) / 100;
        ImGui.BeginTooltip();
        ImGui.TextUnformatted($"Applies to items you sell for {from:N0} gil or more each.");
        ImGui.TextUnformatted("Cheaper items are always updated.");
        ImGui.Separator();
        ImGui.TextUnformatted($"Example: your price is {price:N0} gil.");
        ImGui.TextUnformatted($"New price {lowest:N0} or more: updated.");
        ImGui.TextUnformatted($"New price below {lowest:N0}: left unchanged.");
        ImGui.EndTooltip();
    }
}
