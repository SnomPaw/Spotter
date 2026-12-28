using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Spotter;

/// <summary>The settings, as they are drawn in the window with the options.</summary>
public static class SpotterSettingsUi
{
    private static readonly SpotKind[] Kinds = Enum.GetValues<SpotKind>();

    /// <summary>What can be in the server info bar: the eye, then everything the game's font has.</summary>
    private static readonly int[] Symbols = Enum.GetValues<SeIconChar>().Select(s => (int)s).Distinct().Order().Prepend(0).ToArray();

    private const string FadeTip = "While the mouse is somewhere else and you did not click this window last.";

    private static readonly string PlayIcon = FontAwesomeIcon.Play.ToIconString();

    private const int SymbolsPerLine = 10;
    private const int SymbolLines = 8;

    private static bool _unsaved;
    private static int _previewFrame = int.MinValue;
    private static int _previewTargetsFrame = int.MinValue;
    private static int _dotFrame = int.MinValue;
    private static int _inUseFrame = int.MinValue;

    /// <summary>The slider for the faded background of Spotter is being moved, so it shows that even though it is in use.</summary>
    public static bool PreviewFade => ImGui.GetFrameCount() - (long)_previewFrame <= 1;

    /// <summary>The same for the window with who targeted you.</summary>
    public static bool PreviewTargetsFade => ImGui.GetFrameCount() - (long)_previewTargetsFrame <= 1;

    /// <summary>The dot is being changed, so one shows on yourself.</summary>
    public static bool PreviewDot => ImGui.GetFrameCount() - (long)_dotFrame <= 1;

    /// <summary>Somebody is in the options, so the windows do not fade.</summary>
    public static bool WindowsShownInUse => ImGui.GetFrameCount() - (long)_inUseFrame <= 1;

    /// <summary>Where a sound of your own is made, for the menus to pick one.</summary>
    public static SoundWindow? Sounds { get; set; }

    public static void ShowWindowsInUse() => _inUseFrame = ImGui.GetFrameCount();

    public static void Draw(SpotterHost host)
    {
        var settings = host.Settings;
        var save = host.Save;
        if (ImGui.CollapsingHeader("Windows###spotWindows", ImGuiTreeNodeFlags.DefaultOpen))
            DrawWindows(settings, save);
        if (ImGui.CollapsingHeader("List###spotList", ImGuiTreeNodeFlags.DefaultOpen))
            DrawList(settings, save);
        if (ImGui.CollapsingHeader("Sync plugins###spotSyncs", ImGuiTreeNodeFlags.DefaultOpen))
            DrawSyncs(host);
        if (ImGui.CollapsingHeader("Clicks###spotClicks", ImGuiTreeNodeFlags.DefaultOpen))
            DrawClicks(settings, save);
        if (ImGui.CollapsingHeader("Targeting you###spotTargeting", ImGuiTreeNodeFlags.DefaultOpen))
            DrawTargeting(settings, save);
        if (ImGui.CollapsingHeader("Server info bar###spotBar", ImGuiTreeNodeFlags.DefaultOpen))
            DrawBar(settings, save);
        if (ImGui.CollapsingHeader("Colors###spotColors"))
            DrawColors(settings, save);

        ImGui.Separator();
        if (Tick("Disable easter eggs##spotEasterEggs", settings.DisableEasterEggs,
                "Spotter has small, harmless surprises for certain characters. Most people never see one.\nWith this there are none at all."))
        {
            settings.DisableEasterEggs = !settings.DisableEasterEggs;
            save();
        }

        SaveWhenDone(save);
    }

