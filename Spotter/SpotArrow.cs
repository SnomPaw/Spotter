namespace Spotter;

/// <summary>The game's focus target, by object id. 0 is nobody.</summary>
public interface ISpotFocus
{
    ulong Current { get; }

    bool Exists(ulong id);

    void Set(ulong id);
}

/// <summary>
/// Puts the game's focus arrow above someone while the mouse is on their eye, or for longer when it is locked. The focus
/// target you had is given back afterwards. If you set or clear the focus yourself in the meantime, that wins.
/// </summary>
public sealed class SpotArrow(ISpotFocus focus)
{
    private bool _borrowed;
    private ulong _own;
    private ulong _shown;

    /// <summary>Who the arrow stays on, or 0.</summary>
    public ulong Locked { get; private set; }

    /// <summary>Locks the arrow on someone, or lets go when it already is on them.</summary>
    public void Toggle(ulong id) => Locked = Locked == id ? 0 : id;

    /// <summary>Once per frame.</summary>
    /// <param name="hovered">Whose eye the mouse is on, or 0.</param>
    public void Update(ulong hovered)
    {
        if (_shown != 0 && focus.Current != _shown)
            LostFocus();

        if (Locked != 0 && !focus.Exists(Locked))
            Locked = 0;

        var wanted = hovered != 0 && focus.Exists(hovered) ? hovered : Locked;
        if (wanted == 0)
        {
            GiveBack();
            return;
        }

        if (wanted == _shown)
            return;

        if (!_borrowed)
        {
            _own = focus.Current;
            _borrowed = true;
        }

        focus.Set(wanted);
        _shown = wanted;
    }

    public void Release()
    {
        Locked = 0;
        Update(0);
    }

    private void LostFocus()
    {
        // The game drops the focus when that person leaves; anything else was you.
        if (focus.Current != 0 || focus.Exists(_shown))
        {
            if (Locked == _shown)
                Locked = 0;
            _borrowed = false;
            _own = 0;
        }

        _shown = 0;
    }

    private void GiveBack()
    {
        if (_borrowed)
            focus.Set(_own != 0 && focus.Exists(_own) ? _own : 0);
        _borrowed = false;
        _own = 0;
        _shown = 0;
    }
}
