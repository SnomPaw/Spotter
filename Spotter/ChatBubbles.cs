using System;
using System.Linq;
using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace Spotter;

/// <summary>
/// Keeps the colors of the chat words out of the chat bubbles. The game shows a bubble with the message as it went to the
/// chat, after <see cref="ChatWatch"/> marked the words, so this takes those marks out again on the way.
/// </summary>
public sealed unsafe class ChatBubbles : IDisposable
{
    private delegate void ShowBubble(nint module, ushort kind, Utf8String* sender, Utf8String* message, ushort world, byte isYou);

    private readonly SpotterSettings _settings;
    private readonly Action<string> _log;
    private readonly Hook<ShowBubble>? _show;
    private bool _worked;
    private bool _failed;

    public ChatBubbles(IGameInteropProvider interop, SpotterSettings settings, Action<string> log)
    {
        _settings = settings;
        _log = log;
        try
        {
            var address = RaptureLogModule.Addresses.ShowMiniTalkPlayer.Value;
            if (address == nint.Zero)
                throw new InvalidOperationException("no address");

            _show = interop.HookFromAddress<ShowBubble>(address, OnShow);
            _show.Enable();
        }
        catch (Exception ex)
        {
            _show?.Dispose();
            _show = null;
            log($"The game's chat bubbles were not found, so the chat words are colored in them too: {ex.Message}");
        }
    }

    public void Dispose() => _show?.Dispose();

    private void OnShow(nint module, ushort kind, Utf8String* sender, Utf8String* message, ushort world, byte isYou)
    {
        // The game's own text stays as it is: only the bubble gets the copy.
        var plain = Plain(message);
        _show!.Original(module, kind, sender, plain == null ? message : plain, world, isYou);
        if (plain != null)
            plain->Dtor(true);
    }

    /// <summary>A copy of the message without the marks, or null when there are none.</summary>
    private Utf8String* Plain(Utf8String* message)
    {
        if (message == null || _settings.WordsInBubbles || _settings.Words.Count == 0)
            return null;

        try
        {
            var mark = _settings.WordsGlow ? NameColor.Edge : NameColor.Letters;
            if (NameColor.Without(message->AsSpan(), mark, _settings.Words.Select(w => NameColor.Pack(new Vector4(w.Color, 1f)))) is not { } text)
                return null;

            if (!_worked)
                _log("The color of a chat word was left out of a chat bubble. This is only written the first time.");
            _worked = true;
            // It ends with a 0 for the game.
            byte[] whole = [.. text, 0];
            fixed (byte* start = whole)
                return Utf8String.FromSequence(start);
        }
        catch (Exception ex)
        {
            if (!_failed)
                _log($"The colors could not be left out of a chat bubble: {ex.Message}");
            _failed = true;
            return null;
        }
    }
}
