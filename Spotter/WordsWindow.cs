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
    private static readonly string PlacesIcon = FontAwesomeIcon.Filter.ToIconString();
    private static readonly string RemoveIcon = FontAwesomeIcon.TrashAlt.ToIconString();

    private readonly SpotterHost _host;
    private readonly SpotLook _look;
    private string _typed = string.Empty;

    public WindowFinder Finder { get; }

    public WordsWindow(SpotterHost host) : base("Chat words###SpotterWords")
    {
        _host = host;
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
        ImGui.Dummy(new Vector2(room, ImGui.GetFrameHeight()));
        if (text != word.Text)
            Tip(word.Text);

        ImGui.SameLine(soundAt);
        if (SpotterSettingsUi.PickSound("sound", word.Sound, silent: true) is { } sound)
        {
            word.Sound = sound;
            _host.Save();
        }

        ImGui.SameLine(end - ButtonSize.X);
        bool remove;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            remove = ImGui.Button($"{RemoveIcon}##remove", ButtonSize);
        Tip("Do not notice this word anymore");
        return remove;
    }

    private void DrawOptions()
    {
        var settings = _host.Settings;
        if (SpotterSettingsUi.Tick("Whole words only##spotWordsWhole", settings.WordsWhole,
                "With \"Moon\" in the list, \"Moon!\" and \"moon\" count, but \"Moonlit\" does not.\nCapital letters never matter."))
        {
            settings.WordsWhole = !settings.WordsWhole;
            _host.Save();
        }

        ImGui.SameLine();
        if (SpotterSettingsUi.Tick("Glow##spotWordsGlow", settings.WordsGlow,
                "The words keep the color of the chat and get a glow around them in their own color, instead of being colored."))
        {
            settings.WordsGlow = !settings.WordsGlow;
            _host.Save();
        }

        DrawPlaces();
    }

    /// <summary>Which channels count, in the bottom right corner.</summary>
    private void DrawPlaces()
    {
        var off = _host.Settings.WordsNotIn;
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0f, ImGui.GetContentRegionAvail().X - ButtonSize.X));
        bool pressed;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            pressed = ImGui.Button($"{PlacesIcon}##places", ButtonSize);
        if (pressed)
            ImGui.OpenPopup("wordsPlaces");
        Tip($"Pick the chat channels\nNow: {ChatPlaces.Text(off)}");

        using var popup = ImRaii.Popup("wordsPlaces");
        if (!popup)
            return;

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

        ImGui.Separator();
        var settings = _host.Settings;
        var bubbles = settings.WordsInBubbles;
        if (ImGui.Checkbox("Color in chat bubbles##placeBubbles", ref bubbles))
        {
            settings.WordsInBubbles = bubbles;
            _host.Save();
        }

        Tip("The words also have their color in the bubbles above people's heads.\nWithout this, they only have it in the chat.");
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
