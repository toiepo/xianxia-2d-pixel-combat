using GameClient.Session;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Shared Settings panel used in both MainMenu and PauseMenuOverlay.
/// Uses linear 0..1 sliders converted with Mathf.LinearToDb and strictly non-HDR colors (RGB <= 0.90).
/// </summary>
public partial class SettingsPanelView : PanelContainer
{
    public event Action<bool>? VfxQualityChanged;
    public event Action<bool>? SafeAreaToggled;
    public event Action? BackRequested;

    private HSlider _masterSlider = null!;
    private HSlider _bgmSlider = null!;
    private HSlider _sfxSlider = null!;
    private Label _masterVal = null!;
    private Label _bgmVal = null!;
    private Label _sfxVal = null!;
    private Button _vfxBtn = null!;
    private Button _displayBtn = null!;
    private Button _vsyncBtn = null!;
    private Button _safeBtn = null!;
    private Button _backBtn = null!;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", MakePanelStyle());
        CustomMinimumSize = new Vector2(220, 0);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        var title = new Label
        {
            Text = "SETTINGS",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 11);
        title.AddThemeColorOverride("font_color", new Color(0.88f, 0.78f, 0.42f));
        root.AddChild(title);

        (_masterSlider, _masterVal) = AddSliderRow(root, "Master Volume", v =>
        {
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.MasterVolume = v;
            GameSessionConfig.SetBusVolume("Master", v);
            cfg.SaveSettings();
            _masterVal.Text = $"{(int)Mathf.Round(v * 100)}%";
        });
        (_bgmSlider, _bgmVal) = AddSliderRow(root, "BGM Volume", v =>
        {
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.BgmVolume = v;
            GameSessionConfig.SetBusVolume("BGM", v);
            cfg.SaveSettings();
            _bgmVal.Text = $"{(int)Mathf.Round(v * 100)}%";
        });
        (_sfxSlider, _sfxVal) = AddSliderRow(root, "SFX Volume", v =>
        {
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.SfxVolume = v;
            GameSessionConfig.SetBusVolume("SFX", v);
            cfg.SaveSettings();
            _sfxVal.Text = $"{(int)Mathf.Round(v * 100)}%";
        });

        _vfxBtn = MakeButton("");
        _vfxBtn.Pressed += () =>
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.VfxHighQuality = !cfg.VfxHighQuality;
            cfg.SaveSettings();
            RefreshLabels();
            VfxQualityChanged?.Invoke(cfg.VfxHighQuality);
        };
        root.AddChild(_vfxBtn);

        _displayBtn = MakeButton("");
        _displayBtn.Pressed += () =>
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.IsFullscreen = !cfg.IsFullscreen;
            cfg.ApplyDisplaySettings();
            cfg.SaveSettings();
            RefreshLabels();
        };
        root.AddChild(_displayBtn);

        _vsyncBtn = MakeButton("");
        _vsyncBtn.Pressed += () =>
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.VSyncEnabled = !cfg.VSyncEnabled;
            cfg.ApplyDisplaySettings();
            cfg.SaveSettings();
            RefreshLabels();
        };
        root.AddChild(_vsyncBtn);

        _safeBtn = MakeButton("");
        _safeBtn.Visible = AssetPathResolver.IsDevMode();
        _safeBtn.Pressed += () =>
        {
            GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.SimulateSafeArea20x9 = !cfg.SimulateSafeArea20x9;
            RefreshLabels();
            SafeAreaToggled?.Invoke(cfg.SimulateSafeArea20x9);
        };
        root.AddChild(_safeBtn);

        _backBtn = MakeButton("Back");
        _backBtn.Pressed += () => BackRequested?.Invoke();
        root.AddChild(_backBtn);

        RefreshFromConfig();
    }

    public void RefreshFromConfig()
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        _masterSlider.SetValueNoSignal(cfg.MasterVolume);
        _bgmSlider.SetValueNoSignal(cfg.BgmVolume);
        _sfxSlider.SetValueNoSignal(cfg.SfxVolume);
        _masterVal.Text = $"{(int)Mathf.Round(cfg.MasterVolume * 100)}%";
        _bgmVal.Text = $"{(int)Mathf.Round(cfg.BgmVolume * 100)}%";
        _sfxVal.Text = $"{(int)Mathf.Round(cfg.SfxVolume * 100)}%";
        RefreshLabels();
    }

    public void FocusFirst() => _masterSlider?.GrabFocus();

    private void RefreshLabels()
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        _vfxBtn.Text = $"VFX Quality: {(cfg.VfxHighQuality ? "High" : "Low")}";
        _displayBtn.Text = $"Display: {(cfg.IsFullscreen ? "Fullscreen" : "Windowed")} (Alt+Enter)";
        _vsyncBtn.Text = $"VSync: {(cfg.VSyncEnabled ? "ON" : "OFF")}";
        _safeBtn.Text = $"Safe Area 20:9 (F8): {(cfg.SimulateSafeArea20x9 ? "ON" : "OFF")}";
    }

    private static (HSlider Slider, Label ValueLabel) AddSliderRow(VBoxContainer parent, string labelText, Action<float> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        parent.AddChild(row);

        var lbl = new Label { Text = labelText, CustomMinimumSize = new Vector2(88, 16) };
        lbl.AddThemeFontSizeOverride("font_size", 8);
        lbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.90f));
        row.AddChild(lbl);

        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.05,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.All
        };
        row.AddChild(slider);

        var val = new Label { Text = "100%", CustomMinimumSize = new Vector2(30, 16), HorizontalAlignment = HorizontalAlignment.Right };
        val.AddThemeFontSizeOverride("font_size", 8);
        val.AddThemeColorOverride("font_color", new Color(0.82f, 0.85f, 0.72f));
        row.AddChild(val);

        slider.ValueChanged += v => onChanged((float)v);
        return (slider, val);
    }

    private static Button MakeButton(string text)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 20),
            ClipText = false
        };
        b.AddThemeFontSizeOverride("font_size", 9);
        return b;
    }

    private static StyleBoxFlat MakePanelStyle() => new()
    {
        BgColor = new Color(0.06f, 0.09f, 0.12f, 0.92f),
        BorderColor = new Color(0.68f, 0.58f, 0.30f, 0.88f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 10,
        ContentMarginRight = 10,
        ContentMarginTop = 8,
        ContentMarginBottom = 8
    };
}
