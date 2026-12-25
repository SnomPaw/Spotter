namespace Spotter;

/// <summary>One line of the list.</summary>
/// <param name="Key">Stays the same when someone leaves and comes back: name and world, or the object id of an NPC.</param>
/// <param name="Id">The game object id, valid while they are around.</param>
/// <param name="World">Empty for NPCs.</param>
/// <param name="Sync">What their sync plugin knows about them, or null when that is not known.</param>
/// <param name="Gone">Only in a locked list: they are not around right now.</param>
/// <param name="Targeting">They have you as their target.</param>
/// <param name="Friend">In your friend list.</param>
/// <param name="Party">In your party or alliance.</param>
/// <param name="Watched">Their name is in the player search.</param>
/// <param name="Slappy">What Slappy &amp; Grabby knows about them, or null when you are not paired there.</param>
public sealed record SpotEntry(string Key, ulong Id, string Name, string World, SpotKind Kind, float Distance, SyncedPair? Sync = null,
    bool Gone = false, bool Targeting = false, bool Friend = false, bool Party = false, bool Watched = false,
    SlappyPair? Slappy = null)
{
    /// <summary>One of you paused the other, or their mods are held back, so it is as if they were not paired.</summary>
    public bool Apart => Sync is { Apart: true } pair && pair.Plugin == Kind;

    public bool HasProfile => Sync is { HasProfile: true };

    /// <summary>Bytes of video memory their mods take, or -1 when that is not known.</summary>
    public long Vram => Sync?.Load?.VramInUse ?? -1;

    /// <summary>The same for their triangles.</summary>
    public long Triangles => Sync?.Load?.TrianglesInUse ?? -1;

    /// <summary>The last sound of their mods or from Slappy &amp; Grabby, or null when there was none lately.</summary>
    public ModdedSound? Sound => ModdedSound.Newer(Sync?.Sound, Slappy?.Sound);

    public string Label => World.Length > 0 ? $"{Name} @ {World}" : Name;
}
