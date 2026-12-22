using Engine.Logic;
using Microsoft.Xna.Framework;
using Vista;

namespace Engine.Scripting;

/// <summary>
/// The Vista UI showcase (Content/UI/UIShowcase.xml + .css): a landing page for a made-up game built from
/// Vista's components. This script only wires them up: the intro, the nav bar, the shader lab and leaving.
/// </summary>
public sealed class UIShowcaseScript : ScriptBehaviour
{
    public const string ScriptId = "ui-showcase";

    /// <summary>Another document can be shown instead (a component gallery).</summary>
    public string Document = "UI/UIShowcase";
    /// <summary>0 plays the intro; 1-7 open at that section without it.</summary>
    public int StartSection;

    private static readonly string[] Sections = { "#hero", "#worlds", "#lab", "#numbers", "#signals" };
    private static readonly string[] All = { "#hero", "#hero", "#genres", "#worlds", "#lab", "#numbers", "#signals", "#closing" };
    private static readonly string[] Shaders = { "Aurora", "MeshGradient", "LightRays", "LiquidMetal", "DotGrid" };

    private UIManager _ui;
    private bool _wired, _intro, _reducedBefore;
    private float _underline;
    private int _current = -1;

    public override void Start()
    {
        _reducedBefore = UIMotion.Reduced;
        _ui = GameUI.Open(Document, 1080f);
        if (_ui == null) return;
        GameFlow.EscapeQuits = false;
        _intro = StartSection <= 0;
        _underline = 0;
        _ui.Loaded += () => _wired = false;
        _ui.Clicked += element => Click(element.Id);
    }

    public override void Stop()
    {
        UIMotion.Reduced = _reducedBefore;
        GameFlow.EscapeQuits = true;
        GameUI.Close(_ui);
        _ui = null;
        _wired = false;
    }

    public override void Update()
    {
        if (_ui == null) return;
        if (GameInput.MenuBack) { Leave(); return; }
        var scroll = _ui.Component<ScrollView>("#scroll");
        if (scroll == null) return;
        if (!_wired) Wire(scroll);

        if (_intro)
        {
            var count = _ui.Component<CountUp>("#loading");
            if (GameInput.AnyInputPressed || count?.Done != false) EndIntro();
            return;
        }

        float stick = GameInput.RightStick.Y;
        if (System.Math.Abs(stick) > 0.15f) scroll.ScrollBy(-stick * 1400f * DeltaTime);

        int current = 0;
        for (int i = 1; i < Sections.Length; i++)
            if (_ui.Get(Sections[i]) is { } section && section.Position.Y < _ui.CanvasSize.Y * 0.5f) current = i;
        if (current != _current)
        {
            _current = current;
            for (int i = 0; i < Sections.Length; i++) _ui.SetClass("#nav" + i, "current", i == current);
        }
        _ui.SetClass("#nav", "small", scroll.Offset > 500);
        if (_ui.Get("#underline") is { } underline)
        {
            _underline = MathHelper.Lerp(_underline, current * 150f, UIMotion.Damp(12, DeltaTime));
            underline.RuntimeOffset = new Vector2(_underline, 0);
        }
    }

    private void Wire(ScrollView scroll)
    {
        _wired = true;
        _current = -1;
        _ui.SetClass("#intro", "gone", !_intro);
        if (!_intro && StartSection > 0 && _ui.Get(All[System.Math.Min(StartSection, All.Length - 1)]) is { } target)
            scroll.ScrollTo(target.Position.Y - _ui.Get("#scroll").Position.Y + scroll.Offset, jump: true);
        _ui.SetText("#motion", UIMotion.Reduced ? "Motion: off" : "Motion: on");

        var preview = _ui.Component<ShaderSurface>("#preview");
        var dock = _ui.Component<Dock>("#dock");
        if (preview == null || dock == null) return;
        dock.Changed += index =>
        {
            preview.Shader = Shaders[index];
            // The dot grid needs darker dots than the others to read.
            preview.Palette = Shaders[index] == "DotGrid"
                ? new[] { new Vector4(0.25f, 0.27f, 0.42f, 1), new Vector4(0.43f, 0.29f, 1, 1), new Vector4(0.15f, 0.83f, 1, 1) }
                : null;
        };
        dock.Select(0);
        Slider("#speed", value => preview.Speed = value * value * 8f);
        Slider("#intensity", value => preview.Intensity = 0.3f + value * 1.4f);
        Slider("#hue", value => preview.Hue = value);
    }

    private void Slider(string selector, System.Action<float> apply)
    {
        if (_ui.Component<Slider>(selector) is not { } slider) return;
        slider.Changed += apply;
        apply(slider.Value);
    }

    private void EndIntro()
    {
        var transition = _ui.Component<PageTransition>("#transition");
        if (transition == null) { Uncover(); return; }
        transition.Run(Uncover);
    }

    private void Uncover()
    {
        _intro = false;
        _ui.SetClass("#intro", "gone", true);
        RestartEntrances();
    }

    private void RestartEntrances()
    {
        foreach (var node in _ui.QueryAll("split-text, blur-text, count-up, [data-use]"))
        {
            var view = _ui.Find(node);
            view?.Component<GlyphText>()?.Restart();
            view?.Component<Reveal>()?.Restart();
            if (view?.Component<CountUp>() is { } count && node.Id != "loading") count.Restart();
        }
    }

    private void Click(string id)
    {
        var scroll = _ui.Component<ScrollView>("#scroll");
        if (scroll == null || _intro) return;
        if (id is "play" or "explore") Go(scroll, id == "play" ? "#closing" : "#worlds");
        else if (id != null && id.StartsWith("nav") && int.TryParse(id.Substring(3), out int section)) Go(scroll, Sections[section]);
        else if (id == "motion")
        {
            UIMotion.Reduced = !UIMotion.Reduced;
            _ui.SetText("#motion", UIMotion.Reduced ? "Motion: off" : "Motion: on");
        }
        else if (id == "again")
        {
            _ui.Component<PageTransition>("#transition")?.Run(() =>
            {
                scroll.ScrollTo(0, jump: true);
                _ui.Focus(null);
                RestartEntrances();
            });
        }
        else if (id == "leave") Leave();
    }

    private void Go(ScrollView scroll, string selector)
    {
        if (_ui.Get(selector) is not { } target) return;
        scroll.ScrollTo(target.Position.Y - _ui.Get("#scroll").Position.Y + scroll.Offset);
    }

    private static void Leave() => GameFlow.LoadScene("Scenes/MainMenu");
}
