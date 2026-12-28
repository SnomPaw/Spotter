using System;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace Spotter;

/// <summary>Opens the adventurer plate of somebody around you, like "View Adventurer Plate" in the game's own menu.</summary>
public static unsafe class SpotPlate
{
    public static void Open(SpotterHost host, ulong id)
        => host.Framework.RunOnTick(() =>
        {
            // Not an NPC, and not somebody who just left.
            if (host.Objects.SearchById(id) is not IPlayerCharacter player || player.Address == nint.Zero)
                return;

            try
            {
                var module = AgentModule.Instance();
                var plate = module == null ? null : (AgentCharaCard*)module->GetAgentByInternalId(AgentId.CharaCard);
                if (plate != null)
                    plate->OpenCharaCard((GameObject*)player.Address);
            }
            catch (Exception ex)
            {
                host.Log($"The adventurer plate could not be opened: {ex.Message}");
            }
        }, delayTicks: 1);
}
