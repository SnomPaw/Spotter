using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>The dot in the world on who targets you (<see cref="TargetDots"/>): on or off, and how it looks.</summary>
public sealed class DotWindow : Window
{
    private readonly SpotterHost _host;
    private readonly SpotLook _look;

    public WindowFinder Finder { get; }

    public DotWindow(SpotterHost host) : base("Target dot###SpotterDot")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        Finder = new WindowFinder(this, "Target dot", host.Login, host.Log);
        Size = new Vector2(320, 210);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(250, 110),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        var settings = _host.Settings;
        _look.Begin(this, settings.Background, settings.Opacity, false,
            fade: new SpotFading(settings.FadeOut, settings.FadedOpacity, SpotterSettingsUi.PreviewFade));
    }

    public override void PostDraw() => _look.End();

    public override void OnClose() => SpotterSettingsUi.SaveNow(_host.Save);

    public override void Draw()
    {
        _look.MouseOver = SpotDraw.MouseOverWindow();
        SpotterSettingsUi.DrawDots(_host.Settings, _host.Save);
        SpotterSettingsUi.SaveWhenDone(_host.Save);
    }
}
