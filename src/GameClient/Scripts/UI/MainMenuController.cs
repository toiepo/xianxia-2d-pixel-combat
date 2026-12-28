using CoreSimulation.Data;
using CoreSimulation.Simulation;
using GameClient.Rendering;
using GameClient.Session;
using GameClient.Stage;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Minimalist Xianxia Main Menu (480x270) reusing CloudPavilionStage parallax backdrop.
/// Supports both Mouse and Keyboard (WASD/Arrows, Enter/Space/J, Esc).
/// </summary>
public partial class MainMenuController : Node2D
{
    private const string BattleScenePath = "res://Scenes/BattleGreybox.tscn";

    private CloudPavilionStage _stage = null!;
    private Camera2D _camera = null!;
    private VfxQualityController _vfxQuality = null!;
    private SafeAreaContainer _safeArea = null!;
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _aiSubPanel = null!;
    private PanelContainer _card = null!;
    private CharacterSelectPanel _charSelectPanel = null!;
    private SettingsPanelView _settingsPanel = null!;
    private float _camTime;

    private BattleMode _pendingMode = BattleMode.PvPLocal;
    private bool _pendingVsAi;
    private string _pendingAiDifficulty = "normal";
    private string _assetsRoot = "";

    private Button _btnBoss = null!;
    private Button _btnAiEasy = null!;

