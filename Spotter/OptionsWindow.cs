using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>Spotter's options in a window that can be made any size and scrolls.</summary>
public sealed class OptionsWindow : Window
{
    private readonly SpotterHost _host;
    private readonly SpotLook _look;

    public WindowFinder Finder { get; }

    public OptionsWindow(SpotterHost host) : base("Spotter options###SpotterOptions")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        Finder = new WindowFinder(this, "Options", host.Login, host.Log);
        Size = new Vector2(350, 480);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(240, 160),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _look.Begin(this, _host.Settings.Background, 1f, true);
    }

    public override void PostDraw() => _look.End();

    public override void OnClose() => SpotterSettingsUi.SaveNow(_host.Save);

    public override void Draw()
    {
        // The other windows show themselves as they are in use, or a change to their background could not be seen.
        if (IsFocused || SpotDraw.MouseOverWindow())
            SpotterSettingsUi.ShowWindowsInUse();
        SpotterSettingsUi.Draw(_host);
    }
}
