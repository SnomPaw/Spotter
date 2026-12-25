using Dalamud.Plugin.Services;

namespace Spotter;

/// <summary>Whether you are in the game with a character, and not in the main menu or still on the way in.</summary>
public sealed class LoginWatch(IClientState client, IObjectTable objects)
{
    private bool _inGame;

    /// <summary>There is no character while a zone loads either, so once it was there only logging out counts.</summary>
    public bool InGame
    {
        get
        {
            _inGame = client.IsLoggedIn && (_inGame || objects[0] != null);
            return _inGame;
        }
    }

    /// <summary>In group pose the windows would only be in the way. They stay open, so they are back right after.</summary>
    public bool Posing => client.IsGPosing;
}