    public override void _Ready()
    {
        _stage = GetNode<CloudPavilionStage>("CloudPavilionStage");
        _camera = GetNode<Camera2D>("MenuCamera");
        _vfxQuality = GetNode<VfxQualityController>("VfxQuality");

        var cfg = GameSessionConfig.GetOrCreateFallback();
        _vfxQuality.SetQuality(cfg.VfxHighQuality);
        cfg.ApplyAudioSettings();
        var audio = GameClient.Audio.AudioManager.GetOrCreateFallback();
        audio.ClearCombatDucking();
        audio.SetPauseDuck(false);
        audio.PlayBgm("bgm_menu");

        var reg = new StringIdRegistry();
        _assetsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "Assets"));
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01", "arena.json"), reg);
        if (arena.Success && arena.Value is not null)
            _stage.SetArena(arena.Value);
        _stage.LoadStageAssets(Path.Combine(_assetsRoot, "Stages", "cloud_pavilion_01"));
        _stage.SyncCameraX(_camera.Position.X);

        BuildUi();
        _charSelectPanel.InitializeAssets(_assetsRoot);

        if (cfg.OpenModeSelectOnMenu)
        {
            cfg.OpenModeSelectOnMenu = false;
            ShowMainPanel();
        }
        else
        {
            ShowMainPanel();
        }
    }

    public override void _Process(double delta)
    {
        _camTime += (float)delta;
        _camera.Position = new Vector2(Mathf.Round(Mathf.Sin(_camTime * 0.22f) * 28f), -110f);
        _stage.SyncCameraX(_camera.Position.X);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
            return;

        if (key.Keycode == Key.F8)
        {
            _safeArea.ToggleSimulate20x9();
            return;
        }
        if (_charSelectPanel.Visible)
        {
            _charSelectPanel.HandleKey(key.Keycode);
            return;
        }
        if (key.Keycode == Key.Escape)
        {
            if (_settingsPanel.Visible || _aiSubPanel.Visible)
            {
                GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel();
                ShowMainPanel();
            }
            return;
        }
        if (key.Keycode is Key.W or Key.Up) MoveFocus(-1);
        else if (key.Keycode is Key.S or Key.Down) MoveFocus(1);
        else if (key.Keycode is Key.J or Key.Space or Key.Enter)
        {
            if (GetViewport().GuiGetFocusOwner() is Button btn)
                btn.EmitSignal(Button.SignalName.Pressed);
        }
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        _safeArea = new SafeAreaContainer();
        layer.AddChild(_safeArea);

        var center = new CenterContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _safeArea.AddChild(center);

        var frame = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        frame.AddThemeConstantOverride("separation", 6);
        center.AddChild(frame);

        var title = new Label
        {
            Text = "TIÊN KIẾM LUẬN ĐẠO",
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0, 24)
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", new Color(0.88f, 0.78f, 0.42f));
        title.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.08f, 0.12f));
        title.AddThemeConstantOverride("outline_size", 2);
        frame.AddChild(title);

        var sub = new Label
        {
            Text = "— Kiếm Ý Đỉnh Phong —",
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0, 14)
        };
        sub.AddThemeFontSizeOverride("font_size", 8);
        sub.AddThemeColorOverride("font_color", new Color(0.55f, 0.80f, 0.84f));
        frame.AddChild(sub);

        _card = new PanelContainer { CustomMinimumSize = new Vector2(214, 0) };
        _card.AddThemeStyleboxOverride("panel", MakeCardStyle());
        frame.AddChild(_card);

        var cardBody = new VBoxContainer();
        cardBody.AddThemeConstantOverride("separation", 4);
        _card.AddChild(cardBody);

        _mainPanel = new VBoxContainer();
        _mainPanel.AddThemeConstantOverride("separation", 3);
        cardBody.AddChild(_mainPanel);

        _btnBoss = AddMenuButton(_mainPanel, "Đấu Boss (PvE 2-Phase)", () => OpenCharacterSelect(BattleMode.PvEBoss, vsAi: false, "boss_phase_1"));
        AddMenuButton(_mainPanel, "Đấu Máy (vs AI)", ShowAiPanel);
        AddMenuButton(_mainPanel, "Đối Kháng 2 Người (Local PvP)", () => OpenCharacterSelect(BattleMode.PvPLocal, vsAi: false, "normal"));
        AddMenuButton(_mainPanel, "Phòng Tập (Training Room)", () => OpenCharacterSelect(BattleMode.Training, vsAi: false, "normal"));
        AddMenuButton(_mainPanel, "Cài Đặt", ShowSettingsPanel);
        AddMenuButton(_mainPanel, "Thoát", () => GetTree().Quit());

        _aiSubPanel = new VBoxContainer { Visible = false };
        _aiSubPanel.AddThemeConstantOverride("separation", 4);
        cardBody.AddChild(_aiSubPanel);

        var aiTitle = new Label { Text = "CHỌN ĐỘ KHÓ AI", HorizontalAlignment = HorizontalAlignment.Center };
        aiTitle.AddThemeFontSizeOverride("font_size", 10);
        aiTitle.AddThemeColorOverride("font_color", new Color(0.86f, 0.78f, 0.45f));
        _aiSubPanel.AddChild(aiTitle);

        _btnAiEasy = AddMenuButton(_aiSubPanel, "Dễ (Easy)", () => OpenCharacterSelect(BattleMode.PvPLocal, vsAi: true, "easy"));
        AddMenuButton(_aiSubPanel, "Thường (Normal)", () => OpenCharacterSelect(BattleMode.PvPLocal, vsAi: true, "normal"));
        AddMenuButton(_aiSubPanel, "Khó (Hard)", () => OpenCharacterSelect(BattleMode.PvPLocal, vsAi: true, "hard"));
        AddMenuButton(_aiSubPanel, "Quay lại", () => { GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMainPanel(); });

        _charSelectPanel = new CharacterSelectPanel { Visible = false };
        _charSelectPanel.MatchConfirmed += LaunchBattleWithCharacters;
        _charSelectPanel.BackRequested += ShowMainPanel;
        frame.AddChild(_charSelectPanel);

        _settingsPanel = new SettingsPanelView { Visible = false };
        _settingsPanel.VfxQualityChanged += isHigh => _vfxQuality.SetQuality(isHigh);
        _settingsPanel.SafeAreaToggled += on => _safeArea.SetSimulate20x9(on);
        _settingsPanel.BackRequested += () => { GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiCancel(); ShowMainPanel(); };
        frame.AddChild(_settingsPanel);
    }

    private void OpenCharacterSelect(BattleMode mode, bool vsAi, string aiDifficulty)
    {
        _pendingMode = mode;
        _pendingVsAi = vsAi;
        _pendingAiDifficulty = aiDifficulty;
        _card.Visible = false;
        _settingsPanel.Visible = false;
        _charSelectPanel.Open(mode, vsAi, aiDifficulty);
    }

    private void ShowMainPanel()
    {
        _card.Visible = true;
        _mainPanel.Visible = true;
        _aiSubPanel.Visible = false;
        _charSelectPanel.Visible = false;
        _settingsPanel.Visible = false;
        _btnBoss.GrabFocus();
    }

    private void ShowAiPanel()
    {
        _card.Visible = true;
        _mainPanel.Visible = false;
        _aiSubPanel.Visible = true;
        _charSelectPanel.Visible = false;
        _settingsPanel.Visible = false;
        _btnAiEasy.GrabFocus();
    }

    private void ShowSettingsPanel()
    {
        _card.Visible = false;
        _mainPanel.Visible = false;
        _aiSubPanel.Visible = false;
        _charSelectPanel.Visible = false;
        _settingsPanel.RefreshFromConfig();
        _settingsPanel.Visible = true;
        _settingsPanel.FocusFirst();
    }

    private void LaunchBattleWithCharacters(string p1Id, string p2Id)
    {
        var cfg = GameSessionConfig.GetOrCreateFallback();
        cfg.SelectedBattleMode = _pendingMode;
        cfg.VsAiEnabled = _pendingVsAi;
        cfg.AiDifficulty = _pendingAiDifficulty;
        cfg.P1CharacterId = p1Id;
        cfg.P2CharacterId = p2Id;
        GetTree().ChangeSceneToFile(BattleScenePath);
    }

    private void MoveFocus(int dir)
    {
        var container = _aiSubPanel.Visible ? _aiSubPanel : (_mainPanel.Visible ? _mainPanel : null);
        if (container is null) return;
        var buttons = new List<Button>();
        foreach (var child in container.GetChildren())
            if (child is Button b && b.Visible) buttons.Add(b);
        if (buttons.Count == 0) return;

        var focused = GetViewport().GuiGetFocusOwner() as Button;
        int idx = focused is not null ? buttons.IndexOf(focused) : -1;
        int next = idx < 0 ? 0 : (idx + dir + buttons.Count) % buttons.Count;
        if (next != idx) GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiMove();
        buttons[next].GrabFocus();
    }

    private static Button AddMenuButton(VBoxContainer parent, string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 20),
            ClipText = false
        };
        btn.AddThemeFontSizeOverride("font_size", 9);
        btn.AddThemeColorOverride("font_color", new Color(0.86f, 0.90f, 0.90f));
        btn.AddThemeColorOverride("font_hover_color", new Color(0.90f, 0.82f, 0.45f));
        btn.AddThemeColorOverride("font_focus_color", new Color(0.90f, 0.82f, 0.45f));
        btn.AddThemeStyleboxOverride("normal", MakeBtnStyle(new Color(0.10f, 0.16f, 0.21f, 0.88f), new Color(0.32f, 0.48f, 0.56f, 0.85f)));
        btn.AddThemeStyleboxOverride("hover", MakeBtnStyle(new Color(0.16f, 0.26f, 0.30f, 0.94f), new Color(0.85f, 0.72f, 0.36f, 0.90f)));
        btn.AddThemeStyleboxOverride("focus", MakeBtnStyle(new Color(0.16f, 0.26f, 0.30f, 0.94f), new Color(0.88f, 0.76f, 0.40f, 0.90f)));
        btn.Pressed += () =>
        {
            if (text != "Quay lại") GameClient.Audio.AudioManager.GetOrCreateFallback().PlayUiConfirm();
            onPressed();
        };
        parent.AddChild(btn);
        return btn;
    }

    private static StyleBoxFlat MakeCardStyle() => new()
    {
        BgColor = new Color(0.05f, 0.08f, 0.12f, 0.86f),
        BorderColor = new Color(0.68f, 0.58f, 0.30f, 0.86f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 8,
        ContentMarginRight = 8,
        ContentMarginTop = 7,
        ContentMarginBottom = 7
    };

    private static StyleBoxFlat MakeBtnStyle(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 6,
        ContentMarginRight = 6,
        ContentMarginTop = 2,
        ContentMarginBottom = 2
    };
}
