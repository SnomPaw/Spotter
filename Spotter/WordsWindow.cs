using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>The words that are noticed in the chat, each with its color and sound (<see cref="ChatWatch"/>).</summary>
public sealed class WordsWindow : Window
{
    private static readonly string AddIcon = FontAwesomeIcon.Plus.ToIconString();
    private static readonly string RemoveIcon = FontAwesomeIcon.TrashAlt.ToIconString();

    private readonly SpotterHost _host;
    private readonly SpotLook _look;
    private readonly SoundWindow _sounds;
    private string _typed = string.Empty;

    public WindowFinder Finder { get; }

    public WordsWindow(SpotterHost host, SoundWindow sounds) : base("Chat words###SpotterWords")
    {
        _host = host;
        _sounds = sounds;
        _look = new SpotLook(host.Settings);
        Finder = new WindowFinder(this, "Chat words", host.Login, host.Log);
        Size = new Vector2(375, 260);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(320, 160),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    private static Vector2 ButtonSize => new(ImGui.GetFrameHeight() * 1.3f, ImGui.GetFrameHeight());

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        var settings = _host.Settings;
        _look.Begin(this, settings.Background, settings.Opacity, false,
            fade: new SpotFading(settings.FadeOut, settings.FadedOpacity, SpotterSettingsUi.PreviewFade));
    }

    public override void PostDraw() => _look.End();

    public override void OnClose() => SpotterSettingsUi.SaveNow(_host.Save);

    public override void Draw()
    {
        _look.MouseOver = SpotDraw.MouseOverWindow();
        SpotterSettingsUi.SaveWhenDone(_host.Save);
        DrawAdd();

        var options = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
        using (var pane = ImRaii.Child("words", new Vector2(0, Math.Max(1f, ImGui.GetContentRegionAvail().Y - options)), false))
        {
            if (pane)
                DrawWords();
        }

        DrawOptions();
    }

    private void DrawAdd()
    {
        ImGui.SetNextItemWidth(Math.Max(1f, ImGui.GetContentRegionAvail().X - ButtonSize.X - ImGui.GetStyle().ItemSpacing.X));
        var entered = ImGui.InputTextWithHint("##word", "A word, or a few in a row", ref _typed, ChatWords.LongestText, ImGuiInputTextFlags.EnterReturnsTrue);
        // Ready for the next word, as in the player search. Enter in the empty field lets go of it.
        if (entered && !string.IsNullOrWhiteSpace(_typed))
            ImGui.SetKeyboardFocusHere(-1);

        ImGui.SameLine();
        using (ImRaii.Disabled(ChatWords.Clean(_typed) == null))
        {
            bool pressed;
            using (ImRaii.PushFont(UiBuilder.IconFont))
                pressed = ImGui.Button($"{AddIcon}##add", ButtonSize);
            entered |= pressed;
        }

        Tip("Notice this in the chat, or press Enter");
        if (!entered || ChatWords.Clean(_typed) == null)
            return;

        if (ChatWords.Add(_host.Settings.Words, _typed) != null)
            _host.Save();
        _typed = string.Empty;
    }

    private void DrawWords()
    {
        var words = _host.Settings.Words;
        if (words.Count == 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped("Add a word above, for example your name. When somebody says it in the chat, it is colored there and you hear a sound.");
            return;
        }

        ChatWord? removed = null;
        foreach (var word in words)
            if (DrawWord(word))
                removed = word;
        if (removed != null && words.Remove(removed))
            _host.Save();
    }

    /// <summary>True when this word is to be removed.</summary>
    private bool DrawWord(ChatWord word)
    {
        using var id = ImRaii.PushId(RuntimeHelpers.GetHashCode(word));
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        if (SpotterSettingsUi.Color("##color", word.Color) is { } color)
            word.Color = color;
        Tip("The color of this word in the chat");

        ImGui.SameLine();
        var soundWidth = SpotterSettingsUi.SoundWidth;
        var soundAt = MathF.Floor(end - ButtonSize.X - spacing - soundWidth);
        var room = Math.Max(1f, soundAt - spacing - ImGui.GetCursorPosX());
        var at = ImGui.GetCursorScreenPos() + new Vector2(0f, (ImGui.GetFrameHeight() - ImGui.GetTextLineHeight()) / 2f);
        var text = SpotDraw.Fit(word.Text, room);
        // As it will look in the chat.
        var solid = new Vector4(word.Color, 1f);
        if (_host.Settings.WordsGlow)
            SpotDraw.Glow(at, text, solid);
        SpotDraw.EdgedText(at, _host.Settings.WordsGlow ? SpotDraw.StyleColor(ImGuiCol.Text) : solid, text);
        ImGui.InvisibleButton("word", new Vector2(room, ImGui.GetFrameHeight()));
        Tip($"{(text == word.Text ? string.Empty : $"{word.Text}\n")}Right-click for the volume and custom sounds");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            ImGui.OpenPopup("wordMenu");
        DrawMenu(word);

        ImGui.SameLine(soundAt);
        SpotterSettingsUi.PickSound("sound", word.Sound, $"\"{word.Text}\"", sound => SetSound(word, sound), silent: true, volume: word.Volume);

        ImGui.SameLine(end - ButtonSize.X);
        bool remove;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            remove = ImGui.Button($"{RemoveIcon}##remove", ButtonSize);
        Tip("Do not notice this word anymore");
        return remove;
    }

