using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace Spotter;

/// <summary>Picks a sound in a menu of a right-click. It stays open and plays what was picked, to try a few.</summary>
public static class SoundMenu
{
    /// <param name="now">What is picked: 0 for no sound, or null for what it is without one of its own.</param>
    /// <param name="inherit">What it is then, or null when it always has one of its own.</param>
    /// <param name="forWhat">For the title of the window where a file is cut.</param>
    /// <param name="mixed">Several with different sounds, so none of them is marked.</param>
    public static void Draw(SoundWindow window, int? now, string? inherit, string forWhat, Action<int?> set, bool mixed = false)
    {
        var settings = SpotSounds.Settings;
        if (inherit != null)
            Line(inherit, now == null, null);
        Line("No sound", now == 0, 0);
        using (var game = ImRaii.Menu("Sounds of the game"))
        {
            if (game)
                for (var number = 1; number <= GameSounds.Count; number++)
                    Line($"Sound {number}", now == number, number);
        }

        if (settings.OwnSounds.Count > 0)
            ImGui.Separator();
        foreach (var sound in settings.OwnSounds)
            Line($"{sound.Name}##own{sound.Id}", now == sound.Id, sound.Id);
        ImGui.Separator();
        if (ImGui.Selectable("Custom..."))
            window.Import(forWhat, sound => set(sound));
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Pick an mp3 and cut out the part you like");
        if (settings.OwnSounds.Count > 0 && ImGui.Selectable("My sounds..."))
            window.Finder.Show();

        void Line(string label, bool on, int? value)
        {
            if (!ImGui.Selectable(label, on && !mixed, ImGuiSelectableFlags.DontClosePopups))
                return;

            set(value);
            SpotSounds.Play(value ?? 0);
        }
    }
}
