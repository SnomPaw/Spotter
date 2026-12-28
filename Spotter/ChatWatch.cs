using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;

namespace Spotter;

/// <summary>
/// Colors the words you picked in the chat, and plays their sound when somebody else says one. What was said is neither kept
/// nor written to the log.
/// </summary>
public sealed class ChatWatch : IDisposable
{
    private static ChatPlace? PlaceOf(XivChatType type)
        => type switch
        {
            XivChatType.Say => ChatPlace.Say,
            XivChatType.Yell => ChatPlace.Yell,
            XivChatType.Shout => ChatPlace.Shout,
            XivChatType.TellIncoming or XivChatType.TellOutgoing => ChatPlace.Tell,
            XivChatType.Party or XivChatType.CrossParty => ChatPlace.Party,
            XivChatType.Alliance => ChatPlace.Alliance,
            XivChatType.FreeCompany => ChatPlace.FreeCompany,
            XivChatType.Ls1 or XivChatType.Ls2 or XivChatType.Ls3 or XivChatType.Ls4 or
                XivChatType.Ls5 or XivChatType.Ls6 or XivChatType.Ls7 or XivChatType.Ls8 => ChatPlace.Linkshell,
            XivChatType.CrossLinkShell1 or XivChatType.CrossLinkShell2 or XivChatType.CrossLinkShell3 or XivChatType.CrossLinkShell4 or
                XivChatType.CrossLinkShell5 or XivChatType.CrossLinkShell6 or XivChatType.CrossLinkShell7 or XivChatType.CrossLinkShell8 => ChatPlace.CrossLinkshell,
            XivChatType.NoviceNetwork => ChatPlace.NoviceNetwork,
            XivChatType.PvPTeam => ChatPlace.PvpTeam,
            XivChatType.CustomEmote => ChatPlace.Emote,
            _ => null
        };

    private readonly IChatGui _chat;
    private readonly IObjectTable _objects;
    private readonly IFramework _framework;
    private readonly SpotterSettings _settings;
    private readonly Action<string> _log;
    private readonly PingQueue _pings = new();
    private string _lastFailure = string.Empty;

    public ChatWatch(IChatGui chat, IObjectTable objects, IFramework framework, SpotterSettings settings, Action<string> log)
    {
        _chat = chat;
        _objects = objects;
        _framework = framework;
        _settings = settings;
        _log = log;
        // This one comes after all plugins could hide a message, and is made for changing how it looks.
        _chat.CheckMessageHandled += OnMessage;
        _framework.Update += PlayPings;
    }

    public void Dispose()
    {
        _chat.CheckMessageHandled -= OnMessage;
        _framework.Update -= PlayPings;
    }

    private void PlayPings(IFramework framework)
    {
        if (_pings.Empty)
            return;

        // It was turned off while they still play.
        if (!PingsEveryTime)
            _pings.Clear();
        else if (_pings.Due(Environment.TickCount64) is { } ping)
            SpotSounds.Play(ping.Sound, ping.Volume);
    }

    /// <summary>A sound for each word in a message, instead of one for all of them.</summary>
    private bool PingsEveryTime => _settings.PingEveryMatch || EasterEggs.PingsEveryTime(_settings, _objects[0]?.Name.TextValue);

    private void OnMessage(IHandleableChatMessage message)
    {
        if (_settings.Words.Count == 0 || PlaceOf(message.LogKind) is not { } place || _settings.WordsNotIn.Contains(place))
            return;

        try
        {
            var found = new List<ChatWord>();
            var payloads = Marked(message.Message.Payloads, found);
            if (found.Count == 0)
                return;

            message.Message = new SeString(payloads);
            if (IsOwn(message) && !_settings.PingOwnMessages || found.Find(w => w.Sound > 0) is not { } loud)
                return;

            if (PingsEveryTime)
            {
                _log($"Chat words were said ({message.LogKind}): {_pings.Add(found.Where(w => w.Sound > 0).Select(w => new Ping(w.Sound, w.Volume)))} sounds.");
                return;
            }

            SpotSounds.Play(loud.Sound, loud.Volume);
            _log($"A chat word was said ({message.LogKind}): {(OwnSounds.IsOwn(loud.Sound) ? "a sound of your own" : $"sound {loud.Sound}")}.");
        }
        catch (Exception ex)
        {
            if (_lastFailure == ex.Message)
                return;

            _lastFailure = ex.Message;
            _log($"A chat message could not be searched for words: {ex}");
        }
    }

    /// <summary>The message with the words marked. Links stay as they are, or they could not be clicked anymore.</summary>
    private List<Payload> Marked(IEnumerable<Payload> message, List<ChatWord> found)
    {
        var marked = new List<Payload>();
        var inLink = false;
        foreach (var payload in message)
        {
            if (payload is RawPayload raw && raw.Equals(RawPayload.LinkTerminator))
                inLink = false;
            else if (payload is ItemPayload or PlayerPayload or MapLinkPayload or QuestPayload or StatusPayload or PartyFinderPayload or DalamudLinkPayload)
                inLink = true;

            if (inLink || payload is not TextPayload { Text: { Length: > 0 } text } || ChatWords.Find(text, _settings.Words, _settings.WordsWhole) is not { Count: > 0 } words)
            {
                marked.Add(payload);
                continue;
            }

            var at = 0;
            var mark = _settings.WordsGlow ? NameColor.Edge : NameColor.Letters;
            foreach (var word in words)
            {
                if (word.Start > at)
                    marked.Add(new TextPayload(text[at..word.Start]));
                at = word.Start + word.Length;
                marked.Add(new RawPayload(NameColor.Start(mark, NameColor.Pack(new Vector4(word.Word.Color, 1f)))));
                marked.Add(new TextPayload(text[word.Start..at]));
                marked.Add(new RawPayload(NameColor.End(mark)));
                found.Add(word.Word);
            }

            if (at < text.Length)
                marked.Add(new TextPayload(text[at..]));
        }

        return marked;
    }

    /// <summary>The names of others are links in the chat, your own is not.</summary>
    private bool IsOwn(IChatMessage message)
        => message.LogKind == XivChatType.TellOutgoing || message.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault() is not { } sender ||
           sender.PlayerName == _objects[0]?.Name.TextValue;
}