    private void SetSound(ChatWord word, int sound)
    {
        word.Sound = sound;
        word.Volume = Math.Min(word.Volume, ChatWord.Loudest(sound));
        _host.Save();
    }

    /// <summary>The menu of a right-click on a word. Which sound it has is picked in its line.</summary>
    private void DrawMenu(ChatWord word)
    {
        using var popup = ImRaii.Popup("wordMenu");
        if (!popup)
            return;

        ImGui.TextDisabled(word.Text);
        ImGui.Separator();
        var percent = (int)MathF.Round(word.Volume * 100f);
        ImGui.SetNextItemWidth(170f * ImGuiHelpers.GlobalScale);
        using (ImRaii.Disabled(word.Sound == 0))
            if (ImGui.SliderInt("##volume", ref percent, 0, (int)(ChatWord.Loudest(word.Sound) * 100f), "Volume %d%%"))
                word.Volume = Math.Clamp(percent / 100f, 0f, ChatWord.Loudest(word.Sound));
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            _host.Save();
            SpotSounds.Play(word.Sound, word.Volume);
        }

        Tip(word.Sound == 0 ? "It has no sound." : "Only for this word. You hear it when you let go.");
        ImGui.Separator();
        if (ImGui.Selectable("Custom sound..."))
            _sounds.Import($"\"{word.Text}\"", sound => SetSound(word, sound));
        Tip("Pick an mp3 and cut out the part you like");
        if (OwnSounds.Find(_host.Settings, word.Sound) is { } own && ImGui.Selectable("Edit this sound..."))
            _sounds.Edit(own);
        if (_host.Settings.OwnSounds.Count > 0 && ImGui.Selectable("My sounds..."))
            _sounds.Finder.Show();
    }

    /// <summary>What counts, and what happens then, under the list.</summary>
    private void DrawOptions()
    {
        if (ImGui.Button("Channels"))
            ImGui.OpenPopup("wordsPlaces");
        Tip($"Pick the chat channels\nNow: {ChatPlaces.Text(_host.Settings.WordsNotIn)}");
        DrawPlaces();

        ImGui.SameLine();
        if (ImGui.Button("Options"))
            ImGui.OpenPopup("wordsOptions");
        DrawMore();
    }

    private void DrawPlaces()
    {
        using var popup = ImRaii.Popup("wordsPlaces");
        if (!popup)
            return;

        var off = _host.Settings.WordsNotIn;
        ImGui.TextUnformatted("Look for the words in");
        foreach (var place in ChatPlaces.All)
        {
            var on = !off.Contains(place);
            if (!ImGui.Checkbox($"{ChatPlaces.Label(place)}##place{place}", ref on))
                continue;

            ChatPlaces.Set(off, place, on);
            _host.Save();
        }

        if (ImGui.Button("All##places"))
            SetAll(true);
        ImGui.SameLine();
        if (ImGui.Button("None##places"))
            SetAll(false);
    }

    private void DrawMore()
    {
        using var popup = ImRaii.Popup("wordsOptions");
        if (!popup)
            return;

        var settings = _host.Settings;
        if (SpotterSettingsUi.Tick("Whole words only##spotWordsWhole", settings.WordsWhole,
                "With \"Moon\" in the list, \"Moon!\" and \"moon\" count, but \"Moonlit\" does not.\nCapital letters never matter."))
            Save(() => settings.WordsWhole = !settings.WordsWhole);
        if (SpotterSettingsUi.Tick("Glow instead of color##spotWordsGlow", settings.WordsGlow,
                "The words keep the color of the chat and get a glow around them in their own color."))
            Save(() => settings.WordsGlow = !settings.WordsGlow);
        if (SpotterSettingsUi.Tick("Also in chat bubbles##spotWordsBubbles", settings.WordsInBubbles,
                "The words also have their color in the bubbles above people's heads.\nWithout this, they only have it in the chat."))
            Save(() => settings.WordsInBubbles = !settings.WordsInBubbles);
        ImGui.Separator();
        if (SpotterSettingsUi.Tick("Ping on my own messages##spotPingOwn", settings.PingOwnMessages,
                "Also plays the sound when you say one of the words yourself."))
            Save(() => settings.PingOwnMessages = !settings.PingOwnMessages);
        if (SpotterSettingsUi.Tick("Ping for every match##spotPingEvery", settings.PingEveryMatch,
                $"When the words are in one message more than once, the sound plays that many times, up to {PingQueue.Most}.\nWithout this it plays once per message."))
            Save(() => settings.PingEveryMatch = !settings.PingEveryMatch);
    }

    private void Save(Action change)
    {
        change();
        _host.Save();
    }

    private void SetAll(bool on)
    {
        ChatPlaces.SetAll(_host.Settings.WordsNotIn, on);
        _host.Save();
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text);
    }
}
