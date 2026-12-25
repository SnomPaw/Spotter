using System;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Spotter;

/// <summary>
/// Opens the chat for a /tell to somebody around you, like "Send Tell" in the game's own menu. What to say is still to be
/// written: this sends nothing. The game's function also reaches plugins that replace its chat window.
/// </summary>
public static unsafe class SpotTell
{
    /// <summary>What the game's menu gives as the reason: none, just somebody who was picked.</summary>
    private const ushort Direct = 0;

    /// <summary>In the next frame, when the click is over, so that it does not take the keyboard away from the chat again.</summary>
    public static void Start(SpotterHost host, ulong id)
        => host.Framework.RunOnTick(() => Open(host, id), delayTicks: 1);

    private static void Open(SpotterHost host, ulong id)
    {
        // Not an NPC, and not somebody who just left.
        if (host.Objects.SearchById(id) is not IPlayerCharacter player || player.Address == nint.Zero)
            return;

        Utf8String* name = null;
        Utf8String* world = null;
        try
        {
            var shell = RaptureShellModule.Instance();
            if (shell == null || player.HomeWorld.ValueNullable is not { } home)
                return;

            var character = (Character*)player.Address;
            name = Utf8String.FromString(player.Name.TextValue);
            world = Utf8String.FromString(home.Name.ExtractText());
            // Only for the next message: after that the chat is back where it was.
            if (!shell->SetContextTellTarget(name, world, (ushort)player.HomeWorld.RowId, character->AccountId, character->ContentId, Direct, false))
                host.Log("The game did not take the /tell.");
            else
                host.Framework.RunOnTick(() => Focus(host), delayTicks: 1);
        }
        catch (Exception ex)
        {
            host.Log($"The /tell could not be prepared: {ex.Message}");
        }
        finally
        {
            if (name != null)
                name->Dtor(true);
            if (world != null)
                world->Dtor(true);
        }
    }

    /// <summary>Puts the cursor into the chat, as if it was clicked. The function above only says who the message is for.</summary>
    private static void Focus(SpotterHost host)
    {
        try
        {
            var atk = RaptureAtkModule.Instance();
            var stage = AtkStage.Instance();
            var chat = (AddonChatLog*)host.Gui.GetAddonByName("ChatLog").Address;
            // Another plugin can have a chat of its own in place of the game's, and opens that by itself.
            if (atk == null || ((AtkModule*)atk)->IsTextInputActive() || stage == null || stage->AtkInputManager == null ||
                chat == null || !((AtkUnitBase*)chat)->IsVisible || chat->TextInput == null)
                return;

            var line = ((AtkComponentInputBase*)chat->TextInput)->CollisionNode;
            if (line == null || !stage->AtkInputManager->SetFocus((AtkResNode*)line, (AtkUnitBase*)chat, 0))
                host.Log("The chat did not open for the /tell.");
        }
        catch (Exception ex)
        {
            host.Log($"The chat could not be opened for a /tell: {ex.Message}");
        }
    }
}
