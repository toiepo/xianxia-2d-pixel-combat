using Godot;

namespace GameClient.Cutscene;

/// <summary>
/// Manages cinematic Letterbox bars, typewriter dialogue, backdrop dimming (ZIndex -10 behind fighters/VFX),
/// and Camera Zoom. Only Pre-Match Intro pauses BattleSimulation.Step(); Ultimate Intro strictly mirrors
/// SuperFreezeFrames &gt; 0 without adding extra simulation pause.
/// </summary>
public partial class CutsceneManager : Node
{
    public bool IsBlockingSimulation => _preMatchActive;

    private ColorRect _backdropDim = null!; // World-space at ZIndex -10 (behind fighters/VFX)
    private CanvasLayer _uiLayer = null!;
    private ColorRect _topBar = null!;
    private ColorRect _bottomBar = null!;
    private PanelContainer _dialoguePanel = null!;
    private Label _dialogueLabel = null!;
    private Label _bannerLabel = null!;

    private bool _preMatchActive;
    private float _preMatchElapsed;
    private string _dialogueFull = "";
    private float _typeProgress;
    private float _barAmount;
    private bool _ultActive;

    public override void _Ready()
    {
        // World-space dark overlay behind fighters (ZIndex 0) and VFX (ZIndex 5)
        var dimParent = new Node2D { ZIndex = -10 };
        _backdropDim = new ColorRect
        {
            Position = new Vector2(-1200f, -600f),
            Size = new Vector2(2400f, 1200f),
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        dimParent.AddChild(_backdropDim);
        AddChild(dimParent);

        _uiLayer = new CanvasLayer { Layer = 20 };
        AddChild(_uiLayer);

        _topBar = CreateBar(new Vector2(0f, 0f), anchorBottom: false);
        _bottomBar = CreateBar(new Vector2(0f, 0f), anchorBottom: true);
        _uiLayer.AddChild(_topBar);
        _uiLayer.AddChild(_bottomBar);

        _dialoguePanel = new PanelContainer
        {
            Visible = false,
            AnchorLeft = 0.03f, AnchorRight = 0.97f,
            AnchorTop = 1f, AnchorBottom = 1f,
            OffsetTop = -25f, OffsetBottom = -2f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _dialoguePanel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        _dialogueLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _dialogueLabel.AddThemeFontSizeOverride("font_size", 8);
        _dialogueLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.86f, 0.72f));
        _dialoguePanel.AddChild(_dialogueLabel);
        _uiLayer.AddChild(_dialoguePanel);

        _bannerLabel = new Label
        {
            Visible = false,
            AnchorLeft = 0.1f, AnchorRight = 0.9f, AnchorTop = 0.16f, AnchorBottom = 0.3f,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Text = "MYRIAD SWORDS!",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _bannerLabel.AddThemeFontSizeOverride("font_size", 16);
        _bannerLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.80f, 0.36f));
        _bannerLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.09f));
        _bannerLabel.AddThemeConstantOverride("outline_size", 3);
        _uiLayer.AddChild(_bannerLabel);
    }

    public void StartPreMatchIntro(string stageDisplayName = "Cloud Pavilion Summit")
    {
        _preMatchActive = true;
        _preMatchElapsed = 0f;
        _dialogueFull = $"{stageDisplayName} — Let the duel begin!  [Space/Enter/J: Skip]";
        _typeProgress = 0f;
        _dialoguePanel.Visible = true;
        _dialogueLabel.Text = "";
    }

    public void TrySkipIntro()
    {
        if (!_preMatchActive) return;
        _preMatchActive = false;
        _dialoguePanel.Visible = false;
    }

    public void ResetState()
    {
        _preMatchActive = false;
        _ultActive = false;
        _dialoguePanel.Visible = false;
        _bannerLabel.Visible = false;
        _barAmount = 0f;
        ApplyVisuals();
    }

    public void Tick(float delta, int superFreezeFrames, ArenaCameraController camera, string? ultCasterCharId = null)
    {
        if (_preMatchActive)
        {
            _preMatchElapsed += delta;
            _typeProgress += delta * 42f;
            int chars = Mathf.Clamp((int)_typeProgress, 0, _dialogueFull.Length);
            _dialogueLabel.Text = _dialogueFull[..chars];

            if (_preMatchElapsed >= 3.2f)
                TrySkipIntro();
        }

        // Ultimate Intro strictly tracks SuperFreezeFrames > 0 (never pauses sim independently).
        _ultActive = superFreezeFrames > 0;
        if (_ultActive && !string.IsNullOrEmpty(ultCasterCharId))
        {
            _bannerLabel.Text = ultCasterCharId switch
            {
                "thunder_spear_01" => "THUNDER DRAGON SPEAR!",
                "lotus_fan_01" => "PETAL TEMPEST!",
                "boss_sword_demon_01" => "BLOODBLADE CATACLYSM!",
                _ => "MYRIAD SWORDS!"
            };
        }
        _bannerLabel.Visible = _ultActive;

        float targetBar = (_preMatchActive || _ultActive) ? 1f : 0f;
        _barAmount = Mathf.Lerp(_barAmount, targetBar, Mathf.Clamp(delta * 10f, 0f, 1f));
        ApplyVisuals();

        if (_ultActive) camera.SetTargetZoom(1.35f);
        else if (_preMatchActive) camera.SetTargetZoom(1.12f);
        else camera.SetTargetZoom(1.0f);
    }

    private void ApplyVisuals()
    {
        float barHeight = 26f * _barAmount;
        _topBar.OffsetBottom = barHeight;
        _bottomBar.OffsetTop = -barHeight;
        float dimAlpha = _ultActive ? 0.62f * _barAmount : (_preMatchActive ? 0.28f * _barAmount : 0f);
        _backdropDim.Visible = dimAlpha > 0.005f;
        _backdropDim.Color = new Color(0.01f, 0.01f, 0.03f, dimAlpha);
    }

    private static ColorRect CreateBar(Vector2 pos, bool anchorBottom) => new()
    {
        AnchorLeft = 0f, AnchorRight = 1f,
        AnchorTop = anchorBottom ? 1f : 0f,
        AnchorBottom = anchorBottom ? 1f : 0f,
        OffsetTop = 0f, OffsetBottom = 0f,
        Color = Colors.Black,
        MouseFilter = Control.MouseFilterEnum.Ignore
    };
}
