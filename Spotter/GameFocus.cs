using Dalamud.Plugin.Services;

namespace Spotter;

public sealed class GameFocus(ITargetManager targets, IObjectTable objects) : ISpotFocus
{
    public ulong Current => targets.FocusTarget?.GameObjectId ?? 0;

    public bool Exists(ulong id) => objects.SearchById(id) != null;

    public void Set(ulong id) => targets.FocusTarget = id == 0 ? null : objects.SearchById(id);
}
