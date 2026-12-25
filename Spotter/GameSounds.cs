using System;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Spotter;

/// <summary>
/// The 16 sounds of the chat (se.1 to se.16), which the /tell alert uses too. The game plays them itself, so they follow its
/// System Sounds volume and are never louder than that alert.
/// </summary>
public static class GameSounds
{
    public const int Count = 16;

    public static void Play(int number) => UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(number, 1, Count));
}
