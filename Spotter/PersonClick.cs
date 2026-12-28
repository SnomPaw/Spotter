using Dalamud.Bindings.ImGui;

namespace Spotter;

/// <summary>Does what the settings say for a click on somebody (<see cref="SpotClicks"/>).</summary>
public static class PersonClick
{
    /// <param name="left">They were clicked with the left button.</param>
    /// <param name="right">The same with the right one.</param>
    public static void Do(SpotterHost host, SpotPointer pointer, ulong id, bool left, bool right)
    {
        if (!left && !right)
            return;

        Do(host, pointer, id, SpotClicks.Of(host.Settings, !left, ImGui.GetIO().KeyShift));
    }

    public static void Do(SpotterHost host, SpotPointer pointer, ulong id, SpotAction action)
    {
        switch (action)
        {
            case SpotAction.Arrow:
                pointer.Toggle(id);
                break;
            case SpotAction.Target:
                host.Targets.Target = host.Objects.SearchById(id);
                break;
            case SpotAction.Tell:
                SpotTell.Start(host, id);
                break;
            case SpotAction.Plate:
                SpotPlate.Open(host, id);
                break;
        }
    }
}
