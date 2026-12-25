using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Spotter;

/// <summary>Whether the keyboard is used to write something, so Shift only means a capital letter.</summary>
public static unsafe class Typing
{
    /// <summary>In a field of the game, like the chat, or in one of a plugin.</summary>
    public static bool Now
    {
        get
        {
            if (ImGui.GetIO().WantTextInput)
                return true;

            var game = RaptureAtkModule.Instance();
            return game != null && ((AtkModule*)game)->IsTextInputActive();
        }
    }
}
