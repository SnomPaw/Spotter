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

        switch (SpotClicks.Of(host.Settings, !left, ImGui.GetIO().KeyShift))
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
        }
    }
}
