namespace Spotter;

/// <summary>
/// What the mouse points at, for all of Spotter's windows together: they share one arrow, and hold their lists still while
/// the mouse is on something that must not move away from under it.
/// </summary>
public sealed class SpotPointer(ISpotFocus focus)
{
    private readonly SpotArrow _arrow = new(focus);
    private int _frame = -1;
    private ulong _hovered;
    private bool _hold;

    /// <summary>The mouse was on a person or a button in the last frame.</summary>
    public bool HoldStill { get; private set; }

    public bool IsLocked(SpotEntry entry) => !entry.Gone && _arrow.Locked != 0 && _arrow.Locked == entry.Id;

    public void Toggle(ulong id) => _arrow.Toggle(id);

    /// <summary>
    /// Every window calls this before it draws, also while it is folded; the first one in a frame settles the frame before.
    /// </summary>
    public void Frame(int frame)
    {
        if (frame == _frame)
            return;

        _frame = frame;
        _arrow.Update(_hovered);
        HoldStill = _hold;
        _hovered = 0;
        _hold = false;
    }

    public void Hover(ulong id)
    {
        _hovered = id;
        _hold = true;
    }

    public void Hold() => _hold = true;

    public void Release()
    {
        _hovered = 0;
        _hold = false;
        HoldStill = false;
        _arrow.Release();
    }
}