    private static void DrawWindows(SpotterSettings settings, Action save)
    {
        if (Tick("Same width as PlayerSync##spotWidth", settings.FixedWidth, "Only the height of Spotter can be changed then."))
        {
            settings.FixedWidth = !settings.FixedWidth;
            save();
        }

        if (Tick("Small icons at the bottom##spotSmallButtons", settings.SmallButtons,
                "The buttons at the bottom are as small as those at the top and have no words, so there is more room for the list.\n" +
                "The mouse on one still says what it is for."))
        {
            settings.SmallButtons = !settings.SmallButtons;
            save();
        }

        if (Color("Spotter color##spotBackground", settings.Background) is { } background)
            settings.Background = background;
        if (Color("Button color##spotButtonColor", settings.ButtonColor) is { } buttons)
            settings.ButtonColor = buttons;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("In all of Spotter's windows. In the main one, a button shows it while the mouse is on it.");
        if (Percent("Spotter background##spotOpacity", settings.Opacity, "All the way to the right is solid, to the left is invisible. The text stays as it is.") is { } opacity)
            settings.Opacity = opacity;
        if (Tick("Fade Spotter when not in use##spotFade", settings.FadeOut, FadeTip))
        {
            settings.FadeOut = !settings.FadeOut;
            save();
        }

        if (FadeTo("Fade to##spotFadedOpacity", settings.FadeOut, settings.FadedOpacity, ref _previewFrame) is { } faded)
            settings.FadedOpacity = faded;

        if (Color("Targeting you color##spotTargetsBackground", settings.TargetsBackground) is { } targetsBackground)
            settings.TargetsBackground = targetsBackground;
        if (Percent("Targeting you background##spotTargetsOpacity", settings.TargetsOpacity,
                "For the small window with who targeted you. Its title bar stays solid.") is { } targets)
            settings.TargetsOpacity = targets;

        if (Tick("Fade Targeting you when not in use##spotTargetsFade", settings.TargetsFadeOut, FadeTip))
        {
            settings.TargetsFadeOut = !settings.TargetsFadeOut;
            save();
        }

        if (FadeTo("Fade to##spotTargetsFadedOpacity", settings.TargetsFadeOut, settings.TargetsFadedOpacity, ref _previewTargetsFrame) is { } targetsFaded)
            settings.TargetsFadedOpacity = targetsFaded;

        ImGui.Spacing();
    }

    /// <summary>How far a window fades. The new value while the slider is moved, else null.</summary>
    private static float? FadeTo(string label, bool on, float value, ref int previewFrame)
    {
        using var indent = ImRaii.PushIndent();
        using var off = ImRaii.Disabled(!on);
        var moved = Percent(label, value, "The window shows it while you move this slider.");
        if (ImGui.IsItemActive())
            previewFrame = ImGui.GetFrameCount();
        return moved;
    }

    private static void DrawList(SpotterSettings settings, Action save)
    {
        if (Tick("Show the world behind names##spotWorld", settings.ShowWorld,
                "Without it there is more room for the names. Mouse over a name to see the world,\nand the search still finds it."))
        {
            settings.ShowWorld = !settings.ShowWorld;
            save();
        }

        if (Tick("Show the sync buttons##spotSyncButtons", settings.ShowSyncButtons,
                "Behind your PlayerSync and Lightless pairs: the menu, pause, and the icons for permissions and sounds.\n" +
                "They work like in the plugin's own list."))
        {
            settings.ShowSyncButtons = !settings.ShowSyncButtons;
            save();
        }

        if (Tick("Warn about heavy mods##spotWarnings", settings.ShowWarnings,
                "A yellow sign behind the name of whoever is over your warning threshold for VRAM or triangles.\n" +
                "While the number you sort by is shown, that is yellow instead.\n" +
                "The thresholds are the ones you set in PlayerSync and Lightless."))
        {
            settings.ShowWarnings = !settings.ShowWarnings;
            save();
        }

        if (Tick("Hide PlayerSync profiles##spotHideProfiles", settings.HideProfiles, "No profile icon behind the names, so there is more room for them."))
        {
            settings.HideProfiles = !settings.HideProfiles;
            save();
        }

        using (ImRaii.Disabled(settings.HideProfiles))
            DrawOpenedProfiles(settings, save);

        DrawSorts(settings, save);

        if (Tick("Show the number I sort by##spotSortNumber", settings.ShowSortNumber,
                "While you sort by VRAM, triangles or sound, the number is behind the names.\nOnly PlayerSync and Lightless pairs have one.\n" +
                "The small icons before the pause button are hidden then, so the numbers line up.\nOnly a speaker stays, for modded sounds of the last 5 minutes."))
        {
            settings.ShowSortNumber = !settings.ShowSortNumber;
            save();
        }

        if (settings.ShowSortNumber)
        {
            using var indent = ImRaii.PushIndent();
            if (Color("Color of the number##spotSortNumberColor", settings.SortNumberColor) is { } number)
                settings.SortNumberColor = number;
        }

        using (ImRaii.Disabled(settings.Buttons.Count == 0))
        {
            if (ImGui.Button("Buttons back in their first order##spotButtons"))
            {
                settings.Buttons.Clear();
                save();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Drag a button of Spotter onto another one in the same line to move it.");

        ImGui.Spacing();
    }

    private static void DrawSyncs(SpotterHost host)
    {
        var settings = host.Settings;
        if (Tick("Show them at the top of Spotter##spotSyncBar", settings.ShowSyncBar,
                "PlayerSync, Lightless Sync, Snowcloak and Laci Synchroni, each while it is loaded:\n" +
                "how many of your pairs there are around you. Click one to connect or disconnect it,\nright-click it to open its window."))
        {
            settings.ShowSyncBar = !settings.ShowSyncBar;
            host.Save();
        }

        using (ImRaii.Disabled(!settings.ShowSyncBar))
        {
            ExtraSync? removed = null;
            foreach (var extra in settings.ExtraSyncs)
                if (DrawExtra(extra, host.Save))
                    removed = extra;
            if (removed != null && settings.ExtraSyncs.Remove(removed))
                host.Save();

            DrawAddSync(host);
        }

        DrawDoubles(settings, host.Save);
        ImGui.Spacing();
    }

    /// <summary>For people who are paired with you in PlayerSync and in Lightless.</summary>
    private static void DrawDoubles(SpotterSettings settings, Action save)
    {
        if (Tick("Pause people you have twice##spotDoubles", settings.PauseDoubles,
                "For people around you who are paired with you in both PlayerSync and Lightless Sync:\n" +
                "Spotter pauses them in one, so their mods are not downloaded and loaded twice.\n" +
                "They are resumed when the other one does not have them anymore, when you pause them there,\n" +
                "and when you turn this off. So if one is slow, pause somebody in it to get them through the other.\n" +
                "To hide somebody, pause them in both.\n\n" +
                "It is a normal pause, so they see you as offline there too. Whoever your limits paused or you blocked\n" +
                "is not resumed.\n\n" +
                "Turn this off and wait a moment before you remove Spotter, or they stay paused."))
        {
            settings.PauseDoubles = !settings.PauseDoubles;
            save();
        }

        using var indent = ImRaii.PushIndent();
        using (ImRaii.Disabled(!settings.PauseDoubles))
        {
            ImGui.SetNextItemWidth(130f * ImGuiHelpers.GlobalScale);
            using var combo = ImRaii.Combo("Keep them in##spotKeepSync", SpotKinds.Label(settings.KeepSync));
            if (combo)
            {
                foreach (var kind in new[] { SpotKind.PlayerSync, SpotKind.Lightless })
                {
                    if (!ImGui.Selectable(SpotKinds.Label(kind), kind == settings.KeepSync) || kind == settings.KeepSync)
                        continue;

                    settings.KeepSync = kind;
                    save();
                }
            }
        }

        // Also after it was turned off, until everybody is back.
        if (settings.DoublePaused.Count > 0)
            ImGui.TextDisabled($"{settings.DoublePaused.Count} paused by Spotter");
    }

    /// <summary>A plugin that was added. True when it is to be removed.</summary>
    private static bool DrawExtra(ExtraSync extra, Action save)
    {
        using var id = ImRaii.PushId(extra.Title);
        bool remove;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            remove = ImGui.Button(FontAwesomeIcon.TrashAlt.ToIconString(), new Vector2(ImGui.GetFrameHeight() * 1.3f, ImGui.GetFrameHeight()));
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Do not show it anymore");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(130f * ImGuiHelpers.GlobalScale);
        var command = extra.Command;
        if (ImGui.InputTextWithHint("##command", "/name toggle", ref command, 100))
            extra.Command = command;
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The command of this plugin that connects and disconnects it, for a click on it at the top of Spotter.\n" +
                             "Without one, a click does what it does in the server info bar.");
        ImGui.SameLine();
        ImGui.TextUnformatted(extra.Title);
        return remove;
    }

    /// <summary>Whatever other plugins have in the server info bar can be added.</summary>
    private static void DrawAddSync(SpotterHost host)
    {
        ImGui.SetNextItemWidth(190f * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##spotAddSync", "Add another one..."))
        {
            if (combo)
            {
                var extras = host.Settings.ExtraSyncs;
                var titles = host.ServerBar.Entries.Select(e => e.Title)
                    .Where(t => t is not ("Spotter" or "PlayerSync" or "Lightless Sync" or "Snowcloak" or "Laci Synchroni") && !extras.Exists(e => e.Title == t))
                    .Order(StringComparer.OrdinalIgnoreCase).ToList();
                if (titles.Count == 0)
                    ImGui.TextUnformatted("No other plugin is in the server info bar.");
                foreach (var title in titles)
                {
                    if (!ImGui.Selectable(title))
                        continue;

                    extras.Add(new ExtraSync { Title = title, Command = ExtraSync.Guess(title, host.Commands.Commands.Select(c => (c.Key, c.Value.HelpMessage ?? string.Empty))) });
                    host.Save();
                }
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("For a sync plugin Spotter does not know: pick its entry in the server info bar.\n" +
                             "It has to be there, so turn that on in its own settings first.");
    }

    private static void DrawClicks(SpotterSettings settings, Action save)
    {
        if (PickAction("Click##spotClick", settings.Click) is { } click)
            Set(() => settings.Click = click);
        if (PickAction("Right-click##spotRightClick", settings.RightClick) is { } right)
            Set(() => settings.RightClick = right);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("In the player search, a right-click opens a menu with all of these instead.");
        if (PickAction("Shift-click##spotShiftClick", settings.ShiftClick) is { } shift)
            Set(() => settings.ShiftClick = shift);
        if (PickAction("Shift-right-click##spotShiftRightClick", settings.ShiftRightClick) is { } shiftRight)
            Set(() => settings.ShiftRightClick = shiftRight);
        ImGui.Spacing();

        void Set(Action change)
        {
            change();
            save();
        }
    }

    /// <summary>What was picked, else null.</summary>
    private static SpotAction? PickAction(string label, SpotAction now)
    {
        SpotAction? picked = null;
        ImGui.SetNextItemWidth(190f * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo(label, SpotClicks.Label(now)))
        {
            if (combo)
            {
                foreach (var action in SpotClicks.Actions)
                    if (ImGui.Selectable(SpotClicks.Label(action), action == now))
                        picked = action;
            }
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("On the eye in Spotter's list, and on the names in Targeting you,\nthe auto-paused people and the player search.\n" +
                             "The arrow is the game's focus target. The same click lets go of it again.\n" +
                             "/tell opens the chat with their name, and the rest is up to you.");
        return picked;
    }

    private static void DrawSorts(SpotterSettings settings, Action save)
    {
        ImGui.TextUnformatted("In the sort menu");
        using var indent = ImRaii.PushIndent();
        var second = ImGui.GetCursorPosX() + 130f * ImGuiHelpers.GlobalScale;
        for (var i = 0; i < SpotSorts.All.Length; i++)
        {
            if (i % 2 == 1)
                ImGui.SameLine(second);

            var sort = SpotSorts.All[i];
            var shown = !settings.HiddenSorts.Contains(sort);
            var last = shown && !SpotSorts.CanHide(settings.HiddenSorts, sort);
            using var off = ImRaii.Disabled(last);
            if (!Tick($"{SpotSorts.Label(sort)}##spotSort{sort}", shown, "The one you are using right now stays in the menu until you pick another."))
                continue;

            if (shown)
                settings.HiddenSorts.Add(sort);
            else
                settings.HiddenSorts.Remove(sort);
            save();
        }
    }

    private static void DrawOpenedProfiles(SpotterSettings settings, Action save)
    {
        if (Tick("Color profiles I already opened##spotOpened", settings.MarkOpenedProfiles,
                "The profile icon gets another color once you opened that profile from Spotter."))
        {
            settings.MarkOpenedProfiles = !settings.MarkOpenedProfiles;
            save();
        }

        if (!settings.MarkOpenedProfiles)
            return;

        if (Color("Color of opened profiles##spotOpenedColor", settings.OpenedProfileColor) is { } opened)
            settings.OpenedProfileColor = opened;

        ImGui.SetNextItemWidth(110f * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("Remember for##spotOpenedDays", OpenedProfiles.Label(settings.OpenedProfileDays)))
        {
            if (combo)
            {
                foreach (var days in OpenedProfiles.Days)
                {
                    if (!ImGui.Selectable(OpenedProfiles.Label(days), days == settings.OpenedProfileDays))
                        continue;

                    settings.OpenedProfileDays = days;
                    save();
                }
            }
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Counted from the last time you opened it. After that the icon has its normal color again.");

        using (ImRaii.Disabled(settings.OpenedProfiles.Count == 0))
        {
            if (ImGui.Button("Forget opened profiles##spotOpenedForget"))
            {
                settings.OpenedProfiles.Clear();
                save();
            }
        }
    }

    private static void DrawTargeting(SpotterSettings settings, Action save)
    {
        if (Tick("Show who targets me##spotTrack", settings.TrackTargeting,
                "They go to the top of the list with a glow, and the clock button opens a small window with who did it before.\n" +
                "Off in PvP. The history is forgotten when you close the game."))
        {
            settings.TrackTargeting = !settings.TrackTargeting;
            save();
        }

        using (ImRaii.Disabled(!settings.TrackTargeting))
        {
            if (Tick("Not on top while \"Targeting you\" is open##spotApart", settings.TargetsApart,
                    "Whoever targets you is not moved to the top of Spotter while you can see them in the small window.\n" +
                    "Your pairs stay at their usual place with the glow. Strangers are not added when other players are hidden."))
            {
                settings.TargetsApart = !settings.TargetsApart;
                save();
            }

            DrawSound(settings, save);
        }

        ImGui.Spacing();
    }

    /// <summary>The dot in the world. It needs to know who targets you.</summary>
    public static void DrawDots(SpotterSettings settings, Action save)
    {
        if (!settings.TrackTargeting)
        {
            ImGui.TextWrapped("The dot needs \"Show who targets me\", which is turned off in the options.");
            if (ImGui.Button("Turn it on##spotTrackForDot"))
            {
                settings.TrackTargeting = true;
                save();
            }
        }

        using (ImRaii.Disabled(!settings.TrackTargeting))
            DrawDot(settings, save);
    }

    private static void DrawDot(SpotterSettings settings, Action save)
    {
        if (Tick("Put a dot on who targets me##spotDot", settings.TargetDot,
                "A dot in the world on everyone who targets you right now, also while Spotter is closed.\n" +
                "It goes under the game's windows. While you change it below, one shows on yourself."))
        {
            settings.TargetDot = !settings.TargetDot;
            save();
        }

        if (!settings.TargetDot)
            return;

        using var indent = ImRaii.PushIndent();
        var color = settings.TargetDotColor;
        if (ImGui.ColorEdit4("Color of the dot##spotDotColor", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar))
        {
            settings.TargetDotColor = color;
            _unsaved = true;
            _dotFrame = ImGui.GetFrameCount();
        }

        if (Slider("Size##spotDotSize", settings.TargetDotSize, 1f, 40f, "%.0f px") is { } size)
            settings.TargetDotSize = size;
        if (Slider("Height##spotDotHeight", settings.TargetDotHeight, 0f, 4f, "%.1f yalms") is { } height)
            settings.TargetDotHeight = height;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("0 is on the ground at their feet, about 2 is above the head of most people.");

        if (Tick("Dark edge##spotDotEdge", settings.TargetDotEdge, "So the dot also shows on something with the same color."))
        {
            settings.TargetDotEdge = !settings.TargetDotEdge;
            save();
        }
    }

    /// <summary>A slider for the dot, which shows on yourself while it is held. The new value while it is moved, else null.</summary>
    private static float? Slider(string label, float value, float least, float most, string format)
    {
        ImGui.SetNextItemWidth(130f * ImGuiHelpers.GlobalScale);
        var moved = ImGui.SliderFloat(label, ref value, least, most, format);
        if (ImGui.IsItemActive())
            _dotFrame = ImGui.GetFrameCount();
        if (!moved)
            return null;

        _unsaved = true;
        return Math.Clamp(value, least, most);
    }

    private static void DrawBar(SpotterSettings settings, Action save)
    {
        if (Tick("Show Spotter in the server info bar##spotBarEye", settings.BarEye,
                "Click it to open Spotter, right-click it for who targeted you.\nIts place in the bar is set in Dalamud's own settings."))
        {
            settings.BarEye = !settings.BarEye;
            save();
        }

        using (ImRaii.Disabled(!settings.BarEye))
        {
            DrawSymbols(settings, save);
            if (Tick("Same color as the rest of the bar##spotBarSame", settings.BarEyeLikeBar, "Turn this off to pick a color for the symbol."))
            {
                settings.BarEyeLikeBar = !settings.BarEyeLikeBar;
                save();
            }

            if (!settings.BarEyeLikeBar && Color("Color of the symbol##spotBarColor", settings.BarEyeColor) is { } eye)
                settings.BarEyeColor = eye;
        }

        ImGui.Spacing();
    }

    /// <summary>The symbol for the bar, and a menu with all others when it is clicked.</summary>
    private static void DrawSymbols(SpotterSettings settings, Action save)
    {
        var size = new Vector2(ImGui.GetFrameHeight() * 1.3f);
        if (DrawSymbol("now", settings.BarSymbol, false, size))
            ImGui.OpenPopup("spotBarSymbols");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Click to pick another symbol");
        ImGui.SameLine();
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (size.Y - ImGui.GetTextLineHeight()) / 2f);
        ImGui.TextUnformatted("Symbol");

        using var popup = ImRaii.Popup("spotBarSymbols");
        if (!popup)
            return;

        var style = ImGui.GetStyle();
        var room = new Vector2(SymbolsPerLine * (size.X + style.ItemSpacing.X) + style.ScrollbarSize, SymbolLines * (size.Y + style.ItemSpacing.Y));
        using var list = ImRaii.Child("symbols", room, false);
        if (!list)
            return;

        for (var i = 0; i < Symbols.Length; i++)
        {
            if (i % SymbolsPerLine != 0)
                ImGui.SameLine();
            if (DrawSymbol($"symbol{i}", Symbols[i], Symbols[i] == settings.BarSymbol, size))
            {
                settings.BarSymbol = Symbols[i];
                save();
                ImGui.CloseCurrentPopup();
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Symbols[i] == 0
                    ? "Eye\nThe game has none, so Spotter draws it. At the edge of a window it can be a pixel off."
                    : ((SeIconChar)Symbols[i]).ToString());
        }
    }

    private static bool DrawSymbol(string id, int symbol, bool on, Vector2 size)
    {
        using var back = ImRaii.PushColor(ImGuiCol.Button, SpotDraw.StyleColor(ImGuiCol.CheckMark) with { W = 0.28f }, on);
        using var font = ImRaii.PushFont(UiBuilder.IconFont, symbol == 0);
        return ImGui.Button($"{(symbol == 0 ? FontAwesomeIcon.Eye.ToIconString() : ((char)symbol).ToString())}##{id}", size);
    }

    private static void DrawColors(SpotterSettings settings, Action save)
    {
        var style = ImGui.GetStyle();
        var behind = ImGui.GetCursorPosX() + ImGui.GetFrameHeight() + style.ItemInnerSpacing.X +
                     ImGui.CalcTextSize(SpotKinds.Label(SpotKind.OtherSync)).X + style.ItemSpacing.X * 2f;
        foreach (var kind in Kinds)
        {
            var color = settings.Color(kind);
            if (ImGui.ColorEdit4($"{SpotKinds.Label(kind)}##spot{kind}", ref color, ImGuiColorEditFlags.NoInputs))
            {
                settings.SetColor(kind, color);
                _unsaved = true;
            }

            if (kind is SpotKind.Player or SpotKind.Npc)
                continue;

            ImGui.SameLine(behind);
            if (Tick($"In-game names##spotNames{kind}", settings.NamesInGame(kind),
                    "Also gives the names above their heads this color, for everyone you are paired with there.\n" +
                    "Not while one of you has paused the other, or their mods are held back because of your limits.\n" +
                    "Works while Spotter is closed. Off in PvP. Only you see it."))
            {
                settings.SetNamesInGame(kind, !settings.NamesInGame(kind));
                save();
            }
        }

        var glow = settings.GlowColor;
        if (ImGui.ColorEdit4("Glow of who targets me##spotGlow", ref glow, ImGuiColorEditFlags.NoInputs))
        {
            settings.GlowColor = glow;
            _unsaved = true;
        }

        DrawNames(settings, save);
        ImGui.Spacing();
        if (ImGui.Button("Back to the default colors"))
        {
            foreach (var kind in Kinds)
                settings.SetColor(kind, SpotterSettings.DefaultColor(kind));
            settings.GlowColor = SpotterSettings.DefaultGlow;
            settings.Background = settings.TargetsBackground = Vector3.Zero;
            settings.ButtonColor = SpotterSettings.DefaultButton;
            settings.BarEyeColor = SpotterSettings.DefaultBarEye;
            settings.OpenedProfileColor = SpotterSettings.DefaultOpenedProfile;
            settings.SortNumberColor = SpotterSettings.DefaultSortNumber;
            settings.TargetDotColor = SpotterSettings.DefaultTargetDot;
            settings.WatchedColor = SpotterSettings.DefaultWatched;
            _unsaved = true;
        }
    }

    /// <summary>What goes for the colored names of every sync plugin.</summary>
    private static void DrawNames(SpotterSettings settings, Action save)
    {
        ImGui.Spacing();
        ImGui.TextUnformatted("In-game names: don't color");
        using (ImRaii.PushIndent())
        {
            if (Tick("Friends##spotNamesFriends", settings.NamesKeepFriends, "Their names keep the color the game gives them, also when you are paired."))
            {
                settings.NamesKeepFriends = !settings.NamesKeepFriends;
                save();
            }

            if (Tick("Party members##spotNamesParty", settings.NamesKeepParty, "The same for your party and alliance."))
            {
                settings.NamesKeepParty = !settings.NamesKeepParty;
                save();
            }
        }

        ImGui.TextUnformatted("In-game names: also color");
        using (ImRaii.PushIndent())
        {
            if (Tick("Free company tags##spotNamesTag", settings.NamesColorTag,
                    "The tag behind a colored name gets the same color, also when it says Wanderer, Traveler or Voyager."))
            {
                settings.NamesColorTag = !settings.NamesColorTag;
                save();
            }

            if (Tick("Titles##spotNamesTitle", settings.NamesColorTitle, "The title of a colored name gets the same color."))
            {
                settings.NamesColorTitle = !settings.NamesColorTitle;
                save();
            }
        }
    }

    /// <summary>A checkbox with a tooltip. True when it was clicked.</summary>
    public static bool Tick(string label, bool on, string tip)
    {
        var clicked = ImGui.Checkbox(label, ref on);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tip);
        return clicked;
    }

    /// <summary>A color without transparency. The new one while it is changed, else null.</summary>
    public static Vector3? Color(string label, Vector3 color)
    {
        if (!ImGui.ColorEdit3(label, ref color, ImGuiColorEditFlags.NoInputs))
            return null;

        _unsaved = true;
        return color;
    }

    /// <summary>A slider from 0 to 100%. The new value from 0 to 1 while it is moved, else null.</summary>
    private static float? Percent(string label, float value, string tip)
    {
        var percent = (int)MathF.Round(value * 100f);
        ImGui.SetNextItemWidth(130f * ImGuiHelpers.GlobalScale);
        var moved = ImGui.SliderInt(label, ref percent, 0, 100, "%d%%");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(tip);
        if (!moved)
            return null;

        _unsaved = true;
        return Math.Clamp(percent, 0, 100) / 100f;
    }

    private static void DrawSound(SpotterSettings settings, Action save)
    {
        if (Tick("Play a sound when someone targets me##spotSound", settings.TargetSound,
                "Follows the game's System Sounds volume, like the /tell alert."))
        {
            settings.TargetSound = !settings.TargetSound;
            save();
        }

        PickSound("spotSound", settings.TargetSoundNumber, "who targets you", picked =>
        {
            settings.TargetSoundNumber = picked;
            save();
        });

        using (ImRaii.Disabled(!settings.TargetSound))
        {
            var step = TargetChime.StepOf(settings.TargetSoundAgain);
            ImGui.SetNextItemWidth(130f * ImGuiHelpers.GlobalScale);
            if (ImGui.SliderInt("Wait for the same person##spotSoundAgain", ref step, 0, TargetChime.Steps.Length - 1, TargetChime.Label(settings.TargetSoundAgain),
                    ImGuiSliderFlags.NoInput))
            {
                settings.TargetSoundAgain = TargetChime.Steps[Math.Clamp(step, 0, TargetChime.Steps.Length - 1)];
                _unsaved = true;
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("When somebody stops targeting you and starts again within this time, there is no second sound.\n" +
                             "It counts from when they stopped. Somebody else can still set it off.");
    }

    /// <summary>How wide <see cref="PickSound"/> is, with its button.</summary>
    public static float SoundWidth
    {
        get
        {
            using var font = ImRaii.PushFont(UiBuilder.IconFont);
            return 100f * ImGuiHelpers.GlobalScale + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(PlayIcon).X + ImGui.GetStyle().FramePadding.X * 2f;
        }
    }

    /// <summary>The menu with all sounds, one to make a new one from a file, and a button to hear the one that is picked.</summary>
    /// <param name="forWhat">For the title of the window where a file is cut.</param>
    /// <param name="set">Gets the new one, which can be later when it is cut first.</param>
    /// <param name="room">When something comes behind it in the line, how much that needs. The menu gets a bit narrower for it.</param>
    /// <param name="silent">"No sound" can be picked too, which is 0.</param>
    /// <param name="volume">For the button, 1 for as loud as it is.</param>
    public static void PickSound(string id, int sound, string forWhat, Action<int> set, float room = 0f, bool silent = false, float volume = 1f)
    {
        int? picked = null;
        var width = 100f * ImGuiHelpers.GlobalScale;
        if (room > 0f)
            width = Math.Clamp(ImGui.GetContentRegionAvail().X - room - ImGui.GetFrameHeight() * 1.3f - ImGui.GetStyle().ItemSpacing.X, width * 0.84f, width);
        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo($"##{id}Number", OwnSounds.Label(SpotSounds.Settings, sound)))
        {
            if (combo)
            {
                if (silent && ImGui.Selectable("No sound", sound == 0))
                    picked = 0;
                foreach (var own in SpotSounds.Settings.OwnSounds)
                    if (ImGui.Selectable($"{own.Name}##own{own.Id}", own.Id == sound))
                        picked = own.Id;
                if (ImGui.Selectable("Custom..."))
                    Sounds?.Import(forWhat, set);
                Hint("Pick an mp3 and cut out the part you like");
                for (var number = 1; number <= GameSounds.Count; number++)
                    if (ImGui.Selectable($"Sound {number}", number == sound))
                        picked = number;
            }
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(sound == 0 ? "The game's own chat sounds, and yours" : OwnSounds.IsOwn(sound) ? OwnSounds.Label(SpotSounds.Settings, sound) : $"The game's own chat sounds, and yours. This one is <se.{sound}>.");

        ImGui.SameLine();
        bool play;
        using (ImRaii.Disabled(sound == 0))
        using (ImRaii.PushFont(UiBuilder.IconFont))
            play = ImGui.Button($"{PlayIcon}##{id}Play");
        if (play)
            SpotSounds.Play(sound, volume);
        Hint("Hear this sound");
        if (picked is { } other)
            set(other);
    }

    private static void Hint(string text)
    {
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }

    /// <summary>What happens when somebody from the player search comes near, in one line at the bottom of that window.</summary>
    /// <param name="room">To leave free at the right end of the line.</param>
    public static void DrawWatched(SpotterSettings settings, Action save, float room)
    {
        var color = settings.WatchedColor;
        if (ImGui.ColorEdit4("##spotWatchedColor", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha))
        {
            settings.WatchedColor = color;
            _unsaved = true;
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The color of their names");

        ImGui.SameLine();
        if (Tick("In-game##spotWatchedNames", settings.WatchedNames,
                "Also gives the name above their head this color, even for friends and party members.\nOff in PvP. Only you see it."))
        {
            settings.WatchedNames = !settings.WatchedNames;
            save();
        }

        ImGui.SameLine();
        if (Tick("Sound##spotWatchedSound", settings.WatchedSound,
                "Plays when one of them comes near, also while Spotter is closed. Off in PvP.\n" +
                "Right-click a name or a folder in the list to give it another sound. Without this tick, all of them are silent.\n" +
                "A group that comes together makes one sound.\nThe same person can only set it off again after they were gone for a minute."))
        {
            settings.WatchedSound = !settings.WatchedSound;
            save();
        }

        ImGui.SameLine();
        PickSound("spotWatchedSound", settings.WatchedSoundNumber, "the player search", picked =>
        {
            settings.WatchedSoundNumber = picked;
            save();
        }, room);
    }

    /// <summary>
    /// Dragging through a color or a slider changes it every frame, so it is written once the mouse is let go. Also to be called where
    /// the menu can close before that.
    /// </summary>
    public static void SaveWhenDone(Action save)
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            SaveNow(save);
    }

    public static void SaveNow(Action save)
    {
        if (!_unsaved)
            return;

        _unsaved = false;
        save();
    }
}
